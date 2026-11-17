using System.Collections.Generic;
using UnityEngine;

namespace Talehold.View.Art
{
    /// <summary>
    /// 손 후보 찾기 (09 9.18.11 구현 규칙 단계 ③, docs/art/tools/find_hands.py와 같은 방법): 칸 안에서 피부색에 가까운
    /// 픽셀의 4방향 덩어리를 찾아 크기 순으로 낸다. 순수 함수(픽셀 배열만 본다).
    /// </summary>
    public static class HandCandidates
    {
        public struct Blob
        {
            /// <summary>칸 안 가운데(왼쪽 위 원점).</summary>
            public int X, Y;
            public int Size;
        }

        /// <param name="pixels">텍스처 전체(Texture2D.GetPixels32 순서: 아래 줄부터).</param>
        /// <param name="col">칸 열, <paramref name="row"/>는 위에서부터의 줄.</param>
        public static List<Blob> Find(Color32[] pixels, int texW, int texH, int col, int row, int cellW, int cellH, Color32 skin, int tol, int minSize = 4)
        {
            var ok = new bool[cellW * cellH];
            int x0 = col * cellW, yTop = texH - (row + 1) * cellH; // 텍스처 v 아래 원점
            for (int y = 0; y < cellH; y++)
                for (int x = 0; x < cellW; x++)
                {
                    var p = pixels[(yTop + (cellH - 1 - y)) * texW + x0 + x];
                    int dr = p.r - skin.r, dg = p.g - skin.g, db = p.b - skin.b;
                    ok[y * cellW + x] = p.a >= 128 && dr * dr + dg * dg + db * db <= tol * tol;
                }
            var seen = new bool[cellW * cellH];
            var result = new List<Blob>();
            var queue = new Queue<int>();
            for (int i = 0; i < ok.Length; i++)
            {
                if (!ok[i] || seen[i]) continue;
                seen[i] = true;
                queue.Enqueue(i);
                int n = 0, sx = 0, sy = 0;
                while (queue.Count > 0)
                {
                    int c = queue.Dequeue(), cx = c % cellW, cy = c / cellW;
                    n++; sx += cx; sy += cy;
                    Visit(cx + 1, cy); Visit(cx - 1, cy); Visit(cx, cy + 1); Visit(cx, cy - 1);
                }
                if (n >= minSize) result.Add(new Blob { X = Mathf.RoundToInt(sx / (float)n), Y = Mathf.RoundToInt(sy / (float)n), Size = n });
            }
            result.Sort((a, b) => a.Size != b.Size ? b.Size.CompareTo(a.Size) : a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
            return result;

            void Visit(int x, int y)
            {
                if (x < 0 || y < 0 || x >= cellW || y >= cellH) return;
                int k = y * cellW + x;
                if (!ok[k] || seen[k]) return;
                seen[k] = true;
                queue.Enqueue(k);
            }
        }

        /// <summary>칸 픽셀(왼쪽 위 원점)의 색.</summary>
        public static Color32 PixelAt(Color32[] pixels, int texW, int texH, int col, int row, int cellW, int cellH, int x, int y) =>
            pixels[(texH - (row + 1) * cellH + (cellH - 1 - y)) * texW + col * cellW + x];
    }
}
