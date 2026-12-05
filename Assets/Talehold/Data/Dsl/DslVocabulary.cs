using System;
using System.Collections.Generic;
using System.Linq;

namespace Talehold.Data.Dsl
{
    /// <summary>
    /// 한 맥락(행동 gate, 스토리렛 …)에서 쓸 수 있는 경로와 함수. 로드 시 식을 이것으로 검사한다(08 8.6).
    /// 경로 패턴의 {이름} 자리는 placeholder 검사기로 ID를 확인한다(검사기가 없으면 아무 이름이나 받는다).
    /// </summary>
    public sealed class DslVocabulary
    {
        sealed class PathRule
        {
            public string[] Segments;
            public DslKind Kind;
        }

        public sealed class FunctionRule
        {
            public string Name;
            public DslKind[] Params;
            public int RequiredParams;
            public DslKind Returns;
            /// <summary>첫 인자가 문자열 리터럴이어야 하고 이 목록 안에 있어야 한다(null이면 검사 안 함).</summary>
            public IReadOnlyCollection<string> FirstArgValues;
            /// <summary>두 번째 인자가 문자열 리터럴일 때 이 목록 안에 있어야 한다(has의 특성 ID).</summary>
            public IReadOnlyCollection<string> SecondArgValues;
            /// <summary>결과에 붙일 수 있는 필드 → 종류 (relation(a, b).affinity). null이면 필드 없음.</summary>
            public IReadOnlyDictionary<string, DslKind> Members;
            /// <summary>함수마다 더 보는 인자 규칙(리터럴일 때만). 문제를 problems에 더한다. null이면 없음.</summary>
            public Action<DslCall, List<string>> ExtraCheck;
        }

        readonly List<PathRule> _paths = new List<PathRule>();
        readonly Dictionary<string, FunctionRule> _functions = new Dictionary<string, FunctionRule>();
        readonly Dictionary<string, Func<string, bool>> _placeholders = new Dictionary<string, Func<string, bool>>();

        /// <summary>등록한 경로 패턴(예: self.skill.{skill}). 검사기 1판의 근거 항 표가 어휘를 다 덮는지 시험이 본다(17.4).</summary>
        public IEnumerable<string> PathPatterns => _paths.Select(p => string.Join(".", p.Segments));

        /// <summary>등록한 함수 이름.</summary>
        public IEnumerable<string> FunctionNames => _functions.Keys;

        public DslVocabulary Path(string pattern, DslKind kind)
        {
            _paths.Add(new PathRule { Segments = pattern.Split('.'), Kind = kind });
            return this;
        }

        public DslVocabulary Placeholder(string name, Func<string, bool> isValid)
        {
            _placeholders[name] = isValid;
            return this;
        }

        public DslVocabulary Function(string name, DslKind returns, int required, IReadOnlyCollection<string> firstArgValues, params DslKind[] parameters)
        {
            _functions[name] = new FunctionRule { Name = name, Returns = returns, RequiredParams = required, Params = parameters, FirstArgValues = firstArgValues };
            return this;
        }

        /// <summary>식이 참/거짓을 내는 조건식인지, 어휘 안의 경로·함수만 쓰는지, 종류가 맞는지 검사한다. 문제를 모두 모은다.</summary>
        public List<string> CheckCondition(DslExpr expr)
        {
            var problems = new List<string>();
            var kind = KindOf(expr, problems);
            if (kind != DslKind.Bool && kind != DslKind.Unknown) problems.Add($"조건식은 참/거짓이어야 하는데 {Name(kind)}입니다");
            return problems;
        }

        DslKind KindOf(DslExpr e, List<string> problems)
        {
            switch (e)
            {
                case DslLiteral lit:
                    return lit.Kind;
                case DslPath path:
                    return PathKind(path, problems);
                case DslCall call:
                    return CallKind(call, problems);
                case DslNot not:
                    Require(KindOf(not.Operand, problems), DslKind.Bool, "'!'의 피연산자", not.Position, problems);
                    return DslKind.Bool;
                case DslBinary bin:
                    var l = KindOf(bin.Left, problems);
                    var r = KindOf(bin.Right, problems);
                    if (bin.IsLogical)
                    {
                        Require(l, DslKind.Bool, "&&·||의 피연산자", bin.Position, problems);
                        Require(r, DslKind.Bool, "&&·||의 피연산자", bin.Position, problems);
                    }
                    else if (bin.IsOrdering)
                    {
                        Require(l, DslKind.Number, "크기 비교의 피연산자", bin.Position, problems);
                        Require(r, DslKind.Number, "크기 비교의 피연산자", bin.Position, problems);
                    }
                    else if (l != DslKind.Unknown && r != DslKind.Unknown && l != r)
                    {
                        problems.Add($"{Name(l)}와 {Name(r)}는 같은지 비교할 수 없습니다 (위치 {bin.Position})");
                    }
                    return DslKind.Bool;
                default:
                    throw new ArgumentException("알 수 없는 식 노드", nameof(e));
            }
        }

        DslKind PathKind(DslPath path, List<string> problems)
        {
            foreach (var rule in _paths)
            {
                if (rule.Segments.Length != path.Segments.Count) continue;
                bool match = true;
                string badId = null;
                for (int i = 0; i < rule.Segments.Length && match; i++)
                {
                    string pattern = rule.Segments[i], seg = path.Segments[i];
                    if (pattern.StartsWith("{", StringComparison.Ordinal))
                    {
                        string ph = pattern.Substring(1, pattern.Length - 2);
                        if (_placeholders.TryGetValue(ph, out var isValid) && !isValid(seg)) badId = $"{ph} '{seg}'";
                    }
                    else
                    {
                        match = pattern == seg;
                    }
                }
                if (!match) continue;
                if (badId != null) problems.Add($"경로 {path.Text}: 없는 {badId}");
                return rule.Kind;
            }
            problems.Add($"알 수 없는 경로 '{path.Text}' (위치 {path.Position})");
            return DslKind.Unknown;
        }

        DslKind CallKind(DslCall call, List<string> problems)
        {
            if (!_functions.TryGetValue(call.Name, out var fn))
            {
                problems.Add($"알 수 없는 함수 '{call.Name}' (위치 {call.Position})");
                foreach (var a in call.Args) KindOf(a, problems);
                return DslKind.Unknown;
            }
            if (call.Args.Count < fn.RequiredParams || call.Args.Count > fn.Params.Length)
                problems.Add($"{call.Name}의 인자는 {fn.RequiredParams}~{fn.Params.Length}개여야 하는데 {call.Args.Count}개입니다");
            for (int i = 0; i < call.Args.Count; i++)
            {
                var k = KindOf(call.Args[i], problems);
                if (i < fn.Params.Length) Require(k, fn.Params[i], $"{call.Name}의 인자 {i + 1}", call.Position, problems);
            }
            if (fn.FirstArgValues != null && call.Args.Count > 0)
            {
                if (!(call.Args[0] is DslLiteral lit) || lit.Kind != DslKind.String)
                    problems.Add($"{call.Name}의 첫 인자는 문자열 리터럴이어야 합니다");
                else if (!fn.FirstArgValues.Contains(lit.Text))
                    problems.Add($"{call.Name}: '{lit.Text}'는 쓸 수 없습니다 (가능: {string.Join(", ", fn.FirstArgValues)})");
            }
            if (fn.SecondArgValues != null && call.Args.Count > 1 && call.Args[1] is DslLiteral lit2 && lit2.Kind == DslKind.String
                && !fn.SecondArgValues.Contains(lit2.Text))
                problems.Add($"{call.Name}: '{lit2.Text}'는 없는 ID입니다");
            fn.ExtraCheck?.Invoke(call, problems);
            if (fn.Members != null)
            {
                if (call.Member == null) { problems.Add($"{call.Name}에는 필드가 필요합니다 ({string.Join(", ", fn.Members.Keys)})"); return DslKind.Unknown; }
                if (!fn.Members.TryGetValue(call.Member, out var memberKind)) { problems.Add($"{call.Name}의 결과에는 필드 '{call.Member}'가 없습니다"); return DslKind.Unknown; }
                return memberKind;
            }
            if (call.Member != null) problems.Add($"{call.Name}의 결과에는 필드 '{call.Member}'가 없습니다");
            return fn.Returns;
        }

        static void Require(DslKind actual, DslKind expected, string what, int pos, List<string> problems)
        {
            if (actual != DslKind.Unknown && actual != expected)
                problems.Add($"{what}는 {Name(expected)}여야 하는데 {Name(actual)}입니다 (위치 {pos})");
        }

        static string Name(DslKind k)
        {
            switch (k)
            {
                case DslKind.Number: return "숫자";
                case DslKind.String: return "문자열";
                case DslKind.Bool: return "참/거짓";
                case DslKind.Entity: return "개체";
                default: return "알 수 없음";
            }
        }

        // ---------- 맥락별 어휘 ----------

        /// <summary>상호작용 조건의 어휘 (05 5.3 구현 규칙). 특성 ID는 traits.json과 대조한다.</summary>
        public static DslVocabulary ForInteractions(GameData data)
        {
            var traits = new HashSet<string>(data.Traits.Select(t => t.Id));
            var v = new DslVocabulary()
                .Path("self", DslKind.Entity).Path("target", DslKind.Entity)
                .Path("self.stress", DslKind.Number).Path("target.stress", DslKind.Number)
                .Path("self.mood", DslKind.Number).Path("target.mood", DslKind.Number)
                .Path("self.cha", DslKind.Number).Path("target.cha", DslKind.Number)
                .Function("valueGap", DslKind.Number, 2, null, DslKind.Entity, DslKind.Entity)
                .Function("has", DslKind.Bool, 2, null, DslKind.Entity, DslKind.String)
                .Function("relation", DslKind.Number, 2, null, DslKind.Entity, DslKind.Entity)
                .Function("memory", DslKind.Bool, 2, null, DslKind.Entity, DslKind.String, DslKind.Entity) // 화해의 근거 (05 5.3, 17.8)
                .Function("hoursWorkedNear", DslKind.Number, 2, null, DslKind.Entity, DslKind.Entity)
                .Function("motive", DslKind.Number, 2, null, DslKind.Entity, DslKind.String, DslKind.Entity);
            v._functions["has"].SecondArgValues = traits;
            v._functions["memory"].SecondArgValues = new HashSet<string>(data.Memories.Select(m => m.Id));
            v._functions["motive"].SecondArgValues = new HashSet<string>(data.Motives.Select(m => m.Id));
            v._functions["relation"].Members = new Dictionary<string, DslKind>
            {
                ["affinity"] = DslKind.Number, ["trust"] = DslKind.Number, ["respect"] = DslKind.Number,
            };
            return v;
        }

        /// <summary>대사 조건의 어휘 (05 5.9 구현 규칙). 상호작용 어휘의 self 대신 speaker, 그리고 종족.</summary>
        public static DslVocabulary ForLines(GameData data)
        {
            var traits = new HashSet<string>(data.Traits.Select(t => t.Id));
            var v = new DslVocabulary();
            foreach (var who in new[] { "speaker", "target" })
                v.Path(who, DslKind.Entity).Path(who + ".race", DslKind.String)
                 .Path(who + ".stress", DslKind.Number).Path(who + ".mood", DslKind.Number).Path(who + ".cha", DslKind.Number);
            v.Function("valueGap", DslKind.Number, 2, null, DslKind.Entity, DslKind.Entity)
             .Function("has", DslKind.Bool, 2, null, DslKind.Entity, DslKind.String)
             .Function("relation", DslKind.Number, 2, null, DslKind.Entity, DslKind.Entity);
            v._functions["has"].SecondArgValues = traits;
            v._functions["relation"].Members = new Dictionary<string, DslKind>
            {
                ["affinity"] = DslKind.Number, ["trust"] = DslKind.Number, ["respect"] = DslKind.Number,
            };
            return v;
        }

        /// <summary>
        /// 스토리렛 조건·filter·priority의 어휘 (05 5.7 스토리렛 엔진 구현 규칙). names는 쓸 수 있는 배역 이름(filter면 self 포함).
        /// onOccasion이면 지금 자리의 값 occasion.*을 더한다 (24.11, 단계 2a).
        /// </summary>
        public static DslVocabulary ForStorylets(GameData data, IEnumerable<string> names, bool onFact, bool onOccasion = false)
        {
            var skills = new HashSet<string>(data.Skills.Select(s => s.Id));
            var needs = new HashSet<string>(NeedIds.All);
            var traits = new HashSet<string>(data.Traits.Select(t => t.Id));
            var memories = new HashSet<string>(data.Memories.Select(m => m.Id));
            var v = new DslVocabulary().Placeholder("skill", s => skills.Contains(s) || s == JobSkill).Placeholder("need", needs.Contains)
                                       .Placeholder("stat", s => FixedIds.Stats.Contains(s));
            foreach (var n in names)
            {
                v.Path(n + ".stat.{stat}", DslKind.Number); // 능력치 (03 3.10 구현 규칙)
                v.Path(n + ".fame", DslKind.Number).Path(n + ".field", DslKind.String).Path(n + ".capable", DslKind.Bool)
                 .Path(n + ".hero", DslKind.Bool).Path(n + ".momentDays", DslKind.Number); // 명성·영웅 (03 3.13 구현 규칙)
                v.Path(n, DslKind.Entity)
                 .Path(n + ".stress", DslKind.Number).Path(n + ".loyalty", DslKind.Number).Path(n + ".mood", DslKind.Number)
                 .Path(n + ".race", DslKind.String).Path(n + ".job", DslKind.String).Path(n + ".age", DslKind.String)
                 .Path(n + ".skill.{skill}", DslKind.Number).Path(n + ".skill.{skill}.interest", DslKind.String)
                 .Path(n + ".need.{need}", DslKind.Number)
                 .Path(n + ".fatigue", DslKind.Number).Path(n + ".grievance", DslKind.Number).Path(n + ".injured", DslKind.Bool) // 17.8 근거 어휘
                 .Path(n + ".arrears", DslKind.Number).Path(n + ".wallet", DslKind.Number); // 돈의 근거 (17.11, 2026-11-30)
                v.Path(n + ".recognition", DslKind.Number); // 인정 욕구 = 특성 recognition 합 (24.11)
            }
            v.Path("day", DslKind.Number).Path("hour", DslKind.Number).Path("hoursToWave", DslKind.Number).Path("phase", DslKind.String)
             .Path("fortress.cohesion", DslKind.Number).Path("fortress.mood", DslKind.Number)
             .Path("fortress.support", DslKind.Number).Path("fortress.tension", DslKind.Number);
            if (onFact) v.Path("fact.actor", DslKind.Entity);
            if (onOccasion) // 지금 자리의 값 (24.11). 단계 2a의 넷에 단계 3이 silver(한 사람에게 준 상)를 더했다
                v.Path("occasion.kind", DslKind.String).Path("occasion.option", DslKind.String)
                 .Path("occasion.size", DslKind.Number).Path("occasion.drink", DslKind.Bool)
                 .Path("occasion.silver", DslKind.Number);
            v.Function("relation", DslKind.Number, 2, null, DslKind.Entity, DslKind.Entity)
             .Function("label", DslKind.String, 2, null, DslKind.Entity, DslKind.Entity)
             .Function("hoursWorkedNear", DslKind.Number, 2, null, DslKind.Entity, DslKind.Entity)
             .Function("has", DslKind.Bool, 2, null, DslKind.Entity, DslKind.String)
             .Function("memory", DslKind.Bool, 2, null, DslKind.Entity, DslKind.String, DslKind.Entity)
             .Function("motive", DslKind.Number, 2, null, DslKind.Entity, DslKind.String, DslKind.Entity) // 동기 강도 (04 4.15)
             .Function("resource", DslKind.Number, 1, new[] { "food", "material", "silver" }, DslKind.String)
             .Function("daysSince", DslKind.Number, 1, null, DslKind.String)
             .Function("daysSinceBetween", DslKind.Number, 3, null, DslKind.Entity, DslKind.Entity, DslKind.String) // 24.11
             .Function("attended", DslKind.Number, 3, null, DslKind.Entity, DslKind.String, DslKind.Number, DslKind.String) // 24.11
             .Function("othersAttended", DslKind.Number, 3, null, DslKind.Entity, DslKind.String, DslKind.Number); // 24.11
            var occasions = new HashSet<string>((data.Occasions ?? new List<OccasionDef>()).Select(o => o.Id));
            v._functions["attended"].SecondArgValues = occasions;
            v._functions["othersAttended"].SecondArgValues = occasions;
            var attendedCheck = AttendedArgsCheck(data);
            v._functions["attended"].ExtraCheck = attendedCheck;
            v._functions["othersAttended"].ExtraCheck = attendedCheck;
            v._functions["has"].SecondArgValues = traits;
            v._functions["memory"].SecondArgValues = memories;
            v._functions["motive"].SecondArgValues = new HashSet<string>(data.Motives.Select(m => m.Id));
            v._functions["relation"].Members = new Dictionary<string, DslKind>
            {
                ["affinity"] = DslKind.Number, ["trust"] = DslKind.Number, ["respect"] = DslKind.Number,
            };
            return v;
        }

        /// <summary>
        /// attended·othersAttended의 인자 규칙 (24.11): 일수(셋째)가 숫자 리터럴이면 0보다 커야 한다.
        /// 갈래(넷째)가 문자열 리터럴이면 그 종류(둘째, 리터럴일 때)의 갈래에 있어야 한다. 종류가 리터럴이 아니면 어느 종류의 갈래에든 있어야 한다.
        /// </summary>
        static Action<DslCall, List<string>> AttendedArgsCheck(GameData data)
        {
            var kinds = data.Occasions ?? new List<OccasionDef>();
            return (call, problems) =>
            {
                if (call.Args.Count > 2 && call.Args[2] is DslLiteral days && days.Kind == DslKind.Number && days.Number <= 0)
                    problems.Add($"{call.Name}: 일수는 0보다 커야 하는데 {days.Number}입니다");
                if (call.Args.Count <= 3 || !(call.Args[3] is DslLiteral opt) || opt.Kind != DslKind.String) return;
                var kind = call.Args[1] is DslLiteral k && k.Kind == DslKind.String ? kinds.FirstOrDefault(o => o.Id == k.Text) : null;
                bool known = kind != null ? kind.Option(opt.Text) != null : kinds.Any(o => o.Option(opt.Text) != null);
                if (!known) problems.Add($"{call.Name}: 갈래 '{opt.Text}'는 {(kind != null ? $"자리 '{kind.Id}'에 " : "")}없습니다");
            };
        }

        /// <summary>숫자 식인지 검사한다(priority).</summary>
        public List<string> CheckNumber(DslExpr expr)
        {
            var problems = new List<string>();
            var kind = KindOf(expr, problems);
            if (kind != DslKind.Number && kind != DslKind.Unknown) problems.Add($"숫자 식이어야 하는데 {Name(kind)}입니다");
            return problems;
        }

        /// <summary>기술 자리의 "지금 직무 기술" (05 5.7, 2026-11-30): 직무 ID로 분기하지 않고 그 사람의 직무 기술을 가리킨다.</summary>
        public const string JobSkill = "job";

        /// <summary>count 함수의 필터 (04 4.13 gate 어휘).</summary>
        public static readonly IReadOnlyCollection<string> GateCountFilters = new[]
        {
            "talkable", "needsHelp", "patients", "healers", "residentsNear", "enemiesInReach", "injuredAllies", "enemiesNearZone",
        };

        /// <summary>행동 gate의 어휘 (04 4.13). 기술 ID는 skills.json과 대조한다.</summary>
        public static DslVocabulary ForActionGates(GameData data)
        {
            var skills = new HashSet<string>(data.Skills.Select(s => s.Id));
            var needs = new HashSet<string>(NeedIds.All);
            return new DslVocabulary()
                .Placeholder("skill", skills.Contains)
                .Placeholder("need", needs.Contains)
                .Path("self.need.{need}", DslKind.Number)
                .Path("schedule.slot", DslKind.String)
                .Path("self", DslKind.Entity)
                .Path("self.job", DslKind.String)
                .Path("self.training", DslKind.String)
                .Path("self.hasPassion", DslKind.Bool)
                .Path("self.wallet", DslKind.Number)
                .Path("self.stress", DslKind.Number)
                .Path("self.burden", DslKind.Number)
                .Path("self.grievance", DslKind.Number)
                .Path("self.arrears", DslKind.Number)
                .Path("self.loyalty", DslKind.Number)
                .Path("self.fear", DslKind.Number)
                .Path("self.injury", DslKind.Number)
                .Path("self.treated", DslKind.Bool)
                .Path("self.skill.{skill}", DslKind.Number)
                .Path("self.zone", DslKind.String)
                .Path("self.abilityReady", DslKind.Bool)
                .Path("self.moveOrder", DslKind.Bool)
                .Path("self.stallOwner", DslKind.Bool) // 오늘 좌판 주인 + 저녁 장 시간 (13.6 장터)
                .Path("self.needsInput", DslKind.Bool) // 재료 장보기가 필요하고 가능 (13.6 장보기)
                .Path("ally.inSight", DslKind.Bool)
                .Path("ally.danger", DslKind.Number)
                .Path("policy.{policy}", DslKind.String)
                .Path("phase", DslKind.String)
                .Function("facilityOpen", DslKind.Bool, 1, null, DslKind.String)
                .Function("motive", DslKind.Number, 2, null, DslKind.Entity, DslKind.String) // 동기 강도 (04 4.15 단계 12)
                .Function("workplaceOpen", DslKind.Bool, 1, null, DslKind.String)
                .Function("jobHauls", DslKind.Bool, 1, null, DslKind.String) // 나르기가 직무인 직무 (잡역, 13.4)
                .Function("canEat", DslKind.Bool, 1, null, DslKind.Entity)
                .Function("price", DslKind.Number, 1, null, DslKind.String)
                .Function("count", DslKind.Number, 1, GateCountFilters, DslKind.String, DslKind.Number);
        }
    }
}
