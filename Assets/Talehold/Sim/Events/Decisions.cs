using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Events
{
    /// <summary>대기 중인 성주 결정 하나 (05 5.7 성주 결정 구현 규칙).</summary>
    public sealed class PendingDecision
    {
        public int Id { get; }
        public StoryletDef Storylet { get; }
        public EntryId Fact { get; }
        public IReadOnlyDictionary<string, Character> Roles { get; }
        /// <summary>배역 순서(문구 자리표시자).</summary>
        public IReadOnlyList<Character> Order { get; }
        public bool Urgent => Storylet.Decision.Urgency == DecisionUrgency.Urgent;
        /// <summary>request의 기한 틱. urgent는 -1.</summary>
        public long ExpiresAt { get; }
        public long CreatedTick { get; }

        internal PendingDecision(int id, StoryletDef s, EntryId fact, IReadOnlyDictionary<string, Character> roles, IReadOnlyList<Character> order, long created, long expiresAt)
        {
            Id = id;
            Storylet = s;
            Fact = fact;
            Roles = roles;
            Order = order;
            CreatedTick = created;
            ExpiresAt = expiresAt;
        }

        /// <summary>문구 자리표시자: 배역 이름 순서.</summary>
        public string[] Args => Order.Select(c => c.Name).ToArray();
    }

    /// <summary>결정 대기열 (World.Decisions). urgent가 있으면 생활 시계가 멈춘다.</summary>
    public sealed class DecisionQueue
    {
        readonly List<PendingDecision> _items = new List<PendingDecision>();
        int _next = 1;

        public IReadOnlyList<PendingDecision> Items => _items;
        public bool HasUrgent => _items.Any(d => d.Urgent);
        public PendingDecision Get(int id) => _items.Find(d => d.Id == id);

        /// <summary>알림함 순서: urgent 먼저, 그다음 남은 시간이 적은 순, 같으면 ID 순.</summary>
        public IEnumerable<PendingDecision> Inbox => _items.OrderByDescending(d => d.Urgent).ThenBy(d => d.ExpiresAt).ThenBy(d => d.Id);

        internal PendingDecision Add(StoryletDef s, EntryId fact, IReadOnlyDictionary<string, Character> roles, IReadOnlyList<Character> order, long now, long expiresAt)
        {
            var d = new PendingDecision(_next++, s, fact, roles, order, now, expiresAt);
            _items.Add(d);
            return d;
        }

        internal void Remove(PendingDecision d) => _items.Remove(d);
    }

    /// <summary>성주의 결정을 고른다 (07 7.11).</summary>
    public sealed class ChooseDecisionCommand : Command
    {
        public int Decision { get; }
        public string Choice { get; }

        public ChooseDecisionCommand(int decision, string choice)
        {
            Decision = decision;
            Choice = choice;
        }
    }

    /// <summary>
    /// 결정 처리 (05 5.7 성주 결정 구현 규칙): 대기열에 넣기, ChooseDecision, 기한 만료(정시 단계).
    /// </summary>
    public sealed class DecisionSystem : ITickSystem
    {
        readonly GameData _data;

        public DecisionSystem(GameData data) => _data = data;

        public void Register(World world)
        {
            world.Commands.Register<ChooseDecisionCommand>((w, cmd) =>
            {
                var d = w.Decisions.Get(cmd.Decision);
                if (d == null) return CommandResult.Reject("err.no_decision");
                var choice = d.Storylet.Decision.Choice(cmd.Choice);
                if (choice == null) return CommandResult.Reject("err.unknown_choice");
                cmd.Fact = Resolve(w, d, choice, false);
                return CommandResult.Ok();
            });
            world.Pipeline.Register(TickStage.Hourly, this);
        }

        /// <summary>스토리렛이 결정과 함께 발생했다 → 대기열. urgent면 자동 일시정지.</summary>
        public PendingDecision Open(World world, StoryletDef s, EntryId fact, IReadOnlyDictionary<string, Character> roles, IReadOnlyList<Character> order)
        {
            var dec = s.Decision;
            long now = world.Clock.Tick;
            long expires = dec.Urgency == DecisionUrgency.Urgent ? -1
                : now + (long)Math.Round((dec.ExpiresInHours ?? _data.Balance.Decisions.DefaultExpiresHours) * SimClock.MinutesPerHour);
            var d = world.Decisions.Add(s, fact, roles, order, now, expires);
            if (d.Urgent) world.RequestPause();
            return d;
        }

        /// <summary>기한 만료: 기본 선택을 성주의 결정으로 적용한다(정시 단계).</summary>
        public void Tick(World world)
        {
            long now = world.Clock.Tick;
            foreach (var d in world.Decisions.Items.Where(d => !d.Urgent && now >= d.ExpiresAt).OrderBy(d => d.Id).ToList())
                Resolve(world, d, d.Storylet.Decision.Choice(d.Storylet.Decision.DefaultChoice), true);
        }

        /// <summary>선택 사실 → 가치관 반응 → 효과. 선택 사실 ID를 돌려준다.</summary>
        public EntryId Resolve(World world, PendingDecision d, DecisionChoiceDef choice, bool expired)
        {
            var s = d.Storylet;
            long now = world.Clock.Tick;
            world.Decisions.Remove(d);
            var fact = world.Log.Record(now, LogType.Command, expired ? "DecisionExpired" : "ChooseDecision", s.Log.Importance,
                d.Order.Select(c => c.Id).ToArray(), new[] { new CauseCandidate(d.Fact, CauseKind.Trigger, 1f) }, LogFlags.PlayerDecision,
                s.ChoiceLogKey(choice.Id), d.Args);

            // 가치관 반응 (3.11)
            var b = _data.Balance.Decisions;
            var liked = _data.MoodFactors.Find(m => m.Id == b.LikedMood);
            var disliked = _data.MoodFactors.Find(m => m.Id == b.DislikedMood);
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value))
            {
                int reaction = Reaction(c, choice);
                if (reaction == 0) continue;
                c.LoyaltyTrack.Change(fact.Id, Math.Max(-b.LoyaltyMax, Math.Min(b.LoyaltyMax, reaction * b.LoyaltyPerReaction)), now);
                if (reaction >= b.MoodThreshold && liked != null) c.MoodFactors.Add(liked, now, 1f, 0, fact.Id);
                else if (reaction <= -b.MoodThreshold && disliked != null) c.MoodFactors.Add(disliked, now, 1f, 0, fact.Id);
            }

            DslEffects.ApplyAll(choice.ParsedEffects, new EffectScope(world, _data, d.Roles, fact.Id, s.Id));
            return fact.Id;
        }

        /// <summary>반응 = Σ 태그 값 × 그 가치관 강도 (3.11).</summary>
        public static int Reaction(Character c, DecisionChoiceDef choice)
        {
            int r = 0;
            foreach (var kv in choice.Values) r += kv.Value * c.ValueOf(kv.Key);
            return r;
        }
    }
}
