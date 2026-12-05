using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Talehold.Data.Dsl
{
    /// <summary>검사기 1판의 위반 하나 (17.4). 문장은 무엇이, 왜, 어느 규칙인지를 한 줄에 담는다.</summary>
    public sealed class StoryletLintViolation
    {
        public string RuleId { get; }
        public string StoryletId { get; }
        /// <summary>스토리렛이 든 파일 이름(예: stories1.json). 모르면 null.</summary>
        public string File { get; }
        /// <summary>위반이 걸린 배역. 스토리렛 전체에 걸리면 null.</summary>
        public string Role { get; }
        public string Message { get; }

        public StoryletLintViolation(string ruleId, string storyletId, string file, string role, string message)
        {
            RuleId = ruleId;
            StoryletId = storyletId;
            File = file;
            Role = role;
            Message = message;
        }

        /// <summary>기준 목록에서 쓰는 열쇠: "규칙 스토리렛[ 배역]". 문장 표현이 바뀌어도 그대로다.</summary>
        public string Key => Role == null ? $"{RuleId} {StoryletId}" : $"{RuleId} {StoryletId} {Role}";

        public override string ToString() => Message;
    }

    /// <summary>근거 항 표의 가름 (17.4). 근거 = 구체적인 사실·기억·동기·관계·직무 상태. 보정 = 누적 수치·성격·시간. 구조 = 배역 그 자체.</summary>
    public enum LintTermClass { Basis, Modifier, Structure }

    /// <summary>
    /// 스토리렛 납득 검사기 1판 (17.4, 17.9 단계 5의 일부). 결정(PM 2026-12-05, 사용자 승인 전).
    /// design 필드 없이 배역 filter·priority·조건·효과를 파서(DslParser)로 읽은 식 트리를 걷는다.
    /// 게임 실행 경로(Validator)에는 잇지 않는다. 실제 데이터 검사는 EditMode 시험(StoryletPlausibilityTests)이 맡는다.
    /// </summary>
    public static class StoryletLint
    {
        /// <summary>17.2 N2: 나→대상 호감이 이 값 이하여야 대상의 근거가 된다.</summary>
        public const double AffinityThreshold = -20;

        public const string RuleFactName = "F1";
        public const string RuleBasis = "N1";
        public const string RuleTargetBasis = "N2";
        public const string RuleTraitNotBasis = "N4";
        public const string RuleCooldown = "N8";
        public const string RulePersonality = "P1";
        public const string RuleVocabulary = "V1";

        // ---------- 근거 항 표 (17.4). 어휘가 늘면 여기에만 한 줄 더한다 ----------

        static readonly Dictionary<string, LintTermClass> FunctionTable = new Dictionary<string, LintTermClass>(StringComparer.Ordinal)
        {
            ["memory"] = LintTermClass.Basis,
            ["motive"] = LintTermClass.Basis,
            ["relation"] = LintTermClass.Basis,
            ["label"] = LintTermClass.Basis,
            ["daysSince"] = LintTermClass.Basis,
            ["hoursWorkedNear"] = LintTermClass.Basis,
            ["resource"] = LintTermClass.Basis,
            ["attended"] = LintTermClass.Basis, // 자리 기록 (24.11, 단계 2a)
            ["othersAttended"] = LintTermClass.Basis,
            ["daysSinceBetween"] = LintTermClass.Basis,
            ["has"] = LintTermClass.Modifier,
        };

        /// <summary>배역 뒤의 경로 (배역 이름·self 다음 마디들). {이름}은 아무 마디 하나.</summary>
        static readonly (string pattern, LintTermClass cls)[] RolePathTable =
        {
            ("", LintTermClass.Structure),
            ("job", LintTermClass.Basis),
            ("skill.{skill}", LintTermClass.Basis),
            ("skill.{skill}.interest", LintTermClass.Basis),
            ("grievance", LintTermClass.Basis),
            ("arrears", LintTermClass.Basis),
            ("injured", LintTermClass.Basis),
            ("hero", LintTermClass.Basis),
            ("momentDays", LintTermClass.Basis),
            ("stress", LintTermClass.Modifier),
            ("mood", LintTermClass.Modifier),
            ("fatigue", LintTermClass.Modifier),
            ("loyalty", LintTermClass.Modifier),
            ("need.{need}", LintTermClass.Modifier),
            ("wallet", LintTermClass.Modifier),
            ("fame", LintTermClass.Modifier),
            ("field", LintTermClass.Modifier),
            ("capable", LintTermClass.Modifier),
            ("race", LintTermClass.Modifier),
            ("age", LintTermClass.Modifier),
            ("stat.{stat}", LintTermClass.Modifier),
            ("recognition", LintTermClass.Modifier), // 인정 욕구 = 특성 필드 합 (24.11)
        };

        /// <summary>배역에 붙지 않는 경로.</summary>
        static readonly (string pattern, LintTermClass cls)[] GlobalPathTable =
        {
            ("hour", LintTermClass.Modifier),
            ("day", LintTermClass.Modifier),
            ("hoursToWave", LintTermClass.Modifier),
            ("phase", LintTermClass.Modifier),
            ("fortress.{field}", LintTermClass.Modifier),
            ("fact.actor", LintTermClass.Structure),
            ("occasion.{field}", LintTermClass.Modifier), // 지금 자리의 값 (24.11, onOccasion에서만)
        };

        /// <summary>05 5.7 "성격이 들어가야 한다"의 성격 어휘 (P1). 가치관을 읽는 스토리렛 어휘는 아직 없다.</summary>
        static readonly HashSet<string> PersonalityFunctions = new HashSet<string>(StringComparer.Ordinal) { "has", "memory", "motive", "relation", "label" };

        /// <summary>
        /// 성격 어휘로 치는 배역 경로 (P1). .recognition은 가진 특성의 필드 합이라 특성(has)과 같은 성격 어휘다(24.11).
        /// 결정(PM 2026-12-05, 사용자 승인 전).
        /// </summary>
        static readonly HashSet<string> PersonalityRolePaths = new HashSet<string>(StringComparer.Ordinal) { ".recognition" };

        public static LintTermClass? ClassifyFunction(string name) => FunctionTable.TryGetValue(name, out var c) ? c : (LintTermClass?)null;

        /// <summary>배역 뒤 경로(점으로 이은 마디, 배역 그 자체면 "")의 가름. 표에 없으면 null.</summary>
        public static LintTermClass? ClassifyRolePath(string rest) => Match(RolePathTable, rest);

        public static LintTermClass? ClassifyGlobalPath(string path) => Match(GlobalPathTable, path);

        static LintTermClass? Match((string pattern, LintTermClass cls)[] table, string path)
        {
            var segs = path.Length == 0 ? Array.Empty<string>() : path.Split('.');
            foreach (var (pattern, cls) in table)
            {
                var ps = pattern.Length == 0 ? Array.Empty<string>() : pattern.Split('.');
                if (ps.Length != segs.Length) continue;
                bool ok = true;
                for (int i = 0; i < ps.Length && ok; i++) ok = ps[i].StartsWith("{", StringComparison.Ordinal) || ps[i] == segs[i];
                if (ok) return cls;
            }
            return null;
        }

        // ---------- 실행 ----------

        /// <summary>식 하나와 그 식에서 self가 가리키는 배역(조건이면 null), 사람이 읽을 자리 이름.</summary>
        sealed class Scope
        {
            public DslExpr Expr;
            public string Self;
            public string Where;
            public bool Gate; // filter·조건이면 참, priority면 거짓
        }

        sealed class Term
        {
            public string Label;
            public string Where;
            public LintTermClass? Class;
            public bool Gate;
            public string Function; // 함수 항이면 이름
        }

        /// <summary>
        /// 데이터 전체를 검사한다. fileOf는 스토리렛 ID → 파일 이름(없으면 null). 결과는 (스토리렛 ID, 규칙 ID, 문장) 서수 순.
        /// 파싱이 안 되는 식은 건너뛴다(읽기 때 Validator가 오류로 낸다).
        /// </summary>
        public static List<StoryletLintViolation> Run(GameData data, IReadOnlyDictionary<string, string> fileOf = null)
        {
            var known = FactKinds.Known(data);
            var emotion = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var m in data.Memories) if (m.Id != null) emotion[m.Id] = m.Emotion;
            var bias = new Dictionary<string, float>(StringComparer.Ordinal);
            foreach (var m in data.Motives) if (m.Id != null) bias[m.Id] = m.TargetBias;

            var result = new List<StoryletLintViolation>();
            foreach (var s in data.Storylets)
            {
                string file = null;
                if (fileOf != null && s.Id != null) fileOf.TryGetValue(s.Id, out file);
                CheckOne(s, file, known, emotion, bias, result);
            }
            return result.OrderBy(v => v.StoryletId, StringComparer.Ordinal)
                         .ThenBy(v => v.RuleId, StringComparer.Ordinal)
                         .ThenBy(v => v.Message, StringComparer.Ordinal).ToList();
        }

        static void CheckOne(StoryletDef s, string file, ISet<string> known, Dictionary<string, int> emotion, Dictionary<string, float> bias,
                             List<StoryletLintViolation> result)
        {
            string type = s.Trigger?.Type;
            bool hourly = type == StoryletTriggers.Hourly, onFact = type == StoryletTriggers.OnFact;
            bool onOccasion = type == StoryletTriggers.OnOccasion; // 계기(자리 사실)가 근거인 것으로 본다: N1 통과, N8·P1은 onFact처럼 (24.4)
            string head = $"{file ?? "storylets"} {s.Id}";
            void Add(string rule, string role, string text) => result.Add(new StoryletLintViolation(rule, s.Id, file, role, $"[{rule}] {head}: {text}"));

            var roles = s.Roles.Select(r => r.Name).Where(n => !string.IsNullOrEmpty(n)).ToList();
            var scopes = new List<Scope>();
            foreach (var r in s.Roles)
            {
                if (string.IsNullOrEmpty(r.Name)) continue;
                var f = TryParse(r.Filter);
                if (f != null) scopes.Add(new Scope { Expr = f, Self = r.Name, Where = $"배역 {r.Name} filter", Gate = true });
                var p = TryParse(r.Priority);
                if (p != null) scopes.Add(new Scope { Expr = p, Self = r.Name, Where = $"배역 {r.Name} priority", Gate = false });
            }
            foreach (var c in s.Conditions)
            {
                var e = TryParse(c);
                if (e != null) scopes.Add(new Scope { Expr = e, Self = null, Where = "조건", Gate = true });
            }

            var names = new HashSet<string>(roles, StringComparer.Ordinal) { "self" };
            var terms = new List<Term>();
            foreach (var sc in scopes) Collect(sc.Expr, sc, names, terms);

            // F1: 사실 이름
            if (onFact) // fact와 facts의 이름 하나하나 (05 5.7)
                foreach (var f in s.Trigger.AllFacts.Where(f => !string.IsNullOrEmpty(f)).Distinct(StringComparer.Ordinal))
                    if (!known.Contains(f))
                        Add(RuleFactName, null, $"onFact 계기 사실 '{f}'는 알려진 사실 종류가 아니다(FactKinds). 17.4 F1");
            var seenFacts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sc in scopes)
                foreach (var call in Calls(sc.Expr).Where(c => c.Name == "daysSince" || c.Name == "daysSinceBetween"))
                {
                    int at = call.Name == "daysSince" ? 0 : 2; // daysSinceBetween(a, b, 'X')의 X (24.11)
                    if (call.Args.Count <= at) continue;
                    if (!(call.Args[at] is DslLiteral lit) || lit.Kind != DslKind.String)
                    {
                        if (seenFacts.Add("?" + Print(call, sc.Self)))
                            Add(RuleFactName, null, $"{Print(call, sc.Self)}({sc.Where})의 사실 이름이 문자열 리터럴이 아니라 확인할 수 없다. 17.4 F1");
                    }
                    else if (!known.Contains(lit.Text) && seenFacts.Add(lit.Text))
                        Add(RuleFactName, null, $"{(at == 0 ? "daysSince(" : "daysSinceBetween(…, ")}'{lit.Text}')의 사실 이름 '{lit.Text}'는 알려진 사실 종류가 아니다(FactKinds). 17.4 F1");
                }

            // V1: 표에 없는 어휘
            foreach (var g in terms.Where(t => t.Class == null).GroupBy(t => t.Label, StringComparer.Ordinal))
                Add(RuleVocabulary, null, $"어휘 '{g.Key}'({string.Join(", ", g.Select(t => t.Where).Distinct())})가 근거 항 표에 없다. 근거인지 정해지지 않았다. 17.4 V1");

            // N1·N4: 정시 스토리렛의 근거 항
            if (hourly)
            {
                var gate = terms.Where(t => t.Gate).ToList();
                if (!gate.Any(t => t.Class == LintTermClass.Basis))
                {
                    var used = gate.Where(t => t.Class == LintTermClass.Modifier).Select(t => t.Label).Distinct().ToList();
                    Add(RuleBasis, null, $"정시 스토리렛의 조건·배역 filter에 근거 항이 없다(쓴 항: {(used.Count == 0 ? "없음" : string.Join(", ", used))}). 누적 수치·성격·시간은 보정일 뿐이다. 17.2 N1");
                    var traits = gate.Where(t => t.Function == "has").Select(t => t.Label).Distinct().ToList();
                    if (traits.Count > 0)
                        Add(RuleTraitNotBasis, null, $"근거 항 없이 특성({string.Join(", ", traits)})으로 사건을 연다. 특성은 근거가 아니라 크기와 갈래다. 17.2 N4");
                }
            }

            // N8: 쿨다운
            if ((hourly || onFact || onOccasion) && !(s.CooldownDays > 0f) && !s.Once)
                Add(RuleCooldown, null, $"{(hourly ? "정시" : onFact ? "onFact" : "onOccasion")} 스토리렛에 cooldownDays(0보다 큼)도 once도 없다. 17.2 N8");

            // P1: 성격 어휘 (튜토리얼 제외)
            if ((hourly || onFact || onOccasion) && !s.Tutorial
                && !terms.Any(t => (t.Function != null && PersonalityFunctions.Contains(t.Function)) || (t.Function == null && PersonalityRolePaths.Contains(t.Label))))
                Add(RulePersonality, null, "배역 filter·priority·조건에 성격 어휘(has·memory·motive·relation·label·.recognition)가 하나도 없다. 05 5.7 성격이 들어가야 한다");

            // N2: 대상의 근거
            if (roles.Count > 0) CheckTargets(s, roles, scopes.Where(sc => sc.Gate).ToList(), emotion, bias, Add);
        }

        // ---------- N2 ----------

        static void CheckTargets(StoryletDef s, List<string> roles, List<Scope> gates, Dictionary<string, int> emotion, Dictionary<string, float> bias,
                                 Action<string, string, string> add)
        {
            string actor = roles[0];
            var effects = new List<(string text, DslEffect eff)>();
            foreach (var e in s.Effects) { var p = TryParseEffect(e); if (p != null) effects.Add((e, p)); }
            if (s.Decision != null)
                foreach (var ch in s.Decision.Choices)
                    foreach (var e in ch.Effects) { var p = TryParseEffect(e); if (p != null) effects.Add(($"선택지 {ch.Id}: {e}", p)); }

            var groups = new List<(string y, string x, List<string> texts)>();
            foreach (var (text, eff) in effects)
            {
                var hit = NegativeTarget(eff, actor, emotion);
                if (hit == null) continue;
                var (y, x) = hit.Value;
                if (y == actor || x == y || !roles.Contains(y) || !roles.Contains(x)) continue;
                var g = groups.FindIndex(t => t.y == y && t.x == x);
                if (g < 0) groups.Add((y, x, new List<string> { text }));
                else groups[g].texts.Add(text);
            }

            foreach (var (y, x, texts) in groups)
            {
                bool strong = false;
                var weak = new List<string>();
                foreach (var sc in gates) strong |= FindBasis(sc.Expr, sc.Self, x, y, emotion, bias, weak);
                if (strong) continue;
                string what = string.Join(", ", texts);
                if (weak.Count > 0)
                    add(RuleTargetBasis, y, $"배역 {y}에게 부정 효과({what})가 가는데 대상 근거가 문턱보다 약하다: {string.Join(", ", weak.Distinct())} (필요: {Num(AffinityThreshold)} 이하). 17.2 N2");
                else
                    add(RuleTargetBasis, y, $"배역 {y}에게 부정 효과({what})가 가는데 {x}→{y} 근거(호감 {Num(AffinityThreshold)} 이하·부정 기억·피하는 동기·같은 직무)가 조건·filter에 없다. 17.2 N2");
            }
        }

        /// <summary>효과가 배역 Y에게 부정이면 (Y, 상대 X). X는 효과에 적힌 상대, 없으면 첫 배역.</summary>
        static (string y, string x)? NegativeTarget(DslEffect e, string actor, Dictionary<string, int> emotion)
        {
            if (e.Op == DslEffectOp.Call && e.Call != null)
            {
                var c = e.Call;
                if (c.Name == "addMemory" && c.Args.Count >= 2 && c.Args[1] is DslLiteral mem && mem.Kind == DslKind.String
                    && emotion.TryGetValue(mem.Text, out var emo) && emo < 0)
                    return (RoleName(c.Args[0], null), c.Args.Count > 2 ? RoleName(c.Args[2], null) : actor);
                if (c.Name == "injure" && c.Args.Count >= 1) return (RoleName(c.Args[0], null), actor);
                return null;
            }
            if (!(e.Value is DslLiteral lit) || lit.Kind != DslKind.Number) return null;
            double delta = e.Op == DslEffectOp.Add ? lit.Number : e.Op == DslEffectOp.Sub ? -lit.Number : 0;
            if (delta == 0) return null;
            if (e.Target is DslCall rel && rel.Name == "relation" && rel.Args.Count == 2 && (rel.Member == "affinity" || rel.Member == "trust"))
                return delta < 0 ? (RoleName(rel.Args[0], null), RoleName(rel.Args[1], null)) : ((string, string)?)null;
            if (e.Target is DslPath path && path.Segments.Count == 2)
            {
                if (path.Segments[1] == "stress" && delta > 0) return (path.Segments[0], actor);
                if (path.Segments[1] == "mood" && delta < 0) return (path.Segments[0], actor);
            }
            return null;
        }

        /// <summary>
        /// 식 e가 참이려면 X가 Y를 향한 근거가 반드시 있어야 하는지 본다(17.4 N2). &&는 한쪽, ||는 모든 갈래.
        /// 부정(!) 아래는 세지 않는다. 기억은 맨 항·== true, 동기는 > n·>= n(n > 0)일 때만 근거다.
        /// 호감 조건이 문턱보다 느슨하면 weak에 남긴다.
        /// </summary>
        static bool FindBasis(DslExpr e, string self, string x, string y, Dictionary<string, int> emotion, Dictionary<string, float> bias, List<string> weak)
        {
            switch (e)
            {
                case DslNot _:
                    return false;
                case DslBinary b when b.IsLogical:
                {
                    bool left = FindBasis(b.Left, self, x, y, emotion, bias, weak);
                    bool right = FindBasis(b.Right, self, x, y, emotion, bias, weak);
                    return b.Op == DslOp.And ? left || right : left && right;
                }
                case DslBinary b:
                {
                    double? bound = null;
                    if ((b.Op == DslOp.Le || b.Op == DslOp.Lt) && IsAffinity(b.Left, self, x, y) && b.Right is DslLiteral r && r.Kind == DslKind.Number) bound = r.Number;
                    if ((b.Op == DslOp.Ge || b.Op == DslOp.Gt) && IsAffinity(b.Right, self, x, y) && b.Left is DslLiteral l && l.Kind == DslKind.Number) bound = l.Number;
                    if (bound.HasValue)
                    {
                        if (bound.Value <= AffinityThreshold) return true;
                        weak.Add(Print(b, self));
                        return false;
                    }
                    if (b.Op == DslOp.Eq && b.Left is DslPath lp && b.Right is DslPath rp && lp.Segments.Count == 2 && rp.Segments.Count == 2
                        && lp.Segments[1] == "job" && rp.Segments[1] == "job")
                    {
                        string a = Resolve(lp.Segments[0], self), c = Resolve(rp.Segments[0], self);
                        return (a == x && c == y) || (a == y && c == x);
                    }
                    // memory(X, 'M', Y) == true 꼴 (양쪽 어느 쪽이든)
                    if (b.Op == DslOp.Eq)
                    {
                        if (b.Left is DslCall lm && IsTrue(b.Right)) return IsMemoryBasis(lm, self, x, y, emotion);
                        if (b.Right is DslCall rm && IsTrue(b.Left)) return IsMemoryBasis(rm, self, x, y, emotion);
                        return false;
                    }
                    // motive(X, 'M', Y) >= n 또는 > n (n > 0), 뒤집은 꼴 n <= motive(...)도 같다
                    if ((b.Op == DslOp.Ge || b.Op == DslOp.Gt) && b.Left is DslCall gm && IsPositiveNumber(b.Right)) return IsMotiveBasis(gm, self, x, y, bias);
                    if ((b.Op == DslOp.Le || b.Op == DslOp.Lt) && b.Right is DslCall lmo && IsPositiveNumber(b.Left)) return IsMotiveBasis(lmo, self, x, y, bias);
                    return false;
                }
                case DslCall call:
                    return IsMemoryBasis(call, self, x, y, emotion);
                default:
                    return false;
            }
        }

        static bool IsTrue(DslExpr e) => e is DslLiteral lit && lit.Kind == DslKind.Bool && lit.Bool;

        static bool IsPositiveNumber(DslExpr e) => e is DslLiteral lit && lit.Kind == DslKind.Number && lit.Number > 0;

        /// <summary>X→Y 꼴의 사람 사이 호출이면 둘째 인자(ID)를 돌려준다.</summary>
        static string PairCallId(DslCall call, string name, string self, string x, string y)
        {
            if (call.Name != name || call.Args.Count < 3 || !(call.Args[1] is DslLiteral id) || id.Kind != DslKind.String) return null;
            if (RoleName(call.Args[0], self) != x || RoleName(call.Args[2], self) != y) return null;
            return id.Text;
        }

        static bool IsMemoryBasis(DslCall call, string self, string x, string y, Dictionary<string, int> emotion)
        {
            string id = PairCallId(call, "memory", self, x, y);
            return id != null && emotion.TryGetValue(id, out var emo) && emo < 0;
        }

        static bool IsMotiveBasis(DslCall call, string self, string x, string y, Dictionary<string, float> bias)
        {
            string id = PairCallId(call, "motive", self, x, y);
            return id != null && bias.TryGetValue(id, out var tb) && tb < 0f;
        }

        static bool IsAffinity(DslExpr e, string self, string x, string y) =>
            e is DslCall c && c.Name == "relation" && c.Member == "affinity" && c.Args.Count == 2
            && RoleName(c.Args[0], self) == x && RoleName(c.Args[1], self) == y;

        static string Resolve(string seg, string self) => seg == "self" ? self : seg;

        static string RoleName(DslExpr e, string self) =>
            e is DslPath p && p.Segments.Count == 1 ? Resolve(p.Segments[0], self) : null;

        // ---------- 항 모으기 ----------

        static void Collect(DslExpr e, Scope sc, HashSet<string> roleNames, List<Term> terms)
        {
            switch (e)
            {
                case DslLiteral _:
                    return;
                case DslPath p:
                {
                    LintTermClass? cls;
                    string label;
                    if (roleNames.Contains(p.Segments[0]))
                    {
                        string rest = string.Join(".", p.Segments.Skip(1));
                        cls = ClassifyRolePath(rest);
                        label = rest.Length == 0 ? Resolve(p.Segments[0], sc.Self) ?? p.Segments[0] : "." + rest;
                    }
                    else
                    {
                        cls = ClassifyGlobalPath(p.Text);
                        label = p.Text;
                    }
                    terms.Add(new Term { Label = label, Where = sc.Where, Class = cls, Gate = sc.Gate });
                    return;
                }
                case DslCall c:
                    terms.Add(new Term { Label = c.Name + "(...)", Where = sc.Where, Class = ClassifyFunction(c.Name), Gate = sc.Gate, Function = c.Name });
                    foreach (var a in c.Args) Collect(a, sc, roleNames, terms);
                    return;
                case DslNot n:
                    Collect(n.Operand, sc, roleNames, terms);
                    return;
                case DslBinary b:
                    Collect(b.Left, sc, roleNames, terms);
                    Collect(b.Right, sc, roleNames, terms);
                    return;
            }
        }

        static IEnumerable<DslCall> Calls(DslExpr e)
        {
            switch (e)
            {
                case DslCall c:
                    yield return c;
                    foreach (var a in c.Args) foreach (var x in Calls(a)) yield return x;
                    break;
                case DslNot n:
                    foreach (var x in Calls(n.Operand)) yield return x;
                    break;
                case DslBinary b:
                    foreach (var x in Calls(b.Left)) yield return x;
                    foreach (var x in Calls(b.Right)) yield return x;
                    break;
            }
        }

        // ---------- 읽기·쓰기 ----------

        static DslExpr TryParse(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return null;
            try { return DslParser.Parse(source); }
            catch (DslParseException) { return null; }
        }

        static DslEffect TryParseEffect(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return null;
            try { return DslParser.ParseEffect(source); }
            catch (DslParseException) { return null; }
        }

        static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>식을 다시 글로 쓴다. self는 그 식의 배역 이름으로 바꾼다.</summary>
        static string Print(DslExpr e, string self)
        {
            switch (e)
            {
                case DslLiteral lit:
                    return lit.Kind == DslKind.Number ? Num(lit.Number) : lit.Kind == DslKind.String ? $"'{lit.Text}'" : (lit.Bool ? "true" : "false");
                case DslPath p:
                    return string.Join(".", p.Segments.Select((s, i) => i == 0 && self != null ? Resolve(s, self) : s));
                case DslCall c:
                    return $"{c.Name}({string.Join(", ", c.Args.Select(a => Print(a, self)))})" + (c.Member == null ? "" : "." + c.Member);
                case DslNot n:
                    return "!" + Wrap(n.Operand, self);
                case DslBinary b:
                    return $"{Wrap(b.Left, self)} {Op(b.Op)} {Wrap(b.Right, self)}";
                default:
                    return "?";
            }
        }

        static string Wrap(DslExpr e, string self) => e is DslBinary b && b.IsLogical ? "(" + Print(e, self) + ")" : Print(e, self);

        static string Op(DslOp op)
        {
            switch (op)
            {
                case DslOp.And: return "&&";
                case DslOp.Or: return "||";
                case DslOp.Eq: return "==";
                case DslOp.Ne: return "!=";
                case DslOp.Lt: return "<";
                case DslOp.Le: return "<=";
                case DslOp.Gt: return ">";
                default: return ">=";
            }
        }
    }
}
