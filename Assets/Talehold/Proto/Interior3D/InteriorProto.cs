using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Talehold.Proto
{
    // 3D 실내 비교 시험 (09 9.9 실내 비교 시험, 15 마을). 게임 Sim과 연결하지 않는 버리는 시험 코드다.
    // 배치·색·크기는 tavern.json에서 읽는다. 사람 몸 비율 같은 도형 치수만 여기 둔다.

    [Serializable] public class ProtoGround { public float[] size, center; public string grass, path, grassTex, pathTex; }
    [Serializable] public class ProtoPath { public float[] from, to; }
    [Serializable] public class ProtoBuilding { public string id, roof, wall, floor, floorTex, wallTex, roofTex; public int[] origin; public bool hover; public string[] rows; }
    [Serializable] public class ProtoPiece { public string ch, kind, color, anchor, model; public float[] size; public float y, yaw; public bool merge; }
    [Serializable] public class ProtoProp { public string kind; public float[] at; }
    [Serializable] public class ProtoPerson { public string name, building, pose, face, body, skin, hair, anim, sitAtEnd, archetype; public int[] at, path; }
    [Serializable]
    public class ProtoLayout
    {
        public float wallHeight, cutHeight, roofPitch;
        public ProtoGround ground;
        public ProtoPath[] paths;
        public ProtoBuilding[] buildings;
        public ProtoPiece[] legend;
        public ProtoProp[] props;
        public ProtoPerson[] people;
        public ProtoPixel pixel;
    }

    public sealed partial class InteriorProto : MonoBehaviour
    {
        public TextAsset Layout;
        [Tooltip("파이프라인 렌더러 목록에서 Universal Renderer의 순번 (InteriorProtoTools.Setup이 채운다)")]
        public int RendererIndex = -1;

        public Camera Camera { get; private set; }
        public int YawStep { get; set; }
        public float Zoom { get; set; } = 8.5f;
        public Vector3 Target { get; set; }
        /// <summary>R로 고정해 둔 지붕 걷기 (건물 ID).</summary>
        public readonly HashSet<string> Opened = new HashSet<string>();
        public string Hovered { get; private set; }
        /// <summary>도형 사람 대신 세울 외부 3D 모델 (예: VARCO 3D). 키를 사람 키(1.25)에 맞춘다.</summary>
        public GameObject ModelOverride;
        public Texture2D ModelTexture;

        void ModelBody(Person p)
        {
            var go = Instantiate(ModelOverride, p.Upper);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            float k = 1.25f / Mathf.Max(0.01f, b.size.y);
            go.transform.localScale *= k;
            go.transform.localPosition = new Vector3(0, -(b.min.y - p.Root.position.y) * k, 0);
            // FBX 재질은 내장 셰이더라 URP Lit로 바꾼다 (텍스처는 그대로)
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var r in rs)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = new Material(lit);
                    var tex = mats[i] != null && mats[i].mainTexture != null ? mats[i].mainTexture : ModelTexture;
                    if (tex != null) m.SetTexture("_BaseMap", tex);
                    m.SetFloat("_Smoothness", 0f);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }

        /// <summary>스냅샷 도구가 배치 데이터를 바꿔 볼 때 (예: 도트 시트 비교).</summary>
        public System.Action<ProtoLayout> LayoutOverride;

        sealed class WallPiece
        {
            public List<Transform> Segments = new List<Transform>();
            public List<float> Heights = new List<float>();
            public List<float> Full = new List<float>();
            public List<Mesh> FullMesh = new List<Mesh>(), CutMesh = new List<Mesh>(); // 타일 텍스처 벽: 늘이지 않고 메시를 바꾼다 (09 9.16)
            public List<Vector3> Normals = new List<Vector3>();
        }

        sealed class Built
        {
            public ProtoBuilding Def;
            public Rect Area; // 월드 x·z
            public GameObject Roof;
            public readonly List<WallPiece> Walls = new List<WallPiece>();
        }

        sealed class Person
        {
            public ProtoPerson Def;
            public Transform Root, Upper, Head, StandLegs, SitLegs;
            public Vector3[] Path;
            public float Phase, Clock;
            public bool Sitting;
            public SpriteRig Sprite;
        }

        ProtoLayout _l;
        Transform _root;
        Light _sun;
        readonly List<Built> _buildings = new List<Built>();
        readonly List<Person> _people = new List<Person>();
        readonly List<Light> _fires = new List<Light>();
        readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();
        float _yawShown;

        void Awake() => Build();

        // ---------- 짓기 ----------

        public void Build()
        {
            _l = JsonUtility.FromJson<ProtoLayout>(Layout.text);
            LayoutOverride?.Invoke(_l);
            if (_root != null) Kill(_root.gameObject);
            _root = new GameObject("Built").transform;
            _root.SetParent(transform, false);
            _buildings.Clear(); _people.Clear(); _fires.Clear();

            SetupCameraAndLight();
            SetupPixel();
            BuildGround();
            foreach (var b in _l.buildings) BuildBuilding(b);
            _outline = true; // 가구·소품·사람에만 외곽선 (도트 렌더 시험)
            foreach (var p in _l.props) BuildProp(p);
            foreach (var p in _l.people) BuildPerson(p);
            _outline = false;

            var tavern = _buildings[0].Area;
            Target = new Vector3(tavern.center.x, 0.6f, tavern.center.y);
            _yawShown = Yaw(YawStep);
            ApplyCamera();
            ApplyRoofs();
        }

        void SetupCameraAndLight()
        {
            if (Camera == null)
            {
                var cam = transform.Find("Camera");
                if (cam == null) { cam = new GameObject("Camera").transform; cam.SetParent(transform, false); }
                Camera = cam.TryGetComponent<Camera>(out var existing) ? existing : cam.gameObject.AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            Camera.orthographic = true;
            Camera.nearClipPlane = 0.1f;
            Camera.farClipPlane = 200f;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = Hex("#2E3B2A");
            var data = Camera.GetUniversalAdditionalCameraData();
            if (RendererIndex >= 0) data.SetRenderer(RendererIndex);
            data.renderShadows = true;

            if (_sun == null)
            {
                var sun = transform.Find("Sun");
                if (sun == null) { sun = new GameObject("Sun").transform; sun.SetParent(transform, false); }
                _sun = sun.TryGetComponent<Light>(out var existing) ? existing : sun.gameObject.AddComponent<Light>();
            }
            _sun.type = LightType.Directional;
            _sun.color = Hex("#FFE9C8");
            _sun.intensity = 1.15f;
            _sun.shadows = LightShadows.Soft;
            _sun.shadowStrength = 0.65f;
            _sun.transform.rotation = Quaternion.Euler(52f, 20f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("#9FB2C8");
            RenderSettings.ambientEquatorColor = Hex("#8C8470");
            RenderSettings.ambientGroundColor = Hex("#4A4436");
        }

        void BuildGround()
        {
            var g = _l.ground;
            Surface(_root, "Ground", new Vector3(g.center[0], -0.05f, g.center[1]), new Vector3(g.size[0], 0.1f, g.size[1]), g.grassTex, g.grass);
            foreach (var p in _l.paths)
            {
                var a = new Vector3(p.from[0], 0.005f, p.from[1]);
                var b = new Vector3(p.to[0], 0.005f, p.to[1]);
                var mid = (a + b) / 2f;
                var len = Vector3.Distance(a, b) + 1.2f;
                var t = Surface(_root, "Path", mid, new Vector3(1.2f, 0.02f, len), g.pathTex, g.path);
                t.rotation = Quaternion.LookRotation(b - a);
            }
        }

        void BuildBuilding(ProtoBuilding def)
        {
            var built = new Built { Def = def };
            var root = new GameObject("Building " + def.id).transform;
            root.SetParent(_root, false);
            int depth = def.rows.Length, width = def.rows[0].Length;
            float ox = def.origin[0], oz = def.origin[1];
            built.Area = new Rect(ox - 0.5f, oz - depth + 0.5f, width, depth);
            var legend = new Dictionary<char, ProtoPiece>();
            foreach (var p in _l.legend) legend[p.ch[0]] = p;
            var floor = Hex(def.floor);
            var used = new bool[depth, width]; // 묶어서 지은 가구 칸 (09 9.15)

            for (int r = 0; r < depth; r++)
            for (int c = 0; c < width; c++)
            {
                char ch = def.rows[r][c];
                var at = new Vector3(ox + c, 0f, oz - r);
                // 바닥 (판자 느낌으로 칸마다 조금씩 다른 밝기)
                float shade = (c + r) % 2 == 0 ? 1f : 0.93f;
                if (TileTex(def.floorTex) != null) Surface(root, "Floor", at + Vector3.up * 0.01f, new Vector3(1f, 0.02f, 1f), def.floorTex, "#FFFFFF");
                else Box(root, "Floor", at + Vector3.up * 0.01f, new Vector3(1f, 0.02f, 1f), floor * shade);

                if (ch == '#' || ch == 'w' || ch == 'D')
                {
                    var piece = new WallPiece();
                    if (r == 0) piece.Normals.Add(Vector3.forward);
                    if (r == depth - 1) piece.Normals.Add(Vector3.back);
                    if (c == 0) piece.Normals.Add(Vector3.left);
                    if (c == width - 1) piece.Normals.Add(Vector3.right);
                    float h = _l.wallHeight;
                    _wallTex = def.wallTex;
                    if (ch == '#') AddSegment(piece, root, at, 0f, h, def.wall);
                    else if (ch == 'w') { AddSegment(piece, root, at, 0f, 0.75f, def.wall); AddSegment(piece, root, at, 1.35f, h - 1.35f, def.wall); WindowGlass(root, at, piece); }
                    else AddSegment(piece, root, at, 1.45f, h - 1.45f, def.wall); // 문 위 인방
                    built.Walls.Add(piece);
                }
                else if (legend.TryGetValue(ch, out var p) && !used[r, c])
                {
                    // 같은 가구가 이어진 칸은 물체 하나로 (가로로 이어진 길이 × 같은 길이가 이어진 줄 수)
                    int w = 1, h = 1;
                    if (p.merge)
                    {
                        while (c + w < width && def.rows[r][c + w] == ch && !used[r, c + w]) w++;
                        while (r + h < depth && RunMatches(def.rows[r + h], c, w, ch, used, r + h)) h++;
                    }
                    for (int dr = 0; dr < h; dr++) for (int dc = 0; dc < w; dc++) used[r + dr, c + dc] = true;
                    var center = at + new Vector3((w - 1) / 2f, 0f, -(h - 1) / 2f);
                    _outline = true; BuildPiece(root, p, center, w, h); _outline = false;
                }
            }
            _roofTex = def.roofTex;
            built.Roof = BuildRoof(root, built.Area, def.roof, def.wall);
            _buildings.Add(built);
        }

        void AddSegment(WallPiece piece, Transform parent, Vector3 at, float baseY, float height, string color)
        {
            Transform t;
            if (TileTex(_wallTex) != null)
            {
                t = Surface(parent, "Wall", at + Vector3.up * (baseY + height / 2f), new Vector3(1f, height, 1f), _wallTex, "#FFFFFF");
                piece.FullMesh.Add(BoxMesh(new Vector3(1f, height, 1f)));
                piece.CutMesh.Add(BoxMesh(new Vector3(1f, _l.cutHeight, 1f)));
            }
            else
            {
                t = Box(parent, "Wall", at + Vector3.up * (baseY + height / 2f), new Vector3(1f, height, 1f), color);
                piece.FullMesh.Add(null);
                piece.CutMesh.Add(null);
            }
            piece.Segments.Add(t);
            piece.Heights.Add(baseY);
            piece.Full.Add(height);
        }

        void WindowGlass(Transform parent, Vector3 at, WallPiece piece)
        {
            var glass = Box(parent, "Glass", at + Vector3.up * 1.05f, new Vector3(0.9f, 0.6f, 0.9f), "#F2D27A");
            piece.Segments.Add(glass);
            piece.Heights.Add(0.75f);
            piece.Full.Add(0.6f);
            piece.FullMesh.Add(null);
            piece.CutMesh.Add(null);
        }

        static bool RunMatches(string row, int c, int w, char ch, bool[,] used, int r)
        {
            for (int i = 0; i < w; i++) if (c + i >= row.Length || row[c + i] != ch || used[r, c + i]) return false;
            return true;
        }

        void BuildPiece(Transform parent, ProtoPiece p, Vector3 at, int w = 1, int h = 1)
        {
            var size = new Vector3(p.size[0] + (w - 1), p.size[1], p.size[2] + (h - 1));
            if (TryModel(parent, p, at, size))
            {
                if (p.kind == "hearth") FireLight(parent, at);
                return;
            }
            if (p.anchor == "north") at += Vector3.forward * (1f - size.z) / 2f;
            var center = at + Vector3.up * (p.y + size.y / 2f);
            switch (p.kind)
            {
                case "cylinder":
                    Prim(PrimitiveType.Cylinder, parent, "Piece " + p.ch, center, new Vector3(size.x, size.y / 2f, size.z), p.color);
                    break;
                case "hearth":
                {
                    Box(parent, "Hearth", center, size, p.color);
                    Box(parent, "Hearth Mouth", at + new Vector3(0, 0.3f, -size.z / 2f + 0.05f), new Vector3(size.x * 0.6f, 0.45f, 0.12f), "#2A1E18");
                    var fire = Prim(PrimitiveType.Sphere, parent, "Fire", at + new Vector3(0, 0.22f, -size.z / 2f + 0.12f), Vector3.one * 0.28f, "#FF9A3A");
                    Emit(fire, Hex("#FF7A1A") * 3f);
                    FireLight(parent, at);
                    break;
                }
                default:
                    Box(parent, "Piece " + p.ch, center, size, p.color);
                    break;
            }
        }

        void FireLight(Transform parent, Vector3 at)
        {
            var light = new GameObject("Fire Light").AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.position = at + new Vector3(0, 0.6f, -0.9f);
            light.type = LightType.Point;
            light.color = Hex("#FFA24A");
            light.range = 5f;
            light.intensity = 2.2f;
            _fires.Add(light);
        }

        GameObject BuildRoof(Transform parent, Rect area, string color, string wall)
        {
            var roof = new GameObject("Roof");
            roof.transform.SetParent(parent, false);
            float pitch = _l.roofPitch * Mathf.Deg2Rad, over = 0.35f, h = _l.wallHeight;
            bool alongX = area.width >= area.height;
            float span = (alongX ? area.height : area.width) / 2f;  // 처마에서 용마루까지 수평 거리
            float length = (alongX ? area.width : area.height) + over * 2f;
            float rise = span * Mathf.Tan(pitch);
            float slope = (span + over) / Mathf.Cos(pitch);
            var c = new Vector3(area.center.x, 0, area.center.y);
            for (int side = -1; side <= 1; side += 2)
            {
                // 지붕판: 용마루에서 처마 쪽으로 기울인 얇은 상자
                Vector3 outward = alongX ? new Vector3(0, 0, side) : new Vector3(side, 0, 0);
                float run = (span + over) / 2f;
                var pos = c + outward * run + Vector3.up * (h + rise - run * Mathf.Tan(pitch));
                var panelSize = alongX ? new Vector3(length, 0.12f, slope) : new Vector3(slope, 0.12f, length);
                var t = TileTex(_roofTex) != null ? Surface(roof.transform, "Roof Panel", pos, panelSize, _roofTex, "#FFFFFF") : Box(roof.transform, "Roof Panel", pos, panelSize, color);
                t.rotation = alongX ? Quaternion.Euler(side * _l.roofPitch, 0, 0) : Quaternion.Euler(0, 0, -side * _l.roofPitch);
                // 박공(삼각 벽)
                var gable = new GameObject("Gable");
                gable.transform.SetParent(roof.transform, false);
                Vector3 endAxis = alongX ? Vector3.right : Vector3.forward;
                Vector3 across = alongX ? Vector3.forward : Vector3.right;
                var end = c + endAxis * side * (alongX ? area.width : area.height) / 2f;
                gable.AddComponent<MeshFilter>().sharedMesh = Triangle(end + Vector3.up * h - across * span, end + Vector3.up * h + across * span, end + Vector3.up * (h + rise));
                gable.AddComponent<MeshRenderer>().sharedMaterial = TileTex(_wallTex) != null ? TileMat(_wallTex, Hex("#E6E6E6")) : Mat(Hex(wall) * 0.9f);
            }
            return roof;
        }

        static Mesh Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            var m = new Mesh { vertices = new[] { a, b, c, a, c, b } };
            // 박공 UV: 벽 평면의 가로(x 또는 z)와 높이(y)를 유닛 그대로 (09 9.16)
            bool xPlane = Mathf.Abs(a.x - b.x) > Mathf.Abs(a.z - b.z);
            Vector2 Uv(Vector3 v) => new Vector2(xPlane ? v.x : v.z, v.y);
            m.uv = new[] { Uv(a), Uv(b), Uv(c), Uv(a), Uv(c), Uv(b) };
            m.triangles = new[] { 0, 1, 2, 3, 4, 5 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        void BuildProp(ProtoProp p)
        {
            var at = new Vector3(p.at[0], 0, p.at[1]);
            if (p.kind == "tree")
            {
                Prim(PrimitiveType.Cylinder, _root, "Trunk", at + Vector3.up * 0.6f, new Vector3(0.3f, 0.6f, 0.3f), "#6B4A2E");
                Prim(PrimitiveType.Sphere, _root, "Leaves", at + Vector3.up * 1.6f, new Vector3(1.6f, 1.4f, 1.6f), "#4E7A36");
                Prim(PrimitiveType.Sphere, _root, "Leaves", at + new Vector3(0.3f, 2.2f, 0.1f), new Vector3(1.1f, 1.0f, 1.1f), "#5C8A40");
            }
            else if (p.kind == "well")
            {
                Prim(PrimitiveType.Cylinder, _root, "Well", at + Vector3.up * 0.35f, new Vector3(1.1f, 0.35f, 1.1f), "#9A9A92");
                Prim(PrimitiveType.Cylinder, _root, "Water", at + Vector3.up * 0.71f, new Vector3(0.85f, 0.01f, 0.85f), "#3D6E8E");
                Box(_root, "Post", at + new Vector3(-0.5f, 0.9f, 0), new Vector3(0.1f, 1.1f, 0.1f), "#6B4A2E");
                Box(_root, "Post", at + new Vector3(0.5f, 0.9f, 0), new Vector3(0.1f, 1.1f, 0.1f), "#6B4A2E");
                Box(_root, "Well Roof", at + Vector3.up * 1.5f, new Vector3(1.4f, 0.1f, 0.9f), "#8E4A34");
            }
        }

        // ---------- 사람 (2등신 도형) ----------

        void BuildPerson(ProtoPerson def)
        {
            var b = _buildings.Find(x => x.Def.id == def.building);
            Vector3 Tile(int c, int r) => new Vector3(b.Def.origin[0] + c, 0, b.Def.origin[1] - r);
            var p = new Person { Def = def, Phase = _people.Count * 0.73f };
            p.Root = new GameObject("Person " + def.name).transform;
            p.Root.SetParent(_root, false);
            p.Root.position = Tile(def.at[0], def.at[1]);
            p.Root.rotation = Quaternion.Euler(0, Face(def.face), 0);

            p.StandLegs = Group(p.Root, "Stand Legs");
            p.SitLegs = Group(p.Root, "Sit Legs");
            p.Upper = Group(p.Root, "Upper");
            p.Head = Group(p.Upper, "Head");
            p.Head.localPosition = new Vector3(0, 0.98f, 0);
            if (Style == CharacterStyle.Mesh && ModelOverride != null) ModelBody(p);
            else if (Style == CharacterStyle.Mesh) MeshBody(p, def);
            else MakeSprite(p);

            if (def.path != null && def.path.Length >= 4)
            {
                p.Path = new Vector3[def.path.Length / 2];
                for (int i = 0; i < p.Path.Length; i++) p.Path[i] = Tile(def.path[i * 2], def.path[i * 2 + 1]);
            }
            SetPose(p, def.pose == "sit");
            _people.Add(p);
        }

        /// <summary>B안: 도형 3D 사람.</summary>
        void MeshBody(Person p, ProtoPerson def)
        {
            for (int s = -1; s <= 1; s += 2)
                Box(p.StandLegs, "Leg", new Vector3(s * 0.08f, 0.14f, 0), new Vector3(0.11f, 0.28f, 0.12f), "#4A3A2E", local: true);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(p.SitLegs, "Thigh", new Vector3(s * 0.08f, 0.42f, 0.14f), new Vector3(0.11f, 0.11f, 0.28f), "#4A3A2E", local: true);
                Box(p.SitLegs, "Shin", new Vector3(s * 0.08f, 0.2f, 0.26f), new Vector3(0.1f, 0.4f, 0.1f), "#4A3A2E", local: true);
            }

            Prim(PrimitiveType.Capsule, p.Upper, "Body", new Vector3(0, 0.52f, 0), new Vector3(0.38f, 0.26f, 0.32f), def.body, local: true);
            for (int s = -1; s <= 1; s += 2)
                Prim(PrimitiveType.Capsule, p.Upper, "Arm", new Vector3(s * 0.22f, 0.54f, 0.02f), new Vector3(0.11f, 0.17f, 0.11f), def.body, local: true);
            Prim(PrimitiveType.Sphere, p.Head, "Face", Vector3.zero, Vector3.one * 0.5f, def.skin, local: true);
            Prim(PrimitiveType.Sphere, p.Head, "Hair", new Vector3(0, 0.07f, -0.04f), new Vector3(0.53f, 0.42f, 0.52f), def.hair, local: true);
            for (int s = -1; s <= 1; s += 2)
                Prim(PrimitiveType.Sphere, p.Head, "Eye", new Vector3(s * 0.09f, -0.02f, 0.225f), Vector3.one * 0.065f, "#1A1410", local: true);
        }

        static void SetPose(Person p, bool sit)
        {
            p.Sitting = sit;
            p.StandLegs.gameObject.SetActive(!sit);
            p.SitLegs.gameObject.SetActive(sit);
            p.Upper.localPosition = new Vector3(0, sit ? 0.1f : 0f, sit ? -0.04f : 0f);
        }

        static float Face(string f) => f == "e" ? 90f : f == "s" ? 180f : f == "w" ? 270f : 0f;

        // ---------- 보기: 카메라·지붕 ----------

        static float Yaw(int step) => 45f + 90f * step;

        public void ApplyCamera()
        {
            Camera.orthographicSize = Zoom;
            var rot = Quaternion.Euler(30f, _yawShown, 0f);
            Camera.transform.rotation = rot;
            Camera.transform.position = Target - rot * Vector3.forward * 60f;
            AfterCamera();
        }

        public void SnapCamera()
        {
            _yawShown = Yaw(YawStep);
            ApplyCamera();
        }

        /// <summary>지붕: 고정했거나 마우스가 올라가 있으면 걷고, 카메라 쪽 벽을 낮춘다 (15.2).</summary>
        public void ApplyRoofs()
        {
            var toCam = -(Quaternion.Euler(0, _yawShown, 0) * Vector3.forward);
            foreach (var b in _buildings)
            {
                bool open = Opened.Contains(b.Def.id) || (b.Def.hover && Hovered == b.Def.id);
                b.Roof.SetActive(!open);
                foreach (var w in b.Walls)
                {
                    bool front = false;
                    foreach (var n in w.Normals) if (Vector3.Dot(n, toCam) > 0.1f) front = true;
                    bool cut = open && front;
                    for (int i = 0; i < w.Segments.Count; i++)
                    {
                        var seg = w.Segments[i];
                        if (w.Heights[i] > 0f) { seg.gameObject.SetActive(!cut); continue; }
                        float hh = cut ? _l.cutHeight : w.Full[i];
                        if (w.FullMesh[i] != null) seg.GetComponent<MeshFilter>().sharedMesh = cut ? w.CutMesh[i] : w.FullMesh[i];
                        else seg.localScale = new Vector3(seg.localScale.x, hh, seg.localScale.z);
                        seg.position = new Vector3(seg.position.x, hh / 2f, seg.position.z);
                    }
                }
            }
        }

        void Update()
        {
            if (!Application.isPlaying || _l == null) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null)
            {
                if (kb.qKey.wasPressedThisFrame) YawStep = (YawStep + 3) % 4;
                if (kb.eKey.wasPressedThisFrame) YawStep = (YawStep + 1) % 4;
                if (kb.rKey.wasPressedThisFrame)
                {
                    string id = Hovered ?? _buildings[0].Def.id;
                    if (!Opened.Remove(id)) Opened.Add(id);
                }
                // T: 캐릭터 A안(도트 스프라이트) ↔ B안(도형 3D), P: 도트 렌더 켜기·끄기 (09 9.9 4단계)
                if (kb.tKey.wasPressedThisFrame) { Style = Style == CharacterStyle.Sprite ? CharacterStyle.Mesh : CharacterStyle.Sprite; Build(); }
                if (kb.pKey.wasPressedThisFrame) { PixelLook = !PixelLook; SetPixelOff(); Build(); }
            }
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    if (PixelLook) PixelScale = NextScale(scroll > 0 ? 1 : -1); // 도트는 정수배로만 확대
                    else Zoom = Mathf.Clamp(Zoom - Mathf.Sign(scroll) * 0.6f, 3f, 16f);
                }
                Hovered = null;
                var mp = mouse.position.ReadValue();
                if (PixelLook) mp /= Mathf.Max(1, PixelScale); // 카메라는 낮은 해상도 텍스처에 그린다
                var ray = Camera.ScreenPointToRay(mp);
                var plane = new Plane(Vector3.up, Vector3.up * _l.wallHeight * 0.5f);
                if (plane.Raycast(ray, out float d))
                {
                    var hit = ray.GetPoint(d);
                    foreach (var b in _buildings)
                        if (b.Area.Contains(new Vector2(hit.x, hit.z))) Hovered = b.Def.id;
                }
            }
            float target = Yaw(YawStep);
            _yawShown = Mathf.MoveTowardsAngle(_yawShown, target, 360f * Time.deltaTime);
            ApplyCamera();
            ApplyRoofs();
            Animate(Time.deltaTime);
        }

        void Animate(float dt)
        {
            float t = Time.time;
            foreach (var p in _people)
            {
                if (p.Path != null) Walk(p, dt);
                if (p.Def.anim == "sway") p.Upper.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 2f + p.Phase) * 5f);
                if (p.Sitting) p.Head.localPosition = new Vector3(0, 0.98f + Mathf.Sin(t * 1.6f + p.Phase) * 0.015f, 0);
            }
            for (int i = 0; i < _fires.Count; i++) _fires[i].intensity = 1.8f + Mathf.PerlinNoise(t * 3f, i) * 0.9f;
        }

        void Walk(Person p, float dt)
        {
            const float speed = 1.3f, sitSeconds = 4f;
            p.Clock += dt;
            float total = 0f;
            for (int i = 1; i < p.Path.Length; i++) total += Vector3.Distance(p.Path[i - 1], p.Path[i]);
            float walkTime = total / speed;
            if (p.Clock > walkTime + sitSeconds) p.Clock = 0f;
            if (p.Clock >= walkTime)
            {
                if (!p.Sitting)
                {
                    SetPose(p, true);
                    p.Root.position = p.Path[p.Path.Length - 1];
                    p.Root.rotation = Quaternion.Euler(0, Face(p.Def.sitAtEnd), 0);
                }
                return;
            }
            if (p.Sitting) SetPose(p, false);
            float dist = p.Clock * speed;
            for (int i = 1; i < p.Path.Length; i++)
            {
                float seg = Vector3.Distance(p.Path[i - 1], p.Path[i]);
                if (dist <= seg || i == p.Path.Length - 1)
                {
                    var dir = p.Path[i] - p.Path[i - 1];
                    p.Root.position = Vector3.Lerp(p.Path[i - 1], p.Path[i], seg > 0 ? Mathf.Clamp01(dist / seg) : 1f) + Vector3.up * Mathf.Abs(Mathf.Sin(p.Clock * 9f)) * 0.04f;
                    if (dir.sqrMagnitude > 0.001f) p.Root.rotation = Quaternion.LookRotation(dir);
                    return;
                }
                dist -= seg;
            }
        }

        // ---------- 도형 도우미 ----------

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        Transform Box(Transform parent, string name, Vector3 pos, Vector3 size, string color, bool local = false) =>
            Prim(PrimitiveType.Cube, parent, name, pos, size, color, local);

        Transform Box(Transform parent, string name, Vector3 pos, Vector3 size, Color color)
        {
            var t = Prim(PrimitiveType.Cube, parent, name, pos, size, "#FFFFFF");
            t.GetComponent<MeshRenderer>().sharedMaterial = Mat(color);
            return t;
        }

        Transform Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, string color, bool local = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Kill(go.GetComponent<Collider>());
            var t = go.transform;
            t.SetParent(parent, false);
            if (local) t.localPosition = pos; else t.position = pos;
            t.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat(Hex(color));
            AddOutline(go);
            return t;
        }

        void Emit(Transform t, Color emission)
        {
            var m = new Material(t.GetComponent<MeshRenderer>().sharedMaterial);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            t.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        Material Mat(Color c)
        {
            string key = ColorUtility.ToHtmlStringRGBA(c);
            if (_mats.TryGetValue(key, out var m)) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            m = new Material(shader) { name = "Proto " + key };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", PixelLook ? 0f : 0.12f);
            _mats[key] = m;
            return m;
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
