using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;

namespace Talehold.Sim.Events.Dsl
{
    /// <summary>효과를 적용할 문맥: 배역 → 캐릭터, 원인 사실, 출처(기분 요인 이름).</summary>
    public sealed class EffectScope
    {
        public World World { get; }
        public GameData Data { get; }
        public IReadOnlyDictionary<string, Character> Roles { get; }
        /// <summary>효과의 원인(보통 사건 사실). 장부·기억·기분 요인의 출처가 된다.</summary>
        public EntryId Cause { get; }
        /// <summary>기분 요인 event.{Source}의 출처(스토리렛 ID).</summary>
        public string Source { get; }
        /// <summary>자리 사건(24.4)이면 그 자리. leaveOccasion이 읽는다. 아니면 null.</summary>
        public Lord.OccasionRecord Occasion { get; }

        public EffectScope(World world, GameData data, IReadOnlyDictionary<string, Character> roles, EntryId cause, string source,
            Lord.OccasionRecord occasion = null)
        {
            if (!cause.IsValid) throw new ArgumentException("효과에는 원인 사실이 필요합니다 (12.6)", nameof(cause));
            World = world;
            Data = data;
            Roles = roles;
            Cause = cause;
            Source = source;
            Occasion = occasion;
        }
    }

    /// <summary>
    /// 효과식 실행 (05 5.7 "효과식 문법"). 검사(DslEffectCheck)를 통과한 효과만 받는다고 가정하고, 어긋나면 예외.
    /// 모든 변경은 원인 사실 ID를 받는 API로만 한다(12.6).
    /// </summary>
    public static class DslEffects
    {
        public static void ApplyAll(IReadOnlyList<DslEffect> effects, EffectScope scope)
        {
            foreach (var e in effects) Apply(e, scope);
        }

        public static void Apply(DslEffect e, EffectScope s)
        {
            if (e.Op == DslEffectOp.Call) { Call(e.Call, s); return; }
            var lit = (DslLiteral)e.Value;
            long now = s.World.Clock.Tick;

            if (e.Target is DslCall rel) // relation(a, b).axis
            {
                var r = s.World.Relations.Get(Role(s, rel.Args[0]).Id, Role(s, rel.Args[1]).Id)
                        ?? throw new InvalidOperationException("관계가 없습니다");
                float d = Signed(e, (float)lit.Number);
                switch (rel.Member)
                {
                    case "affinity": r.AddAffinity(s.Cause, d, now); break;
                    case "trust": r.AddTrust(s.Cause, d, now); break;
                    default: r.AddRespect(s.Cause, d, now); break;
                }
                return;
            }

            var seg = ((DslPath)e.Target).Segments;
            if (seg[0] == "fortress") { Fortress(s, seg[1], Signed(e, (float)lit.Number)); return; }

            var c = s.Roles[seg[0]];
            switch (seg[1])
            {
                case "mood":
                    var def = new MoodFactorDef
                    {
                        Id = "event." + s.Source,
                        Name = s.Data.Strings.Has("mood.event." + s.Source) ? s.Data.Strings.Get("mood.event." + s.Source) : s.Source,
                        Value = (int)Math.Round(Signed(e, (float)lit.Number), MidpointRounding.AwayFromZero),
                        DurationHours = e.DurationHours ?? 0f,
                    };
                    c.MoodFactors.Add(def, now, 1f, 0, s.Cause);
                    break;
                case "stress":
                    c.StressTrack.Change(s.Cause, Delta(e, c.Stress, (float)lit.Number), now);
                    break;
                case "loyalty":
                    c.LoyaltyTrack.Change(s.Cause, Delta(e, c.Loyalty, (float)lit.Number), now);
                    break;
                case "need":
                    for (int i = 0; i < NeedIds.All.Count; i++)
                        if (NeedIds.All[i] == seg[2])
                            c.Needs[i] = Math.Max(0f, Math.Min(Character.NeedMax, c.Needs[i] + Delta(e, c.Needs[i], (float)lit.Number)));
                    break;
                case "job":
                    if ((c.JobId ?? JobKinds.None) != lit.Text) JobAssignment.Change(s.World, s.Data, c, lit.Text, s.Cause);
                    break;
                case "skill":
                    string skillId = seg[2] == DslVocabulary.JobSkill ? s.Data.Job(c.JobId ?? JobKinds.None)?.Skill : seg[2]; // 지금 직무 기술 (05 5.7)
                    if (string.IsNullOrEmpty(skillId)) break;
                    var skill = c.Skill(skillId);
                    if (skill == null) { skill = new SkillState(skillId, 0); c.Skills.Add(skill); }
                    skill.Interest = lit.Text == "passion" ? InterestLevel.Passion : lit.Text == "interest" ? InterestLevel.Interest : InterestLevel.None;
                    break;
                default:
                    throw new InvalidOperationException($"효과 대상 '{string.Join(".", seg)}'를 적용할 수 없습니다");
            }
        }

        static void Call(DslCall call, EffectScope s)
        {
            var c = Role(s, call.Args[0]);
            if (call.Name == "makeHero") { Heroes.MakeHero(s.World, c, s.Cause); return; }
            if (call.Name == DslEffectCheck.LeaveOccasion) { LeaveOccasion(s, c); return; }
            if (call.Name == DslEffectCheck.RevealConcerns) // 근심 고르기 (24.6): 둘째 인자는 정수
            {
                Lord.Concerns.Reveal(s, c, (int)((DslLiteral)call.Args[1]).Number);
                return;
            }
            string id = ((DslLiteral)call.Args[1]).Text;
            switch (call.Name)
            {
                case DslEffectCheck.AddMotive: // addMotive(배역, '동기', 강도, 대상 배역?) (05 5.7)
                    var motive = s.Data.Motives.Find(m => m.Id == id) ?? throw new InvalidOperationException($"동기 '{id}'가 없습니다");
                    CharacterId? about = call.Args.Count > 3 ? Role(s, call.Args[3]).Id : (CharacterId?)null;
                    new MotiveSystem(s.Data).Strengthen(s.World, c, motive, about, (float)((DslLiteral)call.Args[2]).Number, s.Cause);
                    break;
                case "addMemory":
                    var def = s.Data.Memory(id) ?? throw new InvalidOperationException($"기억 '{id}'가 없습니다");
                    CharacterId? subject = call.Args.Count > 2 ? Role(s, call.Args[2]).Id : (CharacterId?)null;
                    c.Memories.Add(s.World, def, subject, s.Cause, s.Data.Balance.Memory);
                    break;
                case "addTrait":
                    if (!c.Traits.Contains(id)) c.Traits.Add(id);
                    break;
                case "removeTrait":
                    c.Traits.Remove(id);
                    break;
                case "injure": // 부상 (17.11): 지금보다 무거울 때만, 원인 = 이 사건
                    if (Enum.TryParse<InjuryLevel>(id, out var level) && level > c.Injury)
                        Combat.Aftermath.Injure(s.World, s.Data, c, level, new[] { new Log.CauseCandidate(s.Cause, Log.CauseKind.Trigger, 1f) });
                    break;
                default:
                    throw new InvalidOperationException($"효과 함수 '{call.Name}'가 없습니다");
            }
        }

        /// <summary>
        /// 자리를 뜬다 (24.4 자리 사건 엔진의 규칙): 주먹다짐 때와 같은 길. 자리 행동을 끝내고(먹지 못함) 명단에는 남긴다.
        /// 받은 바탕 효과는 되돌리지 않는다. 자리 사건 밖이면 검증기가 막는다.
        /// </summary>
        static void LeaveOccasion(EffectScope s, Character c)
        {
            var r = s.Occasion ?? throw new InvalidOperationException("leaveOccasion은 자리 사건에서만 씁니다 (24.4)");
            var def = s.World.Occasions.Def(r.Kind);
            if (def != null) Lord.OccasionProgress.EndScene(s.World, s.Data, def, r, c, fed: false);
            r.Leave(c.Id);
        }

        static void Fortress(EffectScope s, string what, float delta)
        {
            var eco = s.World.Economy ?? throw new InvalidOperationException("경제가 없는 런입니다");
            int amount = (int)Math.Round(delta, MidpointRounding.AwayFromZero);
            if (what == "treasury")
            {
                if (amount > 0) eco.Mint(eco.Treasury, amount);
                else
                {
                    amount = -Math.Min(-amount, eco.Treasury.Balance);
                    if (amount < 0) eco.Burn(eco.Treasury, -amount);
                }
                if (amount != 0) eco.Treasury.Ledger.Add(s.Cause, amount, s.World.Clock.Tick);
            }
            else if (what == "food") eco.Stockpile.Food = Math.Max(0, eco.Stockpile.Food + amount);
            else eco.Stockpile.Material = Math.Max(0, eco.Stockpile.Material + amount);
        }

        static Character Role(EffectScope s, DslExpr e) => s.Roles[((DslPath)e).Segments[0]];

        static float Signed(DslEffect e, float v) => e.Op == DslEffectOp.Sub ? -v : v;

        /// <summary>+= / -=는 그대로, =는 지금 값과의 차이.</summary>
        static float Delta(DslEffect e, float current, float v) => e.Op == DslEffectOp.Set ? v - current : Signed(e, v);
    }
}
