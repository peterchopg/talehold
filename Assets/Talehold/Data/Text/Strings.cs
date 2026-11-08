using System;
using System.Collections.Generic;
using System.Text;

namespace Talehold.Data.Text
{
    /// <summary>
    /// 한 언어의 문자열 표 (07 7.12). 자리표시자 {0} {1}… 와 조사 {0:이/가}.
    /// 키가 없으면 ‹키›를 돌려준다.
    /// </summary>
    public sealed class Strings
    {
        readonly Dictionary<string, string> _table;

        public Strings(Dictionary<string, string> table) => _table = table ?? new Dictionary<string, string>();

        public bool Has(string key) => key != null && _table.ContainsKey(key);
        public IEnumerable<string> Keys => _table.Keys;
        public string Raw(string key) => key != null && _table.TryGetValue(key, out var s) ? s : null;

        public string Get(string key, params string[] args) => Get(key, (IReadOnlyList<string>)args);

        /// <summary>사실 문구: Get(entry.TextKey, entry.TextArgs).</summary>
        public string Get(string key, IReadOnlyList<string> args)
        {
            var template = Raw(key);
            return template == null ? "‹" + key + "›" : Format(template, args);
        }

        /// <summary>{n} → args[n], {n:이/가} → args[n] + 조사. 없는 순번은 빈 문자열.</summary>
        public static string Format(string template, IReadOnlyList<string> args)
        {
            var sb = new StringBuilder(template.Length + 16);
            int i = 0;
            while (i < template.Length)
            {
                char ch = template[i];
                if (ch == '{')
                {
                    int close = template.IndexOf('}', i + 1);
                    if (close > i && TryParse(template.Substring(i + 1, close - i - 1), out int index, out string josa))
                    {
                        string value = args != null && index < args.Count ? args[index] ?? "" : "";
                        sb.Append(value);
                        if (josa != null) sb.Append(Josa.Pick(value, josa));
                        i = close + 1;
                        continue;
                    }
                }
                sb.Append(ch);
                i++;
            }
            return sb.ToString();
        }

        /// <summary>자리표시자 안쪽 "n" 또는 "n:이/가". 조사 쌍은 Josa.Pairs 안에 있어야 한다.</summary>
        public static bool TryParse(string inner, out int index, out string josa)
        {
            josa = null;
            int colon = inner.IndexOf(':');
            string number = colon < 0 ? inner : inner.Substring(0, colon);
            if (!int.TryParse(number, out index) || index < 0) return false;
            if (colon < 0) return true;
            josa = inner.Substring(colon + 1);
            return Josa.IsPair(josa);
        }

        /// <summary>문장의 자리표시자 문법 문제. '{'로 시작해 '}'로 닫힌 것은 모두 올바른 자리표시자여야 한다.</summary>
        public static List<string> Check(string template)
        {
            var problems = new List<string>();
            int i = 0;
            while ((i = template.IndexOf('{', i)) >= 0)
            {
                int close = template.IndexOf('}', i + 1);
                if (close < 0) { problems.Add("닫히지 않은 '{'"); break; }
                string inner = template.Substring(i + 1, close - i - 1);
                if (!TryParse(inner, out _, out _)) problems.Add($"자리표시자 '{{{inner}}}'가 올바르지 않습니다");
                i = close + 1;
            }
            return problems;
        }
    }

    /// <summary>한국어 조사 고르기 (07 7.12). 받침 판정은 Sim 바깥에 둔다.</summary>
    public static class Josa
    {
        /// <summary>받침 있을 때 / 없을 때.</summary>
        public static readonly IReadOnlyList<string> Pairs = new[] { "이/가", "을/를", "은/는", "와/과", "으로/로", "아/야", "이에요/예요" };

        public static bool IsPair(string pair)
        {
            foreach (var p in Pairs) if (p == pair) return true;
            return false;
        }

        // 숫자 0~9를 읽은 소리의 받침: 영 일 이 삼 사 오 육 칠 팔 구 → (받침 종성 인덱스, 0이면 없음). ㄹ = 8.
        static readonly int[] DigitJong = { 21, 8, 0, 16, 0, 0, 1, 8, 8, 0 };

        /// <summary>단어 뒤에 붙일 조사. pair는 "받침형/무받침형"(와/과만 반대 순서라 따로 처리).</summary>
        public static string Pick(string word, string pair)
        {
            var parts = pair.Split('/');
            string withFinal = parts[0], withoutFinal = parts[1];
            if (pair == "와/과") { withFinal = "과"; withoutFinal = "와"; }

            int jong = FinalConsonant(word);
            if (jong < 0) return withFinal + "(" + withoutFinal + ")";
            if (pair == "으로/로") return jong == 0 || jong == 8 ? withoutFinal : withFinal;
            return jong == 0 ? withoutFinal : withFinal;
        }

        /// <summary>마지막 글자의 종성 인덱스(0 = 없음). 판정할 수 없으면 -1.</summary>
        public static int FinalConsonant(string word)
        {
            if (string.IsNullOrEmpty(word)) return -1;
            char last = word[word.Length - 1];
            if (last >= '가' && last <= '힣') return (last - 0xAC00) % 28;
            if (last >= '0' && last <= '9') return DigitJong[last - '0'];
            return -1;
        }
    }
}
