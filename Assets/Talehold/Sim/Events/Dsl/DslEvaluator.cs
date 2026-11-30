using System;
using System.Collections.Generic;
using Talehold.Data.Dsl;
using Talehold.Sim.Log;

namespace Talehold.Sim.Events.Dsl
{
    /// <summary>DSL 값 (05 5.7): 숫자, 문자열, 참/거짓, 개체(캐릭터 ID).</summary>
    public readonly struct DslValue
    {
        public readonly DslKind Kind;
        public readonly double Number;
        public readonly string Text;
        public readonly bool Bool;
        public readonly int Entity;

        DslValue(DslKind kind, double number, string text, bool b, int entity)
        {
            Kind = kind;
            Number = number;
            Text = text;
            Bool = b;
            Entity = entity;
        }

        public static DslValue Of(double v) => new DslValue(DslKind.Number, v, null, false, 0);
        public static DslValue Of(string v) => new DslValue(DslKind.String, 0, v ?? "", false, 0);
        public static DslValue Of(bool v) => new DslValue(DslKind.Bool, 0, null, v, 0);
        public static DslValue OfEntity(int id) => new DslValue(DslKind.Entity, 0, null, false, id);

        public override string ToString()
        {
            switch (Kind)
            {
                case DslKind.Number: return Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                case DslKind.String: return $"'{Text}'";
                case DslKind.Bool: return Bool ? "true" : "false";
                case DslKind.Entity: return $"#{Entity}";
                default: return "?";
            }
        }
    }

    /// <summary>
    /// 조건식이 읽는 세계. 경로·함수 값을 돌려주고, 그 값의 출처가 있으면 sources에 더한다.
    /// 맥락(행동 gate, 스토리렛 …)마다 구현이 다르다.
    /// </summary>
    public interface IDslContext
    {
        DslValue Resolve(IReadOnlyList<string> path, List<SourceRef> sources);
        DslValue Call(string name, IReadOnlyList<DslValue> args, string member, List<SourceRef> sources);
    }

    public sealed class DslEvaluationException : Exception
    {
        public DslEvaluationException(string message, int position) : base($"{message} (위치 {position})") { }
    }

    /// <summary>
    /// 조건식 평가 (05 5.7). 왼쪽부터 짧은 평가. 참일 때의 출처 규칙:
    /// &&는 양쪽 합, ||는 참이 된 쪽만, !는 안쪽 그대로. 최종 결과가 거짓이면 출처는 비운다.
    /// </summary>
    public static class DslEvaluator
    {
        /// <summary>조건식을 평가한다. 참이면 조건을 만족시킨 출처를 sources에 더한다.</summary>
        public static bool Test(DslExpr expr, IDslContext ctx, List<SourceRef> sources = null)
        {
            var local = new List<SourceRef>();
            var v = Eval(expr, ctx, local);
            if (v.Kind != DslKind.Bool) throw new DslEvaluationException($"조건식의 결과가 참/거짓이 아니라 {v}입니다", expr.Position);
            if (v.Bool && sources != null) AddDistinct(sources, local);
            return v.Bool;
        }

        /// <summary>숫자 식을 평가한다 (스토리렛 priority). 쓰인 출처를 sources에 더한다.</summary>
        public static double Number(DslExpr expr, IDslContext ctx, List<SourceRef> sources = null)
        {
            var local = new List<SourceRef>();
            var v = Eval(expr, ctx, local);
            if (v.Kind != DslKind.Number) throw new DslEvaluationException($"숫자 식의 결과가 숫자가 아니라 {v}입니다", expr.Position);
            if (sources != null) AddDistinct(sources, local);
            return v.Number;
        }

        /// <summary>목록의 조건식이 모두 참인가 (gate). 앞에서부터 평가하고 거짓이 나오면 멈춘다.</summary>
        public static bool AllTrue(IReadOnlyList<DslExpr> exprs, IDslContext ctx, List<SourceRef> sources = null)
        {
            var local = sources == null ? null : new List<SourceRef>();
            foreach (var e in exprs)
                if (!Test(e, ctx, local)) return false;
            if (sources != null) AddDistinct(sources, local);
            return true;
        }

        static DslValue Eval(DslExpr e, IDslContext ctx, List<SourceRef> sources)
        {
            switch (e)
            {
                case DslLiteral lit:
                    return lit.Kind == DslKind.Number ? DslValue.Of(lit.Number)
                        : lit.Kind == DslKind.String ? DslValue.Of(lit.Text)
                        : DslValue.Of(lit.Bool);
                case DslPath path:
                    return ctx.Resolve(path.Segments, sources);
                case DslCall call:
                    var args = new DslValue[call.Args.Count];
                    for (int i = 0; i < args.Length; i++) args[i] = Eval(call.Args[i], ctx, sources);
                    return ctx.Call(call.Name, args, call.Member, sources);
                case DslNot not:
                    return DslValue.Of(!AsBool(Eval(not.Operand, ctx, sources), "'!'", not.Position));
                case DslBinary bin:
                    return bin.IsLogical ? Logical(bin, ctx, sources) : Compare(bin, ctx, sources);
                default:
                    throw new ArgumentException("알 수 없는 식 노드", nameof(e));
            }
        }

        static DslValue Logical(DslBinary bin, IDslContext ctx, List<SourceRef> sources)
        {
            var left = new List<SourceRef>();
            bool l = AsBool(Eval(bin.Left, ctx, left), "&&·||", bin.Position);
            bool shortCircuit = bin.Op == DslOp.And ? !l : l;
            if (shortCircuit)
            {
                sources.AddRange(left);
                return DslValue.Of(l);
            }

            var right = new List<SourceRef>();
            bool r = AsBool(Eval(bin.Right, ctx, right), "&&·||", bin.Position);
            if (bin.Op == DslOp.And)
            {
                sources.AddRange(left);
                sources.AddRange(right);
            }
            else
            {
                sources.AddRange(right); // ||: 왼쪽은 거짓이었다. 참이 된 쪽만.
            }
            return DslValue.Of(r);
        }

        static DslValue Compare(DslBinary bin, IDslContext ctx, List<SourceRef> sources)
        {
            var ls = new List<SourceRef>();
            var rs = new List<SourceRef>();
            var l = Eval(bin.Left, ctx, ls);
            var r = Eval(bin.Right, ctx, rs);
            // 사실 출처(daysSince)는 그 사실이 최근임을 요구하는 쪽에서만 원인이다: 왼쪽은 < ≤, 오른쪽은 > ≥.
            // 없었음을 요구하는 비교(daysSince ≥ n)는 원인을 남기지 않는다 (12.7 경로 E, 2026-11-30)
            bool leftRecent = bin.Op == DslOp.Lt || bin.Op == DslOp.Le;
            bool rightRecent = bin.Op == DslOp.Gt || bin.Op == DslOp.Ge;
            // 그 거울: 있음·큼의 근거 사실(FactBasis, 함께 일한 시간)은 작음을 요구하는 쪽이 아닐 때만 (17.12)
            foreach (var s in ls) if (Keep(s, leftRecent)) sources.Add(s);
            foreach (var s in rs) if (Keep(s, rightRecent)) sources.Add(s);
            if (bin.IsOrdering)
            {
                if (l.Kind != DslKind.Number || r.Kind != DslKind.Number)
                    throw new DslEvaluationException($"크기 비교는 숫자끼리만 됩니다: {l}, {r}", bin.Position);
                switch (bin.Op)
                {
                    case DslOp.Lt: return DslValue.Of(l.Number < r.Number);
                    case DslOp.Le: return DslValue.Of(l.Number <= r.Number);
                    case DslOp.Gt: return DslValue.Of(l.Number > r.Number);
                    default: return DslValue.Of(l.Number >= r.Number);
                }
            }

            if (l.Kind != r.Kind) throw new DslEvaluationException($"종류가 다른 값은 같은지 비교할 수 없습니다: {l}, {r}", bin.Position);
            bool equal;
            switch (l.Kind)
            {
                case DslKind.Number: equal = l.Number == r.Number; break;
                case DslKind.String: equal = string.Equals(l.Text, r.Text, StringComparison.Ordinal); break;
                case DslKind.Bool: equal = l.Bool == r.Bool; break;
                default: equal = l.Entity == r.Entity; break;
            }
            return DslValue.Of(bin.Op == DslOp.Eq ? equal : !equal);
        }

        static bool Keep(SourceRef s, bool asksSmall) =>
            s.Type == SourceType.Fact ? asksSmall : s.Type == SourceType.FactBasis ? !asksSmall : true;

        static bool AsBool(DslValue v, string what, int pos)
        {
            if (v.Kind != DslKind.Bool) throw new DslEvaluationException($"{what}의 피연산자는 참/거짓이어야 하는데 {v}입니다", pos);
            return v.Bool;
        }

        static void AddDistinct(List<SourceRef> target, List<SourceRef> items)
        {
            foreach (var s in items)
                if (s.Type != SourceType.None && !target.Contains(s)) target.Add(s);
        }
    }
}
