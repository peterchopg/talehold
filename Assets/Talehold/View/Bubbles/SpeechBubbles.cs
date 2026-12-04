using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.View.Characters;
using Talehold.View.Map;
using Talehold.View.Ui;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.View.Bubbles
{
    /// <summary>
    /// 말풍선 (05 5.9). 상호작용 사실(틱 11단계 발행)을 받아 화자 머리 위에 띄운다. Sim 상태는 읽기만 한다.
    /// W6 말풍선 정리: 양피지 판 + 테두리 + 꼬리, 왼쪽 색 원 아이콘, "화자 → 상대" 이름 줄, 줄 바꾼 대사. 멀리서는 아이콘만.
    /// </summary>
    public sealed class SpeechBubbles : MonoBehaviour
    {
        sealed class Slot
        {
            public Transform Root;
            public SpriteRenderer Edge, Back, Tail, Circle, Picture;
            public TextMesh Glyph, Title, Text;
        }

        static readonly Vector3 HeadOffset = new Vector3(0f, 1.3f, 0f); // 2등신 머리 위 (09 9.8 W6)
        static readonly Color FillColor = new Color(0.98f, 0.95f, 0.87f, 0.97f);
        static readonly Color EdgeColor = new Color(0.36f, 0.26f, 0.17f, 1f);
        static readonly Color Ink = new Color(0.23f, 0.17f, 0.12f);
        static readonly Color TitleInk = new Color(0.45f, 0.32f, 0.18f);
        const float TextSize = 0.13f;
        const float TitleSize = 0.1f;
        const float IconDiameter = 0.5f;
        const float PadX = 0.13f, PadY = 0.09f, IconGap = 0.1f, LineGap = 0.03f, EdgeWidth = 0.035f;
        const float TailWidth = 0.3f, TailHeight = 0.22f;
        const float StackGap = 0.05f;
        const float SpeakerHalfWidth = 0.3f, SpeakerHeight = 1.2f; // 화자 몸을 덮는 이름표도 흐리게

        readonly List<Slot> _slots = new List<Slot>();
        GameData _data;
        World _world;
        CharacterMarkers _markers;
        WhiteboxMapView _map;
        Camera _camera;
        BubbleBoard _board;
        System.Func<CharacterId, bool> _canShow;
        Color _fail;
        static Sprite _tail;

        public BubbleBoard Board => _board;

        /// <summary>지금 보이는 HUD 패널의 월드 영역 (W6 말풍선 펼치기와 HUD 피하기). 없으면 HUD를 피하지 않는다.</summary>
        public System.Func<IReadOnlyList<Rect>> Blockers;

        public void Build(World world, GameData data, CharacterMarkers markers, Camera camera, WhiteboxMapView map = null)
        {
            _world = world;
            _data = data;
            _markers = markers;
            _camera = camera;
            _map = map;
            var b = data.Balance.Bubbles;
            _board = new BubbleBoard(b.MaxVisible, Front.GameSettings.Current.bubbleSeconds); // 말풍선 표시 시간 (07 7.14)
            _canShow = id =>
            {
                var c = _world.Characters.Get(id);
                return c != null && c.Activity != Talehold.Sim.Characters.Activity.Sleeping;
            };
            _fail = UiTheme.Hex(b.FailColor);

            for (int i = 0; i < b.MaxVisible; i++)
            {
                var root = new GameObject("Bubble " + i).transform;
                root.SetParent(transform, false);
                var s = new Slot { Root = root };
                s.Edge = Renderer(root, "Edge", UiTheme.WorldPlate, EdgeColor, SortingOrders.Bubbles, true);
                s.Back = Renderer(root, "Back", UiTheme.WorldPlate, FillColor, SortingOrders.Bubbles + 1, true);
                s.Tail = Renderer(root, "Tail", TailSprite, Color.white, SortingOrders.Bubbles - 1, false); // 모든 말풍선 뒤: 쌓인 말풍선의 긴 꼬리가 아래 말풍선을 가로지르지 않게
                s.Circle = Renderer(root, "Icon", UiTheme.Circle, Color.gray, SortingOrders.Bubbles + 3, false);
                s.Picture = Renderer(root, "Picture", null, Color.white, SortingOrders.Bubbles + 4, false);
                s.Glyph = WhiteboxSprites.Label(root, "", Vector3.zero, Color.white, SortingOrders.Bubbles + 4, TextSize);
                s.Glyph.anchor = TextAnchor.MiddleCenter;
                s.Glyph.fontStyle = FontStyle.Bold;
                s.Title = WhiteboxSprites.Label(root, "", Vector3.zero, TitleInk, SortingOrders.Bubbles + 4, TitleSize);
                s.Title.anchor = TextAnchor.UpperLeft;
                s.Title.alignment = TextAlignment.Left;
                s.Title.fontStyle = FontStyle.Bold;
                s.Text = WhiteboxSprites.Label(root, "", Vector3.zero, Ink, SortingOrders.Bubbles + 4, TextSize);
                s.Text.anchor = TextAnchor.UpperLeft;
                s.Text.alignment = TextAlignment.Left;
                root.gameObject.SetActive(false);
                _slots.Add(s);
            }

            world.Events.Subscribe(OnBatch);
        }

        static SpriteRenderer Renderer(Transform root, string name, Sprite sprite, Color color, int order, bool sliced)
        {
            var r = new GameObject(name).AddComponent<SpriteRenderer>();
            r.transform.SetParent(root, false);
            r.sprite = sprite;
            if (sliced) r.drawMode = SpriteDrawMode.Sliced;
            r.color = color;
            r.sortingOrder = order;
            return r;
        }

        /// <summary>아래로 뾰족한 꼬리. 윗변은 판과 이어지도록 캔버스 밖으로 내보내 테두리를 그리지 않는다.</summary>
        static Sprite TailSprite
        {
            get
            {
                if (_tail != null) return _tail;
                const int w = 24, h = 20;
                var c = new PlaceholderArt.Canvas(w, h);
                c.Shape((x, y) =>
                {
                    // 꼭짓점 (12,1), 윗변 y=24(캔버스 밖)의 이등변 삼각형
                    float half = Mathf.Lerp(0f, 10f, Mathf.Clamp01((y - 1f) / 23f));
                    float side = Mathf.Abs(x - 12f) - half;
                    return Mathf.Max(side * 0.9f, 1f - y);
                }, FillColor);
                _tail = c.ToSprite(h, w / TailWidth);
                return _tail;
            }
        }

        void OnBatch(IReadOnlyList<SimEvent> batch)
        {
            var bb = _data.Balance.Bubbles;
            var emotes = _data.Balance.PlaceholderArt?.InteractionEmotes;
            foreach (var f in batch.OfType<FactRecorded>())
            {
                var e = f.Entry;
                if (e.Type != LogType.Interaction)
                {
                    // 마음의 변화도 머리 위에 (bubbles.facts: 태업·화풀이·동기 생김/풀림·추모)
                    var fb = BubbleLayout.FactBubble(_data, e);
                    if (fb == null) continue;
                    var (rule, text) = fb.Value;
                    int si = BubbleLayout.SpeakerIndex(rule, e); // 말하는 배역 (17.13)
                    string who = _world.Characters.Get(e.Actors[si])?.Name ?? "";
                    string other = e.Actors.Count > 1 ? _world.Characters.Get(e.Actors[si == 0 ? 1 : 0])?.Name : null;
                    _board.Add(new Bubble
                    {
                        FactId = e.Id.Value,
                        Speaker = e.Actors[si],
                        Spoken = true,
                        Icon = "",
                        IconId = rule.Icon,
                        Tint = ColorUtility.TryParseHtmlString("#" + rule.Tint, out var c) ? c : Color.gray,
                        Title = other == null ? who : who + " → " + other,
                        Text = text,
                        Importance = e.Importance,
                        ShownAt = Time.unscaledTime,
                    });
                    continue;
                }
                if (e.Actors.Count == 0) continue;
                var kind = _data.Interaction(e.SubType);
                Color tint = Color.gray;
                if (emotes != null && emotes.TryGetValue(e.SubType, out var spec))
                {
                    var icon = PlaceholderArt.Icon(spec);
                    if (icon.HasValue) tint = icon.Value.color;
                }
                bool failed = BubbleLayout.IsFailure(e.TextKey);
                if (failed) tint = _fail;
                int speakerIndex = failed && kind?.TargetSpeaksOnFailure == true && e.Actors.Count > 1 ? 1 : 0;
                var speakerId = e.Actors[speakerIndex];
                string speaker = _world.Characters.Get(speakerId)?.Name ?? "";
                string target = e.Actors.Count > 1 ? _world.Characters.Get(e.Actors[1 - speakerIndex])?.Name : null;
                _board.Add(new Bubble
                {
                    FactId = e.Id.Value,
                    Speaker = speakerId,
                    Spoken = !string.IsNullOrEmpty(e.LineId),
                    Icon = kind?.Name ?? e.SubType,
                    IconId = bb.Icons.TryGetValue(e.SubType, out var iconId) ? iconId : null,
                    Tint = tint,
                    Title = target == null ? speaker : speaker + " → " + target,
                    Text = _data.LineText(e.LineId, e.LineTopicTextKey),
                    Importance = e.Importance,
                    ShownAt = Time.unscaledTime,
                });
            }
        }

        /// <summary>마커 위치를 따라 그린다. 마커 Refresh 뒤에 부른다.</summary>
        public void Refresh()
        {
            if (_board == null) return;
            Vector2 center = _camera != null ? (Vector2)_camera.transform.position : Vector2.zero;
            var active = _board.Update(Time.unscaledTime, id =>
            {
                var p = _markers.PositionOf(id);
                return p.HasValue ? Vector2.Distance(center, p.Value) : float.MaxValue;
            }, _canShow);

            var order = new List<(Slot slot, Bubble bubble, Vector3 at)>();
            for (int i = 0; i < _slots.Count; i++)
            {
                var b = i < active.Count ? active[i] : null;
                var at = b == null ? null : _markers.PositionOf(b.Speaker);
                _slots[i].Root.gameObject.SetActive(at.HasValue);
                if (at.HasValue) order.Add((_slots[i], b, at.Value));
            }

            var bb = _data.Balance.Bubbles;
            float s = LabelScale.Value; // 확대해도 글자가 거의 같은 크기
            bool iconOnly = s >= bb.IconOnlyScale;
            var placed = new List<Rect>();
            var cover = new List<Rect>();
            var hud = Blockers?.Invoke() ?? (IReadOnlyList<Rect>)System.Array.Empty<Rect>();
            Rect view = View(bb.EdgeMargin * s);

            // 화면 아래(앞)쪽 화자부터 놓고, 이미 놓인 말풍선과 겹치면 위로 쌓는다.
            foreach (var (slot, b, at) in order.OrderBy(o => o.at.y).ThenBy(o => o.bubble.FactId))
            {
                Vector2 size = Measure(slot, b, iconOnly, s, out var content);
                Vector2 tip = at + HeadOffset;
                var rect = new Rect(tip.x - size.x / 2f, tip.y + TailHeight * s, size.x, size.y);
                rect = BubbleLayout.Place(rect, placed, hud, view, StackGap * s, bb.SpreadMax * s, bb.StackWeight);
                placed.Add(rect);
                cover.Add(rect);
                cover.Add(new Rect(tip.x - SpeakerHalfWidth, tip.y - SpeakerHeight, SpeakerHalfWidth * 2f, rect.yMin - tip.y + SpeakerHeight)); // 꼬리와 화자
                Arrange(slot, rect, tip, content, iconOnly, s);
            }

            _map?.FadePlates(r => BubbleLayout.Covered(r, cover), bb.CoveredLabelAlpha);
        }

        /// <summary>카메라가 보는 월드 영역에서 margin만큼 안쪽. 카메라가 없으면 제한하지 않는다.</summary>
        Rect View(float margin)
        {
            if (_camera == null || !_camera.orthographic) return new Rect(-1e6f, -1e6f, 2e6f, 2e6f);
            float hh = _camera.orthographicSize, hw = hh * _camera.aspect;
            Vector2 c = _camera.transform.position;
            return new Rect(c.x - hw + margin, c.y - hh + margin, 2f * (hw - margin), 2f * (hh - margin));
        }

        /// <summary>글자·아이콘을 채우고 판 크기(월드)를 돌려준다. content = (이름·대사 묶음 너비, 높이, 이름 높이).</summary>
        Vector2 Measure(Slot slot, Bubble b, bool iconOnly, float s, out Vector3 content)
        {
            var bb = _data.Balance.Bubbles;
            var picture = UiIcons.Get(b.IconId);
            slot.Circle.color = b.Tint;
            slot.Picture.sprite = picture;
            slot.Picture.enabled = picture != null;
            slot.Glyph.text = picture == null && !string.IsNullOrEmpty(b.Icon) ? b.Icon.Substring(0, 1) : "";

            slot.Title.gameObject.SetActive(!iconOnly);
            slot.Text.gameObject.SetActive(!iconOnly && b.Text != null);
            content = Vector3.zero;
            float d = IconDiameter * s;
            if (iconOnly) return new Vector2(d + PadY * 2f * s, d + PadY * 2f * s);

            slot.Title.text = b.Title ?? "";
            slot.Text.text = string.Join("\n", BubbleLayout.Wrap(b.Text, bb.LineChars, bb.MaxLines));
            slot.Title.transform.localScale = slot.Text.transform.localScale = Vector3.one * s;
            var titleSize = slot.Title.GetComponent<MeshRenderer>().bounds.size;
            var textSize = b.Text != null ? slot.Text.GetComponent<MeshRenderer>().bounds.size : Vector3.zero;
            float w = Mathf.Max(titleSize.x, textSize.x);
            float h = titleSize.y + (b.Text != null ? LineGap * s + textSize.y : 0f);
            content = new Vector3(w, h, titleSize.y);
            return new Vector2(PadX * s + d + IconGap * s + w + PadX * s, Mathf.Max(d, h) + PadY * 2f * s);
        }

        void Arrange(Slot slot, Rect rect, Vector2 tip, Vector3 content, bool iconOnly, float s)
        {
            slot.Root.position = new Vector3(rect.center.x, rect.center.y, 0f);
            slot.Back.size = rect.size;
            slot.Edge.size = rect.size + Vector2.one * EdgeWidth * 2f * s;

            // 꼬리: 화자 쪽(판 안으로 가둔 x)에서 머리를 향해 비스듬히. 위로 쌓였거나 옆으로 밀렸으면 길게 늘인다.
            float tx = Mathf.Clamp(tip.x, rect.xMin + TailWidth * s, rect.xMax - TailWidth * s);
            var tailBase = new Vector2(tx, rect.yMin + EdgeWidth * s * 0.5f); // 판 뒤에서 시작해 테두리 아래로 나온다
            var toTip = tip - tailBase;
            float length = Mathf.Max(TailHeight * s, toTip.magnitude + EdgeWidth * s * 0.5f);
            slot.Tail.transform.position = tailBase;
            slot.Tail.transform.rotation = Quaternion.Euler(0f, 0f, toTip.sqrMagnitude > 1e-6f ? Mathf.Atan2(toTip.x, -toTip.y) * Mathf.Rad2Deg : 0f);
            slot.Tail.transform.localScale = new Vector3(s, length / TailHeight, 1f);

            float d = IconDiameter * s;
            var iconCenter = iconOnly ? rect.center : new Vector2(rect.xMin + PadX * s + d / 2f, rect.center.y);
            Size(slot.Circle, iconCenter, d);
            if (slot.Picture.enabled) Size(slot.Picture, iconCenter, d * 0.7f);
            slot.Glyph.transform.position = iconCenter;
            slot.Glyph.transform.localScale = Vector3.one * s;
            if (iconOnly) return;

            float x0 = rect.xMin + PadX * s + d + IconGap * s;
            float top = rect.center.y + content.y / 2f;
            slot.Title.transform.position = new Vector3(x0, top, 0f);
            slot.Text.transform.position = new Vector3(x0, top - content.z - LineGap * s, 0f);
        }

        static void Size(SpriteRenderer r, Vector2 center, float diameter)
        {
            r.transform.position = center;
            float w = r.sprite != null ? r.sprite.bounds.size.x : 1f;
            r.transform.localScale = Vector3.one * (diameter / Mathf.Max(0.0001f, w));
        }
    }
}
