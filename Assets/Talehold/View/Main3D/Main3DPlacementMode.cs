using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 게임 화면 안 배치 편집 모드 (09 9.0.12, 에디터 Play 전용): F2로 켜고 끈다.
    /// 켜면 시간이 멈추고 모든 건물이 열린다. 가구·소품을 골라 칸 단위로 옮긴다.
    /// R과 [ ]는 회전·크기 조절이고, 고정 목록은 개별 편집한다.
    /// </summary>
    public sealed class Main3DPlacementMode : MonoBehaviour
    {
        Main3DMap _map;
        Main3DCamera _cam;
        SimRunner _runner;
        bool _wasPaused;
        PlacementHandle[] _handles = System.Array.Empty<PlacementHandle>();
        PlacementHandle _selected, _hover;
        bool _dragging;
        Vector3 _grab;
        Vector3 _dragStart;
        Vector2Int _dragDelta;
        LineRenderer _box;
        readonly Dictionary<string, float> _heights = new Dictionary<string, float>();
        readonly Dictionary<string, float> _yawAdds = new Dictionary<string, float>();
        string _message = "";
        Rect _panel;

        public bool Active { get; private set; }

        public void Init(Main3DMap map, Main3DCamera cam, SimRunner runner) { _map = map; _cam = cam; _runner = runner; }

        public void Toggle()
        {
            if (!Application.isEditor) return;
            Active = !Active;
            if (Active)
            {
                _wasPaused = _runner.Paused;
                _runner.Paused = true;
                _handles = FindObjectsByType<PlacementHandle>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (var p in _map.InteriorPlaces) _map.SetOpen(p, true);
                _message = "가구나 장식을 클릭해 고르고 끌어 옮기세요.";
            }
            else
            {
                _runner.Paused = _wasPaused;
                foreach (var p in _map.InteriorPlaces) _map.SetOpen(p, false);
                _selected = null; _dragging = false;
                if (_box != null) _box.enabled = false;
            }
        }

        /// <summary>마우스가 편집 창 위에 있나(카메라 끌기를 막는다). 화면 좌표(아래가 0).</summary>
        public bool PointerOverPanel(Vector2 screen) => Active && _panel.Contains(new Vector2(screen.x, Screen.height - screen.y));

        /// <summary>
        /// 편집 입력. 카메라가 왼쪽 끌기를 받으면 안 되면(가구를 잡고 있음) 참.
        /// </summary>
        public bool HandleInput()
        {
            if (!Active) return false;
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (kb != null && _selected != null)
            {
                if (kb.rKey.wasPressedThisFrame) Rotate(_selected, 90f);
                if (kb.leftBracketKey.wasPressedThisFrame) Resize(_selected, -0.1f);
                if (kb.rightBracketKey.wasPressedThisFrame) Resize(_selected, 0.1f);
                if (kb.deleteKey.wasPressedThisFrame && _selected.IsFixed) ToggleRemoved(_selected);
            }
            if (mouse == null) return false;
            var screen = mouse.position.ReadValue();
            if (PointerOverPanel(screen))
            {
                _hover = null;
                if (!mouse.leftButton.isPressed) _dragging = false;
                return true;
            }
            var ray = _cam.Camera.ScreenPointToRay(screen);
            _hover = Pick(ray);
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _selected = _hover;
                _dragging = _selected != null && _selected.Movable && Ground(ray, out _dragStart);
                if (_dragging)
                {
                    _grab = _selected.transform.position - _dragStart;
                    _dragDelta = _selected.TileDelta;
                }
            }
            if (_dragging && mouse.leftButton.isPressed && Ground(ray, out var at))
            {
                if (_selected.IsFixed)
                {
                    var d = at - _dragStart;
                    _selected.MoveFixed(_dragDelta + new Vector2Int(Mathf.RoundToInt(d.x), Mathf.RoundToInt(-d.z)));
                }
                else
                {
                    var d = at + _grab - _selected.originalPosition;
                    _selected.transform.position = _selected.originalPosition + new Vector3(Mathf.Round(d.x), 0f, Mathf.Round(d.z));
                }
            }
            if (mouse.leftButton.wasReleasedThisFrame) _dragging = false;
            DrawBox();
            return _dragging || (mouse.leftButton.isPressed && _selected != null);
        }

        PlacementHandle Pick(Ray ray)
        {
            PlacementHandle best = null;
            float bestD = float.MaxValue;
            foreach (var h in _handles)
            {
                if (h == null || !h.gameObject.activeInHierarchy) continue;
                if (Bounds(h).IntersectRay(ray, out float d) && d < bestD) { bestD = d; best = h; }
            }
            return best;
        }

        static bool Ground(Ray ray, out Vector3 hit)
        {
            hit = default;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0f) return false;
            hit = ray.origin + ray.direction * t;
            return true;
        }

        static Bounds Bounds(PlacementHandle h)
        {
            var rs = h.Renderers;
            if (rs.Length == 0) return new Bounds(h.transform.position, Vector3.one * 0.5f);
            var b = new Bounds(h.transform.position, Vector3.one * 0.5f);
            bool found = false;
            foreach (var r in rs)
            {
                if (r == null) continue;
                if (found) b.Encapsulate(r.bounds);
                else { b = r.bounds; found = true; }
            }
            return b;
        }

        void Rotate(PlacementHandle sel, float step)
        {
            if (sel.IsFixed)
            {
                sel.FixedEdit.Yaw = (int)Mathf.Repeat(sel.FixedEdit.Yaw + step, 360f);
                sel.ApplyFixed();
                return;
            }
            _yawAdds[sel.model] = Mathf.Repeat((_yawAdds.TryGetValue(sel.model, out var y) ? y : 0f) + step, 360f);
            foreach (var h in _handles)
            {
                if (h == null || h.IsFixed || h.model != sel.model) continue;
                var c = Bounds(h).center;
                var moved = h.TileDelta; // 돌려도 옮긴 칸 수는 그대로
                h.transform.RotateAround(new Vector3(c.x, 0f, c.z), Vector3.up, step);
                h.originalPosition = h.transform.position - new Vector3(moved.x, 0f, -moved.y);
            }
        }

        void Resize(PlacementHandle sel, float delta)
        {
            if (sel.IsFixed)
            {
                sel.FixedEdit.Scale = Mathf.Round(Mathf.Clamp(sel.FixedEdit.Scale + delta, 0.1f, 6f) * 10f) / 10f;
                sel.ApplyFixed();
                return;
            }
            float cur = _heights.TryGetValue(sel.type, out var v) ? v : sel.originalHeight;
            float next = Mathf.Clamp(cur + delta, 0.1f, 6f);
            _heights[sel.type] = next;
            foreach (var h in _handles)
                if (h != null && !h.IsFixed && h.type == sel.type && h.originalHeight > 0f)
                    h.transform.localScale = h.originalScale * (next / h.originalHeight);
        }

        void ToggleRemoved(PlacementHandle h)
        {
            _dragging = false;
            h.FixedEdit.Removed = !h.FixedEdit.Removed;
            h.ApplyFixed();
        }

        void DrawBox()
        {
            var h = _selected ?? _hover;
            if (_box == null)
            {
                _box = new GameObject("PlacementBox").AddComponent<LineRenderer>();
                _box.transform.SetParent(transform, false);
                _box.loop = true; _box.positionCount = 4; _box.widthMultiplier = 0.05f; _box.useWorldSpace = true;
                _box.material = new Material(Shader.Find("Sprites/Default"));
            }
            _box.enabled = h != null && h.gameObject.activeInHierarchy;
            if (!_box.enabled) return;
            var b = Bounds(h);
            float y = 0.05f;
            _box.SetPositions(new[] { new Vector3(b.min.x, y, b.min.z), new Vector3(b.max.x, y, b.min.z), new Vector3(b.max.x, y, b.max.z), new Vector3(b.min.x, y, b.max.z) });
            var col = h == _selected ? (h.Movable ? new Color(1f, 0.85f, 0.2f) : new Color(0.6f, 0.8f, 1f)) : new Color(1f, 1f, 1f, 0.6f);
            if (h.IsFixed && !h.TargetAllowed) col = new Color(1f, 0.3f, 0.25f);
            _box.startColor = _box.endColor = col;
        }

        void OnGUI()
        {
            if (!Active) return;
            _panel = new Rect(Screen.width - 380, 60, 360, 350);
            GUILayout.BeginArea(_panel, GUI.skin.box);
            GUILayout.Label("<b>배치 편집 (F2로 끄기)</b>", new GUIStyle(GUI.skin.label) { richText = true });
            GUILayout.Label("클릭: 고르기 · 끌기: 칸 이동 · R: 회전 · [ ]: 크기");
            if (_selected != null)
            {
                var d = _selected.TileDelta;
                GUILayout.Label($"{_selected.type} · {_selected.place}\n칸 ({_selected.tileX},{_selected.tileY}) → ({_selected.tileX + d.x},{_selected.tileY + d.y})");
                float hgt = _heights.TryGetValue(_selected.type, out var hv) ? hv : _selected.originalHeight;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("↺")) Rotate(_selected, -90f);
                if (GUILayout.Button("↻")) Rotate(_selected, 90f);
                if (GUILayout.Button(_selected.IsFixed ? "작게" : "낮게")) Resize(_selected, -0.1f);
                if (GUILayout.Button(_selected.IsFixed ? "크게" : "높게")) Resize(_selected, 0.1f);
                GUILayout.EndHorizontal();
                if (_selected.IsFixed)
                {
                    var edit = _selected.FixedEdit;
                    GUILayout.Label($"개별 배율 {edit.Scale:0.0} · 개별 회전 {edit.Yaw}°");
                    if (GUILayout.Button(edit.Removed ? "다시 표시" : "이 소품 지우기 (Delete)")) ToggleRemoved(_selected);
                    if (_selected.FixedChanged && GUILayout.Button("저장 전 상태로 되돌리기")) _selected.RestoreFixed();
                }
                else
                {
                    GUILayout.Label($"높이 {hgt:0.0} · 방향 보정 +{(_yawAdds.TryGetValue(_selected.model, out var ya) ? ya : 0f)}°");
                    if (_selected.Movable && d != Vector2Int.zero && GUILayout.Button("이 가구 되돌리기")) _selected.transform.position = _selected.originalPosition;
                }
            }
            int moved = 0, fixedCount = 0;
            foreach (var h in _handles)
            {
                if (h == null) continue;
                if (h.FixedChanged) fixedCount++;
                else if (!h.IsFixed && h.Movable && h.TileDelta != Vector2Int.zero) moved++;
            }
            GUILayout.Label($"옮긴 가구 {moved} · 고친 소품 {fixedCount} · 높이 {_heights.Count}종 · 방향 {_yawAdds.Count}종");
            GUI.enabled = moved > 0 || fixedCount > 0 || _heights.Count > 0 || _yawAdds.Count > 0;
            if (GUILayout.Button("데이터에 저장", GUILayout.Height(28)))
            {
                var movedList = new List<PlacementHandle>(moved + fixedCount);
                foreach (var h in _handles)
                    if (h != null && (h.FixedChanged || (!h.IsFixed && h.Movable && h.TileDelta != Vector2Int.zero))) movedList.Add(h);
                movedList.Sort((a, b) => string.CompareOrdinal(a.source, b.source));
                var (ok, msg) = PlacementSaver.Save(movedList, _heights, _yawAdds, _runner.World, _handles);
                _message = msg;
                if (ok) { _heights.Clear(); _yawAdds.Clear(); }
            }
            GUI.enabled = true;
            GUILayout.Label(_message, new GUIStyle(GUI.skin.label) { wordWrap = true });
            GUILayout.EndArea();
        }
    }
}
