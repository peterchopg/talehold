using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 오늘 00:00 이후의 변화 (07 7.3 W6 UI 2차 상단 바). View가 추적한다(Sim은 모른다).
    /// 날이 바뀌면 그때 값을 기준으로 삼는다.
    /// </summary>
    public sealed class DailyChange
    {
        int _day = -1;
        long _start;

        public long Update(int day, long value)
        {
            if (day != _day)
            {
                _day = day;
                _start = value;
            }
            return value - _start;
        }

        public static string Format(long delta) => delta > 0 ? "+" + delta : delta < 0 ? "−" + (-delta) : "±0";
    }

    /// <summary>
    /// 최근 하루(24시간) 변화 (07 7.3 식량이 줄어드는 이유). 한 시간마다 값을 재 두고, 하루치가 모이기 전에는 null.
    /// 0시 기준 오늘 변화는 수확 전 아침 끼니만으로 음수가 되어 쪽지를 고르는 데 쓰지 않는다(3차 플레이 시험).
    /// </summary>
    public sealed class RollingChange
    {
        readonly Queue<(long tick, long value)> _samples = new Queue<(long, long)>();
        long _lastHour = long.MinValue;

        public long? Update(long tick, long value)
        {
            if (_samples.Count > 0 && tick < _lastHour * SimClock.MinutesPerHour) { _samples.Clear(); _lastHour = long.MinValue; } // 불러오기로 시간이 되돌아감
            long hour = tick / SimClock.MinutesPerHour;
            if (hour != _lastHour) { _lastHour = hour; _samples.Enqueue((tick, value)); }
            while (_samples.Count > 1 && tick - _samples.Peek().tick > SimClock.MinutesPerDay) _samples.Dequeue();
            var first = _samples.Peek();
            return tick - first.tick >= SimClock.MinutesPerDay - SimClock.MinutesPerHour ? value - first.value : (long?)null;
        }
    }

    /// <summary>최근 소식의 종류 아이콘 (07 7.3 W6 UI 2차).</summary>
    public enum FeedCategory { Relation, Event, Battle, Economy, Hero, State }

    public static class FeedCategories
    {
        public static FeedCategory Of(LogType type)
        {
            switch (type)
            {
                case LogType.Interaction: return FeedCategory.Relation;
                case LogType.Storylet:
                case LogType.Command:
                case LogType.Decision: return FeedCategory.Event;
                case LogType.Battle:
                case LogType.Death: return FeedCategory.Battle;
                case LogType.Economy: return FeedCategory.Economy;
                case LogType.Hero: return FeedCategory.Hero;
                default: return FeedCategory.State;
            }
        }

        public static string GlyphKey(FeedCategory c)
        {
            switch (c)
            {
                case FeedCategory.Relation: return "hud.feedkind.relation";
                case FeedCategory.Event: return "hud.feedkind.event";
                case FeedCategory.Battle: return "hud.feedkind.battle";
                case FeedCategory.Economy: return "hud.feedkind.economy";
                case FeedCategory.Hero: return "hud.feedkind.hero";
                default: return "hud.feedkind.state";
            }
        }
    }

    /// <summary>값 → 구간 번호 (경계를 넘은 수). 요새 분위기 라벨·하트 수.</summary>
    public static class Bands
    {
        public static int Of(IReadOnlyList<float> bounds, float value)
        {
            int n = 0;
            foreach (var b in bounds) if (value >= b) n++;
            return n;
        }

        public static string MoodLabel(GameData data, float mood) => data.Strings.Get("hud.mood." + Of(data.Balance.Hud.MoodBands, mood));
    }

    /// <summary>
    /// 선택한 주민 카드의 내용 (07 7.3 W6 UI 2차). 순수 C#. Sim 상태는 읽기만 한다.
    /// </summary>
    public sealed class ResidentCard
    {
        public sealed class Trait
        {
            public string Name;
            public string ColorHex;
            /// <summary>런 중에 생긴 특성(03 3.10, generated: false) — 금 테두리.</summary>
            public bool Earned;
        }

        public sealed class Relation
        {
            public string Name;
            public string Label;
            public int Hearts;
            public bool Hostile;
        }

        public CharacterId Id;
        public string Name;
        public string ArchetypeId;
        public string Subtitle;      // 종족 · 나이대
        public string Job;
        public string Fame;          // 명성 단계 라벨
        public bool Hero;
        public string Emotion;       // EmotionIds
        public List<Trait> Traits = new List<Trait>();
        public string Action;
        /// <summary>부상 상태 한 줄 (07 부상 표시). 고민 줄에 먼저 나온다.</summary>
        public string Injury;
        public float Mood;           // -100~100
        public string MoodLabel;
        public float Stress;
        public float Loyalty;
        public List<(string label, float value)> Needs = new List<(string, float)>();
        public List<Relation> Relations = new List<Relation>();

        public static ResidentCard Build(World world, GameData data, CharacterId id)
        {
            var c = world.Characters.Get(id);
            if (c == null) return null;
            var s = data.Strings;
            var hud = data.Balance.Hud;
            var card = new ResidentCard
            {
                Id = id,
                Name = c.Name,
                ArchetypeId = c.ArchetypeId,
                Subtitle = (data.Races.Find(r => r.Id == c.RaceId)?.Name ?? c.RaceId) + " · " + (data.Ages.Find(a => a.Id == c.AgeId)?.Name ?? c.AgeId) + " · " + s.Get("gender." + c.GenderId),
                Job = c.JobId == null ? s.Get("info.no_job") : data.Job(c.JobId)?.Name ?? c.JobId,
                Hero = c.IsHero,
                Mood = c.Mood,
                MoodLabel = Bands.MoodLabel(data, c.Mood),
                Stress = c.Stress,
                Loyalty = c.Loyalty,
                Emotion = Portraits.PortraitList.EmotionOf(c, data, false),
            };

            var fame = data.Balance.Fame;
            int tier = c.Fame >= fame.Legend ? 3 : c.Fame >= fame.Renowned ? 2 : c.Fame >= fame.Known ? 1 : 0;
            card.Fame = s.Get("hud.card.fame." + tier);

            foreach (var t in c.Traits)
            {
                var def = data.Traits.Find(x => x.Id == t);
                string tag = def?.Tags.FirstOrDefault();
                card.Traits.Add(new Trait
                {
                    Name = def?.Name ?? t,
                    ColorHex = tag != null && hud.TraitTagColors.TryGetValue(tag, out var hex) ? hex : hud.TraitDefaultColor,
                    Earned = def != null && !def.Generated,
                });
            }

            card.Action = c.Injury == InjuryLevel.Dying ? s.Get("hud.card.down") // 쓰러져 결정하지 않는다 (04 단계 9b)
                : c.Action == null || c.Action.Completed ? s.Get("hud.card.idle") : Info.ResidentInfo.NowName(world, data, c);
            card.Injury = Info.ResidentInfo.InjuryStatus(world, data, c);
            foreach (var need in NeedIds.All) card.Needs.Add((s.Get("need." + need), c.Need(need)));

            // 가까운 관계: 호감 절댓값이 큰 순 (같으면 ID 순)
            foreach (var r in world.Relations.All.Where(r => r.From == id && world.Characters.Get(r.To)?.Status == CharacterStatus.Active)
                         .OrderByDescending(r => System.Math.Abs(r.Affinity.Value)).ThenBy(r => r.To.Value).Take(hud.CardRelations))
            {
                var other = world.Characters.Get(r.To);
                card.Relations.Add(new Relation
                {
                    Name = other.Name,
                    Label = s.Get(r.Label == null ? "relation.label.none" : "relation.label." + r.Label),
                    Hearts = Bands.Of(hud.HeartAffinity, r.Affinity.Value),
                    Hostile = r.Affinity.Value < 0f,
                });
            }
            return card;
        }

        /// <summary>
        /// 카드의 이유 한 줄 (07 7.3, 12.10): 이유 문장의 첫 문장만(덧붙임·망설임 없음).
        /// 문장이 없으면(하는 일 없음·빈사·전투 결정) null.
        /// </summary>
        public static string WhyLine(Info.WhyResult r) =>
            r == null || r.Kind == Info.WhyKind.None || r.Kind == Info.WhyKind.Battle ? null : r.First;

        /// <summary>
        /// 이유 한 줄을 다시 만들지 정하는 열쇠 (07 7.3): 고른 주민·결정 기록 시각·지금 행동(ID·시작 시각)·가는 중/하는 중·
        /// 묶임(상호작용이 풀리는 시각)·결정 밖의 일 갈래·빈사. 값으로만 견주고 할당하지 않는다.
        /// </summary>
        public readonly struct WhyKey : System.IEquatable<WhyKey>
        {
            public readonly CharacterId Id;
            public readonly long TraceTick;
            public readonly string ActionId;
            public readonly long ActionStart;
            public readonly bool Moving;
            public readonly long BoundUntil;
            public readonly Sim.AI.OutsideWork Outside;
            public readonly bool Dying;

            public WhyKey(CharacterId id, long traceTick, string actionId, long actionStart, bool moving, long boundUntil, Sim.AI.OutsideWork outside, bool dying)
            {
                Id = id;
                TraceTick = traceTick;
                ActionId = actionId;
                ActionStart = actionStart;
                Moving = moving;
                BoundUntil = boundUntil;
                Outside = outside;
                Dying = dying;
            }

            public static WhyKey Of(World world, Character c)
            {
                var a = c.Action;
                return new WhyKey(c.Id, c.Traces?.Latest?.Tick ?? -1, a?.Def.Id, a?.StartTick ?? -1, a != null && !a.Performing,
                    c.BusyUntilTick > world.Clock.Tick ? c.BusyUntilTick : -1, Sim.AI.DecisionSystem.OutsideWorkOf(world, c), c.Injury == InjuryLevel.Dying);
            }

            public bool Equals(WhyKey o) => Id.Equals(o.Id) && TraceTick == o.TraceTick && string.Equals(ActionId, o.ActionId)
                                            && ActionStart == o.ActionStart && Moving == o.Moving && BoundUntil == o.BoundUntil
                                            && Outside == o.Outside && Dying == o.Dying;
            public override bool Equals(object obj) => obj is WhyKey o && Equals(o);
            public override int GetHashCode() => Id.GetHashCode() ^ TraceTick.GetHashCode() ^ ActionStart.GetHashCode();
        }

        /// <summary>
        /// 카드의 이유 한 줄 캐시 (07 7.3). 카드는 0.2초마다 다시 그리지만 문장은 열쇠가 바뀔 때만 새로 만든다.
        /// 같은 열쇠면 같은 문자열 객체를 돌려준다(그리는 쪽이 참조로 견주고 말줄임을 다시 하지 않게).
        /// </summary>
        public sealed class WhyCache
        {
            WhyKey _key;
            bool _has;
            World _world;  // 새 판·불러오기 뒤에는 열쇠가 우연히 같아도 다시 만든다
            GameData _data;

            public string Text { get; private set; }
            /// <summary>문장을 새로 만든 횟수 (시험용).</summary>
            public int Builds { get; private set; }

            /// <summary>열쇠가 지난번과 다르면 true를 돌려주고 열쇠를 기억한다.</summary>
            public bool NeedsBuild(in WhyKey key)
            {
                if (_has && key.Equals(_key)) return false;
                _has = true;
                _key = key;
                return true;
            }

            public string Get(World world, GameData data, Character c)
            {
                if (!ReferenceEquals(world, _world) || !ReferenceEquals(data, _data))
                {
                    Reset();
                    _world = world;
                    _data = data;
                }
                if (!NeedsBuild(WhyKey.Of(world, c))) return Text;
                Builds++;
                Text = c.Injury == InjuryLevel.Dying ? null // 쓰러져 결정하지 않는다 (04 단계 9b)
                    : WhyLine(Info.WhySentence.Build(Info.WhySentence.ContextOf(world, data, c), data.Strings, Info.WhyNumbers.From(data)));
                return Text;
            }

            public void Reset() => _has = false;
        }
    }
}
