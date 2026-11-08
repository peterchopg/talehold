using System.Collections.Generic;
using System.Globalization;

namespace Talehold.Data.Dsl
{
    /// <summary>
    /// DSL 조건식 파서 (05 5.7 "조건식 문법"). 재귀 하강.
    ///   expr := or · or := and ('||' and)* · and := comparison ('&&' comparison)*
    ///   comparison := unary (비교 연산 unary)? · unary := '!' unary | primary
    ///   primary := 숫자 | '문자열' | true | false | 경로 | 호출 ('.' 이름)? | '(' expr ')'
    /// </summary>
    public sealed class DslParser
    {
        enum T { Number, String, Ident, LParen, RParen, Comma, Dot, Not, And, Or, Eq, Ne, Lt, Le, Gt, Ge, Assign, AddAssign, SubAssign, End }

        readonly struct Token
        {
            public readonly T Type;
            public readonly string Text;
            public readonly int Pos;

            public Token(T type, string text, int pos)
            {
                Type = type;
                Text = text;
                Pos = pos;
            }
        }

        readonly List<Token> _tokens;
        int _i;

        DslParser(List<Token> tokens) => _tokens = tokens;

        public static DslExpr Parse(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) throw new DslParseException("빈 식입니다", 0);
            var parser = new DslParser(Lex(source));
            var expr = parser.Or();
            if (parser.Peek.Type != T.End) throw new DslParseException($"'{parser.Peek.Text}' 앞에서 식이 끝나야 합니다", parser.Peek.Pos);
            return expr;
        }

        /// <summary>효과식 (05 5.7 "효과식 문법"): 호출 | 대상 op 값 (기간)?</summary>
        public static DslEffect ParseEffect(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) throw new DslParseException("빈 효과입니다", 0);
            var p = new DslParser(Lex(source));
            var first = p.Peek;
            var target = p.Primary();
            DslEffect effect;
            if (p.Peek.Type == T.End)
            {
                if (!(target is DslCall call) || call.Member != null) throw new DslParseException("효과는 '대상 = 값' 또는 함수 호출이어야 합니다", first.Pos);
                effect = new DslEffect(first.Pos, DslEffectOp.Call, null, null, call, null);
            }
            else
            {
                DslEffectOp op;
                switch (p.Peek.Type)
                {
                    case T.Assign: op = DslEffectOp.Set; break;
                    case T.AddAssign: op = DslEffectOp.Add; break;
                    case T.SubAssign: op = DslEffectOp.Sub; break;
                    default: throw new DslParseException($"'=', '+=', '-=' 가 필요한데 '{Describe(p.Peek)}'가 있습니다", p.Peek.Pos);
                }
                p.Next();
                if (target is DslCall c && c.Member == null) throw new DslParseException("함수 결과에 값을 넣으려면 필드가 필요합니다 (relation(a, b).affinity)", first.Pos);
                var value = p.Unary();
                float? hours = null;
                if (p.Peek.Type == T.LParen)
                {
                    p.Next();
                    var n = p.Expect(T.Number, "기간 숫자");
                    var unit = p.Expect(T.Ident, "기간 단위(d·h)");
                    double amount = double.Parse(n.Text, NumberStyles.Float, CultureInfo.InvariantCulture);
                    if (unit.Text == "d") hours = (float)(amount * 24);
                    else if (unit.Text == "h") hours = (float)amount;
                    else throw new DslParseException($"기간 단위는 d 또는 h여야 하는데 '{unit.Text}'입니다", unit.Pos);
                    p.Expect(T.RParen, "')'");
                }
                effect = new DslEffect(first.Pos, op, target, value, null, hours);
            }
            if (p.Peek.Type != T.End) throw new DslParseException($"'{p.Peek.Text}' 앞에서 효과가 끝나야 합니다", p.Peek.Pos);
            return effect;
        }

        // ---------- 파서 ----------

        Token Peek => _tokens[_i];
        Token Next() => _tokens[_i++];

        bool Accept(T type)
        {
            if (Peek.Type != type) return false;
            _i++;
            return true;
        }

        Token Expect(T type, string what)
        {
            if (Peek.Type != type) throw new DslParseException($"{what}가 필요한데 '{Describe(Peek)}'가 있습니다", Peek.Pos);
            return Next();
        }

        DslExpr Or()
        {
            var left = And();
            while (Peek.Type == T.Or)
            {
                int pos = Next().Pos;
                left = new DslBinary(pos, DslOp.Or, left, And());
            }
            return left;
        }

        DslExpr And()
        {
            var left = Comparison();
            while (Peek.Type == T.And)
            {
                int pos = Next().Pos;
                left = new DslBinary(pos, DslOp.And, left, Comparison());
            }
            return left;
        }

        DslExpr Unary()
        {
            if (Peek.Type == T.Not)
            {
                int pos = Next().Pos;
                return new DslNot(pos, Unary());
            }
            return Primary();
        }

        DslExpr Comparison()
        {
            var left = Unary();
            if (!TryComparison(Peek.Type, out var op)) return left;
            int pos = Next().Pos;
            var right = Unary();
            if (TryComparison(Peek.Type, out _)) throw new DslParseException("비교는 연쇄할 수 없습니다 (괄호와 &&를 쓰세요)", Peek.Pos);
            return new DslBinary(pos, op, left, right);
        }

        static bool TryComparison(T type, out DslOp op)
        {
            switch (type)
            {
                case T.Eq: op = DslOp.Eq; return true;
                case T.Ne: op = DslOp.Ne; return true;
                case T.Lt: op = DslOp.Lt; return true;
                case T.Le: op = DslOp.Le; return true;
                case T.Gt: op = DslOp.Gt; return true;
                case T.Ge: op = DslOp.Ge; return true;
                default: op = default; return false;
            }
        }

        DslExpr Primary()
        {
            var t = Peek;
            switch (t.Type)
            {
                case T.Number:
                    Next();
                    return DslLiteral.OfNumber(t.Pos, double.Parse(t.Text, NumberStyles.Float, CultureInfo.InvariantCulture));
                case T.String:
                    Next();
                    return DslLiteral.OfString(t.Pos, t.Text);
                case T.LParen:
                    Next();
                    var inner = Or();
                    Expect(T.RParen, "')'");
                    return inner;
                case T.Ident:
                    Next();
                    if (t.Text == "true") return DslLiteral.OfBool(t.Pos, true);
                    if (t.Text == "false") return DslLiteral.OfBool(t.Pos, false);
                    if (Peek.Type == T.LParen) return Call(t);
                    var segments = new List<string> { t.Text };
                    while (Accept(T.Dot)) segments.Add(Expect(T.Ident, "경로 이름").Text);
                    return new DslPath(t.Pos, segments);
                default:
                    throw new DslParseException($"값이 필요한데 '{Describe(t)}'가 있습니다", t.Pos);
            }
        }

        DslExpr Call(Token name)
        {
            Expect(T.LParen, "'('");
            var args = new List<DslExpr>();
            if (!Accept(T.RParen))
            {
                do args.Add(Or());
                while (Accept(T.Comma));
                Expect(T.RParen, "')'");
            }
            string member = Accept(T.Dot) ? Expect(T.Ident, "필드 이름").Text : null;
            if (Peek.Type == T.Dot) throw new DslParseException("호출 결과에는 필드를 하나만 붙일 수 있습니다", Peek.Pos);
            return new DslCall(name.Pos, name.Text, args, member);
        }

        static string Describe(Token t) => t.Type == T.End ? "식의 끝" : t.Text;

        // ---------- 토큰 ----------

        static List<Token> Lex(string s)
        {
            var tokens = new List<Token>();
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                int start = i;
                if (char.IsDigit(c) || (c == '-' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
                {
                    i++;
                    while (i < s.Length && char.IsDigit(s[i])) i++;
                    if (i < s.Length && s[i] == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]))
                    {
                        i++;
                        while (i < s.Length && char.IsDigit(s[i])) i++;
                    }
                    tokens.Add(new Token(T.Number, s.Substring(start, i - start), start));
                    continue;
                }
                if (c == '\'')
                {
                    int end = s.IndexOf('\'', i + 1);
                    if (end < 0) throw new DslParseException("문자열이 닫히지 않았습니다", start);
                    tokens.Add(new Token(T.String, s.Substring(i + 1, end - i - 1), start));
                    i = end + 1;
                    continue;
                }
                if (char.IsLetter(c) || c == '_')
                {
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    tokens.Add(new Token(T.Ident, s.Substring(start, i - start), start));
                    continue;
                }

                string two = i + 1 < s.Length ? s.Substring(i, 2) : null;
                switch (two)
                {
                    case "&&": tokens.Add(new Token(T.And, two, start)); i += 2; continue;
                    case "||": tokens.Add(new Token(T.Or, two, start)); i += 2; continue;
                    case "==": tokens.Add(new Token(T.Eq, two, start)); i += 2; continue;
                    case "!=": tokens.Add(new Token(T.Ne, two, start)); i += 2; continue;
                    case "<=": tokens.Add(new Token(T.Le, two, start)); i += 2; continue;
                    case ">=": tokens.Add(new Token(T.Ge, two, start)); i += 2; continue;
                    case "+=": tokens.Add(new Token(T.AddAssign, two, start)); i += 2; continue;
                    case "-=": tokens.Add(new Token(T.SubAssign, two, start)); i += 2; continue;
                }
                switch (c)
                {
                    case '(': tokens.Add(new Token(T.LParen, "(", start)); break;
                    case ')': tokens.Add(new Token(T.RParen, ")", start)); break;
                    case ',': tokens.Add(new Token(T.Comma, ",", start)); break;
                    case '.': tokens.Add(new Token(T.Dot, ".", start)); break;
                    case '!': tokens.Add(new Token(T.Not, "!", start)); break;
                    case '<': tokens.Add(new Token(T.Lt, "<", start)); break;
                    case '>': tokens.Add(new Token(T.Gt, ">", start)); break;
                    case '=': tokens.Add(new Token(T.Assign, "=", start)); break;
                    default: throw new DslParseException($"알 수 없는 문자 '{c}'", start);
                }
                i++;
            }
            tokens.Add(new Token(T.End, "", s.Length));
            return tokens;
        }
    }
}
