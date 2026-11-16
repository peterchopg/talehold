using System.Collections.Generic;
using System.Linq;
using Talehold.View.Map;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Talehold.Proto
{
    /// <summary>
    /// 실내 비교 시험 2단계: 같은 tavern.json을 지금 게임의 2D 쿼터뷰 방식(아이소메트릭 칸 1×0.5, 다각형을 칠한 스프라이트,
    /// 화면 아래쪽 점으로 앞뒤 정렬)으로 그린다 (09 9.9 실내 비교 시험). 지붕 덮인 건물과 사람은 게임 코드(PlaceholderArt)를 그대로 쓴다.
    /// 3D 시험과 같은 비율: 3D 높이 × cos30° × (1/√2) = 2D 높이.
    /// </summary>
    public sealed class InteriorProto2D : MonoBehaviour
    {
        public TextAsset Layout;
        public int RendererIndex = 0;

        public Camera Camera { get; private set; }
        public float Zoom { get; set; } = 6.4f;
        public Vector2 Target { get; set; }
        public readonly HashSet<string> Opened = new HashSet<string>();
        public string Hovered { get; private set; }

        const float HeightScale = 0.866f * 0.7071f;   // 3D 높이 → 2D 화면 높이
        const float PersonScale = 0.65f;              // 게임 사람(키 약 1.17) → 3D 시험과 같은 키(약 0.77)
        const float SitDrop = 0.09f;                  // 게임의 앉은 자세 (09 9.8 W6 일상 표현)

        sealed class Built
        {
            public ProtoBuilding Def;
            public Rect Area; // 타일 좌표 (x, y 남쪽으로 증가)
            public GameObject Closed, Open;
        }

        ProtoLayout _l;
        Transform _root;
        readonly List<Built> _buildings = new List<Built>();

        void Awake() => Build();

        // 타일 좌표(x 동쪽, y 남쪽) + 높이 → 월드. 게임 IsoMapping과 같은 방향: 동쪽 = 오른쪽 위, 남쪽 = 오른쪽 아래.
        static Vector2 Iso(float x, float y, float h = 0f) => new Vector2((x + y) * 0.5f, (x - y) * 0.25f + h);
        static Vector2 TileOf(Vector2 w) => new Vector2(w.x + 2f * w.y, w.x - 2f * w.y);

        public void Build()
        {
            _l = JsonUtility.FromJson<ProtoLayout>(Layout.text);
            if (_root != null) Kill(_root.gameObject);
            _root = new GameObject("Built").transform;
            _root.SetParent(transform, false);
            _buildings.Clear();
            SetupCamera();
            BuildGround();
            foreach (var b in _l.buildings) BuildBuilding(b);
            foreach (var p in _l.props) BuildProp(p);
            foreach (var p in _l.people) BuildPerson(p);
            var a = _buildings[0].Area;
            Target = Iso(a.center.x, a.center.y, 0.4f);
            ApplyCamera();
            ApplyRoofs();
        }

        void SetupCamera()
        {
            if (Camera == null)
            {
                var cam = transform.Find("Camera");
                if (cam == null) { cam = new GameObject("Camera").transform; cam.SetParent(transform, false); }
                Camera = cam.TryGetComponent<Camera>(out var existing) ? existing : cam.gameObject.AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            Camera.orthographic = true;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = Hex("#2E3B2A");
            Camera.GetUniversalAdditionalCameraData().SetRenderer(RendererIndex);

            // 2D 빛: 전역 빛 + 화덕 점광 (URP 2D 렌더러)
            var global = transform.Find("Global Light");
            if (global == null)
            {
                global = new GameObject("Global Light").transform;
                global.SetParent(transform, false);
                var g = global.gameObject.AddComponent<Light2D>();
                g.lightType = Light2D.LightType.Global;
            }
            var gl = global.GetComponent<Light2D>();
            gl.color = Hex("#FFF1DC");
            gl.intensity = 0.95f;
        }

        /// <summary>카메라 중심을 타일 좌표로 (스냅샷용).</summary>
        public void LookAt(float tileX, float tileY) => Target = Iso(tileX, tileY, 0.4f);

        public void ApplyCamera()
        {
            Camera.orthographicSize = Zoom;
            Camera.transform.position = new Vector3(Target.x, Target.y, -10f);
        }

        // ---------- 짓기 ----------

        void BuildGround()
        {
            var g = _l.ground;
            // 3D 좌표(x, z) → 타일(x, −z)
            float cx = g.center[0], cy = -g.center[1], hx = g.size[0] / 2f, hy = g.size[1] / 2f;
            var paint = new Paint(new[] { Iso(cx - hx, cy - hy), Iso(cx + hx, cy - hy), Iso(cx + hx, cy + hy), Iso(cx - hx, cy + hy) });
            paint.Fill(Hex(g.grass), Iso(cx - hx, cy - hy), Iso(cx + hx, cy - hy), Iso(cx + hx, cy + hy), Iso(cx - hx, cy + hy));
            foreach (var p in _l.paths)
            {
                float x0 = Mathf.Min(p.from[0], p.to[0]) - 0.6f, x1 = Mathf.Max(p.from[0], p.to[0]) + 0.6f;
                float y0 = Mathf.Min(-p.from[1], -p.to[1]) - 0.6f, y1 = Mathf.Max(-p.from[1], -p.to[1]) + 0.6f;
                paint.Fill(Hex(g.path), Iso(x0, y0), Iso(x1, y0), Iso(x1, y1), Iso(x0, y1));
            }
            Place(_root, "Ground", paint, -32000);
        }

        void BuildBuilding(ProtoBuilding def)
        {
            var built = new Built { Def = def };
            int depth = def.rows.Length, width = def.rows[0].Length;
            float ox = def.origin[0], oy = -def.origin[1];
            built.Area = new Rect(ox - 0.5f, oy - 0.5f, width, depth);
            var root = new GameObject("Building " + def.id).transform;
            root.SetParent(_root, false);

            // 지붕 덮음: 게임의 건물 외관 그대로 (PlaceholderArt.Box, 09 9.8 W6 소품·건물 외관)
            built.Closed = new GameObject("Closed");
            built.Closed.transform.SetParent(root, false);
            float x0 = built.Area.xMin, x1 = built.Area.xMax, y0 = built.Area.yMin, y1 = built.Area.yMax;
            var corners = new[] { Iso(x0, y0), Iso(x1, y0), Iso(x1, y1), Iso(x0, y1) };
            float wallH = _l.wallHeight * HeightScale;
            float rise = Mathf.Min(width, depth) / 2f * Mathf.Tan(_l.roofPitch * Mathf.Deg2Rad) * HeightScale;
            var facade = new PlaceholderArt.Facade { Door = Hex("#5A3A24"), Window = Hex("#F2D27A"), Chimney = Hex("#7A7A72"), HasChimney = true };
            var box = PlaceholderArt.Box(corners, wallH, rise, Hex(def.wall), Hex(def.roof), true, facade);
            var closed = new GameObject("House").AddComponent<SpriteRenderer>();
            closed.transform.SetParent(built.Closed.transform, false);
            closed.transform.position = box.origin;
            closed.sprite = box.sprite;
            closed.sortingOrder = Order(box.frontY);

            // 지붕 걷음: 바닥·벽·가구를 칸마다 따로 그려 사람과 앞뒤 정렬한다
            built.Open = new GameObject("Open");
            built.Open.transform.SetParent(root, false);
            var legend = _l.legend.ToDictionary(p => p.ch[0]);
            var floorPaint = new Paint(corners);
            for (int r = 0; r < depth; r++)
            for (int c = 0; c < width; c++)
            {
                float x = ox + c, y = oy + r;
                float shade = (c + r) % 2 == 0 ? 1f : 0.93f;
                floorPaint.Fill(Hex(def.floor) * shade, Iso(x - 0.5f, y - 0.5f), Iso(x + 0.5f, y - 0.5f), Iso(x + 0.5f, y + 0.5f), Iso(x - 0.5f, y + 0.5f));
                char ch = def.rows[r][c];
                bool front = r == depth - 1 || c == 0; // 남쪽·서쪽 벽이 카메라 쪽 (2D는 시점이 하나)
                float h = _l.wallHeight, cut = _l.cutHeight;
                if (ch == '#') Wall(built.Open.transform, x, y, front ? new[] { (0f, cut) } : new[] { (0f, h) }, def.wall);
                else if (ch == 'w') Wall(built.Open.transform, x, y, front ? new[] { (0f, cut) } : new[] { (0f, 0.75f), (1.35f, h) }, def.wall, glass: !front);
                else if (ch == 'D') { if (!front) Wall(built.Open.transform, x, y, new[] { (1.45f, h) }, def.wall); }
                else if (legend.TryGetValue(ch, out var piece)) Piece(built.Open.transform, piece, x, y);
            }
            Place(built.Open.transform, "Floor", floorPaint, -31000);
            _buildings.Add(built);
        }

        void Wall(Transform parent, float x, float y, (float y0, float y1)[] segments, string color, bool glass = false)
        {
            var pts = new List<Vector2>();
            foreach (var s in segments) pts.AddRange(PrismBounds(x - 0.5f, y - 0.5f, x + 0.5f, y + 0.5f, s.y0, s.y1));
            var paint = new Paint(pts);
            if (glass) Prism(paint, x - 0.45f, y - 0.45f, x + 0.45f, y + 0.45f, 0.75f, 1.35f, Hex("#F2D27A"));
            foreach (var s in segments) Prism(paint, x - 0.5f, y - 0.5f, x + 0.5f, y + 0.5f, s.y0, s.y1, Hex(color));
            Place(parent, "Wall", paint, Order(Iso(x - 0.5f, y + 0.5f).y));
        }

        void Piece(Transform parent, ProtoPiece p, float x, float y)
        {
            float sx = p.size[0], sh = p.size[1], sz = p.size[2];
            if (p.anchor == "north") y -= (1f - sz) / 2f;
            var color = Hex(p.color);
            if (p.kind == "cylinder")
            {
                float rx = sx / 2f;
                var paint = new Paint(CylinderBounds(x, y, rx, p.y, p.y + sh));
                Cylinder(paint, x, y, rx, p.y, p.y + sh, color);
                Place(parent, "Piece " + p.ch, paint, Order(Iso(x, y + rx).y));
                return;
            }
            float x0 = x - sx / 2f, x1 = x + sx / 2f, y0 = y - sz / 2f, y1 = y + sz / 2f;
            var bp = new Paint(PrismBounds(x0, y0, x1, y1, p.y, p.y + sh));
            Prism(bp, x0, y0, x1, y1, p.y, p.y + sh, color);
            if (p.kind == "hearth")
            {
                // 아궁이와 불 (남쪽 면)
                Face(bp, Hex("#2A1E18"), x - sx * 0.3f, x + sx * 0.3f, y1, 0.05f, 0.5f);
                Face(bp, Hex("#FF8A2A"), x - sx * 0.2f, x + sx * 0.2f, y1, 0.05f, 0.3f);
                var lightGo = new GameObject("Fire Light");
                lightGo.transform.SetParent(parent, false);
                lightGo.transform.position = Iso(x, y1 + 0.6f, 0.3f);
                var l = lightGo.AddComponent<Light2D>();
                l.lightType = Light2D.LightType.Point;
                l.color = Hex("#FFA24A");
                l.intensity = 1.4f;
                l.pointLightOuterRadius = 3.2f;
                l.pointLightInnerRadius = 0.3f;
            }
            Place(parent, "Piece " + p.ch, bp, Order(Iso(x0, y1).y));
        }

        void BuildProp(ProtoProp p)
        {
            float x = p.at[0], y = -p.at[1];
            if (p.kind == "tree")
            {
                var paint = new Paint(CylinderBounds(x, y, 0.8f, 0f, 3.0f));
                Cylinder(paint, x, y, 0.15f, 0f, 1.2f, Hex("#6B4A2E"));
                var c = Iso(x, y, 1.6f * HeightScale + 0.35f);
                paint.Fill(Hex("#4E7A36"), Circle(c, 0.55f, 0.5f));
                paint.Fill(Hex("#5C8A40"), Circle(c + new Vector2(0.12f, 0.3f), 0.38f, 0.34f));
                Place(_root, "Tree", paint, Order(Iso(x, y + 0.15f).y));
            }
            else if (p.kind == "well")
            {
                var paint = new Paint(CylinderBounds(x, y, 0.75f, 0f, 1.6f));
                Cylinder(paint, x, y, 0.55f, 0f, 0.7f, Hex("#9A9A92"));
                paint.Fill(Hex("#3D6E8E"), Ellipse(Iso(x, y, 0.71f * HeightScale), 0.42f));
                Prism(paint, x - 0.7f, y - 0.45f, x + 0.7f, y + 0.45f, 1.45f, 1.55f, Hex("#8E4A34"));
                Place(_root, "Well", paint, Order(Iso(x, y + 0.55f).y));
            }
        }

        void BuildPerson(ProtoPerson def)
        {
            var b = _buildings.Find(x => x.Def.id == def.building);
            float x = b.Def.origin[0] + def.at[0], y = -b.Def.origin[1] + def.at[1];
            bool inside = b.Area.Contains(new Vector2(x, y));
            var parent = inside ? b.Open.transform : _root;
            var root = new GameObject("Person " + def.name).transform;
            root.SetParent(parent, false);
            root.position = Iso(x, y);
            root.localScale = Vector3.one * PersonScale;
            // 2D 사람은 좌우 두 방향뿐: 북·동 = 위쪽(뒤통수를 보여야 하지만 앞모습), 남·서 = 아래쪽
            bool left = def.face == "n" || def.face == "w";
            var figure = new GameObject("Figure").transform;
            figure.SetParent(root, false);
            figure.localPosition = new Vector3(0, def.pose == "sit" ? -SitDrop : 0f, 0);
            int order = Order(Iso(x, y).y) + 2;
            Part(figure, PlaceholderArt.Shadow, new Color(1, 1, 1, 1), order - 1, left).transform.localPosition = new Vector3(0, -figure.localPosition.y, 0);
            Part(figure, PlaceholderArt.Body, Hex(def.body), order, left);
            Part(figure, PlaceholderArt.Head, Hex(def.skin), order + 1, left);
            Part(figure, PlaceholderArt.Eyes, Color.white, order + 2, left);
            Part(figure, PlaceholderArt.Hair, Hex(def.hair), order + 3, left);
        }

        static SpriteRenderer Part(Transform parent, Sprite sprite, Color color, int order, bool flip)
        {
            var sr = new GameObject(sprite.name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            sr.flipX = flip;
            return sr;
        }

        // ---------- 보기 ----------

        public void ApplyRoofs()
        {
            foreach (var b in _buildings)
            {
                bool open = Opened.Contains(b.Def.id) || (b.Def.hover && Hovered == b.Def.id);
                b.Closed.SetActive(!open);
                b.Open.SetActive(open);
            }
        }

        void Update()
        {
            if (!Application.isPlaying || _l == null) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) Zoom = Mathf.Clamp(Zoom - Mathf.Sign(scroll) * 0.4f, 2f, 12f);
                Hovered = null;
                var w = (Vector2)Camera.ScreenToWorldPoint(mouse.position.ReadValue());
                var t = TileOf(w);
                foreach (var b in _buildings) if (b.Area.Contains(t)) Hovered = b.Def.id;
            }
            if (kb != null && kb.rKey.wasPressedThisFrame)
            {
                string id = Hovered ?? _buildings[0].Def.id;
                if (!Opened.Remove(id)) Opened.Add(id);
            }
            ApplyCamera();
            ApplyRoofs();
        }

        // ---------- 도형 ----------

        static int Order(float frontY) => -Mathf.RoundToInt(frontY * 400f);

        /// <summary>직육면체: 보이는 면(서쪽 = 화면 왼쪽 아래, 남쪽 = 화면 오른쪽 아래)과 윗면.</summary>
        static void Prism(Paint p, float x0, float y0, float x1, float y1, float h0, float h1, Color c)
        {
            float a = h0 * HeightScale, b = h1 * HeightScale;
            p.Fill(c * 0.78f, Iso(x0, y0, a), Iso(x0, y1, a), Iso(x0, y1, b), Iso(x0, y0, b)); // 서쪽 면
            p.Fill(c * 0.94f, Iso(x0, y1, a), Iso(x1, y1, a), Iso(x1, y1, b), Iso(x0, y1, b)); // 남쪽 면
            p.Fill(c, Iso(x0, y0, b), Iso(x1, y0, b), Iso(x1, y1, b), Iso(x0, y1, b));         // 윗면
            var edge = c * 0.55f;
            p.Line(edge, Iso(x0, y1, a), Iso(x0, y1, b));
            p.Line(edge, Iso(x0, y0, b), Iso(x0, y1, b));
            p.Line(edge, Iso(x0, y1, b), Iso(x1, y1, b));
        }

        static IEnumerable<Vector2> PrismBounds(float x0, float y0, float x1, float y1, float h0, float h1)
        {
            foreach (var h in new[] { h0 * HeightScale, h1 * HeightScale })
            {
                yield return Iso(x0, y0, h); yield return Iso(x1, y0, h); yield return Iso(x1, y1, h); yield return Iso(x0, y1, h);
            }
        }

        /// <summary>남쪽 면 위의 사각형(아궁이·불).</summary>
        static void Face(Paint p, Color c, float x0, float x1, float y, float h0, float h1) =>
            p.Fill(c, Iso(x0, y, h0 * HeightScale), Iso(x1, y, h0 * HeightScale), Iso(x1, y, h1 * HeightScale), Iso(x0, y, h1 * HeightScale));

        /// <summary>타일 평면의 반지름 r 원 → 화면 타원 (가로 r·0.707, 세로 r·0.354).</summary>
        static Vector2[] Ellipse(Vector2 center, float r) => Circle(center, r * 0.7071f, r * 0.3536f);

        static Vector2[] Circle(Vector2 center, float rx, float ry)
        {
            var pts = new Vector2[24];
            for (int i = 0; i < pts.Length; i++)
            {
                float t = i * Mathf.PI * 2f / pts.Length;
                pts[i] = center + new Vector2(Mathf.Cos(t) * rx, Mathf.Sin(t) * ry);
            }
            return pts;
        }

        /// <summary>원기둥: 아래·위 타원의 볼록 껍질 = 옆면, 위 타원 = 윗면.</summary>
        static void Cylinder(Paint p, float x, float y, float r, float h0, float h1, Color c)
        {
            var bottom = Ellipse(Iso(x, y, h0 * HeightScale), r);
            var top = Ellipse(Iso(x, y, h1 * HeightScale), r);
            p.Fill(c * 0.86f, Hull(bottom.Concat(top)));
            p.Fill(c, top);
            p.Outline(c * 0.55f, top);
        }

        static IEnumerable<Vector2> CylinderBounds(float x, float y, float r, float h0, float h1)
        {
            var c0 = Iso(x, y, h0 * HeightScale);
            var c1 = Iso(x, y, h1 * HeightScale);
            yield return c0 - new Vector2(r, r * 0.6f);
            yield return c1 + new Vector2(r, r * 0.6f);
        }

        static Vector2[] Hull(IEnumerable<Vector2> points)
        {
            var pts = points.OrderBy(p => p.x).ThenBy(p => p.y).ToList();
            if (pts.Count < 3) return pts.ToArray();
            float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            var hull = new List<Vector2>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                foreach (var pt in pass == 0 ? pts : Enumerable.Reverse(pts))
                {
                    while (hull.Count >= start + 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], pt) <= 0) hull.RemoveAt(hull.Count - 1);
                    hull.Add(pt);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            return hull.ToArray();
        }

        void Place(Transform parent, string name, Paint paint, int order)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.transform.position = paint.Min;
            sr.sprite = paint.ToSprite();
            sr.sortingOrder = order;
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        /// <summary>작은 래스터: 다각형 칠하기와 선 (PlaceholderArt의 내부 래스터와 같은 방식, Ppu 96).</summary>
        sealed class Paint
        {
            const float Ppu = 96f;
            readonly Color32[] _px;
            readonly int _w, _h;
            public readonly Vector2 Min;

            public Paint(IEnumerable<Vector2> bounds)
            {
                var list = bounds.ToList();
                Min = new Vector2(list.Min(p => p.x), list.Min(p => p.y)) - new Vector2(0.06f, 0.06f);
                var max = new Vector2(list.Max(p => p.x), list.Max(p => p.y)) + new Vector2(0.06f, 0.06f);
                _w = Mathf.CeilToInt((max.x - Min.x) * Ppu) + 2;
                _h = Mathf.CeilToInt((max.y - Min.y) * Ppu) + 2;
                _px = new Color32[_w * _h];
            }

            Vector2 P(Vector2 w) => (w - Min) * Ppu;

            public void Fill(Color c, params Vector2[] poly)
            {
                var pts = poly.Select(P).ToArray();
                int x0 = Mathf.Max(0, Mathf.FloorToInt(pts.Min(p => p.x))), x1 = Mathf.Min(_w - 1, Mathf.CeilToInt(pts.Max(p => p.x)));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(pts.Min(p => p.y))), y1 = Mathf.Min(_h - 1, Mathf.CeilToInt(pts.Max(p => p.y)));
                c.a = 1f;
                var c32 = (Color32)c;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        if (Inside(pts, x + 0.5f, y + 0.5f)) _px[y * _w + x] = c32;
            }

            /// <summary>선분 (이미 칠한 칸에만).</summary>
            public void Line(Color c, Vector2 from, Vector2 to)
            {
                c.a = 1f;
                var c32 = (Color32)c;
                var a = P(from);
                var b = P(to);
                int steps = Mathf.CeilToInt(Vector2.Distance(a, b)) + 1;
                for (int i = 0; i <= steps; i++)
                {
                    var q = Vector2.Lerp(a, b, i / (float)steps);
                    int x = Mathf.RoundToInt(q.x), y = Mathf.RoundToInt(q.y);
                    if (x >= 0 && y >= 0 && x < _w && y < _h && _px[y * _w + x].a > 0) _px[y * _w + x] = c32;
                }
            }

            public void Outline(Color c, Vector2[] pts)
            {
                for (int k = 0; k < pts.Length; k++) Line(c, pts[k], pts[(k + 1) % pts.Length]);
            }

            static bool Inside(Vector2[] poly, float x, float y)
            {
                bool inside = false;
                for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                    if ((poly[i].y > y) != (poly[j].y > y) && x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                        inside = !inside;
                return inside;
            }

            public Sprite ToSprite()
            {
                var tex = new Texture2D(_w, _h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels32(_px);
                tex.Apply();
                return Sprite.Create(tex, new Rect(0, 0, _w, _h), Vector2.zero, Ppu);
            }
        }
    }
}
