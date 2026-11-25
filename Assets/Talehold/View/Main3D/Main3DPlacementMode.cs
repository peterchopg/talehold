using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 게임 화면 안 배치 편집 모드 (09 9.0.12, 에디터 Play 전용): F2로 켜고 끈다.
    /// 켜면 시간이 멈추고 모든 건물이 열린다. 가구를 클릭해 고르고 끌어 칸 단위로 옮기며,
    /// R = 같은 모델 90° 돌리기, [ ] = 같은 종류 높이 −/+. 저장은 PlacementSaver.
    /// </summary>
    public sealed class Main3DPlacementMode : MonoBehaviour
    {
        Main3DMap _map;
        Main3DCamera _cam;
        SimRunner _runner;
        bool _wasPaused;
        List<PlacementHandle> _handles = new List<PlacementHandle>();
        PlacementHandle _selected, _hover;
        bool _dragging;
        Vector3 _grab;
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
                _handles = FindObjectsByType<PlacementHandle>(FindObjectsInactive.Include, FindObjectsSortMode.None).ToList();
                foreach (var p in _map.InteriorPlaces.ToList()) _map.SetOpen(p, true);
                _message = "가구를 클릭해 고르고 끌어 옮기세요.";
            }
            else
            {
                _runner.Paused = _wasPaused;
                foreach (var p in _map.InteriorPlaces.ToList()) _map.SetOpen(p, false);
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
            }
            if (mouse == null) return false;
            var screen = mouse.position.ReadValue();
            if (PointerOverPanel(screen)) { _hover = null; return true; }
            var ray = _cam.Camera.ScreenPointToRay(screen);
            _hover = Pick(ray);
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _selected = _hover;
                _dragging = _selected != null && _selected.Movable;
                if (_dragging && Ground(ray, out var hit)) _grab = _selected.transform.position - hit;
                if (_selected != null && !_selected.Movable) _message = "자동 꾸밈·맵 가구는 아직 옮길 수 없습니다(높이·방향만).";
            }
            if (_dragging && mouse.leftButton.isPressed && Ground(ray, out var at))
            {
                var target = at + _grab;
                var d = target - _selected.originalPosition;
                _selected.transform.position = _selected.originalPosition + new Vector3(Mathf.Round(d.x), 0f, Mathf.Round(d.z));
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
            var rs = h.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(h.transform.position, Vector3.one * 0.5f);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        void Rotate(PlacementHandle sel, float step)
        {
            _yawAdds[sel.model] = Mathf.Repeat((_yawAdds.TryGetValue(sel.model, out var y) ? y : 0f) + step, 360f);
            foreach (var h in _handles.Where(x => x != null && x.model == sel.model))
            {
                var c = Bounds(h).center;
                var moved = h.TileDelta; // 돌려도 옮긴 칸 수는 그대로
                h.transform.RotateAround(new Vector3(c.x, 0f, c.z), Vector3.up, step);
                h.originalPosition = h.transform.position - new Vector3(moved.x, 0f, -moved.y);
            }
        }

        void Resize(PlacementHandle sel, float delta)
        {
            float cur = _heights.TryGetValue(sel.type, out var v) ? v : sel.originalHeight;
            float next = Mathf.Clamp(cur + delta, 0.1f, 6f);
            _heights[sel.type] = next;
            foreach (var h in _handles.Where(x => x != null && x.type == sel.type && x.originalHeight > 0f))
                h.transform.localScale = h.originalScale * (next / h.originalHeight);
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
            _box.enabled = h != null;
            if (h == null) return;
            var b = Bounds(h);
            float y = 0.05f;
            _box.SetPositions(new[] { new Vector3(b.min.x, y, b.min.z), new Vector3(b.max.x, y, b.min.z), new Vector3(b.max.x, y, b.max.z), new Vector3(b.min.x, y, b.max.z) });
            var col = h == _selected ? (h.Movable ? new Color(1f, 0.85f, 0.2f) : new Color(0.6f, 0.8f, 1f)) : new Color(1f, 1f, 1f, 0.6f);
            _box.startColor = _box.endColor = col;
        }

        void OnGUI()
        {
            if (!Active) return;
            _panel = new Rect(Screen.width - 380, 60, 360, 300);
            GUILayout.BeginArea(_panel, GUI.skin.box);
            GUILayout.Label("<b>배치 편집 (F2로 끄기)</b>", new GUIStyle(GUI.skin.label) { richText = true });
            GUILayout.Label("클릭: 고르기 · 끌기: 칸 단위 이동 · R: 90° 돌리기 · [ ]: 높이");
            if (_selected != null)
            {
                var d = _selected.TileDelta;
                GUILayout.Label($"{_selected.type} · {_selected.place}\n칸 ({_selected.tileX},{_selected.tileY}) → ({_selected.tileX + d.x},{_selected.tileY + d.y})");
                float hgt = _heights.TryGetValue(_selected.type, out var hv) ? hv : _selected.originalHeight;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("↺")) Rotate(_selected, -90f);
                if (GUILayout.Button("↻")) Rotate(_selected, 90f);
                if (GUILayout.Button("낮게")) Resize(_selected, -0.1f);
                if (GUILayout.Button("높게")) Resize(_selected, 0.1f);
                GUILayout.EndHorizontal();
                GUILayout.Label($"높이 {hgt:0.0} · 방향 보정 +{(_yawAdds.TryGetValue(_selected.model, out var ya) ? ya : 0f)}°");
                if (_selected.Movable && d != Vector2Int.zero && GUILayout.Button("이 가구 되돌리기")) _selected.transform.position = _selected.originalPosition;
            }
            int moved = _handles.Count(h => h != null && h.Movable && h.TileDelta != Vector2Int.zero);
            GUILayout.Label($"옮긴 가구 {moved} · 높이 {_heights.Count}종 · 방향 {_yawAdds.Count}종");
            GUI.enabled = moved > 0 || _heights.Count > 0 || _yawAdds.Count > 0;
            if (GUILayout.Button("데이터에 저장", GUILayout.Height(28)))
            {
                var movedList = _handles.Where(h => h != null && h.Movable && h.TileDelta != Vector2Int.zero).ToList();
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
