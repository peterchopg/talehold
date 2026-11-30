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

        /// <summary>
        /// 자리 고르기 (05 5.9 W6 말풍선 펼치기와 HUD 피하기). 놓인 말풍선과 HUD 패널을 모두 피하는 자리를 먼저 찾고,
        /// 없으면 HUD를 빼고 말풍선만 피하는 자리, 그래도 없으면 보이는 영역 안 가로 위치에서 위로 쌓는다.
        /// </summary>
        public static Rect Place(Rect box, IReadOnlyList<Rect> placed, IReadOnlyList<Rect> hud, Rect view, float gap, float spreadMax, float stackWeight = 1f)
        {
            if (TryPlace(box, placed.Concat(hud).ToList(), view, gap, spreadMax, stackWeight, out var all)) return all;
            if (TryPlace(box, placed, view, gap, spreadMax, stackWeight, out var bubblesOnly)) return bubblesOnly;
            box.x = ClampX(box, view);
            return Stack(box, placed, gap);
        }

        /// <summary>
        /// 장애물과 겹치지 않고, 보이는 영역 안이며, 원래 자리보다 아래로 가지 않고, 가로 이동이 spreadMax
        /// (보이는 영역으로 밀어 넣은 거리가 더 크면 그 거리) 이하인 후보 중 비용(가로 + stackWeight × 세로)이 가장 작은 자리.
        /// 같으면 세로 이동이 작은 쪽, 그다음 왼쪽.
        /// </summary>
        public static bool TryPlace(Rect box, IReadOnlyList<Rect> obstacles, Rect view, float gap, float spreadMax, float stackWeight, out Rect result)
        {
            float w = box.width, h = box.height;
            float x0 = box.x;
            float clampedX = ClampX(box, view);
            float limit = Mathf.Max(spreadMax, Mathf.Abs(clampedX - x0));

            var xs = new List<float> { clampedX };
            var ys = new List<float> { box.y };
            foreach (var o in obstacles)
            {
                xs.Add(o.xMax + gap);
                xs.Add(o.xMin - gap - w);
                ys.Add(o.yMax + gap);
                ys.Add(o.yMin - gap - h);
            }

            const float Eps = 1e-4f;
            bool found = false;
            result = box;
            float bestCost = float.PositiveInfinity, bestDy = float.PositiveInfinity;
            foreach (float x in xs)
            {
                float dx = Mathf.Abs(x - x0);
                if (dx > limit + Eps || x < view.xMin - Eps || x + w > view.xMax + Eps) continue;
                foreach (float y in ys)
                {
                    float dy = y - box.y;
                    if (dy < -Eps || y < view.yMin - Eps || y + h > view.yMax + Eps) continue;
                    var c = new Rect(x, y, w, h);
                    if (obstacles.Any(o => o.Overlaps(c))) continue;
                    float cost = dx + stackWeight * dy;
                    bool better = !found || cost < bestCost - Eps
                        || (Mathf.Abs(cost - bestCost) <= Eps && (dy < bestDy - Eps || (Mathf.Abs(dy - bestDy) <= Eps && x < result.x)));
                    if (!better) continue;
                    found = true;
                    result = c;
                    bestCost = cost;
                    bestDy = dy;
                }
            }
            return found;
        }

        static float ClampX(Rect box, Rect view) =>
            view.width >= box.width ? Mathf.Clamp(box.x, view.xMin, view.xMax - box.width) : view.center.x - box.width / 2f;

        /// <summary>이름표가 말풍선 하나라도에 덮이는지.</summary>
        public static bool Covered(Rect label, IReadOnlyList<Rect> bubbles) => bubbles.Any(b => b.Overlaps(label));

        /// <summary>실패한 상호작용인지 (문구 키가 .fail로 끝남, 05 5.9 W4).</summary>
        public static bool IsFailure(string textKey) => textKey != null && textKey.EndsWith(".fail", System.StringComparison.Ordinal);

        /// <summary>
        /// 상호작용이 아닌 사실의 말풍선 규칙 (bubbles.facts): 문구 키가 먼저, 없으면 사실 종류. 없으면 null.
        /// 대사는 그 규칙의 문자열 키에 사실의 textArgs를 넣어 만든다.
        /// </summary>
        /// <summary>말풍선을 띄울 관련 캐릭터 번호 (17.13). 범위 밖이면 0.</summary>
        public static int SpeakerIndex(Talehold.Data.FactBubbleDef rule, Talehold.Sim.Log.LogEntry e) =>
            rule.Speaker >= 0 && rule.Speaker < e.Actors.Count ? rule.Speaker : 0;

        public static (Talehold.Data.FactBubbleDef rule, string text)? FactBubble(Talehold.Data.GameData data, Talehold.Sim.Log.LogEntry e)
        {
            var facts = data.Balance.Bubbles.Facts;
            if (facts == null || facts.Count == 0 || e.Actors.Count == 0) return null;
            if ((e.TextKey == null || !facts.TryGetValue(e.TextKey, out var rule)) && !facts.TryGetValue(e.SubType ?? "", out rule)) return null;
            string text = data.Strings.Get(rule.LineKey, e.TextArgs ?? new string[0]);
            return (rule, text);
        }
    }
}
