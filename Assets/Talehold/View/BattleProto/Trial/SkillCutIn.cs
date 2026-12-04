using System.Collections;
using System.Collections.Generic;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 필살기 컷신(시험삼아, 니케·블루 아카이브식): 위아래 검은 띠가 들어오며 카메라가 시전자에게 당겨지고(TrialScreen이 맡음),
    /// 흰 섬광 뒤 오른쪽에 큰 삽화와 기울어진 남색·금색 판, 왼쪽에 "필살기" 꼬리표 · 기술 이름 · 이름 · 외침이 미끄러져 들어왔다가 빠진다.
    /// 약 2.6초(실제 시간). 결과에는 아무 영향이 없다(그리기만). 겹치면 하나만(나머지는 버린다).
    /// </summary>
    public sealed class SkillCutIn : MonoBehaviour
    {
        public struct Shot
        {
            public Sprite Portrait;
            public string Name, Skill, Shout;
        }

        static readonly Color Navy = new Color(0.07f, 0.11f, 0.2f, 0.94f), Gold = new Color(0.98f, 0.78f, 0.27f), Cyan = new Color(0.45f, 0.86f, 1f);
        const float Bar = 110f;

        RectTransform _root;
        bool _playing;
        float _t, _seconds = 2.6f;

        /// <summary>컷신 중(전투를 멈추고 카메라를 당길 때 쓴다).</summary>
        public bool Active => _playing;
        /// <summary>0~1 진행. 카메라는 0.1~0.85 사이에 시전자를 당겨 비춘다.</summary>
        public float Progress => _playing ? Mathf.Clamp01(_t / _seconds) : 0f;

        public static SkillCutIn Create(Transform parent)
        {
            var rt = UiKit.Rect("UltimateCutscene", parent);
            rt.Fill();
            var c = rt.gameObject.AddComponent<SkillCutIn>();
            c._root = rt;
            return c;
        }

        public void Play(Shot shot, float seconds)
        {
            if (_playing) return;
            _seconds = Mathf.Max(1.6f, seconds);
            StartCoroutine(Run(shot));
        }

        public void Clear()
        {
            StopAllCoroutines();
            _playing = false;
            if (_root != null) UiKit.Clear(_root);
        }

        IEnumerator Run(Shot s)
        {
            _playing = true;
            _t = 0f;
            _root.SetAsLastSibling();
            var stage = UiKit.Rect("Shot", _root);
            stage.Fill();
            var group = stage.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            // 위아래 영화 띠
            var top = UiKit.Image(stage, "BarTop", null, Color.black, false);
            top.rectTransform.anchorMin = new Vector2(0f, 1f); top.rectTransform.anchorMax = new Vector2(1f, 1f); top.rectTransform.pivot = new Vector2(0.5f, 0f);
            top.rectTransform.sizeDelta = new Vector2(0f, Bar);
            var bottom = UiKit.Image(stage, "BarBottom", null, Color.black, false);
            bottom.rectTransform.anchorMin = new Vector2(0f, 0f); bottom.rectTransform.anchorMax = new Vector2(1f, 0f); bottom.rectTransform.pivot = new Vector2(0.5f, 1f);
            bottom.rectTransform.sizeDelta = new Vector2(0f, Bar);
            var barTag = Label(bottom.rectTransform, "Tag", 16, new Color(1f, 1f, 1f, 0.55f), FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(600f, 24f), "ULTIMATE · 필살기 발동");

            // 장면 전체를 살짝 어둡게(글 읽기 좋게)
            var dim = UiKit.Image(stage, "Dim", null, new Color(0f, 0f, 0f, 0f), false);
            dim.rectTransform.Fill();

            // 오른쪽: 기울어진 남색 판 + 금색 가는 판 + 하늘색 선
            var art = UiKit.Rect("Art", stage);
            art.anchorMin = art.anchorMax = art.pivot = new Vector2(1f, 0.5f);
            art.sizeDelta = new Vector2(1100f, 760f);
            var slabGold = UiKit.Image(art, "Gold", null, Gold, false);
            slabGold.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(-40f, 0f), new Vector2(820f, 900f));
            slabGold.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -14f);
            var slab = UiKit.Image(art, "Navy", null, Navy, false);
            slab.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(0f, 0f), new Vector2(800f, 920f));
            slab.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -14f);
            var stripes = new List<RectTransform>();
            for (int i = 0; i < 5; i++)
            {
                var l = UiKit.Image(art, "Line", null, new Color(Cyan.r, Cyan.g, Cyan.b, 0.25f + 0.12f * (i % 2)), false);
                l.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(-120f - i * 120f, 0f), new Vector2(3f + (i % 2) * 3f, 1100f));
                l.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -14f);
                stripes.Add(l.rectTransform);
            }
            // 삽화: 크게, 빛 번짐(금색 원) 위에
            var halo = UiKit.Image(art, "Halo", OmenView.Dot(), new Color(Gold.r, Gold.g, Gold.b, 0.28f), false);
            halo.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(-260f, 20f), new Vector2(640f, 640f));
            var face = UiKit.Image(art, "Portrait", s.Portrait, s.Portrait != null ? Color.white : new Color(0.3f, 0.32f, 0.4f), false);
            face.preserveAspect = true;
            face.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(-200f, 10f), new Vector2(600f, 600f));

            // 왼쪽 글: 필살기 꼬리표 · 기술 이름 · 이름 · 외침
            var text = UiKit.Rect("Text", stage);
            text.anchorMin = text.anchorMax = text.pivot = new Vector2(0f, 0.5f);
            text.sizeDelta = new Vector2(1000f, 400f);
            var tagBox = UiKit.Image(text, "TagBox", null, Gold, false);
            tagBox.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, 110f), new Vector2(150f, 38f));
            Label(tagBox.rectTransform, "Tag", 20, new Color(0.1f, 0.08f, 0.05f), FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150f, 38f), "필살기");
            var skill = Label(text, "Skill", 88, Color.white, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 30f), new Vector2(1000f, 110f), s.Skill);
            var sh = skill.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.6f);
            sh.effectDistance = new Vector2(4f, -4f);
            var underline = UiKit.Image(text, "Underline", null, Cyan, false);
            underline.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, -32f), new Vector2(0f, 4f));
            Label(text, "Name", 26, new Color(0.88f, 0.92f, 1f), FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, -64f), new Vector2(1000f, 34f), s.Name)
                .gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.6f);
            Label(text, "Shout", 24, Gold, FontStyle.Italic, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, -102f), new Vector2(1000f, 34f), "“" + s.Shout + "”")
                .gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.6f);

            // 섬광
            var flash = UiKit.Image(stage, "Flash", null, new Color(1f, 1f, 1f, 0f), false);
            flash.rectTransform.Fill();

            float T = _seconds;
            float inA = 0.14f * T, artIn = 0.17f * T, outA = 0.83f * T;
            for (_t = 0f; _t < T; _t += Time.unscaledDeltaTime)
            {
                float t = _t;
                float bars = Ease(Mathf.Clamp01(t / inA)) * (1f - Ease(Mathf.Clamp01((t - outA) / (T - outA))));
                top.rectTransform.anchoredPosition = new Vector2(0f, -Bar * bars);
                bottom.rectTransform.anchoredPosition = new Vector2(0f, Bar * bars);
                barTag.color = new Color(1f, 1f, 1f, 0.55f * bars);

                float show = Ease(Mathf.Clamp01((t - artIn) / (0.1f * T)));
                float hide = Ease(Mathf.Clamp01((t - outA) / (0.12f * T)));
                art.anchoredPosition = new Vector2(Mathf.Lerp(1100f, 0f, show) + hide * 1300f - (t - artIn) * 18f, 0f); // 천천히 흐른다
                face.rectTransform.localScale = Vector3.one * (1f + Mathf.Clamp01((t - artIn) / T) * 0.08f);
                halo.rectTransform.localScale = Vector3.one * (0.9f + 0.1f * Mathf.Sin(t * 6f));
                for (int i = 0; i < stripes.Count; i++)
                {
                    var p = stripes[i].anchoredPosition;
                    p.x = -120f - i * 120f - ((t * (220f + i * 40f)) % 700f);
                    stripes[i].anchoredPosition = p;
                }
                float txt = Ease(Mathf.Clamp01((t - artIn - 0.04f * T) / (0.1f * T)));
                text.anchoredPosition = new Vector2(Mathf.Lerp(-900f, 120f, txt) - hide * 1200f + (t - artIn) * 12f, -20f);
                underline.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(0f, 560f, Ease(Mathf.Clamp01((t - artIn - 0.1f * T) / (0.12f * T)))), 4f);
                dim.color = new Color(0f, 0f, 0f, 0.42f * show * (1f - hide));
                // 섬광: 판이 들어올 때 한 번 강하게, 빠질 때 약하게
                float f1 = Bump(t, artIn - 0.02f * T, 0.08f * T) * 0.85f, f2 = Bump(t, outA, 0.07f * T) * 0.35f;
                flash.color = new Color(1f, 1f, 1f, Mathf.Max(f1, f2));
                group.alpha = 1f;
                yield return null;
            }
            Destroy(stage.gameObject);
            _playing = false;
        }

        static float Ease(float x) => 1f - (1f - x) * (1f - x) * (1f - x);
        /// <summary>start에서 0→1→0으로 len 동안 솟는 섬광.</summary>
        static float Bump(float t, float start, float len)
        {
            float k = (t - start) / Mathf.Max(0.001f, len);
            return k < 0f || k > 1f ? 0f : Mathf.Sin(k * Mathf.PI);
        }

        static Text Label(Transform parent, string n, int size, Color color, FontStyle style, TextAnchor anchor, Vector2 at, Vector2 pos, Vector2 box, string text)
        {
            var t = UiKit.Text(parent, n, size, color, anchor, style);
            t.rectTransform.Place(at, pos, box);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.text = text;
            return t;
        }
    }
}
