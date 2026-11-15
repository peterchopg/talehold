using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Talehold.View.Bubbles
{
    /// <summary>
    /// 말풍선 배치 규칙 (05 5.9 W6 말풍선 정리): 줄 바꿈, 겹치면 위로 쌓기, 덮인 이름표 판정. 씬 없이 시험한다.
    /// </summary>
    public static class BubbleLayout
    {
        public const string Ellipsis = "…";

        /// <summary>띄어쓰기 단위로 한 줄 lineChars자 안에서 나눈다. 긴 낱말은 글자 단위로 자르고, maxLines를 넘으면 마지막 줄을 "…"로 줄인다.</summary>
        public static List<string> Wrap(string text, int lineChars, int maxLines)
        {
            var lines = new List<string>();
            if (string.IsNullOrWhiteSpace(text) || lineChars <= 0 || maxLines <= 0) return lines;

            var all = new List<string>();
            var line = new StringBuilder();
            foreach (var word in text.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                string w = word;
                while (w.Length > 0)
                {
                    int need = line.Length == 0 ? w.Length : line.Length + 1 + w.Length;
                    if (need <= lineChars)
                    {
                        if (line.Length > 0) line.Append(' ');
                        line.Append(w);
                        w = "";
                    }
                    else if (line.Length > 0)
                    {
                        all.Add(line.ToString());
                        line.Clear();
                    }
                    else // 한 줄보다 긴 낱말
                    {
                        all.Add(w.Substring(0, lineChars));
                        w = w.Substring(lineChars);
                    }
                }
            }
            if (line.Length > 0) all.Add(line.ToString());

            if (all.Count <= maxLines) return all;
            lines.AddRange(all.Take(maxLines));
            string last = lines[maxLines - 1];
            if (last.Length + Ellipsis.Length > lineChars) last = last.Substring(0, Mathf.Max(0, lineChars - Ellipsis.Length));
            lines[maxLines - 1] = last.TrimEnd() + Ellipsis;
            return lines;
        }

        /// <summary>먼저 놓인 상자들과 겹치지 않을 때까지 위로 올린다(겹친 상자 중 가장 높은 윗변 + gap).</summary>
        public static Rect Stack(Rect box, IReadOnlyList<Rect> placed, float gap)
        {
            for (int guard = 0; guard <= placed.Count; guard++)
            {
                float top = float.NegativeInfinity;
                foreach (var r in placed)
                    if (r.Overlaps(box)) top = Mathf.Max(top, r.yMax);
                if (float.IsNegativeInfinity(top)) break;
                box.y = top + gap;
            }
            return box;
        }

        /// <summary>이름표가 말풍선 하나라도에 덮이는지.</summary>
        public static bool Covered(Rect label, IReadOnlyList<Rect> bubbles) => bubbles.Any(b => b.Overlaps(label));

        /// <summary>실패한 상호작용인지 (문구 키가 .fail로 끝남, 05 5.9 W4).</summary>
        public static bool IsFailure(string textKey) => textKey != null && textKey.EndsWith(".fail", System.StringComparison.Ordinal);
    }
}
