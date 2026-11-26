using System.Collections.Generic;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>
    /// 전투 프로토타입 공통 화면 덧칠: 머리 위 체력 막대·이름, 떠오르는 피해 숫자. 주어진 카메라로 투영한다.
    /// 막대는 키로 재사용한다(BeginFrame → Bar… → EndFrame).
    /// </summary>
    public sealed class BattleOverlay : MonoBehaviour
    {
        sealed class BarView
        {
            public RectTransform Box, Fill;
            public Image FillImage;
            public Text Label;
            public bool Used;
        }

        sealed class PopupView
        {
            public RectTransform Rect;
            public Text Text;
            public Vector3 World;
            public float Born;
        }

        const float BarWidth = 56f, BarHeight = 7f, PopupSeconds = 0.9f, PopupRise = 46f;

        Canvas _canvas;
        RectTransform _root, _bars, _popupsRoot;
        readonly Dictionary<string, BarView> _barViews = new Dictionary<string, BarView>();
        readonly List<PopupView> _popups = new List<PopupView>();

        public Camera Camera;
        public RectTransform Root => _root;

        public bool Visible
        {
            get => _canvas != null && _canvas.enabled;
            set { if (_canvas != null) _canvas.enabled = value; }
        }

        public void Build(int sortingOrder)
        {
            var go = new GameObject("Overlay Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)go.transform;
            _bars = UiKit.Rect("Bars", _root);
            _bars.Fill();
            _popupsRoot = UiKit.Rect("Popups", _root);
            _popupsRoot.Fill();
        }

        public void BeginFrame()
        {
            foreach (var b in _barViews.Values) b.Used = false;
        }

        /// <summary>월드 점 위에 막대 하나. 카메라 뒤면 숨긴다. label이 null이면 이름 없이.</summary>
        public void Bar(string key, Vector3 world, float ratio, Color color, string label)
        {
            if (Camera == null) return;
            if (!_barViews.TryGetValue(key, out var v))
            {
                v = new BarView();
                v.Box = UiKit.Bar(_bars, "Bar " + key, out v.Fill, out v.FillImage);
                v.Box.sizeDelta = new Vector2(BarWidth, BarHeight);
                v.Box.anchorMin = v.Box.anchorMax = new Vector2(0.5f, 0.5f);
                v.Label = UiKit.Text(v.Box, "Name", 15, Color.white, TextAnchor.LowerCenter, FontStyle.Bold);
                v.Label.horizontalOverflow = HorizontalWrapMode.Overflow;
                v.Label.rectTransform.anchorMin = new Vector2(0.5f, 1f);
                v.Label.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                v.Label.rectTransform.sizeDelta = new Vector2(160f, 20f);
                v.Label.rectTransform.anchoredPosition = new Vector2(0f, 12f);
                var shadow = v.Label.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
                _barViews[key] = v;
            }
            v.Used = true;
            var screen = Camera.WorldToScreenPoint(world);
            bool inside = ToLocal(screen, out var local);
            bool show = screen.z > 0f && inside;
            v.Box.gameObject.SetActive(show);
            if (!show) return;
            v.Box.anchoredPosition = local;
            UiKit.SetBar(v.Fill, ratio);
            v.FillImage.color = color;
            v.Label.text = label ?? "";
        }

        public void EndFrame()
        {
            foreach (var b in _barViews.Values) if (!b.Used && b.Box.gameObject.activeSelf) b.Box.gameObject.SetActive(false);
        }

        /// <summary>월드 점에서 떠오르는 글자 (피해 숫자).</summary>
        public void Popup(Vector3 world, string text, Color color, int size = 24)
        {
            var t = UiKit.Text(_popupsRoot, "Popup", size, color, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            t.rectTransform.sizeDelta = new Vector2(120f, 30f);
            t.text = text;
            var outline = t.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            _popups.Add(new PopupView { Rect = t.rectTransform, Text = t, World = world, Born = Time.unscaledTime });
            Place(_popups[_popups.Count - 1]);
        }

        void LateUpdate()
        {
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var p = _popups[i];
                if (Time.unscaledTime - p.Born >= PopupSeconds || p.Rect == null)
                {
                    if (p.Rect != null) Destroy(p.Rect.gameObject);
                    _popups.RemoveAt(i);
                    continue;
                }
                Place(p);
            }
        }

        void Place(PopupView p)
        {
            float k = Mathf.Clamp01((Time.unscaledTime - p.Born) / PopupSeconds);
            if (Camera == null) return;
            var screen = Camera.WorldToScreenPoint(p.World);
            bool inside = ToLocal(screen, out var local);
            bool show = screen.z > 0f && inside;
            p.Rect.gameObject.SetActive(show);
            if (!show) return;
            p.Rect.anchoredPosition = local + new Vector2(0f, PopupRise * k);
            var c = p.Text.color;
            c.a = 1f - k * k;
            p.Text.color = c;
        }

        bool ToLocal(Vector3 screen, out Vector2 local) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, new Vector2(screen.x, screen.y), null, out local);

        public void Clear()
        {
            foreach (var b in _barViews.Values) if (b.Box != null) Destroy(b.Box.gameObject);
            _barViews.Clear();
            foreach (var p in _popups) if (p.Rect != null) Destroy(p.Rect.gameObject);
            _popups.Clear();
        }
    }
}
