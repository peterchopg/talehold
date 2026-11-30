using System;
using Talehold.Data;
using UnityEngine;

namespace Talehold.View.Front
{
    /// <summary>
    /// 오프닝 지도 그림 (22.4 지도 그림). 양피지 위 오시리아 대륙을 코드로 그린다.
    /// 무작위 없이 정수 해시 값 잡음이라 매번 같은 지도다. 픽셀 계산은 순수 함수(시험 가능), 텍스처는 그 결과를 담기만 한다.
    /// </summary>
    public static class OpeningMap
    {
        public const string Plain = "plain", West = "west", Embers = "embers";

        public static Color32 Hex(string hex) =>
            ColorUtility.TryParseHtmlString("#" + hex, out var c) ? (Color32)c : new Color32(255, 0, 255, 255);

        static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        static float Smooth(float t) => t * t * (3 - 2 * t);

        static float ValueNoise(float x, float y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float tx = Smooth(x - xi), ty = Smooth(y - yi);
            float a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        /// <summary>u,v(0~1)에서의 땅 높이: 여러 겹 잡음 + 가운데 볼록함. b.Land 이상이면 땅.</summary>
        public static float Height(OpeningMapBalance b, float u, float v)
        {
            float n = 0, amp = 0.5f, freq = b.NoiseScale, total = 0;
            float aspect = b.Width / (float)Mathf.Max(1, b.Height);
            for (int o = 0; o < b.Octaves; o++)
            {
                n += ValueNoise(u * freq * aspect, v * freq) * amp;
                total += amp;
                amp *= 0.5f;
                freq *= 2f;
            }
            n /= Mathf.Max(0.0001f, total);
            float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
            float bump = 1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx * 0.8f + dy * dy) * b.Falloff); // 가운데가 대륙
            return n * 0.55f + bump * 0.6f;
        }

        public static bool IsLand(OpeningMapBalance b, float u, float v) => Height(b, u, v) >= b.Land;

        /// <summary>지도 픽셀(왼쪽 아래부터 행 순). overlay: plain·west·embers.</summary>
        public static Color32[] Pixels(OpeningMapBalance b, string overlay)
        {
            int w = b.Width, h = b.Height;
            var px = new Color32[w * h];
            Color32 paper = Hex(b.Paper), sea = Hex(b.Sea), land = Hex(b.LandTint), ink = Hex(b.Ink);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                    float height = Height(b, u, v);
                    Color32 c;
                    if (Mathf.Abs(height - b.Land) < b.Coast) c = ink; // 해안선
                    else if (height > b.Land) c = Color32.Lerp(land, paper, Hash(x / 3, y / 3) * 0.25f); // 땅: 종이 결
                    else c = ((x + y) % 14 == 0 && Hash(x / 7, y / 7) > 0.6f) ? Color32.Lerp(sea, ink, 0.25f) : sea; // 바다: 엷은 물결 빗금
                    float edge = Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v));
                    if (edge < 0.012f) c = ink; // 테두리
                    else if (edge < 0.05f) c = Color32.Lerp(c, ink, (0.05f - edge) * 4f); // 가장자리 그을음
                    px[y * w + x] = c;
                }
            if (overlay == West) Dot(px, b, b.West, b.MarkRadius, Hex(b.Mark), ring: true);
            if (overlay == Embers) foreach (var e in b.Embers) Dot(px, b, e, b.EmberRadius, Hex(b.Ember), ring: false);
            return px;
        }

        static void Dot(Color32[] px, OpeningMapBalance b, float[] at, float radius, Color32 color, bool ring)
        {
            if (at == null || at.Length < 2) return;
            int w = b.Width, h = b.Height;
            float r = radius * h;
            int cx = Mathf.RoundToInt(at[0] * w), cy = Mathf.RoundToInt(at[1] * h);
            int R = Mathf.CeilToInt(r * 1.6f);
            for (int y = cy - R; y <= cy + R; y++)
                for (int x = cx - R; x <= cx + R; x++)
                {
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    bool on = ring ? (d <= r * 0.45f || (d >= r * 1.15f && d <= r * 1.5f)) : d <= r; // 붉은 표시는 점과 고리
                    if (on) px[y * w + x] = color;
                }
        }

        /// <summary>텍스처로 (장마다 한 번).</summary>
        public static Texture2D Texture(OpeningMapBalance b, string overlay)
        {
            var tex = new Texture2D(b.Width, b.Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(Pixels(b, overlay));
            tex.Apply(false, true);
            return tex;
        }
    }
}
