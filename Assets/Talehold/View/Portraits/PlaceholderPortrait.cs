using System.Collections.Generic;
using Talehold.Data;
using Talehold.View.Map;
using UnityEngine;

namespace Talehold.View.Portraits
{
    /// <summary>
    /// 초상화 그림이 없을 때 코드가 그리는 얼굴 (09 9.8 W6 도형 초상화).
    /// 맵 위 2등신과 같은 색(피부·머리카락·직무)을 쓰고, 표정은 감정별 수치(<see cref="PortraitExpression"/>)로 그린다.
    /// </summary>
    public static class PlaceholderPortrait
    {
        public const int W = 160, H = 176;
        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        static readonly Color Ink = new Color32(35, 25, 20, 255);
        static readonly Color MouthIn = PlaceholderArt.Hex("7A2E2E");
        static readonly Color Drop = PlaceholderArt.Hex("8CC4EC");
        static readonly Color Cheek = new Color(0.92f, 0.45f, 0.5f, 0.45f);

        /// <summary>그 감정의 표정 수치. 없으면 평온, 그것도 없으면 기본값.</summary>
        public static PortraitExpression Expression(PlaceholderArtBalance art, string emotion)
        {
            if (emotion != null && art.Expressions.TryGetValue(emotion, out var e)) return e;
            return art.Expressions.TryGetValue(EmotionIds.Calm, out var calm) ? calm : new PortraitExpression();
        }

        /// <summary>그 종족의 얼굴 특징. 없으면 기본(둥근 귀, 수염·엄니 없음).</summary>
        public static RaceLook Look(PlaceholderArtBalance art, string raceId) =>
            raceId != null && art.Races.TryGetValue(raceId, out var look) ? look : new RaceLook();

        /// <summary>같은 (원형, 종족, 직무, 감정)이면 같은 스프라이트.</summary>
        public static Sprite Get(PlaceholderArtBalance art, string archetypeId, string raceId, string jobId, string emotion)
        {
            string key = archetypeId + "|" + raceId + "|" + jobId + "|" + emotion;
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            var skin = PlaceholderArt.Hex(art.Skin.TryGetValue(raceId ?? "", out var s) ? s : art.JobDefault);
            var job = PlaceholderArt.Hex(art.Jobs.TryGetValue(jobId ?? "none", out var j) ? j : art.JobDefault);
            var hair = PlaceholderArt.HairColor(art, archetypeId);
            var sprite = Draw(skin, hair, job, Expression(art, emotion), Look(art, raceId));
            Cache[key] = sprite;
            return sprite;
        }

        static System.Func<float, float, float> Seg(float ax, float ay, float bx, float by, float r) => PlaceholderArt.Seg(ax, ay, bx, by, r);

        /// <summary>점 목록을 잇는 굵은 선.</summary>
        static System.Func<float, float, float> Curve(System.Func<float, float> yOf, float x0, float x1, float r, int steps = 8)
        {
            var parts = new System.Func<float, float, float>[steps];
            for (int i = 0; i < steps; i++)
            {
                float a = Mathf.Lerp(x0, x1, i / (float)steps), b = Mathf.Lerp(x0, x1, (i + 1) / (float)steps);
                parts[i] = Seg(a, yOf(a), b, yOf(b), r);
            }
            return PlaceholderArt.Union(parts);
        }

        static System.Func<float, float, float> Max(System.Func<float, float, float> a, System.Func<float, float, float> b) => (x, y) => Mathf.Max(a(x, y), b(x, y));

        static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        static Sprite Draw(Color skin, Color hair, Color job, PortraitExpression e, RaceLook look)
        {
            var c = new PlaceholderArt.Canvas(W, H);
            float fw = Mathf.Clamp(look.FaceWidth, 0.8f, 1.2f);
            float hw = 50f * fw; // 얼굴 반너비
            // 어깨·목
            c.Shape(PlaceholderArt.RBox(80, 14, 64, 36, 28), job);
            c.Shape(PlaceholderArt.Oval(80, 50, 22, 7), Shade(job, 0.8f));
            c.Shape(PlaceholderArt.RBox(80, 56, 13, 12, 5), Shade(skin, 0.86f));
            // 귀·얼굴
            // 귀: earPoint만큼 끝이 위·바깥으로 길어진다
            float ear = Mathf.Clamp01(look.EarPoint);
            float exL = 80f - hw - 1f, exR = 80f + hw + 1f;
            var ears = PlaceholderArt.Union(
                PlaceholderArt.Circle(exL, 96, 9), PlaceholderArt.Circle(exR, 96, 9),
                Seg(exL + 2f, 96, exL - 20f * ear, 96 + 26f * ear, 7f - 2.5f * ear),
                Seg(exR - 2f, 96, exR + 20f * ear, 96 + 26f * ear, 7f - 2.5f * ear));
            c.Shape(ears, skin);
            var head = PlaceholderArt.Oval(80, 100, hw, 52);
            c.Shape(head, skin);
            // 머리카락: 정수리 덮개 + 옆머리 + 앞머리
            var cap = Max(PlaceholderArt.Oval(80, 106, hw + 5f, 51), (x, y) => 120f - y);
            var locks = PlaceholderArt.Union(PlaceholderArt.RBox(80f - hw + 3f, 108, 8, 18, 6), PlaceholderArt.RBox(80f + hw - 3f, 108, 8, 18, 6));
            var bangs = Max(PlaceholderArt.Union(PlaceholderArt.Oval(98, 130, 30, 13), PlaceholderArt.Oval(60, 133, 24, 11)), (x, y) => head(x, y) - 2f);
            c.Shape(PlaceholderArt.Union(cap, locks, bangs), hair);

            // 수염: 턱을 덮는 머리카락 색 + 콧수염 (입은 그 위에 그린다)
            if (look.Beard)
            {
                var beard = Max(PlaceholderArt.Oval(80, 84, hw + 4f, 50f), (x, y) => y - 82f);
                c.Shape(PlaceholderArt.Union(beard, PlaceholderArt.Oval(70, 79, 12, 5), PlaceholderArt.Oval(90, 79, 12, 5)), hair);
            }

            // 코
            float nose = Mathf.Clamp01(look.Nose);
            if (nose > 0.05f) c.Shape(PlaceholderArt.Oval(80, 84, 3f + 6f * nose, 2.5f + 5f * nose), Shade(skin, 0.88f), nose > 0.4f);

            // 볼 홍조
            if (e.Blush) c.Shape(PlaceholderArt.Union(PlaceholderArt.Oval(53, 80, 10, 5), PlaceholderArt.Oval(107, 80, 10, 5)), Cheek, false);

            // 눈: 실눈이면 ∩ 곡선, 아니면 타원 + 하이라이트
            float eyes = Mathf.Clamp(e.Eyes, 0.3f, 1.5f);
            foreach (float cx in new[] { 62f, 98f })
            {
                if (eyes < 0.5f)
                    c.Shape(Curve(x => 92f + 5f * (1f - Mathf.Pow((x - cx) / 7f, 2f)), cx - 7f, cx + 7f, 1.8f), Ink, false);
                else
                {
                    float ry = 8.5f * eyes;
                    c.Shape(PlaceholderArt.Oval(cx, 94, 6.5f, ry), Ink, false);
                    c.Shape(PlaceholderArt.Circle(cx + 2f, 94 + ry * 0.4f, 2.2f), Color.white, false);
                }
            }

            // 눈썹: 안쪽 끝을 brow만큼 올리거나 내린다
            float brow = Mathf.Clamp(e.Brow, -1f, 1f);
            var browColor = Shade(hair, 0.7f);
            c.Shape(PlaceholderArt.Union(
                Seg(50, 110 - brow * 1.5f, 72, 110 + brow * 6f, 2.6f * Mathf.Clamp(look.Brow, 0.5f, 2f)),
                Seg(88, 110 + brow * 6f, 110, 110 - brow * 1.5f, 2.6f * Mathf.Clamp(look.Brow, 0.5f, 2f))), browColor, false);

            // 입: 벌리면 웃는 D 모양(입꼬리 ≥ 0) 또는 O 모양, 다물면 곡선
            float mouth = Mathf.Clamp(e.Mouth, -1f, 1f), open = Mathf.Clamp01(e.Open);
            if (open > 0.05f)
            {
                if (mouth >= 0f) c.Shape(Max(PlaceholderArt.Oval(80, 74, 11, 2f + open * 12f), (x, y) => y - 74f), MouthIn);
                else c.Shape(PlaceholderArt.Oval(80, 70, 6f + open * 2f, 3f + open * 7f), MouthIn);
            }
            else c.Shape(Curve(x => 72f + mouth * 5f * (Mathf.Pow((x - 80f) / 11f, 2f) - 0.5f), 69f, 91f, 1.8f), Ink, false);

            // 엄니: 아랫입술 양쪽에서 위로
            if (look.Tusks)
                c.Shape(PlaceholderArt.Union(PlaceholderArt.RBox(69, 69, 3f, 6f, 2.5f), PlaceholderArt.RBox(91, 69, 3f, 6f, 2.5f)), new Color(0.97f, 0.95f, 0.86f));

            // 눈물·식은땀
            if (e.Tear) c.Shape(PlaceholderArt.Oval(101, 80, 3.5f, 5.5f), Drop);
            if (e.Sweat) c.Shape(PlaceholderArt.Oval(141, 116, 4f, 7f), Drop); // 얼굴 바깥 관자놀이 옆

            return c.ToSprite(H / 2f, 100f);
        }
    }
}
