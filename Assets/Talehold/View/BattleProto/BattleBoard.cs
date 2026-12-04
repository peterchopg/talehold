using System.Collections;
using System.Collections.Generic;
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
            var plaza = _figures.Solid(new Color(0.7f, 0.66f, 0.56f));
            var stone = _figures.Solid(new Color(0.6f, 0.6f, 0.58f));
            var gateMat = _figures.Solid(new Color(0.45f, 0.32f, 0.2f));
            var frame = _figures.Solid(new Color(0.3f, 0.2f, 0.13f));

            // 벌판: 요새 둘레로 넓게
            var center = W(_cx, _cy);
            float reach = Mathf.Max(_hx, _hy) * InsideScale + FieldTiles * OutsideScale; // 성벽 밖 FieldTiles칸까지
            float size = reach * 2f + 20f;
            _figures.Block(_board, "Ground", center + new Vector3(0f, -0.12f, 0f), new Vector3(size, 0.2f, size), grass);
            float half = size * 0.5f;
            foreach (var (dx, dz, sx, sz) in new[] { (0f, half, size + 2f, 2f), (0f, -half, size + 2f, 2f), (half, 0f, 2f, size + 2f), (-half, 0f, 2f, size + 2f) })
                _figures.Block(_board, "Frame", center + new Vector3(dx, 0.3f, dz), new Vector3(sx, 1.2f, sz), frame);
            // 평지: 납작한 풀빛 무늬 (길·언덕은 없다. 숲·바위·밭은 BuildCountryside)
            for (int i = 0; i < 36; i++)
            {
                float u = Hash(i * 7 + 11) * 2f - 1f, v = Hash(i * 7 + 12) * 2f - 1f;
                var p = center + new Vector3(u * (reach - 6f), 0f, v * (reach - 6f));
                if (Mathf.Abs(p.x - center.x) < _hx * InsideScale + 4f && Mathf.Abs(p.z - center.z) < _hy * InsideScale + 4f) continue;
                float k = Hash(i * 7 + 13);
                var patch = _figures.Block(_board, "Patch", p + new Vector3(0f, -0.06f, 0f), new Vector3(6f + k * 14f, 0.04f, 4f + Hash(i * 7 + 14) * 10f), k < 0.5f ? grassDark : grassLight);
                patch.transform.rotation = Quaternion.Euler(0f, Hash(i * 7 + 15) * 180f, 0f);
            }

            // 성 안 바닥
            if (wallTiles.Count > 0)
            {
                var a0 = W(minX, minY); var a1 = W(maxX, maxY);
                _fortMin = Vector3.Min(a0, a1); _fortMax = Vector3.Max(a0, a1);
                _figures.Block(_board, "Plaza", (a0 + a1) * 0.5f + new Vector3(0f, -0.02f, 0f), new Vector3(Mathf.Abs(a1.x - a0.x) + In(1f), 0.06f, Mathf.Abs(a1.z - a0.z) + In(1f)), plaza);
                BuildWalls(map, minX, maxX, minY, maxY, stone, gateMat);
            }
            BuildTown(map, stone);
            BuildCountryside(center, reach);
            if (wallTiles.Count == 0) { _fortMin = center - Vector3.one; _fortMax = center + Vector3.one; }
            _minBound = center - new Vector3(reach, 0f, reach);
            _maxBound = center + new Vector3(reach, 0f, reach);
            _board.gameObject.SetActive(false);
        }

        // ───────────────────────── 성벽 · 마을 · 들판 ─────────────────────────

        const float WallH = 1.15f, WallT = 0.55f, TowerH = 2.1f, TowerW = 1.2f;

        /// <summary>
        /// 성벽 고리: 벽 칸의 바깥 테두리 직사각형을 한 바퀴 잇고(성문 칸은 비움), 모서리·맵 탑 자리에 탑, 성문 양옆에 문루.
        /// 세계 화면과 같은 wall·tower 모델(토막으로 이음). 모델이 없으면 돌 상자 + 총안.
        /// </summary>
        void BuildWalls(MapDef map, float minX, float maxX, float minY, float maxY, Material stone, Material gateMat)
        {
            var root = new GameObject("Walls").transform;
            root.SetParent(_board, false);
            var gates = map.Zones.Where(z => z.Kind == ZoneKinds.Gate).SelectMany(z => z.Slots).ToList();
            var corners = new[] { (minX, minY), (maxX, minY), (maxX, maxY), (minX, maxY) };
            for (int side = 0; side < 4; side++)
            {
                var (ax, ay) = corners[side];
                var (bx, by) = corners[(side + 1) % 4];
                bool alongX = Mathf.Approximately(ay, by);
                // 이 변 위의 성문 칸들 → 틈
                var gaps = gates.Where(g => alongX ? Mathf.Abs(g[1] - ay) < 0.6f : Mathf.Abs(g[0] - ax) < 0.6f)
                                .Select(g => (float)(alongX ? g[0] : g[1])).OrderBy(v => v).ToList();
                float lo = alongX ? Mathf.Min(ax, bx) : Mathf.Min(ay, by), hi = alongX ? Mathf.Max(ax, bx) : Mathf.Max(ay, by);
                var spans = new List<(float, float)>();
                if (gaps.Count == 0) spans.Add((lo, hi));
                else
                {
                    float g0 = gaps.First() - 0.5f, g1 = gaps.Last() + 0.5f;
                    spans.Add((lo, g0));
                    spans.Add((g1, hi));
                    // 문루: 틈 양옆 탑, 나무 문짝, 위 다리
                    Vector3 P(float v, float y = 0f) => alongX ? W(v, ay, y) : W(ax, v, y);
                    Tower(root, P(g0 - 0.6f), TowerH * 0.9f, stone);
                    Tower(root, P(g1 + 0.6f), TowerH * 0.9f, stone);
                    var gc = (P(g0) + P(g1)) * 0.5f;
                    float gw = (P(g1) - P(g0)).magnitude;
                    var door = _figures.Block(root, "GateDoor", gc + new Vector3(0f, WallH * 0.4f, 0f), alongX ? new Vector3(gw, WallH * 0.8f, WallT * 0.35f) : new Vector3(WallT * 0.35f, WallH * 0.8f, gw), gateMat);
                    _figures.Block(root, "GateBridge", gc + new Vector3(0f, WallH * 0.95f, 0f), alongX ? new Vector3(gw + 0.4f, WallH * 0.3f, WallT * 1.1f) : new Vector3(WallT * 1.1f, WallH * 0.3f, gw + 0.4f), stone);
                }
                foreach (var (s0, s1) in spans)
                {
                    if (s1 - s0 < 0.2f) continue;
                    var from = alongX ? W(s0, ay) : W(ax, s0);
                    var to = alongX ? W(s1, ay) : W(ax, s1);
                    if (_figures.PropRun(root, "wall", from, to, WallH, WallT) == 0) StoneRun(root, from, to, stone);
                }
            }
            foreach (var (cx, cy) in corners) Tower(root, W(cx, cy), TowerH, stone);
            foreach (var t in map.Towers.Where(t => t.Pos != null && t.Pos.Length >= 2))
                Tower(root, W(t.Pos[0], t.Pos[1]), TowerH, stone);
        }

        void Tower(Transform root, Vector3 at, float height, Material stone)
        {
            if (_figures.Prop(root, "tower", at, 0f, height) != null) return;
            _figures.Block(root, "Tower", at + new Vector3(0f, height * 0.5f, 0f), new Vector3(TowerW, height, TowerW), stone);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                _figures.Block(root, "TowerMerlon", at + new Vector3(Mathf.Cos(a) * TowerW * 0.38f, height + 0.15f, Mathf.Sin(a) * TowerW * 0.38f), new Vector3(0.28f, 0.3f, 0.28f), stone);
            }
        }

        /// <summary>wall 모델이 없을 때: 돌 상자 벽 + 바깥쪽 총안.</summary>
        void StoneRun(Transform root, Vector3 from, Vector3 to, Material stone)
        {
            var d = to - from;
            float len = new Vector2(d.x, d.z).magnitude;
            var wall = _figures.Block(root, "Rampart", (from + to) * 0.5f + new Vector3(0f, WallH * 0.5f, 0f), new Vector3(WallT, WallH, len), stone);
            wall.transform.rotation = Quaternion.LookRotation(new Vector3(d.x, 0f, d.z));
            int n = Mathf.Max(1, Mathf.FloorToInt(len / 0.5f));
            for (int i = 0; i < n; i += 2)
            {
                var m = _figures.Block(root, "Merlon", Vector3.Lerp(from, to, (i + 0.5f) / n) + new Vector3(0f, WallH + 0.12f, 0f), new Vector3(WallT * 0.9f, 0.24f, 0.24f), stone);
                m.transform.rotation = wall.transform.rotation;
            }
        }

        /// <summary>성 안: 맵 일터 자리에 세계 화면과 같은 시설 모델을 작게, 밭·훈련장·장터 소품. 모델이 없는 자리는 건너뛴다.</summary>
        void BuildTown(MapDef map, Material stone)
        {
            var root = new GameObject("Town").transform;
            root.SetParent(_board, false);
            var keepC = W(_cx, _cy);
            if (!map.Workplaces.ContainsKey("keep")) Tower(root, keepC, TowerH * 1.35f, stone); // 일터에 성채가 없는 맵: 성채 중심에
            foreach (var kv in map.Workplaces.OrderBy(k => k.Key, System.StringComparer.Ordinal))
            {
                if (kv.Value == null || kv.Value.Count == 0) continue;
                float px = (float)kv.Value.Average(t => t[0]), py = (float)kv.Value.Average(t => t[1]);
                var at = W(px, py);
                float face = Mathf.Atan2(keepC.x - at.x, keepC.z - at.z) * Mathf.Rad2Deg; // 성채를 바라본다
                int seed = kv.Key.Length * 31 + (int)px * 7 + (int)py;
                switch (kv.Key)
                {
                    case "keep":
                        // 성채: 큰 탑 하나 + 깃발 (요새 안에서 가장 높다)
                        Tower(root, at, TowerH * 1.35f, stone);
                        _figures.Prop(root, "piece_banner", at + new Vector3(0.5f, 0f, 0.5f), 0f, 1.2f);
                        break;
                    case "farm":
                        for (int i = 0; i < 4; i++)
                            _figures.Prop(root, i % 2 == 0 ? "plot_sprout" : "plot_tilled", at + new Vector3((i % 2) * 0.9f - 0.45f, 0f, (i / 2) * 0.7f - 0.35f), 0f, 0.12f, false);
                        _figures.Prop(root, "scarecrow", at + new Vector3(1.1f, 0f, 0f), face, 0.7f);
                        break;
                    case "training_ground":
                        _figures.Prop(root, "archery_target", at + new Vector3(-0.4f, 0f, 0f), face, 0.5f);
                        _figures.Prop(root, "dummy", at + new Vector3(0.4f, 0f, 0.2f), face, 0.55f);
                        break;
                    case "market":
                        _figures.Prop(root, "stall_empty", at + new Vector3(-0.5f, 0f, 0f), face, 0.6f);
                        _figures.Prop(root, "produce_cart", at + new Vector3(0.5f, 0f, 0.3f), face + 30f, 0.45f);
                        break;
                    default:
                        if (_figures.HasProp(kv.Key)) _figures.Prop(root, kv.Key, at, face + 180f, 1.25f);
                        break;
                }
                if (Hash(seed) < 0.6f) _figures.Prop(root, Hash(seed + 1) < 0.5f ? "barrel" : "crate", at + new Vector3(0.9f, 0f, -0.6f), Hash(seed + 2) * 360f, 0.25f, false);
            }
        }

        /// <summary>
        /// 성벽 밖 들판: 숲(나무 무리), 바위, 밭(이랑·울타리·건초·허수아비), 작은 연못. 길은 없다.
        /// 적이 오는 여덟 방향(45° 간격) 길목과 성벽 바로 앞은 비워 부대가 가려지지 않게 한다.
        /// </summary>
        void BuildCountryside(Vector3 center, float reach)
        {
            var root = new GameObject("Countryside").transform;
            root.SetParent(_board, false);
            float wx = _hx * InsideScale, wz = _hy * InsideScale;
            var leaf = new[] { _figures.Solid(new Color(0.22f, 0.42f, 0.2f)), _figures.Solid(new Color(0.28f, 0.5f, 0.22f)), _figures.Solid(new Color(0.18f, 0.36f, 0.22f)), _figures.Solid(new Color(0.42f, 0.5f, 0.2f)) };
            var bark = _figures.Solid(new Color(0.36f, 0.25f, 0.16f));
            var rock = new[] { _figures.Solid(new Color(0.55f, 0.55f, 0.53f)), _figures.Solid(new Color(0.46f, 0.46f, 0.45f)) };
            var soil = _figures.Solid(new Color(0.48f, 0.36f, 0.22f));
            var furrow = _figures.Solid(new Color(0.38f, 0.28f, 0.17f));
            var crop = _figures.Solid(new Color(0.62f, 0.66f, 0.28f));
            var hay = _figures.Solid(new Color(0.84f, 0.72f, 0.38f));
            var water = _figures.Solid(new Color(0.3f, 0.5f, 0.66f));
            var shore = _figures.Solid(new Color(0.6f, 0.58f, 0.44f));
            var flower = new[] { _figures.Solid(new Color(0.95f, 0.9f, 0.5f)), _figures.Solid(new Color(0.92f, 0.62f, 0.7f)), _figures.Solid(new Color(0.9f, 0.92f, 0.95f)) };

            bool Free(Vector3 p, float margin)
            {
                float dx = p.x - center.x, dz = p.z - center.z;
                if (Mathf.Abs(dx) < wx + 2.5f + margin && Mathf.Abs(dz) < wz + 2.5f + margin) return false; // 성벽 앞
                if (Mathf.Abs(dx) > reach - 1.5f - margin || Mathf.Abs(dz) > reach - 1.5f - margin) return false; // 판 가장자리
                float ang = Mathf.Atan2(dz, dx) * Mathf.Rad2Deg;
                float off = Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 45f) * 45f));
                float dist = new Vector2(dx, dz).magnitude;
                return off * Mathf.Deg2Rad * dist > 3.2f + margin; // 길목 폭(양옆 3.2)
            }
            Vector3 Spot(int n) => center + new Vector3((Hash(n) * 2f - 1f) * reach, 0f, (Hash(n + 1) * 2f - 1f) * reach);

            // 숲: 나무 무리
            int trees = 0;
            for (int g = 0; g < 40 && trees < 170; g++)
            {
                var c = Spot(1000 + g * 13);
                if (!Free(c, 1.5f)) continue;
                int n = 4 + (int)(Hash(1003 + g * 13) * 8f);
                for (int i = 0; i < n; i++)
                {
                    int h = 2000 + g * 97 + i * 5;
                    var p = c + new Vector3((Hash(h) * 2f - 1f) * 3.2f, 0f, (Hash(h + 1) * 2f - 1f) * 3.2f);
                    if (!Free(p, 0f)) continue;
                    Tree(root, p, 0.8f + Hash(h + 2) * 0.7f, Hash(h + 3) < 0.55f, leaf[(int)(Hash(h + 4) * leaf.Length) % leaf.Length], bark);
                    trees++;
                }
            }
            // 외딴 나무
            for (int i = 0; i < 40; i++)
            {
                var p = Spot(3000 + i * 7);
                if (Free(p, 0f)) Tree(root, p, 0.7f + Hash(3002 + i * 7) * 0.6f, Hash(3003 + i * 7) < 0.4f, leaf[i % leaf.Length], bark);
            }
            // 바위
            for (int i = 0; i < 34; i++)
            {
                var p = Spot(4000 + i * 11);
                if (!Free(p, 0f)) continue;
                int n = 1 + (int)(Hash(4002 + i * 11) * 3f);
                for (int k = 0; k < n; k++)
                {
                    float sz = 0.35f + Hash(4003 + i * 11 + k) * 0.7f;
                    var r = _figures.Shape(root, PrimitiveType.Cube, "Rock", p + new Vector3(k * 0.45f - 0.3f, sz * 0.3f, (k % 2) * 0.4f), new Vector3(sz, sz * 0.7f, sz * 0.85f), rock[k % 2]);
                    r.transform.rotation = Quaternion.Euler(Hash(4004 + i + k) * 20f - 10f, Hash(4005 + i + k) * 90f, Hash(4006 + i + k) * 20f - 10f);
                }
            }
            // 밭: 성벽 가까운 바깥, 대각 사이
            int fields = 0;
            for (int i = 0; i < 30 && fields < 7; i++)
            {
                float ang = (i * 45f + 22.5f + (Hash(5000 + i) - 0.5f) * 14f) * Mathf.Deg2Rad;
                float dist = Mathf.Max(wx, wz) + 5f + Hash(5001 + i) * 9f;
                var c = center + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * dist;
                float fw = 4f + Hash(5002 + i) * 3f, fd = 3f + Hash(5003 + i) * 2f;
                if (!Free(c, Mathf.Max(fw, fd) * 0.5f)) continue;
                Field(root, c, fw, fd, Hash(5004 + i) * 30f - 15f, soil, furrow, crop, hay, fields);
                fields++;
            }
            // 연못
            for (int i = 0; i < 8; i++)
            {
                var p = Spot(6000 + i * 3);
                if (!Free(p, 3f)) continue;
                float rx = 3f + Hash(6002 + i) * 2.5f, rz = 2f + Hash(6003 + i) * 2f;
                _figures.Shape(root, PrimitiveType.Cylinder, "Shore", p + new Vector3(0f, -0.05f, 0f), new Vector3(rx + 0.6f, 0.04f, rz + 0.6f), shore, Hash(6004 + i) * 180f);
                _figures.Shape(root, PrimitiveType.Cylinder, "Pond", p + new Vector3(0f, -0.02f, 0f), new Vector3(rx, 0.04f, rz), water, Hash(6004 + i) * 180f);
                break; // 하나만
            }
            // 들꽃
            for (int i = 0; i < 160; i++)
            {
                var p = Spot(7000 + i * 3);
                if (!Free(p, -1.5f)) continue;
                _figures.Shape(root, PrimitiveType.Cube, "Flower", p + new Vector3(0f, 0.03f, 0f), new Vector3(0.14f, 0.06f, 0.14f), flower[i % flower.Length], Hash(7002 + i) * 90f);
            }
        }

        void Tree(Transform root, Vector3 p, float h, bool conifer, Material leaf, Material bark)
        {
            _figures.Shape(root, PrimitiveType.Cylinder, "Trunk", p + new Vector3(0f, h * 0.25f, 0f), new Vector3(0.16f * h, h * 0.25f, 0.16f * h), bark);
            if (conifer)
            {
                for (int k = 0; k < 3; k++)
                {
                    float w = (1.1f - k * 0.3f) * h;
                    _figures.Shape(root, PrimitiveType.Sphere, "Needles", p + new Vector3(0f, h * (0.6f + k * 0.42f), 0f), new Vector3(w, h * 0.55f, w), leaf);
                }
            }
            else
            {
                _figures.Shape(root, PrimitiveType.Sphere, "Crown", p + new Vector3(0f, h * 0.95f, 0f), new Vector3(h * 1.15f, h * 0.95f, h * 1.15f), leaf);
                _figures.Shape(root, PrimitiveType.Sphere, "Crown2", p + new Vector3(h * 0.25f, h * 1.3f, h * 0.1f), new Vector3(h * 0.7f, h * 0.6f, h * 0.7f), leaf);
            }
        }

        void Field(Transform root, Vector3 c, float w, float d, float yaw, Material soil, Material furrow, Material crop, Material hay, int index)
        {
            var g = new GameObject("Field").transform;
            g.SetParent(root, false);
            g.position = c;
            g.rotation = Quaternion.Euler(0f, yaw, 0f);
            void Local(PrimitiveType type, string name, Vector3 lp, Vector3 size, Material m)
            {
                var o = _figures.Shape(g, type, name, Vector3.zero, size, m);
                o.transform.localPosition = lp;
                o.transform.localRotation = Quaternion.identity;
            }
            Local(PrimitiveType.Cube, "Soil", new Vector3(0f, -0.03f, 0f), new Vector3(w, 0.05f, d), soil);
            int rows = Mathf.Max(3, Mathf.RoundToInt(d / 0.5f));
            for (int r = 0; r < rows; r++)
            {
                float z = -d * 0.5f + (r + 0.5f) * d / rows;
                Local(PrimitiveType.Cube, "Row", new Vector3(0f, 0.01f, z), new Vector3(w - 0.3f, 0.06f, d / rows * 0.4f), index % 2 == 0 ? crop : furrow);
            }
            // 울타리: 긴 두 변
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                var a = g.TransformPoint(new Vector3(-w * 0.5f, 0f, sgn * (d * 0.5f + 0.15f)));
                var b = g.TransformPoint(new Vector3(w * 0.5f, 0f, sgn * (d * 0.5f + 0.15f)));
                _figures.PropRun(g, "fence", a, b, 0.35f, 0.12f);
            }
            if (index % 2 == 1)
                for (int k = 0; k < 3; k++)
                    Local(PrimitiveType.Cylinder, "Hay", new Vector3(w * 0.5f + 0.7f, 0.25f, (k - 1) * 0.7f), new Vector3(0.5f, 0.25f, 0.5f), hay);
            else
            {
                var sc = _figures.Prop(g, "scarecrow", g.TransformPoint(new Vector3(0f, 0f, 0f)), yaw, 0.8f);
                if (sc != null) sc.name = "Scarecrow";
            }
        }

        Vector3 _minBound = new Vector3(-1e6f, 0f, -1e6f), _maxBound = new Vector3(1e6f, 0f, 1e6f);
        Vector3 _fortMin, _fortMax;
        /// <summary>작전판 땅 범위(월드). 미니맵이 쓴다.</summary>
        public Vector3 MinBound => _minBound;
        public Vector3 MaxBound => _maxBound;
        /// <summary>성벽 테두리 범위(월드).</summary>
        public Vector3 FortressMin => _fortMin;
        public Vector3 FortressMax => _fortMax;

        static float Hash(int n)
        {
            unchecked
            {
                uint x = (uint)n * 2654435761u;
                x ^= x >> 15; x *= 2246822519u; x ^= x >> 13;
                return (x & 0xFFFFFF) / (float)0x1000000;
            }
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
