using System.Collections;
using System.Linq;
using Talehold.Data;
using Talehold.View.Ui;
using Talehold.View.World3D;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>
    /// 별도 전투 무대(작전판): 요새 실시간 화면과 떨어진 곳에 맵 데이터(성벽·성문·성채·건물·나무·접근로)를 단순한 모형으로 세우고 전용 카메라로만 비춘다.
    /// 부대 지도전(F5)과 실제 웨이브 전황판이 함께 쓴다(둘은 동시에 켜지지 않는다). 화면 전환용 암전·대진 카드도 여기 있다.
    /// </summary>
    public sealed class BattleBoard : MonoBehaviour
    {
        public static readonly Vector3 BoardOrigin = new Vector3(-16000f, 0f, 0f);
        static readonly Color BoardSky = new Color(0.32f, 0.36f, 0.42f);
        const float DistNear = 8f, DistFar = 95f, PitchNear = 34f, PitchFar = 62f;

        BattleFigures _figures;
        Material _matAlly;
        MapDef _builtFor;
        Transform _board;
        Vector2 _pressAt;
        Camera _boardCam;
        Vector3 _camTarget;
        float _zoom = 0.7f, _zoomGoal = 0.7f, _yaw;
        bool _dragging;
        Vector2 _dragLast;
        Canvas _fadeCanvas;
        Image _fadeImage;
        Text _fadeTitle, _fadeSub;

        public float Zoom => _zoom;
        public Camera Camera => _boardCam;
        public bool Dragging => _dragging;
        public Vector2 PressAt => _pressAt;
        /// <summary>작전판 위 물체를 올려 둘 곳(토큰 등).</summary>
        public Transform Root { get; private set; }

        /// <summary>요새 안(성벽 범위)은 이만큼 줄이고, 성벽 밖 벌판은 이만큼 늘려 그린다. 부대 말은 PieceScale로 키운다.</summary>
        public const float InsideScale = 0.45f, OutsideScale = 2.2f, PieceScale = 1.4f, FieldTiles = 15f;
        float _cx = 32f, _cy = 32f, _hx = 1e6f, _hy = 1e6f;

        /// <summary>맵 좌표(타일) → 작전판 월드 좌표. 축마다 따로: 성벽 범위 안은 InsideScale, 밖은 OutsideScale.</summary>
        public Vector3 W(float x, float z, float y = 0f) => BoardOrigin + World3dPlan.ToWorld(Squash(x, _cx, _hx), Squash(z, _cy, _hy), y);

        static float Squash(float v, float c, float h)
        {
            float d = v - c, a = Mathf.Abs(d);
            float m = a <= h ? a * InsideScale : h * InsideScale + (a - h) * OutsideScale;
            return c + Mathf.Sign(d) * m;
        }

        /// <summary>요새 안 길이를 작전판 길이로.</summary>
        static float In(float tiles) => tiles * InsideScale;

        public void Build(BattleFigures figures, int rendererIndex, Material allyCloth)
        {
            _figures = figures;
            _matAlly = allyCloth;
            Root = new GameObject("Board Pieces").transform;
            Root.SetParent(transform, false);
            Root.gameObject.SetActive(false);
            BuildBoardCamera(rendererIndex);
        }

        void BuildBoardCamera(int rendererIndex)
        {
            var camGo = new GameObject("Campaign Board Camera");
            camGo.transform.SetParent(transform, false);
            _boardCam = camGo.AddComponent<Camera>();
            _boardCam.fieldOfView = 34f;
            _boardCam.nearClipPlane = 0.3f;
            _boardCam.farClipPlane = 400f;
            _boardCam.clearFlags = CameraClearFlags.SolidColor;
            _boardCam.backgroundColor = BoardSky;
            _boardCam.depth = 12f;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            if (rendererIndex >= 0) data.SetRenderer(rendererIndex);
            _boardCam.enabled = false;

            var go = new GameObject("Campaign Fade Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _fadeCanvas = go.AddComponent<Canvas>();
            _fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _fadeCanvas.sortingOrder = 32600; // 시험의 장 화면보다 위
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)go.transform;
            _fadeImage = UiKit.Image(root, "Fade", null, new Color(0.04f, 0.03f, 0.03f, 0f), false);
            _fadeImage.rectTransform.Fill();
            _fadeTitle = UiKit.Text(root, "Title", 64, UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            _fadeTitle.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1800f, 90f));
            _fadeTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            _fadeSub = UiKit.Text(root, "Sub", 28, new Color(0.92f, 0.88f, 0.8f), TextAnchor.MiddleCenter, FontStyle.Bold);
            _fadeSub.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(1800f, 50f));
            _fadeSub.horizontalOverflow = HorizontalWrapMode.Overflow;
            _fadeCanvas.enabled = false;
        }

        /// <summary>맵 데이터로 작전판 지형을 만든다(한 번). 요새는 작게, 둘레 벌판은 넓게(W의 축별 축척).</summary>
        void BuildBoard(MapDef map)
        {
            _builtFor = map;
            if (_board != null) Destroy(_board.gameObject);
            _board = new GameObject("Campaign Board").transform;
            _board.SetParent(transform, false);
            _board.position = Vector3.zero;
            int w = map.Size != null && map.Size.Length > 0 ? map.Size[0] : 64, h = map.Size != null && map.Size.Length > 1 ? map.Size[1] : 64;
            var keepC = BattleFronts.KeepCenter(map);
            var wallTiles = map.Zones.Where(z => z.Kind == ZoneKinds.Wall || z.Kind == ZoneKinds.Gate).SelectMany(z => z.Slots).ToList();
            float minX = 0f, maxX = w - 1, minY = 0f, maxY = h - 1;
            if (wallTiles.Count > 0) { minX = wallTiles.Min(t => t[0]); maxX = wallTiles.Max(t => t[0]); minY = wallTiles.Min(t => t[1]); maxY = wallTiles.Max(t => t[1]); }
            _cx = keepC.X; _cy = keepC.Y;
            _hx = Mathf.Max(Mathf.Abs(maxX - _cx), Mathf.Abs(minX - _cx)) + 0.5f;
            _hy = Mathf.Max(Mathf.Abs(maxY - _cy), Mathf.Abs(minY - _cy)) + 0.5f;

            var grass = _figures.Solid(new Color(0.42f, 0.6f, 0.3f));
            var grassDark = _figures.Solid(new Color(0.34f, 0.5f, 0.25f));
            var grassLight = _figures.Solid(new Color(0.55f, 0.66f, 0.36f));
            var hill = _figures.Solid(new Color(0.4f, 0.55f, 0.3f));
            var plaza = _figures.Solid(new Color(0.7f, 0.66f, 0.56f));
            var road = _figures.Solid(new Color(0.68f, 0.57f, 0.4f));
            var stone = _figures.Solid(new Color(0.6f, 0.6f, 0.58f));
            var gateMat = _figures.Solid(new Color(0.45f, 0.32f, 0.2f));
            var trunk = _figures.Solid(new Color(0.38f, 0.27f, 0.18f));
            var leaf = _figures.Solid(new Color(0.22f, 0.4f, 0.2f));
            var leaf2 = _figures.Solid(new Color(0.3f, 0.47f, 0.22f));
            var rock = _figures.Solid(new Color(0.55f, 0.53f, 0.5f));
            var frame = _figures.Solid(new Color(0.3f, 0.2f, 0.13f));

            // 벌판: 요새 둘레로 넓게
            var center = W(_cx, _cy);
            float reach = Mathf.Max(_hx, _hy) * InsideScale + FieldTiles * OutsideScale; // 성벽 밖 FieldTiles칸까지
            float size = reach * 2f + 20f;
            _figures.Block(_board, "Ground", center + new Vector3(0f, -0.12f, 0f), new Vector3(size, 0.2f, size), grass);
            float half = size * 0.5f;
            foreach (var (dx, dz, sx, sz) in new[] { (0f, half, size + 2f, 2f), (0f, -half, size + 2f, 2f), (half, 0f, 2f, size + 2f), (-half, 0f, 2f, size + 2f) })
                _figures.Block(_board, "Frame", center + new Vector3(dx, 0.3f, dz), new Vector3(sx, 1.2f, sz), frame);
            // 들판 무늬·언덕·바위 (결정적 배치)
            for (int i = 0; i < 40; i++)
            {
                float u = Hash(i * 7 + 11) * 2f - 1f, v = Hash(i * 7 + 12) * 2f - 1f;
                var p = center + new Vector3(u * (reach - 6f), 0f, v * (reach - 6f));
                if (Mathf.Abs(p.x - center.x) < _hx * InsideScale + 6f && Mathf.Abs(p.z - center.z) < _hy * InsideScale + 6f) continue;
                float k = Hash(i * 7 + 13);
                if (k < 0.45f)
                {
                    var patch = _figures.Block(_board, "Patch", p + new Vector3(0f, -0.06f, 0f), new Vector3(6f + k * 14f, 0.06f, 4f + Hash(i * 7 + 14) * 10f), k < 0.22f ? grassDark : grassLight);
                    patch.transform.rotation = Quaternion.Euler(0f, Hash(i * 7 + 15) * 180f, 0f);
                }
                else if (k < 0.75f)
                {
                    var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    var col = mound.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    mound.name = "Hill";
                    mound.transform.SetParent(_board, false);
                    float r = 3f + Hash(i * 7 + 16) * 5f;
                    mound.transform.position = p + new Vector3(0f, -r * 0.18f, 0f);
                    mound.transform.localScale = new Vector3(r * 1.6f, r * 0.5f, r);
                    mound.transform.rotation = Quaternion.Euler(0f, Hash(i * 7 + 17) * 180f, 0f);
                    mound.GetComponent<Renderer>().sharedMaterial = hill;
                }
                else
                {
                    var r = _figures.Block(_board, "Rock", p + new Vector3(0f, 0.3f, 0f), new Vector3(1.2f, 0.7f, 0.9f) * (0.7f + k), rock);
                    r.transform.rotation = Quaternion.Euler(0f, Hash(i * 7 + 18) * 180f, 8f);
                }
            }

            // 성 안 바닥
            if (wallTiles.Count > 0)
            {
                var a0 = W(minX, minY); var a1 = W(maxX, maxY);
                _figures.Block(_board, "Plaza", (a0 + a1) * 0.5f + new Vector3(0f, -0.02f, 0f), new Vector3(Mathf.Abs(a1.x - a0.x) + In(1f), 0.06f, Mathf.Abs(a1.z - a0.z) + In(1f)), plaza);
            }
            // 접근로: 벌판 끝에서 성벽까지(점과 점 사이를 이어 그린다)
            foreach (var kv in map.Approaches.OrderBy(k => k.Key, System.StringComparer.Ordinal))
            {
                var pts = kv.Value.OrderByDescending(p => (p[0] - _cx) * (p[0] - _cx) + (p[1] - _cy) * (p[1] - _cy)).Select(p => new Vector2(p[0], p[1])).ToList();
                if (pts.Count == 0) continue;
                var dir = (pts[0] - new Vector2(_cx, _cy)).normalized;
                var far = pts[0] + dir * FieldTiles;
                Road(far.x, far.y, pts[0].x, pts[0].y, road, 2.2f);
                for (int i = 0; i + 1 < pts.Count; i++) Road(pts[i].x, pts[i].y, pts[i + 1].x, pts[i + 1].y, road, 2.2f);
            }
            // 성벽·성문: 칸마다 낮은 덩어리 하나(장식 없음)
            foreach (var z in map.Zones.Where(z => z.Kind == ZoneKinds.Wall || z.Kind == ZoneKinds.Gate))
            {
                bool gate = z.Kind == ZoneKinds.Gate;
                foreach (var t in z.Slots)
                    _figures.Block(_board, gate ? "Gate" : "Wall", W(t[0], t[1], gate ? 0.35f : 0.45f), new Vector3(In(1.05f), gate ? 0.7f : 0.9f, In(1.05f)), gate ? gateMat : stone);
            }
            // 성채: 덩어리 하나
            var ka = map.Keep?.Area;
            if (ka != null && ka.Count >= 2)
            {
                float kx = (ka[0][0] + ka[1][0]) * 0.5f, ky = (ka[0][1] + ka[1][1]) * 0.5f;
                float sx = Mathf.Abs(ka[1][0] - ka[0][0]) + 1f, sy = Mathf.Abs(ka[1][1] - ka[0][1]) + 1f;
                _figures.Block(_board, "Keep", W(kx, ky, 0.6f), new Vector3(In(sx * 0.8f), 1.2f, In(sy * 0.8f)), stone);
            }
            // 나무: 성 밖 벌판에만 숲 덩어리로 (요새 안에는 아무것도 두지 않는다)
            for (int g = 0; g < 18; g++)
            {
                float u = Hash(g * 5 + 101) * 2f - 1f, v = Hash(g * 5 + 102) * 2f - 1f;
                var c = center + new Vector3(u * (reach - 8f), 0f, v * (reach - 8f));
                if (Mathf.Abs(c.x - center.x) < _hx * InsideScale + 10f && Mathf.Abs(c.z - center.z) < _hy * InsideScale + 10f) continue;
                int n = 4 + (int)(Hash(g * 5 + 103) * 8f);
                for (int i = 0; i < n; i++)
                {
                    var p = c + new Vector3((Hash(g * 97 + i * 3) - 0.5f) * 12f, 0f, (Hash(g * 97 + i * 3 + 1) - 0.5f) * 12f);
                    Tree(p, 1.4f + Hash(g * 97 + i * 3 + 2) * 1.0f, trunk, i % 3 == 0 ? leaf2 : leaf);
                }
            }
            _minBound = center - new Vector3(reach, 0f, reach);
            _maxBound = center + new Vector3(reach, 0f, reach);
            _board.gameObject.SetActive(false);
        }

        Vector3 _minBound = new Vector3(-1e6f, 0f, -1e6f), _maxBound = new Vector3(1e6f, 0f, 1e6f);

        static float Hash(int n)
        {
            unchecked
            {
                uint x = (uint)n * 2654435761u;
                x ^= x >> 15; x *= 2246822519u; x ^= x >> 13;
                return (x & 0xFFFFFF) / (float)0x1000000;
            }
        }

        void Road(float x0, float y0, float x1, float y1, Material mat, float width = 1.6f)
        {
            var a = W(x0, y0, -0.01f);
            var b = W(x1, y1, -0.01f);
            float len = Vector3.Distance(a, b);
            if (len < 0.1f) return;
            var r = _figures.Block(_board, "Road", (a + b) * 0.5f, new Vector3(width, 0.04f, len + width), mat);
            r.transform.rotation = Quaternion.LookRotation((b - a).normalized, Vector3.up);
        }

        void Tree(Vector3 at, float s, Material trunk, Material leaf)
        {
            _figures.Block(_board, "Trunk", at + new Vector3(0f, 0.4f * s, 0f), new Vector3(0.18f * s, 0.8f * s, 0.18f * s), trunk);
            var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var col = crown.GetComponent<Collider>();
            if (col != null) Destroy(col);
            crown.name = "Crown";
            crown.transform.SetParent(_board, false);
            crown.transform.position = at + new Vector3(0f, 1.1f * s, 0f);
            crown.transform.localScale = new Vector3(0.95f, 1.1f, 0.95f) * s;
            crown.GetComponent<Renderer>().sharedMaterial = leaf;
        }

        // ───────────────────────── 무대 켜고 끄기 ─────────────────────────

        /// <summary>작전판을 켜고 요새 카메라를 끈다.</summary>
        public void Enter(MapDef map, Camera mainCamera)
        {
            if (_board == null || _builtFor != map) BuildBoard(map);
            _board.gameObject.SetActive(true);
            Root.gameObject.SetActive(true);
            _boardCam.enabled = true;
            if (mainCamera != null) mainCamera.enabled = false; // 요새 실시간 화면은 그리지 않는다
        }

        public void Leave(Camera mainCamera)
        {
            if (_board != null) _board.gameObject.SetActive(false);
            Root.gameObject.SetActive(false);
            _boardCam.enabled = false;
            if (mainCamera != null) mainCamera.enabled = true;
        }

        public bool Visible { get => _boardCam.enabled; set => _boardCam.enabled = value; }

        public void Focus(Vector3 target, float zoom)
        {
            _camTarget = target;
            _zoom = _zoomGoal = Mathf.Clamp01(zoom);
            ApplyBoardCamera();
        }

        void ApplyBoardCamera()
        {
            float dist = Mathf.Lerp(DistNear, DistFar, _zoom);
            float pitch = Mathf.Lerp(PitchNear, PitchFar, _zoom);
            var rot = Quaternion.Euler(pitch, _yaw, 0f);
            _boardCam.transform.SetPositionAndRotation(_camTarget - rot * Vector3.forward * dist, rot);
        }

        /// <summary>작전판 카메라 조작: 휠 확대 · WASD/방향키·끌기 이동 · Q/E 회전.</summary>
        public void UpdateCamera()
        {
            float dt = Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            float dist = Mathf.Lerp(DistNear, DistFar, _zoom);
            if (kb != null)
            {
                var move = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (move != Vector2.zero) _camTarget += Quaternion.Euler(0f, _yaw, 0f) * new Vector3(move.x, 0f, move.y) * (dist * 0.8f * dt);
                if (kb.qKey.isPressed) _yaw += 70f * dt;
                if (kb.eKey.isPressed) _yaw -= 70f * dt;
            }
            if (mouse != null)
            {
                float s = mouse.scroll.ReadValue().y;
                if (!overUi && Mathf.Abs(s) > 0.01f) _zoomGoal = Mathf.Clamp01(_zoomGoal - Mathf.Sign(s) * 0.07f);
                var pos = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame) { _dragging = false; _dragLast = pos; _pressAt = pos; }
                if (mouse.leftButton.isPressed && !overUi && (pos - _pressAt).sqrMagnitude > 64f) _dragging = true;
                if (_dragging && mouse.leftButton.isPressed)
                {
                    var d = pos - _dragLast;
                    float k = dist * 0.0017f;
                    _camTarget -= Quaternion.Euler(0f, _yaw, 0f) * new Vector3(d.x * k, 0f, d.y * k);
                }
                _dragLast = pos;
            }
            _camTarget.x = Mathf.Clamp(_camTarget.x, _minBound.x, _maxBound.x);
            _camTarget.z = Mathf.Clamp(_camTarget.z, _minBound.z, _maxBound.z);
            _zoom = Mathf.Lerp(_zoom, _zoomGoal, 1f - Mathf.Exp(-10f * dt));
            ApplyBoardCamera();
        }

        // ───────────────────────── 화면 전환 ─────────────────────────

        public IEnumerator FadeTo(float target, float seconds)
        {
            _fadeCanvas.enabled = true;
            float from = _fadeImage.color.a;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float a = Mathf.Lerp(from, target, t / seconds);
                SetFade(a);
                yield return null;
            }
            SetFade(target);
            if (target <= 0f) _fadeCanvas.enabled = false;
        }

        public void SetFade(float a)
        {
            _fadeImage.color = new Color(0.04f, 0.03f, 0.03f, a);
            _fadeTitle.color = new Color(UiTheme.GoldLight.r, UiTheme.GoldLight.g, UiTheme.GoldLight.b, a);
            _fadeSub.color = new Color(0.92f, 0.88f, 0.8f, a);
        }

        /// <summary>암전 화면의 큰 글자·작은 글자.</summary>
        public void Card(string title, string sub)
        {
            _fadeTitle.text = title ?? "";
            _fadeSub.text = sub ?? "";
        }

        /// <summary>암전 → 카드 잠깐 → (가운데에서 할 일) → 밝아짐. 화면 전환 한 번.</summary>
        public IEnumerator Transition(string title, string sub, System.Action middle, float hold = 0.55f)
        {
            Card(title, sub);
            yield return FadeTo(1f, 0.35f);
            if (hold > 0f) yield return new WaitForSecondsRealtime(hold);
            middle?.Invoke();
            yield return FadeTo(0f, 0.45f);
        }
    }
}
