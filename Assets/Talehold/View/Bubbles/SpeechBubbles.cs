using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.View.Characters;
using Talehold.View.Map;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.View.Bubbles
{
    /// <summary>
    /// 말풍선 (05 5.9). 상호작용 사실(틱 11단계 발행)을 받아 화자 머리 위에 띄운다. Sim 상태는 읽기만 한다.
    /// 화이트박스: 어두운 상자 + "[이름] 대사" 글자.
    /// </summary>
    public sealed class SpeechBubbles : MonoBehaviour
    {
        sealed class Slot
        {
            public Transform Root;
            public TextMesh Text;
            public SpriteRenderer Back;
        }

        static readonly Vector3 HeadOffset = new Vector3(0f, 1.6f, 0f); // 2등신 머리 위 (09 9.8 W6)
        const float CharacterSize = 0.09f;
        const float Padding = 0.08f;
        const float Gap = 0.04f;

        readonly List<Slot> _slots = new List<Slot>();
        GameData _data;
        CharacterMarkers _markers;
        Camera _camera;
        BubbleBoard _board;

        public BubbleBoard Board => _board;

        public void Build(World world, GameData data, CharacterMarkers markers, Camera camera)
        {
            _data = data;
            _markers = markers;
            _camera = camera;
            _board = new BubbleBoard(data.Balance.Bubbles.MaxVisible, data.Balance.Bubbles.Seconds);

            var box = Ui.UiTheme.WorldPlate; // HUD와 같은 양피지 말풍선 (07 7.3 W6 UI 2차)
            for (int i = 0; i < data.Balance.Bubbles.MaxVisible; i++)
            {
                var root = new GameObject("Bubble " + i).transform;
                root.SetParent(transform, false);
                var back = new GameObject("Back").AddComponent<SpriteRenderer>();
                back.transform.SetParent(root, false);
                back.sprite = box;
                back.drawMode = SpriteDrawMode.Sliced;
                back.color = new Color(0.97f, 0.93f, 0.84f, 0.95f);
                back.sortingOrder = SortingOrders.Bubbles;
                var text = WhiteboxSprites.Label(root, "", Vector3.zero, new Color(0.23f, 0.17f, 0.12f), SortingOrders.Bubbles + 1, CharacterSize);
                text.anchor = TextAnchor.MiddleCenter;
                root.gameObject.SetActive(false);
                _slots.Add(new Slot { Root = root, Text = text, Back = back });
            }

            world.Events.Subscribe(OnBatch);
        }

        void OnBatch(IReadOnlyList<SimEvent> batch)
        {
            foreach (var f in batch.OfType<FactRecorded>())
            {
                var e = f.Entry;
                if (e.Type != LogType.Interaction || e.Actors.Count == 0) continue;
                var kind = _data.Interaction(e.SubType);
                _board.Add(new Bubble
                {
                    FactId = e.Id.Value,
                    Speaker = e.Actors[0],
                    Icon = kind?.Name ?? e.SubType,
                    Text = _data.LineText(e.LineId),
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
            });

            // 화면 아래(앞)쪽 화자부터 놓고, 이미 놓인 말풍선과 겹치면 위로 쌓는다(가까이 선 동료끼리 글자가 뭉개지지 않게).
            var order = new List<(Slot slot, Bubble bubble, Vector3 at)>();
            for (int i = 0; i < _slots.Count; i++)
            {
                var b = i < active.Count ? active[i] : null;
                var at = b == null ? null : _markers.PositionOf(b.Speaker);
                _slots[i].Root.gameObject.SetActive(at.HasValue);
                if (at.HasValue) order.Add((_slots[i], b, at.Value));
            }

            var placed = new List<Rect>();
            foreach (var (slot, b, at) in order.OrderBy(o => o.at.y).ThenBy(o => o.bubble.FactId))
            {
                slot.Text.text = b.Text == null ? $"[{b.Icon}]" : $"[{b.Icon}] {b.Text}";
                slot.Root.localScale = Vector3.one * LabelScale.Value; // 확대해도 글자가 거의 같은 크기
                slot.Root.position = at + HeadOffset;
                var size = slot.Text.GetComponent<MeshRenderer>().bounds.size;
                var box = new Vector2(size.x + Padding * 2f, size.y + Padding * 2f);
                slot.Back.size = box / LabelScale.Value; // 판은 말풍선(배율 적용됨)의 자식이라 월드 크기를 배율로 나눈다

                var rect = new Rect((Vector2)slot.Root.position - box / 2f, box);
                for (int guard = 0; guard < placed.Count && placed.Any(r => r.Overlaps(rect)); guard++)
                {
                    float top = placed.Where(r => r.Overlaps(rect)).Max(r => r.yMax);
                    rect.y = top + Gap;
                }
                slot.Root.position = new Vector3(rect.center.x, rect.center.y, slot.Root.position.z);
                placed.Add(rect);
            }
        }
    }
}
