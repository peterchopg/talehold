using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.View.Bubbles;
using Talehold.View.Map;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 도트 3D 화면의 말풍선·머리 위 아이콘·감정·이름표 (09 9.17 3단계). 도트 화면과 HUD 사이의 화면 오버레이 캔버스에 그린다.
    /// 말풍선 목록은 2D와 같은 BubbleBoard, 자리는 BubbleLayout.Place를 화면 픽셀로. Sim 상태는 읽기만 한다.
    /// </summary>
    public sealed class WorldOverlay3D : MonoBehaviour
    {
        sealed class Head
        {
            public CharacterId Id;
            public RectTransform Root;
            public Image Circle, Picture;
            public Text Glyph, Name;
            public float EmoteAt = -100f;
            public string EmoteSpec;
        }

        sealed class Slot
        {
            public RectTransform Root, Tail;
            public Image Edge, Back, Circle, Picture;
            public Text Glyph, Title, Text;
        }

        World _world;
        GameData _data;
        World3dBalance _b;
        PixelCamera _cam;
        ResidentSprites3D _residents;
        BubbleBoard _board;
        Canvas _canvas;
        readonly List<Head> _heads = new List<Head>();
        readonly List<Slot> _slots = new List<Slot>();
        Color _fill, _edge, _ink, _titleInk;

        /// <summary>HUD 패널의 화면 영역(픽셀). 말풍선이 피한다.</summary>
        public System.Func<IReadOnlyList<Rect>> Blockers;
        public Canvas Canvas => _canvas;

        public void Build(World world, GameData data, World3dBalance b, PixelCamera cam, ResidentSprites3D residents, BubbleBoard board)
        {
            _world = world;
            _data = data;
            _b = b;
            _cam = cam;
            _residents = residents;
            _board = board;
            _fill = UiTheme.Parchment;
            _edge = UiTheme.Border;
            _ink = UiTheme.Ink;
            _titleInk = UiTheme.InkMuted;

            var go = new GameObject("World Overlay");
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = b.Overlay.SortingOrder;
            var scaler = go.AddComponent<CanvasScaler>(); // HUD와 같은 기준 (07 7.3)
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var o = b.Overlay;
            foreach (var id in residents.Ids)
            {
                var root = UiKit.Rect("Head " + id.Value, _canvas.transform);
                Anchor(root, new Vector2(o.IconSize, o.IconSize));
                var h = new Head { Id = id, Root = root };
                h.Circle = UiKit.Image(root, "Circle", UiTheme.Circle, Color.white, false);
                h.Circle.rectTransform.Fill();
                h.Picture = UiKit.Image(root, "Picture", null, Color.white, false);
                h.Picture.rectTransform.Fill(o.IconSize * 0.15f, o.IconSize * 0.15f, o.IconSize * 0.15f, o.IconSize * 0.15f);
                h.Glyph = UiKit.Text(root, "Glyph", Mathf.RoundToInt(o.IconSize * 0.55f), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                h.Glyph.rectTransform.Fill();
                h.Name = UiKit.Text(root, "Name", o.NameSize, Color.white, TextAnchor.LowerCenter, FontStyle.Bold);
                h.Name.rectTransform.anchorMin = new Vector2(0.5f, 1f);
                h.Name.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                h.Name.rectTransform.pivot = new Vector2(0.5f, 0f);
                h.Name.rectTransform.sizeDelta = new Vector2(200f, o.NameSize * 1.6f);
                h.Name.rectTransform.anchoredPosition = new Vector2(0f, 2f);
                var shadow = h.Name.gameObject.AddComponent<Outline>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
                _heads.Add(h);
            }

            for (int i = 0; i < data.Balance.Bubbles.MaxVisible; i++)
            {
                var root = UiKit.Rect("Bubble " + i, _canvas.transform);
                Anchor(root, Vector2.one * 10f);
                var s = new Slot { Root = root };
                s.Tail = UiKit.Image(root, "Tail", TailSprite(), _fill, false).rectTransform;
                s.Tail.anchorMin = s.Tail.anchorMax = new Vector2(0f, 0f);
                s.Tail.pivot = new Vector2(0.5f, 1f);
                s.Edge = UiKit.Image(root, "Edge", UiTheme.WorldPlate, _edge, true);
                s.Edge.rectTransform.Fill(-o.Edge, -o.Edge, -o.Edge, -o.Edge);
                s.Back = UiKit.Image(root, "Back", UiTheme.WorldPlate, _fill, true);
                s.Back.rectTransform.Fill();
                s.Circle = UiKit.Image(root, "Icon", UiTheme.Circle, Color.gray, false);
                s.Picture = UiKit.Image(s.Circle.transform, "Picture", null, Color.white, false);
                s.Picture.rectTransform.Fill(o.IconSize * 0.15f, o.IconSize * 0.15f, o.IconSize * 0.15f, o.IconSize * 0.15f);
                s.Glyph = UiKit.Text(s.Circle.transform, "Glyph", Mathf.RoundToInt(o.IconSize * 0.55f), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                s.Glyph.rectTransform.Fill();
                s.Title = UiKit.Text(root, "Title", o.TitleSize, _titleInk, TextAnchor.UpperLeft, FontStyle.Bold);
                s.Text = UiKit.Text(root, "Text", o.FontSize, _ink, TextAnchor.UpperLeft);
                foreach (var t in new[] { s.Title, s.Text }) { t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; }
                root.gameObject.SetActive(false);
                _slots.Add(s);
            }

            world.Events.Subscribe(OnBatch);
        }

        static void Anchor(RectTransform r, Vector2 size)
        {
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = size;
        }

        static Sprite _tail;

        /// <summary>아래로 뾰족한 꼬리 (2D 말풍선과 같은 모양).</summary>
        static Sprite TailSprite()
        {
            if (_tail != null) return _tail;
            const int w = 24, h = 20;
            var c = new PlaceholderArt.Canvas(w, h);
            c.Shape((x, y) =>
            {
                float half = Mathf.Lerp(0f, 10f, Mathf.Clamp01((y - 1f) / 23f));
                return Mathf.Max((Mathf.Abs(x - 12f) - half) * 0.9f, 1f - y);
            }, Color.white);
            _tail = c.ToSprite(h, 100f);
            return _tail;
        }

        /// <summary>상호작용 사실 → 두 사람 머리 위 감정 아이콘 (09 9.8 W6 일상 표현과 같은 표).</summary>
        void OnBatch(IReadOnlyList<SimEvent> batch)
        {
            var emotes = _data.Balance.PlaceholderArt.InteractionEmotes;
            foreach (var f in batch.OfType<FactRecorded>())
            {
                if (f.Entry.Type != LogType.Interaction || !emotes.TryGetValue(f.Entry.SubType, out var spec)) continue;
                foreach (var id in f.Entry.Actors)
                    foreach (var h in _heads)
                        if (h.Id == id) { h.EmoteAt = Time.unscaledTime; h.EmoteSpec = spec; }
            }
        }

        bool OnScreen(Vector2 p) => p.x >= 0f && p.y >= 0f && p.x <= _cam.ScreenWidth && p.y <= _cam.ScreenHeight;

        /// <summary>주민 판 Refresh 뒤에 부른다.</summary>
        public void Refresh(CharacterId? selected)
        {
            if (_canvas == null) return;
            float k = Mathf.Max(0.0001f, _canvas.scaleFactor); // 화면 픽셀 ↔ 캔버스 단위
            float now = Time.unscaledTime;
            var o = _b.Overlay;
            var art = _data.Balance.PlaceholderArt;

            var active = _board.Update(now, id =>
            {
                var at = _residents.PositionOf(id);
                return at.HasValue ? Vector3.Distance(at.Value, _cam.Target) : float.MaxValue;
            });
            var speakers = new HashSet<CharacterId>(active.Select(b => b.Speaker));

            // 머리 위 아이콘·이름표
            foreach (var h in _heads)
            {
                var feet = _residents.PositionOf(h.Id);
                var c = _world.Characters.Get(h.Id);
                Vector2 screen = feet.HasValue ? _cam.ToScreen(feet.Value + Vector3.up * o.HeadHeight) : Vector2.one * -1e6f;
                bool show = feet.HasValue && c != null && OnScreen(screen);
                bool isSelected = selected.HasValue && selected.Value == h.Id;
                var icon = show ? OverlayPlan.HeadIcon(c.Activity, speakers.Contains(h.Id), now, h.EmoteAt, art.EmoteSeconds, h.EmoteSpec, art.ActivityIcons) : null;
                h.Root.gameObject.SetActive(show && (icon.HasValue || isSelected));
                if (!h.Root.gameObject.activeSelf) continue;
                h.Root.anchoredPosition = screen / k + Vector2.up * ((icon?.rise ?? 0f) * o.EmoteRise);
                bool hasIcon = icon.HasValue;
                h.Circle.enabled = hasIcon;
                var parsed = hasIcon ? PlaceholderArt.Icon(icon.Value.spec) : null;
                var picture = hasIcon ? UiIcons.Get(PlaceholderArt.IconId(icon.Value.spec)) : null;
                h.Circle.color = parsed?.color ?? Color.gray;
                h.Picture.sprite = picture;
                h.Picture.enabled = picture != null;
                h.Glyph.text = hasIcon && picture == null ? parsed?.glyph ?? "" : "";
                h.Name.text = isSelected ? c.Name : "";
            }

            // 말풍선: 앞(화면 아래)쪽 화자부터 놓고 겹치면 옆·위로
            var bb = _data.Balance.Bubbles;
            var hud = Blockers?.Invoke() ?? (IReadOnlyList<Rect>)System.Array.Empty<Rect>();
            float m = o.EdgeMargin * k;
            var view = new Rect(m, m, _cam.ScreenWidth - 2f * m, _cam.ScreenHeight - 2f * m);
            float pxPerUnit = Mathf.Max(1, _cam.Scale) / Mathf.Max(0.0001f, _b.UnitsPerTexel);
            var placed = new List<Rect>();
            var order = new List<(Slot slot, Bubble bubble, Vector2 tip)>();
            for (int i = 0; i < _slots.Count; i++)
            {
                var b = i < active.Count ? active[i] : null;
                var feet = b == null ? null : _residents.PositionOf(b.Speaker);
                Vector2 tip = feet.HasValue ? _cam.ToScreen(feet.Value + Vector3.up * o.HeadHeight) : Vector2.zero;
                bool show = feet.HasValue && OnScreen(tip);
                _slots[i].Root.gameObject.SetActive(show);
                if (show) order.Add((_slots[i], b, tip));
            }
            foreach (var (slot, b, tip) in order.OrderBy(x => x.tip.y).ThenBy(x => x.bubble.FactId))
            {
                var size = Measure(slot, b) * k; // 캔버스 단위 → 픽셀
                var rect = new Rect(tip.x - size.x / 2f, tip.y + o.TailHeight * k, size.x, size.y);
                rect = BubbleLayout.Place(rect, placed, hud, view, o.StackGap * k, bb.SpreadMax * pxPerUnit, bb.StackWeight);
                placed.Add(rect);
                Arrange(slot, rect, tip, k);
                slot.Root.SetAsLastSibling();
            }
        }

        /// <summary>글자·아이콘을 채우고 판 크기(캔버스 단위)를 돌려준다.</summary>
        Vector2 Measure(Slot s, Bubble b)
        {
            var o = _b.Overlay;
            var bb = _data.Balance.Bubbles;
            var picture = UiIcons.Get(b.IconId);
            s.Circle.color = b.Tint;
            s.Picture.sprite = picture;
            s.Picture.enabled = picture != null;
            s.Glyph.text = picture == null && !string.IsNullOrEmpty(b.Icon) ? b.Icon.Substring(0, 1) : "";
            s.Title.text = b.Title ?? "";
            s.Text.text = b.Text == null ? "" : string.Join("\n", BubbleLayout.Wrap(b.Text, bb.LineChars, bb.MaxLines));
            s.Text.gameObject.SetActive(b.Text != null);
            float w = Mathf.Max(s.Title.preferredWidth, b.Text != null ? s.Text.preferredWidth : 0f);
            float h = s.Title.preferredHeight + (b.Text != null ? s.Text.preferredHeight : 0f);
            return new Vector2(o.Pad + o.IconSize + o.IconGap + w + o.Pad, Mathf.Max(o.IconSize, h) + o.Pad * 2f);
        }

        /// <summary>판·꼬리·아이콘·글자를 놓는다. rect·tip은 화면 픽셀.</summary>
        void Arrange(Slot s, Rect rect, Vector2 tip, float k)
        {
            var o = _b.Overlay;
            s.Root.anchoredPosition = rect.center / k;
            s.Root.sizeDelta = rect.size / k;
            var size = rect.size / k;

            // 꼬리: 판 아래 변(화자 쪽으로 가둔 x)에서 머리를 향해
            float tx = Mathf.Clamp((tip.x - rect.xMin) / k, o.TailWidth, size.x - o.TailWidth);
            var baseLocal = new Vector2(tx, o.Edge * 0.5f);
            var toTip = tip / k - (rect.min / k + baseLocal);
            s.Tail.anchoredPosition = baseLocal;
            s.Tail.sizeDelta = new Vector2(o.TailWidth, Mathf.Max(o.TailHeight, toTip.magnitude));
            s.Tail.localRotation = Quaternion.Euler(0f, 0f, toTip.sqrMagnitude > 1e-6f ? Mathf.Atan2(toTip.x, -toTip.y) * Mathf.Rad2Deg : 0f);
            s.Tail.SetAsFirstSibling();

            var circle = s.Circle.rectTransform;
            circle.anchorMin = circle.anchorMax = new Vector2(0f, 0.5f);
            circle.pivot = new Vector2(0f, 0.5f);
            circle.sizeDelta = Vector2.one * o.IconSize;
            circle.anchoredPosition = new Vector2(o.Pad, 0f);

            float x0 = o.Pad + o.IconSize + o.IconGap;
            float th = s.Title.preferredHeight;
            float contentH = th + (s.Text.gameObject.activeSelf ? s.Text.preferredHeight : 0f);
            float top = size.y / 2f + contentH / 2f;
            Place(s.Title.rectTransform, new Vector2(x0, top), new Vector2(size.x - x0 - o.Pad, th));
            Place(s.Text.rectTransform, new Vector2(x0, top - th), new Vector2(size.x - x0 - o.Pad, s.Text.preferredHeight));
        }

        static void Place(RectTransform r, Vector2 topLeftFromBottomLeft, Vector2 size)
        {
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = topLeftFromBottomLeft;
            r.sizeDelta = size;
        }
    }
}
