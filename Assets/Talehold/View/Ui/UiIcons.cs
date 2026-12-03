using System.Collections.Generic;
using Talehold.View.Map;
using UnityEngine;
using SdfFn = System.Func<float, float, float>;

namespace Talehold.View.Ui
{
    /// <summary>
    /// HUD 색 원 안에 들어가는 흰 도형 그림 아이콘 (09 9.8 W6 그림 아이콘).
    /// 아이콘 그림 에셋(Icons/{id})이 있으면 그것을 먼저 쓴다. 모르는 ID면 null(한 글자로 대신한다).
    /// </summary>
    public static class UiIcons
    {
        const int S = 64;
        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        static readonly Color White = Color.white;
        static readonly Color Detail = new Color(0f, 0f, 0f, 0.32f); // 흰 그림 위 어두운 무늬

        /// <summary>코드가 그릴 줄 아는 아이콘 ID.</summary>
        public static readonly string[] Known =
        {
            "hud_food", "hud_material", "hud_silver", "hud_people", "hud_mood", "hud_wave", "hud_inbox", "hud_info",
            "hud_news", "hud_commands", "hud_time",
            "feed_relation", "feed_event", "feed_battle", "feed_economy", "feed_hero", "feed_state",
            "talk_dots", "talk_pair", "talk_book", "talk_bolt", "talk_anger", "talk_burst",
            "act_work", "act_rest", "act_note", "act_sleep",
        };

        /// <summary>소식 종류의 아이콘 ID.</summary>
        public static string Feed(FeedCategory c) => "feed_" + c.ToString().ToLowerInvariant();

        /// <summary>아이콘 그림: 에셋 → 도형 → null.</summary>
        public static Sprite Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var art = Art.ArtRegistry.Current.Find(new Art.ArtKey(Art.ArtKind.Icon, id));
            if (art != null) return art;
            if (Cache.TryGetValue(id, out var cached) && cached != null) return cached;
            var sprite = Draw(id);
            Cache[id] = sprite;
            return sprite;
        }

        static SdfFn Max(SdfFn a, SdfFn b) => (x, y) => Mathf.Max(a(x, y), b(x, y));

        /// <summary>정사각형을 45도 돌린 것 (하트 아래쪽).</summary>
        static SdfFn Diamond(float cx, float cy, float h, float r) => (x, y) =>
        {
            float u = (x - cx + (y - cy)) * 0.7071f, v = (y - cy - (x - cx)) * 0.7071f;
            return PlaceholderArt.RoundedBox(u, v, h, h, r);
        };

        /// <summary>꼭짓점 별 (극좌표로 바깥·안쪽 반지름 사이를 오간다). 기본 다섯 꼭짓점.</summary>
        static SdfFn Star(float cx, float cy, float outer, float inner, int points = 5) => (x, y) =>
        {
            float dx = x - cx, dy = y - cy;
            float a = Mathf.Atan2(dx, dy); // 위가 0
            float k = Mathf.Repeat(a / (Mathf.PI * 2f / points), 1f);
            float tri = Mathf.Abs(k - 0.5f) * 2f; // 꼭짓점에서 1, 사이에서 0
            return Mathf.Sqrt(dx * dx + dy * dy) - Mathf.Lerp(inner, outer, tri * tri);
        };

        static void Coin(PlaceholderArt.Canvas c, float cx, float cy, float r)
        {
            c.Shape(PlaceholderArt.Circle(cx, cy, r), White, false);
            c.Shape(Max(PlaceholderArt.Circle(cx, cy, r - 4f), (x, y) => -(PlaceholderArt.Circle(cx, cy, r - 7f)(x, y))), Detail, false); // 테두리 홈
        }

        static void Sword(PlaceholderArt.Canvas c)
        {
            c.Shape(PlaceholderArt.Seg(22, 22, 50, 50, 5f), White, false);   // 날
            c.Shape(PlaceholderArt.Seg(13, 29, 29, 13, 4f), White, false);   // 코등이
            c.Shape(PlaceholderArt.Seg(10, 10, 20, 20, 3.5f), White, false); // 손잡이
            c.Shape(PlaceholderArt.Seg(26, 26, 46, 46, 1.2f), Detail, false); // 날 가운데 줄
        }

        static void Bell(PlaceholderArt.Canvas c)
        {
            c.Shape(PlaceholderArt.Union(Max(PlaceholderArt.Oval(32, 30, 16, 20), (x, y) => 20f - y), PlaceholderArt.RBox(32, 21, 21, 3.5f, 2f)), White, false);
            c.Shape(PlaceholderArt.Circle(32, 52, 4f), White, false);
            c.Shape(PlaceholderArt.Circle(32, 13, 4.5f), White, false);
        }

        /// <summary>둥근 말풍선 + 왼쪽 아래 꼬리.</summary>
        static SdfFn Balloon(float cx, float cy, float hx, float hy, float tailX, float tailY) =>
            PlaceholderArt.Union(PlaceholderArt.RBox(cx, cy, hx, hy, hy * 0.7f), PlaceholderArt.Seg(cx - hx * 0.45f, cy - hy * 0.4f, tailX, tailY, 3f));

        static Sprite Draw(string id)
        {
            var c = new PlaceholderArt.Canvas(S, S);
            switch (id)
            {
                case "hud_food": // 빵
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.Oval(32, 26, 24, 12), PlaceholderArt.Oval(32, 33, 20, 13)), White, false);
                    foreach (float x0 in new[] { 20f, 30f, 40f }) c.Shape(PlaceholderArt.Seg(x0, 28, x0 + 6, 40, 1.6f), Detail, false);
                    break;
                case "hud_material": // 통나무 둘
                    foreach (float y0 in new[] { 21f, 41f })
                    {
                        c.Shape(PlaceholderArt.RBox(34, y0, 22, 8, 8), White, false);
                        c.Shape(PlaceholderArt.Circle(14, y0, 7.5f), White, false);
                        c.Shape(Max(PlaceholderArt.Circle(14, y0, 5f), (x, y) => -PlaceholderArt.Circle(14, y0, 2.5f)(x, y)), Detail, false); // 나이테
                    }
                    break;
                case "hud_silver":
                case "feed_economy": // 은화 두 닢
                    Coin(c, 25, 26, 15);
                    Coin(c, 38, 37, 16);
                    break;
                case "hud_people": // 사람 둘
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.Circle(42, 42, 8), PlaceholderArt.RBox(42, 20, 12, 10, 8)), new Color(1f, 1f, 1f, 0.7f), false);
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.Circle(25, 39, 10), PlaceholderArt.RBox(25, 16, 15, 11, 9)), White, false);
                    break;
                case "hud_mood": // 웃는 얼굴
                    c.Shape(PlaceholderArt.Circle(32, 32, 23), White, false);
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.Oval(24, 37, 3, 4), PlaceholderArt.Oval(40, 37, 3, 4)), Detail, false);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = Mathf.Lerp(-12f, 12f, i / 6f), b = Mathf.Lerp(-12f, 12f, (i + 1) / 6f);
                        c.Shape(PlaceholderArt.Seg(32 + a, 24 + a * a / 24f, 32 + b, 24 + b * b / 24f, 2.2f), Detail, false);
                    }
                    break;
                case "hud_wave":
                case "feed_battle":
                    Sword(c);
                    break;
                case "hud_inbox": // 편지
                    c.Shape(PlaceholderArt.RBox(32, 32, 24, 16, 3), White, false);
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.Seg(10, 46, 32, 29, 2f), PlaceholderArt.Seg(32, 29, 54, 46, 2f)), Detail, false);
                    break;
                case "hud_info": // i
                    c.Shape(PlaceholderArt.Circle(32, 48, 5.5f), White, false);
                    c.Shape(PlaceholderArt.RBox(32, 24, 5.5f, 14, 2), White, false);
                    break;
                case "hud_news":
                case "feed_state":
                    Bell(c);
                    break;
                case "hud_commands": // 깃발
                    c.Shape(PlaceholderArt.RBox(18, 31, 2.8f, 24, 1.5f), White, false);
                    c.Shape(PlaceholderArt.RBox(35, 44, 15, 10, 2), White, false);
                    break;
                case "hud_time": // 모래시계
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.RBox(32, 54, 17, 3.5f, 1.5f), PlaceholderArt.RBox(32, 10, 17, 3.5f, 1.5f)), White, false);
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.Oval(32, 42, 12, 11), PlaceholderArt.Oval(32, 22, 12, 11), PlaceholderArt.RBox(32, 32, 3, 6, 1)), White, false);
                    c.Shape(PlaceholderArt.Oval(32, 19, 8, 5), Detail, false); // 모래
                    break;
                case "feed_relation": // 하트
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.Circle(24, 38, 12), PlaceholderArt.Circle(40, 38, 12), Diamond(32, 29, 14, 3)), White, false);
                    break;
                case "feed_event": // 두루마리
                    c.Shape(PlaceholderArt.RBox(32, 32, 17, 19, 2), White, false);
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.RBox(32, 52, 21, 4.5f, 4.5f), PlaceholderArt.RBox(32, 12, 21, 4.5f, 4.5f)), White, false);
                    foreach (float y0 in new[] { 39f, 32f, 25f }) c.Shape(PlaceholderArt.RBox(32, y0, 10, 1.3f, 1), Detail, false);
                    break;
                case "feed_hero": // 별
                    c.Shape(Star(32, 31, 26, 11), White, false);
                    break;
                case "talk_dots": // 점 셋 말풍선
                    c.Shape(Balloon(32, 36, 24, 16, 12, 10), White, false);
                    foreach (float x0 in new[] { 21f, 32f, 43f }) c.Shape(PlaceholderArt.Circle(x0, 36, 3.8f), Detail, false);
                    break;
                case "talk_pair": // 겹친 말풍선 둘
                    c.Shape(Balloon(38, 42, 19, 12, 54, 24), new Color(1f, 1f, 1f, 0.7f), false);
                    c.Shape(Balloon(26, 27, 19, 12, 10, 8), White, false);
                    foreach (float x0 in new[] { 19f, 26f, 33f }) c.Shape(PlaceholderArt.Circle(x0, 27, 2.6f), Detail, false);
                    break;
                case "talk_book": // 펼친 책
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.RBox(19, 32, 12, 17, 2), PlaceholderArt.RBox(45, 32, 12, 17, 2)), White, false);
                    foreach (float y0 in new[] { 40f, 33f, 26f })
                    {
                        c.Shape(PlaceholderArt.RBox(19, y0, 7, 1.2f, 1), Detail, false);
                        c.Shape(PlaceholderArt.RBox(45, y0, 7, 1.2f, 1), Detail, false);
                    }
                    break;
                case "talk_bolt": // 번개
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.Seg(40, 56, 22, 31, 4.5f), PlaceholderArt.Seg(22, 31, 42, 31, 4.5f), PlaceholderArt.Seg(42, 31, 24, 7, 4.5f)), White, false);
                    break;
                case "talk_anger": // 화난 십자 표시(네 모서리 꺾쇠)
                    foreach (var (sx, sy) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
                        c.Shape(PlaceholderArt.Union(PlaceholderArt.Seg(32 + sx * 7, 32 + sy * 22, 32 + sx * 7, 32 + sy * 7, 4f), PlaceholderArt.Seg(32 + sx * 7, 32 + sy * 7, 32 + sx * 22, 32 + sy * 7, 4f)), White, false);
                    break;
                case "talk_burst": // 터지는 별
                    c.Shape(Star(32, 32, 28, 14, 8), White, false);
                    c.Shape(Star(32, 32, 14, 8, 8), Detail, false);
                    break;
                case "act_work": // 망치
                    c.Shape(PlaceholderArt.Seg(16, 10, 38, 40, 4f), White, false);              // 자루
                    c.Shape(PlaceholderArt.RBox(42, 44, 15, 8, 2), White, false);              // 머리 (기울이지 않은 단순형)
                    c.Shape(PlaceholderArt.RBox(42, 44, 15, 1.5f, 1), Detail, false);
                    break;
                case "act_rest": // 김 나는 잔
                    c.Shape(PlaceholderArt.RBox(28, 22, 15, 13, 4), White, false);
                    c.Shape(Max(PlaceholderArt.Circle(45, 24, 8), (x, y) => -PlaceholderArt.Circle(45, 24, 4)(x, y)), White, false); // 손잡이
                    foreach (float x0 in new[] { 22f, 34f })
                        c.Shape(PlaceholderArt.Union(PlaceholderArt.Seg(x0, 40, x0 + 3, 47, 2f), PlaceholderArt.Seg(x0 + 3, 47, x0, 54, 2f)), White, false);
                    break;
                case "act_note": // 음표
                    c.Shape(PlaceholderArt.Oval(22, 16, 9, 7), White, false);
                    c.Shape(PlaceholderArt.Oval(44, 22, 9, 7), White, false);
                    c.Shape(PlaceholderArt.Union(PlaceholderArt.RBox(29, 34, 2.5f, 18, 1), PlaceholderArt.RBox(51, 40, 2.5f, 18, 1)), White, false);
                    c.Shape(PlaceholderArt.Seg(29, 51, 51, 57, 4f), White, false);
                    break;
                case "act_sleep": // Zz
                    foreach (var (cx, cy, h) in new[] { (24f, 26f, 13f), (46f, 44f, 8f) })
                        c.Shape(PlaceholderArt.Union(
                            PlaceholderArt.Seg(cx - h, cy + h, cx + h, cy + h, 3.5f),
                            PlaceholderArt.Seg(cx + h, cy + h, cx - h, cy - h, 3.5f),
                            PlaceholderArt.Seg(cx - h, cy - h, cx + h, cy - h, 3.5f)), White, false);
                    break;
                default:
                    return null;
            }
            return c.ToSprite(S / 2f, 100f);
        }
    }
}
