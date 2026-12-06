using System;
using System.Collections.Generic;
using System.Linq;

namespace Talehold.Data.Dsl
{
    /// <summary>
    /// 효과식 어휘 검사 (05 5.7 "효과식 문법"의 대상 어휘 표). 배역 이름은 그 스토리렛의 배역으로 받는다.
    /// 문제를 모두 모은다(08 8.6).
    /// </summary>
    public sealed class DslEffectCheck
    {
        public static readonly IReadOnlyList<string> InterestValues = new[] { "none", "interest", "passion" };
        /// <summary>자리를 뜨는 효과 (24.4 자리 사건 엔진의 규칙, 24.11).</summary>
        public const string LeaveOccasion = "leaveOccasion";
        /// <summary>동기를 세우는 효과 (05 5.7).</summary>
        public const string AddMotive = "addMotive";
        /// <summary>근심 고르기 효과 (24.6).</summary>
        public const string RevealConcerns = "revealConcerns";

        readonly HashSet<string> _roles;
        readonly HashSet<string> _skills;
        readonly HashSet<string> _needs;
        readonly HashSet<string> _jobs;
        readonly HashSet<string> _traits;
        readonly HashSet<string> _memories;
        readonly HashSet<string> _leaveRoles;
        readonly HashSet<string> _motives;

        /// <param name="leaveRoles">leaveOccasion을 쓸 수 있는 배역(자리 사건의 from: participants 배역). null이면 leaveOccasion은 오류.</param>
        public DslEffectCheck(GameData data, IEnumerable<string> roles, IEnumerable<string> leaveRoles = null)
        {
            _leaveRoles = leaveRoles == null ? null : new HashSet<string>(leaveRoles);
            _roles = new HashSet<string>(roles);
            _skills = new HashSet<string>(data.Skills.Select(s => s.Id));
            _needs = new HashSet<string>(NeedIds.All);
            _jobs = new HashSet<string>(data.Jobs.Select(j => j.Id));
            _traits = new HashSet<string>(data.Traits.Select(t => t.Id));
            _memories = new HashSet<string>(data.Memories.Select(m => m.Id));
            _motives = new HashSet<string>(data.Motives.Select(m => m.Id));
        }

        public List<string> Check(DslEffect e)
        {
            var problems = new List<string>();
            if (e.Op == DslEffectOp.Call) CheckCall(e.Call, problems);
            else CheckAssign(e, problems);
            return problems;
        }

        void CheckAssign(DslEffect e, List<string> p)
        {
            if (!(e.Value is DslLiteral lit) || lit.Kind == DslKind.Bool)
            {
                p.Add($"효과의 값은 숫자나 '문자열' 리터럴이어야 합니다 (위치 {e.Position})");
                return;
            }
            bool add = e.Op == DslEffectOp.Add || e.Op == DslEffectOp.Sub;

            if (e.Target is DslCall call)
            {
                if (call.Name != "relation" || call.Args.Count != 2) { p.Add($"값을 바꿀 수 있는 함수는 relation(a, b)뿐입니다 (위치 {e.Position})"); return; }
                foreach (var a in call.Args) RequireRole(a, p);
                if (call.Member != "affinity" && call.Member != "trust" && call.Member != "respect") p.Add($"relation의 필드 '{call.Member}'는 바꿀 수 없습니다");
                if (!add) p.Add("관계 축은 += 또는 -=로만 바꿉니다");
                Number(lit, p);
                NoDuration(e, p);
                return;
            }

            var s = ((DslPath)e.Target).Segments;
            if (s.Count == 2 && s[0] == "fortress" && (s[1] == "treasury" || s[1] == "food" || s[1] == "material"))
            {
                if (!add) p.Add($"fortress.{s[1]}는 += 또는 -=로만 바꿉니다");
                Number(lit, p);
                NoDuration(e, p);
                return;
            }
            if (!_roles.Contains(s[0])) { p.Add($"알 수 없는 배역 '{s[0]}' (가능: {string.Join(", ", _roles)})"); return; }

            string rest = string.Join(".", s.Skip(1));
            if (rest == "mood")
            {
                if (!add) p.Add("기분은 += 또는 -=로만 바꿉니다");
                if (!e.DurationHours.HasValue || e.DurationHours.Value <= 0f) p.Add("기분 효과에는 기간 (5d)·(12h)이 필요합니다");
                Number(lit, p);
                return;
            }
            NoDuration(e, p);
            if (rest == "stress" || rest == "loyalty") { Number(lit, p); return; }
            if (s.Count == 3 && s[1] == "need")
            {
                if (!_needs.Contains(s[2])) p.Add($"없는 욕구 '{s[2]}'");
                Number(lit, p);
                return;
            }
            if (rest == "job")
            {
                if (e.Op != DslEffectOp.Set) p.Add("직무는 =로만 정합니다");
                if (lit.Kind != DslKind.String || !_jobs.Contains(lit.Text)) p.Add($"없는 직무 '{lit.Text}'");
                return;
            }
            if (s.Count == 4 && s[1] == "skill" && s[3] == "interest")
            {
                if (!_skills.Contains(s[2]) && s[2] != DslVocabulary.JobSkill) p.Add($"없는 기술 '{s[2]}'");
                if (e.Op != DslEffectOp.Set) p.Add("관심도는 =로만 정합니다");
                if (lit.Kind != DslKind.String || !InterestValues.Contains(lit.Text)) p.Add($"관심도는 {string.Join("·", InterestValues)} 중 하나여야 합니다");
                return;
            }
            p.Add($"바꿀 수 없는 대상 '{string.Join(".", s)}' (위치 {e.Position})");
        }

        void CheckCall(DslCall c, List<string> p)
        {
            switch (c.Name)
            {
                case "addMemory":
                    if (c.Args.Count < 2 || c.Args.Count > 3) { p.Add("addMemory(배역, '기억 타입', 대상 배역?)"); return; }
                    RequireRole(c.Args[0], p);
                    RequireId(c.Args[1], _memories, "기억 타입", p);
                    if (c.Args.Count == 3) RequireRole(c.Args[2], p);
                    break;
                case "addTrait":
                case "removeTrait":
                    if (c.Args.Count != 2) { p.Add($"{c.Name}(배역, '특성')"); return; }
                    RequireRole(c.Args[0], p);
                    RequireId(c.Args[1], _traits, "특성", p);
                    break;
                case "injure": // 부상 (17.11)
                    if (c.Args.Count != 2) { p.Add("injure(배역, 'Light'|'Severe')"); return; }
                    RequireRole(c.Args[0], p);
                    RequireId(c.Args[1], new HashSet<string>(InjuryIds.All), "부상 단계", p);
                    break;
                case "makeHero": // 영웅 탄생 (03 3.13)
                    if (c.Args.Count != 1) { p.Add("makeHero(배역)"); return; }
                    RequireRole(c.Args[0], p);
                    break;
                case LeaveOccasion: // 자리를 뜬다 (24.4): 자리 사건의 from: participants 배역만
                    if (c.Args.Count != 1) { p.Add("leaveOccasion(배역)"); return; }
                    if (_leaveRoles == null) { p.Add("leaveOccasion은 onOccasion 스토리렛에서만 씁니다 (24.4)"); return; }
                    RequireRole(c.Args[0], p);
                    if (c.Args[0] is DslPath lp && lp.Segments.Count == 1 && _roles.Contains(lp.Segments[0]) && !_leaveRoles.Contains(lp.Segments[0]))
                        p.Add($"leaveOccasion의 배역 '{lp.Segments[0]}'는 자리에 앉은 사람(from: participants)이어야 합니다 (24.4)");
                    break;
                case AddMotive: // 동기를 세운다·키운다 (05 5.7, 24.6 꾸짖음 반응)
                    if (c.Args.Count < 3 || c.Args.Count > 4) { p.Add("addMotive(배역, '동기 타입', 강도, 대상 배역?)"); return; }
                    RequireRole(c.Args[0], p);
                    RequireId(c.Args[1], _motives, "동기 타입", p);
                    if (!(c.Args[2] is DslLiteral ml) || ml.Kind != DslKind.Number || ml.Number <= 0) p.Add("addMotive의 강도는 양수 리터럴이어야 합니다");
                    if (c.Args.Count == 4) RequireRole(c.Args[3], p);
                    break;
                case RevealConcerns: // 근심 고르기 (24.6): 둘째 인자는 1 이상의 정수
                    if (c.Args.Count != 2) { p.Add("revealConcerns(배역, 근심 수)"); return; }
                    RequireRole(c.Args[0], p);
                    if (!(c.Args[1] is DslLiteral cl) || cl.Kind != DslKind.Number || cl.Number < 1 || cl.Number != Math.Floor(cl.Number))
                        p.Add("revealConcerns의 근심 수는 1 이상의 정수 리터럴이어야 합니다");
                    break;
                default:
                    p.Add($"알 수 없는 효과 함수 '{c.Name}' (가능: addMemory, addTrait, removeTrait, injure, makeHero, leaveOccasion, addMotive, revealConcerns)");
                    break;
            }
            if (c.Member != null) p.Add($"{c.Name}에는 필드를 붙이지 않습니다");
        }

        void RequireRole(DslExpr e, List<string> p)
        {
            if (!(e is DslPath path) || path.Segments.Count != 1 || !_roles.Contains(path.Segments[0]))
                p.Add($"배역 이름이 필요합니다 (가능: {string.Join(", ", _roles)})");
        }

        static void RequireId(DslExpr e, HashSet<string> ids, string what, List<string> p)
        {
            if (!(e is DslLiteral lit) || lit.Kind != DslKind.String) p.Add($"{what}는 '문자열' 리터럴이어야 합니다");
            else if (!ids.Contains(lit.Text)) p.Add($"없는 {what} '{lit.Text}'");
        }

        static void Number(DslLiteral lit, List<string> p)
        {
            if (lit.Kind != DslKind.Number) p.Add("숫자 값이 필요합니다");
        }

        static void NoDuration(DslEffect e, List<string> p)
        {
            if (e.DurationHours.HasValue) p.Add("기간은 기분 효과에만 붙입니다");
        }
    }
}
