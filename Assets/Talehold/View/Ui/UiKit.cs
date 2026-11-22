using System;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>uGUI 부품을 코드로 만드는 도우미 (07 7.3 W6 UI 2차). 프리팹 없이 HUD를 짓는다.</summary>
    public static class UiKit
    {
        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>앵커(0~1)와 피벗을 같게 두고, 그 점에서의 위치·크기(기준 해상도 픽셀).</summary>
        public static RectTransform Place(this RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        /// <summary>부모를 채우되 여백(왼, 아래, 오른, 위).</summary>
        public static RectTransform Fill(this RectTransform r, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.offsetMin = new Vector2(left, bottom);
            r.offsetMax = new Vector2(-right, -top);
            return r;
        }

        public static Image Image(Transform parent, string name, Sprite sprite, Color color, bool sliced = true)
        {
            var r = Rect(name, parent);
            var img = r.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = sliced ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>양피지 판 + 그림자.</summary>
        public static RectTransform Panel(Transform parent, string name)
        {
            var shadow = Image(parent, name + " Shadow", UiTheme.PanelPlain, UiTheme.Shadow);
            var panel = Image(shadow.transform, name, UiTheme.Panel, Color.white);
            panel.raycastTarget = true; // 판 위 클릭은 맵으로 가지 않는다
            if (UiTheme.Estate) panel.rectTransform.Fill(0, 3, 3, 0); else panel.rectTransform.Fill(0, 4, 4, 0);
            return shadow.rectTransform;
        }

        /// <summary>판 안쪽(그림자 아래의 실제 판) Transform.</summary>
        public static Transform Inner(RectTransform panel) => panel.GetChild(0);

        /// <summary>판 위쪽 머리띠: 아이콘 원 + 굵은 제목. 띠 RectTransform을 돌려준다(오른쪽에 글자·버튼을 더 붙인다).</summary>
        public static RectTransform Header(Transform parent, string title, string glyph, string iconId = null)
        {
            if (UiTheme.Estate) return EstateHeader(parent, title, glyph, iconId);
            var band = Image(parent, "Header", UiTheme.PanelPlain, UiTheme.HeaderBand).rectTransform;
            band.anchorMin = new Vector2(0, 1);
            band.anchorMax = new Vector2(1, 1);
            band.pivot = new Vector2(0.5f, 1);
            band.offsetMin = new Vector2(6, -46);
            band.offsetMax = new Vector2(-6, -6);
            var icon = Icon(band, glyph, UiTheme.Gold, 30, iconId);
            icon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(30, 30));
            var t = Text(band, "Title", 21, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(46, 0), new Vector2(200, 34));
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.text = title;
            return band;
        }

        /// <summary>
        /// 장원 양식 머리: 띠 없이 작은 메달 + 명조 제목 + 아래 놋쇠 실선(Anno류 장부 머리). 높이는 기존 띠와 같다(위 46px).
        /// </summary>
        static RectTransform EstateHeader(Transform parent, string title, string glyph, string iconId)
        {
            var band = Rect("Header", parent);
            band.anchorMin = new Vector2(0, 1);
            band.anchorMax = new Vector2(1, 1);
            band.pivot = new Vector2(0.5f, 1);
            band.offsetMin = new Vector2(14, -48);
            band.offsetMax = new Vector2(-14, -10);
            var icon = Icon(band, glyph, UiTheme.Navy, 28, iconId);
            icon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(28, 28));
            var t = Text(band, "Title", 20, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(38, 1), new Vector2(220, 32));
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.text = title;
            var rule = Image(band, "Rule", UiTheme.Rule, Color.white, false).rectTransform;
            rule.anchorMin = new Vector2(0, 0);
            rule.anchorMax = new Vector2(1, 0);
            rule.pivot = new Vector2(0.5f, 0.5f);
            rule.offsetMin = new Vector2(0, -2);
            rule.offsetMax = new Vector2(0, 2);
            return band;
        }

        public static Text Text(Transform parent, string name, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var r = Rect(name, parent);
            var t = r.gameObject.AddComponent<Text>();
            t.font = UiTheme.Estate && style == FontStyle.Bold && size >= 18 ? UiTheme.TitleFont : UiTheme.Font; // 장원 양식: 큰 굵은 글자는 명조
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            t.supportRichText = true;
            return t;
        }

        /// <summary>
        /// 색 원 아이콘. 안에는 아이콘 그림(<see cref="UiIcons"/>: 에셋 → 도형)을, 없으면 한 글자를 넣는다 (09 9.8 W6 그림 아이콘).
        /// </summary>
        public static Image Icon(Transform parent, string glyph, Color color, float size, string iconId = null)
        {
            var img = Image(parent, "Icon " + (iconId ?? glyph), UiTheme.Circle, UiTheme.IconTint(color), false);
            img.rectTransform.sizeDelta = new Vector2(size, size);
            if (UiTheme.Estate) Image(img.transform, "Ring", UiTheme.Ring, Color.white, false).rectTransform.Fill(); // 놋쇠 고리
            else Image(img.transform, "Ring", UiTheme.Circle, new Color(1f, 1f, 1f, 0.25f), false).rectTransform.Fill(2, 2, 2, 2);
            var t = Text(img.transform, "Glyph", Mathf.RoundToInt(size * (UiTheme.Estate ? 0.42f : 0.52f)), UiTheme.Estate ? UiTheme.GoldLight : Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill();
            var pic = Image(img.transform, "Picture", null, UiTheme.Estate ? UiTheme.GoldLight : Color.white, false);
            float pad = size * (UiTheme.Estate ? 0.24f : 0.16f);
            pic.rectTransform.Fill(pad, pad, pad, pad);
            pic.preserveAspect = true;
            SetIcon(img, iconId, glyph);
            return img;
        }

        /// <summary>아이콘 내용을 바꾼다: 그림이 있으면 그림, 없으면 글자.</summary>
        public static void SetIcon(Image icon, string iconId, string glyph)
        {
            var sprite = UiIcons.Get(iconId);
            var pic = icon.transform.Find("Picture")?.GetComponent<Image>();
            var text = icon.transform.Find("Glyph")?.GetComponent<Text>();
            if (pic != null)
            {
                pic.sprite = sprite;
                pic.enabled = sprite != null;
            }
            if (text != null) text.text = sprite != null ? "" : glyph;
        }

        /// <summary>붉은 원 배지 (숫자 또는 !). 비우면 숨긴다.</summary>
        public static Text Badge(Transform parent, Vector2 pos)
        {
            var img = Image(parent, "Badge", UiTheme.Circle, UiTheme.Alert, false);
            img.rectTransform.Place(new Vector2(1f, 1f), pos, new Vector2(24, 24));
            var t = Text(img.transform, "Count", 15, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill();
            return t;
        }

        public static void SetBadge(Text badge, string text)
        {
            badge.text = text;
            badge.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        /// <summary>판 모양 버튼. 글자 Text를 돌려준다.</summary>
        public static Button Button(Transform parent, string name, Action onClick, out Text label, int fontSize = 18)
        {
            var img = Image(parent, name, UiTheme.ButtonFace, UiTheme.ParchmentDark);
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = UiTheme.GoldLight;
            colors.pressedColor = UiTheme.Gold;
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.8f, 0.78f, 0.74f, 0.7f);
            b.colors = colors;
            b.targetGraphic = img;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            label = Text(img.transform, "Label", fontSize, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.Fill(6, 2, 6, 2);
            return b;
        }

        /// <summary>막대(배경 + 채움). fill의 fillAmount 대신 너비 비율로 채운다.</summary>
        public static RectTransform Bar(Transform parent, string name, out RectTransform fill, out Image fillImage)
        {
            var bg = Image(parent, name, UiTheme.Bar, new Color(0.36f, 0.27f, 0.18f, 0.25f));
            var f = Image(bg.transform, "Fill", UiTheme.Bar, UiTheme.Good);
            fill = f.rectTransform;
            fill.anchorMin = new Vector2(0, 0);
            fill.anchorMax = new Vector2(1, 1);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            fillImage = f;
            return bg.rectTransform;
        }

        public static void SetBar(RectTransform fill, float ratio)
        {
            ratio = Mathf.Clamp01(ratio);
            fill.anchorMax = new Vector2(ratio, 1f);
        }

        /// <summary>알약 칩(특성 등). 글자 길이에 맞춰 너비를 정한다.</summary>
        public static RectTransform Chip(Transform parent, string text, Color fill, Color textColor, Color? outline, int fontSize = 15)
        {
            var bg = Image(parent, "Chip " + text, UiTheme.Pill, fill);
            if (outline.HasValue) // 테두리: 바깥은 테두리 색, 안쪽 2px 들여 채움 색
            {
                bg.color = outline.Value;
                var inner = Image(bg.transform, "Inner", UiTheme.Pill, fill);
                inner.rectTransform.Fill(2, 2, 2, 2);
            }
            var t = Text(bg.transform, "Text", fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill(8, 0, 8, 0);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.text = text;
            bg.rectTransform.sizeDelta = new Vector2(t.preferredWidth + 18f, fontSize + 12f);
            return bg.rectTransform;
        }

        /// <summary>가로 줄 배치(자식 크기 그대로).</summary>
        public static HorizontalLayoutGroup Row(RectTransform r, float spacing)
        {
            var h = r.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            return h;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var c = t.GetChild(i).gameObject;
                c.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(c);
                else UnityEngine.Object.DestroyImmediate(c); // 에디터 스냅샷 도구
            }
        }
    }
}
