using System;
using System.Collections.Generic;

namespace Talehold.Data.Dsl
{
    // DSL 조건식 트리 (docs/spec/05-social-events.md 5.7). 파서가 만들고, Sim의 평가기가 읽는다.

    public enum DslOp { And, Or, Eq, Ne, Lt, Le, Gt, Ge }

    /// <summary>값의 종류. Unknown은 어휘 검사에서 종류를 알 수 없는 경우.</summary>
    public enum DslKind { Unknown, Number, String, Bool, Entity }

    public abstract class DslExpr
    {
        /// <summary>원본 식에서의 위치(0부터). 오류 메시지용.</summary>
        public int Position { get; }

        protected DslExpr(int position) => Position = position;
    }

    public sealed class DslLiteral : DslExpr
    {
        public DslKind Kind { get; }
        public double Number { get; }
        public string Text { get; }
        public bool Bool { get; }

        DslLiteral(int pos, DslKind kind, double number, string text, bool b) : base(pos)
        {
            Kind = kind;
            Number = number;
            Text = text;
            Bool = b;
        }

        public static DslLiteral OfNumber(int pos, double v) => new DslLiteral(pos, DslKind.Number, v, null, false);
        public static DslLiteral OfString(int pos, string v) => new DslLiteral(pos, DslKind.String, 0, v, false);
        public static DslLiteral OfBool(int pos, bool v) => new DslLiteral(pos, DslKind.Bool, 0, null, v);
    }

    /// <summary>점으로 이은 경로. 예: self.skill.healing</summary>
    public sealed class DslPath : DslExpr
    {
        public IReadOnlyList<string> Segments { get; }
        public string Text => string.Join(".", Segments);

        public DslPath(int pos, IReadOnlyList<string> segments) : base(pos) => Segments = segments;
    }

    /// <summary>함수 호출. Member가 있으면 결과의 필드(예: relation(a, b).affinity).</summary>
    public sealed class DslCall : DslExpr
    {
        public string Name { get; }
        public IReadOnlyList<DslExpr> Args { get; }
        public string Member { get; }

        public DslCall(int pos, string name, IReadOnlyList<DslExpr> args, string member) : base(pos)
        {
            Name = name;
            Args = args;
            Member = member;
        }
    }

    /// <summary>논리 부정(!).</summary>
    public sealed class DslNot : DslExpr
    {
        public DslExpr Operand { get; }

        public DslNot(int pos, DslExpr operand) : base(pos) => Operand = operand;
    }

    public sealed class DslBinary : DslExpr
    {
        public DslOp Op { get; }
        public DslExpr Left { get; }
        public DslExpr Right { get; }

        public DslBinary(int pos, DslOp op, DslExpr left, DslExpr right) : base(pos)
        {
            Op = op;
            Left = left;
            Right = right;
        }

        public bool IsLogical => Op == DslOp.And || Op == DslOp.Or;
        public bool IsOrdering => Op == DslOp.Lt || Op == DslOp.Le || Op == DslOp.Gt || Op == DslOp.Ge;
    }

    public enum DslEffectOp { Set, Add, Sub, Call }

    /// <summary>
    /// 효과 하나 (05 5.7 "효과식 문법"): 대상 op 값 (기간)? 또는 함수 호출.
    /// </summary>
    public sealed class DslEffect
    {
        public DslEffectOp Op { get; }
        /// <summary>대상: DslPath 또는 필드가 붙은 DslCall(relation(a, b).affinity). 호출 효과면 null.</summary>
        public DslExpr Target { get; }
        public DslExpr Value { get; }
        /// <summary>호출 효과(addMemory 등). 아니면 null.</summary>
        public DslCall Call { get; }
        /// <summary>기간(시간). 없으면 null.</summary>
        public float? DurationHours { get; }
        public int Position { get; }

        public DslEffect(int pos, DslEffectOp op, DslExpr target, DslExpr value, DslCall call, float? durationHours)
        {
            Position = pos;
            Op = op;
            Target = target;
            Value = value;
            Call = call;
            DurationHours = durationHours;
        }
    }

    public sealed class DslParseException : Exception
    {
        public int Position { get; }

        public DslParseException(string message, int position) : base($"{message} (위치 {position})") => Position = position;
    }
}
