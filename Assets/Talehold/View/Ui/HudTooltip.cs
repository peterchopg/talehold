using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>
    /// HUD 툴팁 한 곳(07 7.3 Main3D 1층): 마우스를 올린 부품의 <see cref="HudTip"/>이 내용을 그 순간 만들고, 이 판이 마우스 옆에 그린다.
    /// </summary>
    public sealed class HudTooltip : MonoBehaviour
    {
        static HudTooltip _current;
        RectTransform _root, _canvasRect;
        Canvas _canvas;
        Text _text;
        HudTip _owner;

        public static HudTooltip Create(RectTransform canvasRoot)
        {
            var bg = UiKit.Image(canvasRoot, "Tooltip", UiTheme.PanelPlain, UiTheme.Estate ? UiTheme.Navy : new Color(0.23f, 0.17f, 0.12f, 0.95f));
            var tip = bg.gameObject.AddComponent<HudTooltip>();
            tip._root = bg.rectTransform;
            tip._root.anchorMin = tip._root.anchorMax = Vector2.zero;
            tip._root.pivot = new Vector2(0, 1);
            tip._canvasRect = canvasRoot;
            tip._canvas = canvasRoot.GetComponent<Canvas>();
            var edge = bg.gameObject.AddComponent<Outline>(); // 놋쇠 테
            edge.effectColor = UiTheme.BorderLight;
            edge.effectDistance = new Vector2(1.5f, -1.5f);
            tip._text = UiKit.Text(bg.transform, "Text", 15, UiTheme.Estate ? UiTheme.BarInk : Color.white, TextAnchor.UpperLeft);
            tip._text.rectTransform.Fill(12, 8, 12, 8);
            tip._text.horizontalOverflow = HorizontalWrapMode.Wrap;
            tip._text.verticalOverflow = VerticalWrapMode.Overflow;
            bg.gameObject.SetActive(false);
            _current = tip;
            return tip;
        }

        internal static void Show(HudTip owner)
        {
            if (_current == null || owner.Text == null) return;
            string text = owner.Text();
            if (string.IsNullOrEmpty(text)) return;
            _current._owner = owner;
            _current._text.text = text;
            float w = Mathf.Min(360f, _current._text.preferredWidth + 26f);
            _current._root.sizeDelta = new Vector2(w, 0);
            _current._root.sizeDelta = new Vector2(w, _current._text.preferredHeight + 18f);
            _current.gameObject.SetActive(true);
            _current.transform.SetAsLastSibling();
            _current.Follow();
        }

        internal static void Hide(HudTip owner)
        {
            if (_current == null || _current._owner != owner) return;
            _current._owner = null;
            _current.gameObject.SetActive(false);
        }

        void Update()
        {
            if (_owner == null || !_owner.isActiveAndEnabled) { _owner = null; gameObject.SetActive(false); return; }
            Follow();
        }

        void Follow()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            var cam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, mouse.position.ReadValue(), cam, out var local);
            var size = _canvasRect.rect.size;
            var p = local + size * 0.5f + new Vector2(18, -22); // 캔버스 왼쪽 아래 기준
            p.x = Mathf.Min(p.x, size.x - _root.sizeDelta.x - 4);
            if (p.y - _root.sizeDelta.y < 4) p.y = _root.sizeDelta.y + 4;
            _root.anchoredPosition = p;
        }
    }

    /// <summary>마우스를 올리면 툴팁을 띄우는 부품. Text는 올린 순간 부른다.</summary>
    public sealed class HudTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler
    {
        public Func<string> Text;

        public static HudTip On(Component target, Func<string> text)
        {
            var g = target.GetComponent<Graphic>();
            if (g == null) { g = target.gameObject.AddComponent<Image>(); g.color = new Color(1, 1, 1, 0); }
            g.raycastTarget = true;
            var tip = target.gameObject.GetComponent<HudTip>() ?? target.gameObject.AddComponent<HudTip>();
            tip.Text = text;
            return tip;
        }

        public void OnPointerEnter(PointerEventData e) => HudTooltip.Show(this);
        public void OnPointerExit(PointerEventData e) => HudTooltip.Hide(this);
        /// <summary>누르면 감춘다: 단추가 연 판(예: 소식 목록) 머리를 가리지 않게 (2026-12-01 플레이 점검).</summary>
        public void OnPointerDown(PointerEventData e) => HudTooltip.Hide(this);
        void OnDisable() => HudTooltip.Hide(this);
    }
}
