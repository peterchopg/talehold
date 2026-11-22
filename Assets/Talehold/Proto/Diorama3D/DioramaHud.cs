using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.Proto.Diorama
{
    /// <summary>
    /// 말풍선·동기 아이콘(05 5.9, 07 7.3): 월드 점을 화면 좌표로 옮겨 HUD 층에 그린다.
    /// 캔버스는 Screen Space - Camera라 스냅샷(cam.Render)에도 함께 찍힌다.
    /// </summary>
    public sealed class DioramaHud : MonoBehaviour
    {
        public Canvas Canvas;
        public Font Font;
        public Sprite BubbleSprite, CircleSprite;
        public Sprite[] MotiveIcons = new Sprite[0];
        public Text Status, Help;

        sealed class Mark
        {
            public DioramaResident who;
            public RectTransform bubble, icon;
            public Text text;
            public Image iconImage;
            public float until;
        }

        readonly List<Mark> _marks = new List<Mark>();
        Camera _cam;

        public void Init(Camera cam) { _cam = cam; }

        Mark Get(DioramaResident who)
        {
            for (int i = 0; i < _marks.Count; i++)
                if (_marks[i].who == who) return _marks[i];
            var m = new Mark { who = who };
            m.bubble = MakeBubble(out m.text);
            m.icon = MakeIcon(out m.iconImage);
            m.bubble.gameObject.SetActive(false);
            m.icon.gameObject.SetActive(false);
            _marks.Add(m);
            return m;
        }

        public void Say(DioramaResident who, string line, float seconds)
        {
            var m = Get(who);
            m.text.text = line;
            m.until = Time.time + seconds;
            m.bubble.gameObject.SetActive(true);
        }

        public void Motive(DioramaResident who, int icon)
        {
            var m = Get(who);
            bool on = icon >= 0 && icon < MotiveIcons.Length;
            m.icon.gameObject.SetActive(on);
            if (on) m.iconImage.sprite = MotiveIcons[icon];
        }

        public void ClearAll()
        {
            for (int i = 0; i < _marks.Count; i++)
            {
                _marks[i].bubble.gameObject.SetActive(false);
                _marks[i].icon.gameObject.SetActive(false);
            }
        }

        void LateUpdate() { Layout(); }

        public void Layout()
        {
            if (_cam == null || Canvas == null) return;
            var canvasRect = (RectTransform)Canvas.transform;
            for (int i = 0; i < _marks.Count; i++)
            {
                var m = _marks[i];
                // 숨긴 주민(2차 시험의 KayKit 주민 등)에게는 말풍선·동기 아이콘을 띄우지 않는다
                if (!m.who.gameObject.activeInHierarchy)
                {
                    m.bubble.gameObject.SetActive(false);
                    m.icon.gameObject.SetActive(false);
                    continue;
                }
                if (m.bubble.gameObject.activeSelf && Application.isPlaying && Time.time > m.until)
                    m.bubble.gameObject.SetActive(false);
                var sp = _cam.WorldToScreenPoint(m.who.HeadTop);
                bool front = sp.z > 0;
                // 화면 좌표 → 캔버스 좌표(카메라 렌더 크기 기준)
                float sx = sp.x / _cam.pixelWidth * canvasRect.rect.width;
                float sy = sp.y / _cam.pixelHeight * canvasRect.rect.height;
                var pos = new Vector2(sx, sy);
                if (m.icon.gameObject.activeSelf)
                {
                    m.icon.gameObject.SetActive(front);
                    m.icon.anchoredPosition = pos + new Vector2(0, 18);
                }
                if (m.bubble.gameObject.activeSelf)
                {
                    float lift = m.icon.gameObject.activeSelf ? 66 : 24;
                    m.bubble.anchoredPosition = pos + new Vector2(0, lift);
                }
            }
        }

        RectTransform MakeBubble(out Text text)
        {
            var go = new GameObject("Bubble", typeof(RectTransform), typeof(Image), typeof(ContentSizeFitter), typeof(HorizontalLayoutGroup));
            var rt = (RectTransform)go.transform;
            rt.SetParent(Canvas.transform, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0f);
            var img = go.GetComponent<Image>();
            img.sprite = BubbleSprite;
            img.type = Image.Type.Sliced;
            img.color = new Color(0.96f, 0.91f, 0.80f, 0.97f);
            var lg = go.GetComponent<HorizontalLayoutGroup>();
            lg.padding = new RectOffset(16, 16, 9, 12);
            lg.childControlWidth = lg.childControlHeight = true;
            var fit = go.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var tgo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            tgo.transform.SetParent(rt, false);
            text = tgo.GetComponent<Text>();
            text.font = Font;
            text.fontSize = 28;
            text.color = new Color(0.23f, 0.16f, 0.12f);
            text.alignment = TextAnchor.MiddleCenter;
            return rt;
        }

        RectTransform MakeIcon(out Image image)
        {
            var go = new GameObject("Motive", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(Canvas.transform, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(50, 50);
            var bg = go.GetComponent<Image>();
            bg.sprite = CircleSprite;
            bg.color = new Color(0.96f, 0.91f, 0.80f, 0.97f);
            var igo = new GameObject("Glyph", typeof(RectTransform), typeof(Image));
            var irt = (RectTransform)igo.transform;
            irt.SetParent(rt, false);
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(5, 5);
            irt.offsetMax = new Vector2(-5, -5);
            image = igo.GetComponent<Image>();
            image.preserveAspect = true;
            return rt;
        }
    }
}
