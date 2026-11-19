using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Proto.Diorama;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 3D 디오라마 시험장(09 9.0.11) 장면을 코드로 세운다: 식당 + 이웃 대장간 + 밭, 주민 3명, 빛·후처리·HUD.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.Build -quit
    /// 장면: Assets/Talehold/Proto/Diorama3D/Diorama3D.unity (Play로 확인, 키는 F1)
    /// </summary>
    public static partial class DioramaTools
    {
        public const string Dir = "Assets/Talehold/Proto/Diorama3D";
        public const string ScenePath = Dir + "/Diorama3D.unity";
        const string GenDir = Dir + "/Generated";
        const string RendererPath = GenDir + "/DioramaRenderer.asset";
        const string KayKit = "Assets/Art3D/KayKit";
        const string Recolored = "Assets/Art3D/Palette/Recolored";
        const string VarcoDir = "Assets/Art3D/Props";

        static DioramaData _data;
        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        // ───────────────────────────── 진입점 ─────────────────────────────

        [MenuItem("Talehold/디오라마 시험/장면 만들기")]
        public static void Build()
        {
            AssetDatabase.Refresh();
            EnsureFolder(GenDir);
            _data = DioramaData.Parse(File.ReadAllText(Dir + "/diorama.json"));
            Mats.Clear();
            int rendererIndex = EnsureRenderer();
            SetupUiImport();
            var controller = BuildController();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var world = new GameObject("Diorama").transform;

            BuildBoard(world);
            var buildings = new List<DioramaBuilding>
            {
                BuildCanteen(world),
                BuildSmithy(world),
            };
            BuildField(world);
            BuildNature(world);
            var anchors = BuildAnchors(world);
            var glows = new List<Renderer>();
            var lamps = BuildLamps(world, glows);

            var residentsRoot = new GameObject("Residents").transform;
            residentsRoot.SetParent(world, false);
            var residents = _data.residents.Select(r => BuildResident(residentsRoot, r, controller)).ToArray();
            var enemy = BuildEnemyTemplate(residentsRoot, controller);

            var sun = BuildSun();
            var volume = BuildVolume();
            var cam = BuildCamera(rendererIndex, volume);
            var hud = BuildHud(cam.GetComponent<Camera>());

            var sky = new GameObject("Sky").AddComponent<DioramaSky>();
            sky.Sun = sun;
            sky.Lamps = lamps;
            sky.LampGlows = glows.ToArray();
            sky.GlowOn = Mat("glow_on", "#f3c66a", emission: 2.2f);
            sky.GlowOff = Mat("glow_off", "#4a525c");
            sky.Hour = _data.time.start;
            cam.GetComponent<DioramaBackground>().Sky = sky;

            var director = new GameObject("Director").AddComponent<DioramaDirector>();
            director.DataJson = AssetDatabase.LoadAssetAtPath<TextAsset>(Dir + "/diorama.json");
            director.CameraRig = cam;
            director.Hud = hud;
            director.Sky = sky;
            director.Residents = residents;
            director.Buildings = buildings.ToArray();
            director.Anchors = anchors;
            director.BasketOnTable = PlaceBasketOnTable(world);
            var perf = director.gameObject.AddComponent<DioramaPerf>();
            perf.EnemyTemplate = enemy;
            perf.Board = new Rect(0, 0, BoardW, BoardH);
            director.Perf = perf;

            // 에디트 모드에서도 바로 보이게: 시작 배치·카메라·벽
            director.Init();
            sky.Apply();
            cam.SetZoomImmediate(cam.DefaultZoom01);
            cam.Apply();
            director.PlaceStart();
            foreach (var b in buildings) b.Tick(10f);
            foreach (var r in residents) r.Pose(r.BaseMotion, "", 0.3f);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Diorama] 장면 저장: {ScenePath} (렌더러 {rendererIndex}). Play 뒤 F1로 키 안내.");
        }

        // ───────────────────────────── 판(디오라마 바닥) ─────────────────────────────

        public const float BoardW = 28f, BoardH = 20f;

        static void BuildBoard(Transform world)
        {
            var root = Group(world, "Board");
            var grassTex = GroundTexture("ground_grass", new[] { "#8f9f4f", "#9fa86a", "#8f9f4f", "#c2b45a" }, 11);
            var grass = Mat("ground_grass", "#ffffff", grassTex, tiling: new Vector2(BoardW / 7f, BoardH / 7f));
            var soil = Mat("soil_side", "#5e4232");
            var rock = Mat("rock_side", "#4a525c");
            var lip = Mat("grass_lip", "#5f6b35");
            // 위: 풀 판, 그 아래 흙 단면 두 층(흙·돌). 가장자리는 "책 위의 미니어처"처럼 끝난다(9.0.3)
            Box(root, "Grass", new Vector3(BoardW / 2, -0.1f, BoardH / 2), new Vector3(BoardW, 0.2f, BoardH), grass);
            Box(root, "GrassLip", new Vector3(BoardW / 2, -0.24f, BoardH / 2), new Vector3(BoardW + 0.04f, 0.1f, BoardH + 0.04f), lip);
            Box(root, "Soil", new Vector3(BoardW / 2, -0.75f, BoardH / 2), new Vector3(BoardW - 0.06f, 0.95f, BoardH - 0.06f), soil);
            Box(root, "Rock", new Vector3(BoardW / 2, -1.45f, BoardH / 2), new Vector3(BoardW - 0.2f, 0.5f, BoardH - 0.2f), rock);
            // 바닥판(책상) 그림자 받이
            Box(root, "Table", new Vector3(BoardW / 2, -1.8f, BoardH / 2), new Vector3(BoardW + 30, 0.2f, BoardH + 30), Mat("table", "#e9ebe4"));

            // 길: 남쪽 가장자리에서 두 건물 사이를 지나 북쪽으로. 살짝 굽는다
            var path = Mat("path", "#ffffff", GroundTexture("ground_path", new[] { "#b98a5a", "#b8b6ab", "#b98a5a" }, 23), tiling: new Vector2(0.5f, 1.5f));
            var pts = new[] { new Vector2(12.4f, -0.2f), new Vector2(12.1f, 3f), new Vector2(12.0f, 6.5f), new Vector2(12.2f, 10f), new Vector2(12.0f, 14f), new Vector2(12.4f, 20.2f) };
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                var mid = (a + b) / 2; var d = b - a;
                var t = Box(root, "Path" + i, new Vector3(mid.x, 0.005f, mid.y), new Vector3(1.7f, 0.02f, d.magnitude + 0.9f), path);
                t.rotation = Quaternion.Euler(0, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 0);
                t.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            // 문 앞 갈래길
            Box(root, "PathCanteen", new Vector3(10.9f, 0.006f, 6.3f), new Vector3(2.6f, 0.02f, 1.2f), path).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box(root, "PathSmithy", new Vector3(12.7f, 0.006f, 10.0f), new Vector3(1.4f, 0.02f, 2.0f), path).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        // ───────────────────────────── 건물 ─────────────────────────────

        enum Edge { Wall, Window, Door, Open }

        /// <summary>
        /// 직사각형 건물 하나. edges: 남·동·북·서 순서로 각 변의 칸마다 한 글자(W 벽, I 창, D 문, O 트임).
        /// 벽 칸은 바깥 방향을 가지고, 카메라 쪽이면 허리 높이로 낮춘다.
        /// </summary>
        static DioramaBuilding BuildShell(Transform world, string id, Rect r, string[] edges, string floorHex, string wallHex, string roofHex, bool gableAlongX)
        {
            var root = Group(world, id);
            var b = root.gameObject.AddComponent<DioramaBuilding>();
            b.Id = id;
            b.Footprint = r;
            float h = _data.cutaway.wallHeight;
            var plaster = Mat("plaster_" + wallHex, wallHex);
            var timber = Mat("timber", "#5e4232");
            var stone = Mat("stone", "#9aa3a8");
            var floor = Mat("floor_" + floorHex, "#ffffff", FloorTexture("floor_" + floorHex.TrimStart('#'), floorHex), tiling: new Vector2(r.width, r.height));
            var glassOn = Mat("window", "#2f343c");

            Box(root, "Plinth", new Vector3(r.center.x, 0.05f, r.center.y), new Vector3(r.width + 0.3f, 0.1f, r.height + 0.3f), stone);
            Box(root, "Floor", new Vector3(r.center.x, 0.11f, r.center.y), new Vector3(r.width, 0.02f, r.height), floor);

            var dirs = new[] { Vector3.back, Vector3.right, Vector3.forward, Vector3.left };
            for (int side = 0; side < 4; side++)
            {
                string spec = edges[side];
                var outward = dirs[side];
                int n = spec.Length;
                for (int i = 0; i < n; i++)
                {
                    // 변 위의 칸 가운데
                    Vector3 c;
                    switch (side)
                    {
                        case 0: c = new Vector3(r.xMin + i + 0.5f, 0, r.yMin); break;
                        case 1: c = new Vector3(r.xMax, 0, r.yMin + i + 0.5f); break;
                        case 2: c = new Vector3(r.xMax - i - 0.5f, 0, r.yMax); break;
                        default: c = new Vector3(r.xMin, 0, r.yMax - i - 0.5f); break;
                    }
                    var kind = spec[i] switch { 'I' => Edge.Window, 'D' => Edge.Door, 'O' => Edge.Open, _ => Edge.Wall };
                    if (kind == Edge.Open) continue;
                    var seg = new GameObject($"Wall_{side}_{i}").transform;
                    seg.SetParent(root, false);
                    seg.position = c;
                    seg.rotation = Quaternion.LookRotation(outward);
                    const float t = 0.14f;
                    switch (kind)
                    {
                        case Edge.Wall:
                            LocalBox(seg, "Panel", new Vector3(0, h / 2, 0), new Vector3(1f, h, t), plaster);
                            break;
                        case Edge.Window:
                            LocalBox(seg, "Low", new Vector3(0, 0.35f, 0), new Vector3(1f, 0.7f, t), plaster);
                            LocalBox(seg, "High", new Vector3(0, h - 0.2f, 0), new Vector3(1f, 0.4f, t), plaster);
                            LocalBox(seg, "PostL", new Vector3(-0.42f, h / 2, 0), new Vector3(0.16f, h, t), plaster);
                            LocalBox(seg, "PostR", new Vector3(0.42f, h / 2, 0), new Vector3(0.16f, h, t), plaster);
                            LocalBox(seg, "Sill", new Vector3(0, 0.72f, 0.02f), new Vector3(0.78f, 0.05f, t + 0.08f), timber);
                            var glass = LocalBox(seg, "Glass", new Vector3(0, 0.98f, 0), new Vector3(0.68f, 0.56f, 0.03f), glassOn);
                            b.NightLights = b.NightLights.Append(glass.gameObject).ToArray();
                            break;
                        case Edge.Door:
                            LocalBox(seg, "Lintel", new Vector3(0, h - 0.17f, 0), new Vector3(1f, 0.34f, t), plaster);
                            LocalBox(seg, "FrameL", new Vector3(-0.45f, h / 2, 0), new Vector3(0.1f, h, t + 0.04f), timber);
                            LocalBox(seg, "FrameR", new Vector3(0.45f, h / 2, 0), new Vector3(0.1f, h, t + 0.04f), timber);
                            break;
                    }
                    // 벽 위 들보(목조 띠)
                    LocalBox(seg, "Beam", new Vector3(0, h - 0.04f, 0.01f), new Vector3(1f, 0.08f, t + 0.03f), timber);
                    b.Walls.Add(new DioramaBuilding.Wall { root = seg, outward = outward });
                }
            }
            // 모서리 기둥(두 방향 사이 바깥 방향)
            var corners = new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) };
            for (int k = 0; k < 4; k++)
            {
                var post = new GameObject("Corner" + k).transform;
                post.SetParent(root, false);
                post.position = new Vector3(corners[k].x, 0, corners[k].y);
                LocalBox(post, "Post", new Vector3(0, h / 2 + 0.02f, 0), new Vector3(0.2f, h + 0.04f, 0.2f), timber);
                var o = (dirs[k] + dirs[(k + 3) % 4]).normalized;
                b.Walls.Add(new DioramaBuilding.Wall { root = post, outward = o });
            }

            // 지붕: 박공. 흐려지며 들려 걷힌다
            var roof = new GameObject("Roof").transform;
            roof.SetParent(root, false);
            roof.position = new Vector3(r.center.x, h, r.center.y);
            var shingles = FloorTexture("roof_" + roofHex.TrimStart('#'), roofHex);
            var roofOpaque = Mat("roof_" + roofHex, "#ffffff", shingles, tiling: new Vector2(1f, 1.4f));
            var roofFade = Mat("roof_" + roofHex + "_fade", "#ffffff", shingles, tiling: new Vector2(1f, 1.4f), transparent: true);
            float span = gableAlongX ? r.height : r.width;
            float len = (gableAlongX ? r.width : r.height) + 0.5f;
            float rise = span * 0.45f;
            var rr = new List<Renderer>();
            var shell = new GameObject("RoofShell");
            shell.transform.SetParent(roof, false);
            if (!gableAlongX) shell.transform.localRotation = Quaternion.Euler(0, 90, 0);
            shell.AddComponent<MeshFilter>().sharedMesh = RoofMesh(id, span, len, rise, 0.35f, 0.12f);
            rr.Add(shell.AddComponent<MeshRenderer>());
            var ridge = LocalBox(shell.transform, "Ridge", new Vector3(0, rise + 0.07f, 0), new Vector3(len + 0.06f, 0.12f, 0.18f), roofOpaque);
            rr.Add(ridge.GetComponent<Renderer>());
            b.Roof = roof;
            b.RoofRenderers = rr.ToArray();
            // 지붕 렌더러들은 같은 재질 하나로 흐리게: 박공·용마루도 지붕 재질로 둔다
            foreach (var x in rr) x.sharedMaterial = roofOpaque;
            b.RoofOpaque = roofOpaque;
            b.RoofFade = roofFade;
            return b;
        }

        /// <summary>
        /// 박공지붕 한 덩어리(용마루 = x축). 위 두 경사면 + 아래면 + 박공 삼각형 두 개 + 처마 두께. 면마다 정점을 따로 둬 각진 음영.
        /// </summary>
        static Mesh RoofMesh(string id, float span, float len, float rise, float overhang, float thick)
        {
            float hs = span / 2, hl = len / 2;
            float drop = overhang * rise / hs;           // 처마는 벽 밖으로 나가며 내려간다
            float ez = hs + overhang, ey = -drop;
            var v = new List<Vector3>();
            var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                t.AddRange(new[] { k, k + 1, k + 2 });
            }
            var top = new Vector3(0, rise, 0);
            // 위 경사면(남·북)
            Quad(new Vector3(-hl, ey, -ez), new Vector3(-hl, rise, 0), new Vector3(hl, rise, 0), new Vector3(hl, ey, -ez));
            Quad(new Vector3(hl, ey, ez), new Vector3(hl, rise, 0), new Vector3(-hl, rise, 0), new Vector3(-hl, ey, ez));
            // 아래면(지붕이 흐려질 때 안쪽이 비어 보이지 않게)
            float by = -thick;
            Quad(new Vector3(hl, ey + by, -ez), new Vector3(hl, rise + by, 0), new Vector3(-hl, rise + by, 0), new Vector3(-hl, ey + by, -ez));
            Quad(new Vector3(-hl, ey + by, ez), new Vector3(-hl, rise + by, 0), new Vector3(hl, rise + by, 0), new Vector3(hl, ey + by, ez));
            // 처마 두께
            Quad(new Vector3(-hl, ey + by, -ez), new Vector3(-hl, ey, -ez), new Vector3(hl, ey, -ez), new Vector3(hl, ey + by, -ez));
            Quad(new Vector3(hl, ey + by, ez), new Vector3(hl, ey, ez), new Vector3(-hl, ey, ez), new Vector3(-hl, ey + by, ez));
            // 박공(벽 위 삼각형, 벽선 안쪽)
            float gx = hl - 0.25f;
            Tri(new Vector3(-gx, 0, -hs), new Vector3(-gx, 0, hs), new Vector3(-gx, rise - 0.05f, 0));
            Tri(new Vector3(gx, 0, hs), new Vector3(gx, 0, -hs), new Vector3(gx, rise - 0.05f, 0));
            // 지붕 끝 단면(경사판 두께)
            foreach (float x in new[] { -hl, hl })
            {
                var q1 = new[] { new Vector3(x, ey + by, -ez), new Vector3(x, rise + by, 0), new Vector3(x, rise, 0), new Vector3(x, ey, -ez) };
                var q2 = new[] { new Vector3(x, rise + by, 0), new Vector3(x, ey + by, ez), new Vector3(x, ey, ez), new Vector3(x, rise, 0) };
                if (x > 0) { System.Array.Reverse(q1); System.Array.Reverse(q2); } // 동쪽 끝은 반대로 감는다
                Quad(q1[0], q1[1], q1[2], q1[3]);
                Quad(q2[0], q2[1], q2[2], q2[3]);
            }
            var m = new Mesh { name = "Roof_" + id };
            m.SetVertices(v);
            // 기와 줄이 용마루와 나란하도록: u = 길이 방향, v = 경사를 따라 내려온 거리
            var uv = new List<Vector2>(v.Count);
            foreach (var p in v) uv.Add(new Vector2(p.x, Mathf.Abs(p.z) + (rise - p.y)));
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            string path = $"{GenDir}/roof_{id}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>식당: 7×5칸, 남쪽 문(길 쪽), 창 넷. 홀(긴 식탁·의자), 북쪽 화덕과 조리대.</summary>
        static DioramaBuilding BuildCanteen(Transform world)
        {
            var r = new Rect(4, 7, 7, 5);
            var b = BuildShell(world, "canteen", r, new[] { "WIWWWDW", "WIWIW", "WWIWWIW", "WWIWW" }, "#b98a5a", "#f3e6c8", "#b8643c", true);
            var t = b.transform;
            float fs = _data.scale.furniture, rs = _data.scale.restaurant;
            // 긴 식탁과 의자
            Model(t, "Furniture/table_medium_long", new Vector3(6.2f, 0.12f, 8.7f), 0, fs, "furniture");
            foreach (var x in new[] { 5.6f, 6.8f })
            {
                Model(t, "Furniture/chair_A_wood", new Vector3(x, 0.12f, 7.95f), 0, fs, "furniture");
                Model(t, "Furniture/chair_A_wood", new Vector3(x, 0.12f, 9.45f), 180, fs, "furniture");
            }
            // 둥근 식탁 하나
            Model(t, "Restaurant/table_round_A_small", new Vector3(9.4f, 0.12f, 9.9f), 0, rs * 1.2f, "restaurant");
            Model(t, "Furniture/chair_stool_wood", new Vector3(8.7f, 0.12f, 9.9f), 0, fs, "furniture");
            Model(t, "Furniture/chair_stool_wood", new Vector3(10.1f, 0.12f, 9.9f), 0, fs, "furniture");
            // 북쪽: 화덕(VARCO 자리) + 조리대
            Hearth(t, new Vector3(6.2f, 0.12f, 11.45f));
            Model(t, "Restaurant/kitchencounter_straight_B", new Vector3(8.4f, 0.12f, 11.45f), 180, rs, "restaurant");
            Model(t, "Restaurant/kitchencounter_straight_B", new Vector3(9.4f, 0.12f, 11.45f), 180, rs, "restaurant");
            Model(t, "Restaurant/pot_A_stew", new Vector3(8.4f, 0.62f, 11.4f), 0, rs * 0.6f, "restaurant");
            Model(t, "Restaurant/cuttingboard", new Vector3(9.4f, 0.62f, 11.4f), 10, rs * 0.6f, "restaurant");
            Model(t, "Restaurant/jar_C_large", new Vector3(10.5f, 0.12f, 11.5f), 0, rs * 0.9f, "restaurant");
            Model(t, "Restaurant/crate_potatoes", new Vector3(4.6f, 0.12f, 11.3f), 15, rs * 0.45f, "restaurant");
            Model(t, "Medieval/barrel", new Vector3(4.5f, 0.12f, 10.4f), 0, _data.scale.medieval, "medieval");
            Model(t, "Furniture/rug_rectangle_A", new Vector3(6.2f, 0.121f, 8.7f), 0, fs * 1.1f, "furniture");
            Model(t, "Restaurant/stew_bowl", new Vector3(6.8f, 0.62f, 8.8f), 0, rs * 0.5f, "restaurant");
            Model(t, "Restaurant/plate", new Vector3(5.6f, 0.62f, 8.45f), 0, rs * 0.45f, "restaurant");
            return b;
        }

        /// <summary>대장간: 5×4칸, 서쪽(길 쪽)이 트인 작업장. 모루(VARCO)·화로·작업대.</summary>
        static DioramaBuilding BuildSmithy(Transform world)
        {
            var r = new Rect(13, 8, 5, 4);
            var b = BuildShell(world, "smithy", r, new[] { "WWIWW", "WIWW", "WWWWW", "OOOO" }, "#9aa3a8", "#b8b6ab", "#6f7880", false);
            var t = b.transform;
            Anvil(t, new Vector3(15.0f, 0.12f, 9.8f), 90);
            Forge(t, new Vector3(17.0f, 0.12f, 11.2f));
            Model(t, "Restaurant/kitchentable_B", new Vector3(14.2f, 0.12f, 11.45f), 180, _data.scale.restaurant, "restaurant");
            Model(t, "Medieval/barrel", new Vector3(13.5f, 0.12f, 8.6f), 0, _data.scale.medieval, "medieval");
            Model(t, "Medieval/bucket_water", new Vector3(16.0f, 0.12f, 9.8f), 0, _data.scale.medieval, "medieval");
            // 밖: 장작·통·외바퀴 수레
            Model(world, "Medieval/resource_lumber", new Vector3(17.4f, 0, 7.3f), 0, _data.scale.medieval, "medieval");
            Model(world, "Medieval/wheelbarrow", new Vector3(12.7f, 0, 12.4f), 210, _data.scale.medieval, "medieval");
            Model(world, "Medieval/crate_A_big", new Vector3(12.7f, 0, 8.3f), 20, _data.scale.medieval, "medieval");
            return b;
        }

        static void BuildField(Transform world)
        {
            var root = Group(world, "Field");
            var soil = Mat("field_soil", "#8a6142");
            var ridge = Mat("field_ridge", "#5e4232");
            var rect = new Rect(19.0f, 7.4f, 4.2f, 5.0f);
            Box(root, "Plot", new Vector3(rect.center.x, 0.03f, rect.center.y), new Vector3(rect.width, 0.06f, rect.height), soil);
            int rows = 5;
            for (int i = 0; i < rows; i++)
            {
                float x = rect.xMin + 0.5f + i * (rect.width - 1f) / (rows - 1);
                Box(root, "Ridge" + i, new Vector3(x, 0.09f, rect.center.y), new Vector3(0.38f, 0.1f, rect.height - 0.5f), ridge);
                for (int k = 0; k < 7; k++)
                {
                    float z = rect.yMin + 0.6f + k * (rect.height - 1.2f) / 6f;
                    bool cabbage = (i + k) % 3 == 0;
                    var crop = Model(root, cabbage ? "Forest/Bush_1_A_Color1" : "Forest/Grass_2_A_Color1", new Vector3(x, 0.12f, z), (i * 37 + k * 53) % 360, cabbage ? 1.3f : 0.55f, "forest");
                    crop.GetComponentInChildren<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            // 울타리(서쪽 문 하나): 높이 약 0.5
            const float fence = 0.9f, step = 1.15f * fence;
            for (float z = rect.yMin + step / 2; z < rect.yMax; z += step)
            {
                bool gate = Mathf.Abs(z - 9.9f) < step / 2;
                Model(root, gate ? "Medieval/fence_wood_straight_gate" : "Medieval/fence_wood_straight", new Vector3(rect.xMin - 0.25f - 1.0f * fence, 0, z), 0, fence, "medieval");
                Model(root, "Medieval/fence_wood_straight", new Vector3(rect.xMax + 0.25f - 1.0f * fence, 0, z), 0, fence, "medieval");
            }
            Model(root, "Medieval/sack", new Vector3(18.6f, 0, 12.7f), 30, _data.scale.medieval * 1.4f, "medieval");
        }

        static void BuildNature(Transform world)
        {
            var root = Group(world, "Nature");
            float fs = _data.scale.forest;
            // 나무: 북·서 가장자리와 남동 모서리. 늦가을이라 잎 진 나무를 섞는다
            var trees = new (string, Vector3, float)[]
            {
                ("Tree_1_A", new Vector3(1.4f, 0, 17.8f), 0), ("Tree_3_A", new Vector3(4.5f, 0, 18.4f), 40), ("Tree_Bare_1_A", new Vector3(7.6f, 0, 17.0f), 10),
                ("Tree_2_A", new Vector3(9.5f, 0, 18.6f), 70), ("Tree_4_A", new Vector3(15.5f, 0, 18.2f), 0), ("Tree_1_A", new Vector3(19.0f, 0, 17.5f), 120),
                ("Tree_3_A", new Vector3(23.6f, 0, 18.0f), 200), ("Tree_Bare_1_A", new Vector3(26.5f, 0, 15.8f), 50), ("Tree_2_A", new Vector3(1.2f, 0, 13.5f), 90),
                ("Tree_Bare_1_A", new Vector3(1.0f, 0, 8.6f), 160), ("Tree_4_A", new Vector3(1.6f, 0, 4.0f), 30), ("Tree_1_A", new Vector3(26.4f, 0, 2.0f), 0),
                ("Tree_3_A", new Vector3(23.5f, 0, 1.6f), 130), ("Tree_Bare_1_A", new Vector3(17.5f, 0, 2.3f), 80),
            };
            foreach (var (id, p, rot) in trees) Model(root, "Forest/" + id + "_Color1", p, rot, fs * (0.8f + (p.x * 7 % 3) * 0.1f), "forest");
            var rocks = new[] { new Vector3(10.6f, 0, 2.6f), new Vector3(26.2f, 0, 9.5f), new Vector3(6.0f, 0, 15.6f), new Vector3(20.0f, 0, 15.2f) };
            for (int i = 0; i < rocks.Length; i++) Model(root, "Forest/Rock_" + (i % 3 + 1) + "_A_Color1", rocks[i], i * 70, fs * 0.8f, "forest");
            // 덤불·풀 흩뿌리기: 건물·길·밭을 피한다(결정적 해시)
            var avoid = new[] { new Rect(3.6f, 6.0f, 7.8f, 6.4f), new Rect(12.2f, 7.2f, 6.2f, 5.4f), new Rect(18.0f, 6.8f, 5.8f, 6.2f), new Rect(10.8f, -1, 2.8f, 22), new Rect(9.4f, 5.6f, 3.4f, 1.4f) };
            uint s = 2166136261;
            for (int i = 0; i < 140; i++)
            {
                s = (s ^ (uint)i) * 16777619; float x = 0.4f + (s % 10000) / 10000f * (BoardW - 0.8f);
                s = (s ^ 0x9e37u) * 16777619; float z = 0.4f + (s % 10000) / 10000f * (BoardH - 0.8f);
                var p = new Vector2(x, z);
                if (avoid.Any(a => a.Contains(p))) continue;
                int kind = (int)(s % 7);
                string id = kind switch { 0 => "Bush_1_A", 1 => "Bush_2_A", 2 => "Bush_3_A", 3 => "Grass_1_C", _ => "Grass_1_A" };
                var m = Model(root, "Forest/" + id + "_Color1", new Vector3(x, 0, z), s % 360, fs * (kind <= 2 ? 0.7f : 0.8f), "forest");
                if (kind > 2) m.GetComponentInChildren<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>연출 지점(05 장면 축소판). 회전 = 그 자리에서 바라보는 방향.</summary>
        static Transform BuildAnchors(Transform world)
        {
            var root = Group(world, "Anchors");
            void A(string name, float x, float z, float yaw)
            {
                var t = new GameObject(name).transform;
                t.SetParent(root, false);
                t.position = new Vector3(x, 0.12f, z);
                t.rotation = Quaternion.Euler(0, yaw, 0);
            }
            A("field_work", 21.0f, 9.6f, 215);
            A("field_gate", 18.2f, 9.9f, 270);
            A("smithy_front", 12.6f, 10.0f, 90);
            A("anvil_work", 15.0f, 10.45f, 180);
            A("path_mid", 12.0f, 7.2f, 225);
            A("canteen_door", 9.5f, 6.3f, 0);
            A("canteen_in", 9.5f, 7.6f, 270);
            A("garon_seat_front", 5.6f, 7.45f, 0);
            float seatZ = 7.95f + _data.seat.back;
            A("garon_seat", 5.6f, seatZ, 0);
            A("hearth_work", 6.2f, 10.75f, 0);
            A("hearth_front", 7.4f, 9.9f, 200);
            A("mira_serve", 5.6f, 9.75f, 180);
            // 앉은 자리 높이 보정
            root.Find("garon_seat").position += Vector3.up * _data.seat.up;
            return root;
        }

        static Light[] BuildLamps(Transform world, List<Renderer> glows)
        {
            var root = Group(world, "Lamps");
            var lamps = new List<Light>();
            var post = Mat("timber", "#5e4232");
            void Lantern(Vector3 p, float range, float intensity)
            {
                var pole = Box(root, "Pole", p + new Vector3(0, 0.6f, 0), new Vector3(0.07f, 1.2f, 0.07f), post);
                var g = Box(root, "Lantern", p + new Vector3(0, 1.25f, 0), new Vector3(0.16f, 0.2f, 0.16f), Mat("glow_on", "#f3c66a", emission: 2.2f));
                glows.Add(g.GetComponent<Renderer>());
                lamps.Add(PointLight(root, p + new Vector3(0, 1.3f, 0), new Color(1f, 0.72f, 0.4f), range, intensity));
            }
            Lantern(new Vector3(10.4f, 0, 6.1f), 4.5f, 1.6f);
            Lantern(new Vector3(12.5f, 0, 11.4f), 4.5f, 1.6f);
            Lantern(new Vector3(18.4f, 0, 11.2f), 3.5f, 1.2f);
            // 실내 등불(밤에 켜짐)
            lamps.Add(PointLight(root, new Vector3(7.2f, 1.4f, 9.2f), new Color(1f, 0.75f, 0.45f), 5f, 1.4f));
            // 창: 밤에 따뜻하게 빛난다
            foreach (var b in world.GetComponentsInChildren<DioramaBuilding>())
                foreach (var g in b.NightLights) glows.Add(g.GetComponent<Renderer>());
            return lamps.ToArray();
        }

        // ───────────────────────────── 화덕·모루·화로(VARCO 자리) ─────────────────────────────

        /// <summary>VARCO로 만든 모델이 Art3D/Props/{id}/{id}.fbx 또는 .glb에 있으면 그것을, 없으면 도형 자리 표시를 쓴다.</summary>
        static GameObject Varco(string id)
        {
            foreach (var ext in new[] { ".fbx", ".glb", ".obj" })
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{VarcoDir}/{id}/{id}{ext}");
                if (go != null) return go;
            }
            return null;
        }

        static Transform PlaceVarco(Transform parent, string id, Vector3 pos, float yaw, float height)
        {
            var src = Varco(id);
            if (src == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            go.name = id + "_varco";
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            // 크기 1유닛 기준: 높이를 맞추고 피벗을 바닥 가운데로(9.0.9 정리 규칙)
            var bounds = RendererBounds(go);
            float k = bounds.size.y > 1e-4f ? height / bounds.size.y : 1f;
            go.transform.localScale = Vector3.one * k;
            bounds = RendererBounds(go);
            go.transform.position += pos - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var tex = AssetDatabase.FindAssets("t:Texture2D", new[] { $"{VarcoDir}/{id}" }).Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => p.Contains("_pal"));
            if (tex != null)
            {
                var m = Mat("varco_" + id, "#ffffff", AssetDatabase.LoadAssetAtPath<Texture2D>(tex));
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = Enumerable.Repeat(m, r.sharedMaterials.Length).ToArray();
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            return go.transform;
        }

        static void Hearth(Transform parent, Vector3 p)
        {
            var root = Group(parent, "Hearth");
            if (PlaceVarco(root, "hearth", p, 180, 1.3f) == null)
            {
                var stone = Mat("hearth_stone", "#b8b6ab");
                var dark = Mat("hearth_dark", "#2f343c");
                Box(root, "Base", p + new Vector3(0, 0.3f, 0), new Vector3(1.3f, 0.6f, 0.7f), stone);
                Box(root, "Mouth", p + new Vector3(0, 0.32f, -0.3f), new Vector3(0.7f, 0.4f, 0.12f), dark);
                Box(root, "Hood", p + new Vector3(0, 0.95f, 0.05f), new Vector3(1.1f, 0.7f, 0.55f), stone);
                Box(root, "Chimney", p + new Vector3(0, 1.6f, 0.15f), new Vector3(0.5f, 0.8f, 0.4f), stone);
            }
            Box(root, "Fire", p + new Vector3(0, 0.25f, -0.25f), new Vector3(0.4f, 0.16f, 0.12f), Mat("fire", "#d9772e", emission: 3f)).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            PointLight(root, p + new Vector3(0, 0.45f, -0.7f), new Color(1f, 0.55f, 0.25f), 4.5f, 2.2f);
        }

        static void Anvil(Transform parent, Vector3 p, float yaw)
        {
            var root = Group(parent, "Anvil");
            if (PlaceVarco(root, "anvil", p, yaw, 0.72f) != null) return;
            var iron = Mat("iron", "#4a525c");
            var wood = Mat("timber", "#5e4232");
            Box(root, "Stump", p + new Vector3(0, 0.18f, 0), new Vector3(0.42f, 0.36f, 0.42f), wood);
            var top = Box(root, "Top", p + new Vector3(0, 0.46f, 0), new Vector3(0.62f, 0.14f, 0.26f), iron);
            top.rotation = Quaternion.Euler(0, yaw, 0);
            Box(root, "Waist", p + new Vector3(0, 0.38f, 0), new Vector3(0.2f, 0.06f, 0.18f), iron);
        }

        static void Forge(Transform parent, Vector3 p)
        {
            var root = Group(parent, "Forge");
            var stone = Mat("stone_dark", "#6f7880");
            Box(root, "Base", p + new Vector3(0, 0.3f, 0), new Vector3(1.0f, 0.6f, 0.9f), stone);
            Box(root, "Coals", p + new Vector3(0, 0.61f, -0.05f), new Vector3(0.6f, 0.04f, 0.5f), Mat("coals", "#d9772e", emission: 3.5f)).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box(root, "Hood", p + new Vector3(0, 1.35f, 0.15f), new Vector3(0.8f, 0.5f, 0.6f), stone);
            Box(root, "Flue", p + new Vector3(0, 1.85f, 0.2f), new Vector3(0.35f, 0.6f, 0.35f), stone);
            PointLight(root, p + new Vector3(0, 0.9f, -0.5f), new Color(1f, 0.5f, 0.2f), 4f, 2.4f);
        }

        static Transform PlaceBasketOnTable(Transform world)
        {
            var t = Basket(world, "BasketOnTable");
            t.position = new Vector3(5.6f, 0.62f, 8.75f);
            return t;
        }

        /// <summary>빵 바구니(VARCO 자리): 바구니 + 빵 세 덩이.</summary>
        static Transform Basket(Transform parent, string name)
        {
            var root = Group(parent, name);
            var v = Varco("bread_basket");
            if (v != null)
            {
                PlaceVarco(root, "bread_basket", root.position, 0, 0.26f);
                return root;
            }
            var wicker = Mat("wicker", "#c9963f");
            var bread = Mat("bread", "#b8643c");
            LocalBox(root, "Bowl", new Vector3(0, 0.07f, 0), new Vector3(0.36f, 0.14f, 0.26f), wicker);
            LocalBox(root, "Rim", new Vector3(0, 0.15f, 0), new Vector3(0.4f, 0.03f, 0.3f), Mat("timber_light", "#b98a5a"));
            for (int i = 0; i < 3; i++)
            {
                var b = LocalPrim(root, PrimitiveType.Capsule, "Bread" + i, new Vector3(-0.09f + i * 0.09f, 0.19f, 0), new Vector3(0.09f, 0.08f, 0.09f), bread);
                b.localRotation = Quaternion.Euler(90, 20 * i, 0);
            }
            return root;
        }

        // ───────────────────────────── 주민 ─────────────────────────────

        static DioramaResident BuildResident(Transform parent, ResidentData def, AnimatorController controller)
        {
            var go = Body(parent, def.body, def.id, Mat("res_" + def.id, "#ffffff", Tex(Recolored + "/" + def.texture + ".png")), def.hide, controller);
            go.transform.localScale = Vector3.Scale(Vector3.one * _data.scale.character, new Vector3(def.scale[0], def.scale[1], def.scale[2]));
            var r = go.AddComponent<DioramaResident>();
            r.Id = def.id;
            r.DisplayName = def.name;
            ColorUtility.TryParseHtmlString(def.personalColor, out r.PersonalColor);
            r.Animator = go.GetComponent<Animator>();
            r.HandRight = Find(go.transform, "handslot.r");
            r.HandLeft = Find(go.transform, "handslot.l");
            r.Head = Find(go.transform, "head");
            Dress(go, r, def);
            // 들고 다니는 빵 바구니(나르기 때만 보임): 두 손 사이, 가슴 앞
            var chest = Find(go.transform, "chest");
            var basket = Basket(go.transform, "Carried");
            basket.SetPositionAndRotation(chest.position + go.transform.rotation * Vector3.Scale(new Vector3(0, -0.15f, 0.55f), go.transform.lossyScale), go.transform.rotation);
            basket.localScale = Vector3.one / (_data.scale.character * def.scale[0]);
            basket.SetParent(chest, true);
            basket.gameObject.SetActive(false);
            r.Carried = basket;
            return r;
        }

        static GameObject Body(Transform parent, string body, string name, Material mat, string[] hide, AnimatorController controller)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{KayKit}/Characters/{body}.fbx");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = name;
            go.transform.SetParent(parent, false);
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (hide.Contains(smr.name)) { Object.DestroyImmediate(smr.gameObject); continue; }
                smr.sharedMaterial = mat;
                smr.updateWhenOffscreen = false;
            }
            // 손에 쥔 무기 슬롯 기본 모델(KayKit 캐릭터에 붙어 있으면) 제거
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) Object.DestroyImmediate(mf.gameObject);
            var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            return go;
        }

        /// <summary>종족·직무 부품(9.0.4): 머리 부품(밀짚모자·수염·머릿수건), 앞치마, 손 소품. 지금은 도형으로 만든 자리 표시.</summary>
        static void Dress(GameObject go, DioramaResident r, ResidentData def)
        {
            var head = r.Head;
            var headSmr = go.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(s => s.name.EndsWith("_Head"));
            // 머리 크기(모델 원래 단위): 머리 뼈 기준 위쪽 끝과 반지름. 메시 좌표 = 머리 뼈 기준
            float top = 0.85f, rad = 0.45f;
            if (headSmr != null)
            {
                var mb = headSmr.sharedMesh.bounds;
                top = mb.max.y; // 머리 메시는 머리 뼈 높이에 놓인 지역 좌표다(Inspect: Barbarian_Head -0.08..0.97)
                rad = Mathf.Max(mb.extents.x, mb.extents.z);
            }
            Color pc = r.PersonalColor;
            var personal = Mat("personal_" + def.id, ColorUtility.ToHtmlStringRGB(pc).Insert(0, "#"));
            switch (def.hat)
            {
                case "straw":
                {
                    var straw = Mat("straw", "#ead08a");
                    BonePrim(head, PrimitiveType.Cylinder, "HatBrim", new Vector3(0, top - 0.1f, 0), new Vector3(rad * 2.1f, 0.03f, rad * 2.1f), straw);
                    BonePrim(head, PrimitiveType.Cylinder, "HatCrown", new Vector3(0, top + 0.05f, 0), new Vector3(rad * 1.5f, 0.14f, rad * 1.5f), straw);
                    BonePrim(head, PrimitiveType.Cylinder, "HatBand", new Vector3(0, top - 0.02f, 0), new Vector3(rad * 1.53f, 0.05f, rad * 1.53f), personal);
                    // 오크 엄니
                    var tusk = Mat("tusk", "#f3e6c8");
                    BonePrim(head, PrimitiveType.Cube, "TuskL", new Vector3(-0.14f, 0.12f, rad * 0.95f), new Vector3(0.07f, 0.14f, 0.07f), tusk);
                    BonePrim(head, PrimitiveType.Cube, "TuskR", new Vector3(0.14f, 0.12f, rad * 0.95f), new Vector3(0.07f, 0.14f, 0.07f), tusk);
                    break;
                }
                case "beard":
                {
                    var copper = Mat("copper_hair", "#b8643c");
                    BonePrim(head, PrimitiveType.Sphere, "Beard", new Vector3(0, 0.02f, rad * 0.78f), new Vector3(rad * 1.3f, rad * 0.75f, rad * 0.55f), copper);
                    BonePrim(head, PrimitiveType.Capsule, "BraidL", new Vector3(-0.13f, -0.28f, rad * 0.85f), new Vector3(0.11f, 0.17f, 0.11f), copper);
                    BonePrim(head, PrimitiveType.Capsule, "BraidR", new Vector3(0.13f, -0.28f, rad * 0.85f), new Vector3(0.11f, 0.17f, 0.11f), copper);
                    BonePrim(head, PrimitiveType.Sphere, "BeadL", new Vector3(-0.13f, -0.42f, rad * 0.85f), Vector3.one * 0.08f, personal);
                    BonePrim(head, PrimitiveType.Sphere, "BeadR", new Vector3(0.13f, -0.42f, rad * 0.85f), Vector3.one * 0.08f, personal);
                    break;
                }
                case "scarf":
                {
                    BonePrim(head, PrimitiveType.Sphere, "Scarf", new Vector3(0, top * 0.74f, -0.05f), new Vector3(rad * 1.62f, top * 0.5f, rad * 1.62f), personal);
                    BonePrim(head, PrimitiveType.Sphere, "Knot", new Vector3(0, top * 0.55f, -rad * 1.0f), new Vector3(0.2f, 0.15f, 0.15f), personal);
                    break;
                }
            }
            // 표정(9.0.4 표정 6종 중 우선 2종): 기쁨 = 볼 홍조 + 웃는 입, 슬픔 = 눈물 + 처진 입
            var happy = new GameObject("Expr_happy").transform;
            happy.SetParent(head, false);
            var sad = new GameObject("Expr_sad").transform;
            sad.SetParent(head, false);
            var blush = Mat("blush", "#c7766a");
            var ink = Mat("ink", "#3b2a20");
            var tear = Mat("tear", "#8fb3c8");
            float fz = rad * 0.97f;
            foreach (float sx in new[] { -1f, 1f })
                BonePrim(head, PrimitiveType.Sphere, "Cheek", new Vector3(sx * rad * 0.55f, top * 0.3f, fz * 0.93f), new Vector3(0.16f, 0.1f, 0.05f), blush).SetParent(happy, true);
            BonePrim(head, PrimitiveType.Cube, "Smile", new Vector3(0, top * 0.2f, fz), new Vector3(0.16f, 0.035f, 0.03f), ink).SetParent(happy, true);
            foreach (float sx in new[] { -1f, 1f })
                BonePrim(head, PrimitiveType.Cube, "SmileEnd", new Vector3(sx * 0.09f, top * 0.23f, fz * 0.99f), new Vector3(0.04f, 0.06f, 0.03f), ink).SetParent(happy, true);
            BonePrim(head, PrimitiveType.Capsule, "Tear", new Vector3(rad * 0.38f, top * 0.25f, fz * 0.98f), new Vector3(0.05f, 0.07f, 0.05f), tear).SetParent(sad, true);
            BonePrim(head, PrimitiveType.Cube, "Frown", new Vector3(0, top * 0.17f, fz), new Vector3(0.14f, 0.03f, 0.03f), ink).SetParent(sad, true);
            happy.gameObject.SetActive(false);
            sad.gameObject.SetActive(false);
            r.ExpressionParts = new[] { null, happy.gameObject, sad.gameObject };

            var chest = Find(go.transform, "chest");
            if (def.id != "garon")
            {
                var apron = Mat(def.id == "bron" ? "apron_leather" : "apron_cream", def.id == "bron" ? "#5e4232" : "#ead08a");
                // 앞치마: 가슴 앞에서 무릎까지
                var hips = Find(go.transform, "hips");
                BonePrim(hips, PrimitiveType.Cube, "Apron", new Vector3(0, -0.06f, 0.3f), new Vector3(0.5f, 0.46f, 0.03f), apron);
            }
            else
            {
                BonePrim(chest, PrimitiveType.Cube, "Strap", new Vector3(0, 0.0f, 0.3f), new Vector3(0.12f, 0.45f, 0.03f), personal).Rotate(0, 0, 35, Space.Self);
            }
            // 손 소품(오른손 슬롯)
            var hand = r.HandRight;
            var wood = Mat("timber_light", "#b98a5a");
            var iron = Mat("iron", "#4a525c");
            switch (def.tool)
            {
                case "hammer":
                    LocalPrim(hand, PrimitiveType.Cylinder, "Handle", new Vector3(0, 0.12f, 0), new Vector3(0.06f, 0.2f, 0.06f), wood);
                    LocalBox(hand, "Head", new Vector3(0, 0.34f, 0), new Vector3(0.24f, 0.12f, 0.12f), iron);
                    break;
                case "pitchfork":
                    LocalPrim(hand, PrimitiveType.Cylinder, "Shaft", new Vector3(0, 0.15f, 0), new Vector3(0.05f, 0.75f, 0.05f), wood);
                    for (int i = -1; i <= 1; i++)
                        LocalBox(hand, "Tine" + i, new Vector3(i * 0.07f, 0.98f, 0), new Vector3(0.025f, 0.22f, 0.025f), iron);
                    LocalBox(hand, "Bar", new Vector3(0, 0.88f, 0), new Vector3(0.18f, 0.03f, 0.03f), iron);
                    break;
                case "ladle":
                    LocalPrim(hand, PrimitiveType.Cylinder, "Stick", new Vector3(0, 0.15f, 0), new Vector3(0.035f, 0.18f, 0.035f), wood);
                    LocalPrim(hand, PrimitiveType.Sphere, "Cup", new Vector3(0, 0.34f, 0.03f), new Vector3(0.12f, 0.07f, 0.12f), wood);
                    break;
            }
        }

        static GameObject BuildEnemyTemplate(Transform parent, AnimatorController controller)
        {
            var go = Body(parent, "Knight", "EnemyTemplate", Mat("res_enemy", "#ffffff", Tex(Recolored + "/enemy_pal.png")), new[] { "Knight_Cape" }, controller);
            go.transform.localScale = Vector3.one * _data.scale.character;
            var r = go.AddComponent<DioramaResident>();
            r.Id = "enemy";
            r.DisplayName = "적";
            r.Animator = go.GetComponent<Animator>();
            r.Head = Find(go.transform, "head");
            go.transform.position = new Vector3(1, 0, 1);
            go.SetActive(false);
            return go;
        }

        // ───────────────────────────── 애니메이터 ─────────────────────────────

        /// <summary>
        /// 동작 표(diorama.json motions)에서 공유 애니메이터를 만든다. 상태 이름 = 동작 id.
        /// base 층(온몸) + arms 층(가슴 위만, 걷기·앉기 위에 나르기·먹기·말하기를 겹친다).
        /// </summary>
        static AnimatorController BuildController()
        {
            string path = GenDir + "/Resident.controller";
            AssetDatabase.DeleteAsset(path);
            var clips = AssetDatabase.FindAssets("t:Model", new[] { KayKit + "/Animations" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .SelectMany(p => AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>())
                .Where(c => !c.name.StartsWith("__preview"))
                .GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            ac.AddLayer("arms");
            var layers = ac.layers;
            layers[1].avatarMask = ArmsMask();
            layers[1].defaultWeight = 0;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            ac.layers = layers;
            var baseSm = ac.layers[0].stateMachine;
            var armsSm = ac.layers[1].stateMachine;
            armsSm.AddState("none");
            foreach (var m in _data.motions)
            {
                if (!clips.TryGetValue(m.clip, out var clip))
                {
                    Debug.LogError($"[Diorama] 클립 없음: {m.clip} (동작 {m.id})");
                    continue;
                }
                var st = (m.layer == "arms" ? armsSm : baseSm).AddState(m.id);
                st.motion = clip;
                if (m.id == "idle") baseSm.defaultState = st;
            }
            Debug.Log($"[Diorama] 애니메이터: 동작 {_data.motions.Count}개 (클립 {clips.Count}개 중)");
            return ac;
        }

        static AvatarMask ArmsMask()
        {
            string path = GenDir + "/ArmsMask.mask";
            AssetDatabase.DeleteAsset(path);
            var mask = new AvatarMask();
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{KayKit}/Characters/Barbarian.fbx");
            mask.AddTransformPath(src.transform, true);
            for (int i = 0; i < mask.transformCount; i++)
            {
                string p = mask.GetTransformPath(i);
                bool arms = p.Contains("/chest/upperarm") || p.EndsWith("/chest/head") || p.Contains("/chest/head/");
                mask.SetTransformActive(i, arms);
            }
            AssetDatabase.CreateAsset(mask, path);
            return mask;
        }

        // ───────────────────────────── 빛·카메라·후처리·HUD ─────────────────────────────

        static Light BuildSun()
        {
            var go = new GameObject("Sun");
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.85f;
            l.shadowBias = 0.03f;
            l.shadowNormalBias = 0.3f;
            return l;
        }

        static Light PointLight(Transform parent, Vector3 p, Color c, float range, float intensity)
        {
            var go = new GameObject("PointLight");
            go.transform.SetParent(parent, false);
            go.transform.position = p;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }

        static DioramaCamera BuildCamera(int rendererIndex, Volume volume)
        {
            var go = new GameObject("Camera");
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.86f, 0.80f, 0.68f);
            cam.allowHDR = true;
            var extra = go.AddComponent<UniversalAdditionalCameraData>();
            extra.SetRenderer(rendererIndex);
            extra.renderPostProcessing = true;
            extra.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            extra.antialiasingQuality = AntialiasingQuality.High;
            extra.requiresDepthTexture = true;
            var rig = go.AddComponent<DioramaCamera>();
            rig.Config = _data.camera;
            rig.Bounds = new Rect(2, 2, BoardW - 4, BoardH - 4);
            rig.Target = new Vector3(13.5f, 0, 9.4f);
            rig.Yaw = 25f;
            rig.PostVolume = volume;
            go.AddComponent<DioramaBackground>();
            return rig;
        }

        static Volume BuildVolume()
        {
            string path = GenDir + "/DioramaPost.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.15f);
            ca.contrast.Override(10f);
            ca.saturation.Override(4f);
            ca.colorFilter.Override(new Color(1f, 0.97f, 0.93f));
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.93f, 0.97f, 1.10f, 0f));   // 그림자는 푸른 쪽
            smh.highlights.Override(new Vector4(1.06f, 1.01f, 0.93f, 0f)); // 밝은 곳은 호박색 쪽
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.45f);
            bloom.scatter.Override(0.65f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.24f);
            vig.smoothness.Override(0.5f);
            vig.color.Override(new Color(0.23f, 0.16f, 0.12f));
            var dof = profile.Add<DepthOfField>(true);
            dof.mode.Override(DepthOfFieldMode.Bokeh);
            dof.focusDistance.Override(22f);
            dof.focalLength.Override(150f);
            dof.aperture.Override(5.6f);
            var lut = profile.Add<ColorLookup>(true);
            lut.texture.Override(MakeLut());
            lut.contribution.Override(0.6f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            var go = new GameObject("PostVolume");
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.sharedProfile = profile;
            return v;
        }

        static DioramaHud BuildHud(Camera cam)
        {
            var go = new GameObject("Hud", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            var hud = go.AddComponent<DioramaHud>();
            hud.Canvas = canvas;
            hud.Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hud.BubbleSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art3D/UI/bubble.png");
            hud.CircleSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art3D/UI/circle.png");
            hud.MotiveIcons = new[]
            {
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art3D/UI/motive_hunger.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art3D/UI/motive_social.png"),
            };
            hud.Status = HudText(go.transform, "Status", new Vector2(0, 1), new Vector2(24, -20), 20, TextAnchor.UpperLeft);
            hud.Help = HudText(go.transform, "Help", new Vector2(0, 0), new Vector2(24, 24), 18, TextAnchor.LowerLeft);
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            return hud;
        }

        static Text HudText(Transform parent, string name, Vector2 anchor, Vector2 pos, int size, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(1300, 120);
            var t = go.GetComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.alignment = align;
            t.color = new Color(0.97f, 0.94f, 0.86f);
            go.GetComponent<Shadow>().effectColor = new Color(0.1f, 0.07f, 0.05f, 0.8f);
            return t;
        }

        // ───────────────────────────── 렌더러(SSAO·부드러운 그림자) ─────────────────────────────

        static int EnsureRenderer()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<UniversalRendererData>();
                data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                AssetDatabase.CreateAsset(data, RendererPath);
                var ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ssao.name = "SSAO";
                AssetDatabase.AddObjectToAsset(ssao, data);
                data.rendererFeatures.Add(ssao);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out _, out long localId);
                var so = new SerializedObject(data);
                var map = so.FindProperty("m_RendererFeatureMap");
                map.arraySize = 1;
                map.GetArrayElementAtIndex(0).longValue = localId;
                so.ApplyModifiedPropertiesWithoutUndo();
                var sso = new SerializedObject(ssao);
                SetFloat(sso, "m_Settings.Intensity", 1.6f);
                SetFloat(sso, "m_Settings.Radius", 0.35f);
                SetFloat(sso, "m_Settings.DirectLightingStrength", 0.3f);
                sso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssets();
            }
            var pipeline = (GraphicsSettings.defaultRenderPipeline ?? QualitySettings.renderPipeline) as UniversalRenderPipelineAsset;
            if (pipeline == null) throw new InvalidOperationException("URP 파이프라인 자산을 찾지 못했습니다");
            var pso = new SerializedObject(pipeline);
            // 부드러운 그림자(9.0.3). 2D 렌더러(게임 기본 화면)는 이 값을 쓰지 않는다
            pso.FindProperty("m_SoftShadowsSupported").boolValue = true;
            var list = pso.FindProperty("m_RendererDataList");
            int index = -1;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == data) index = i;
            if (index < 0)
            {
                list.arraySize++;
                index = list.arraySize - 1;
                list.GetArrayElementAtIndex(index).objectReferenceValue = data;
            }
            pso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            AssetDatabase.SaveAssets();
            return index;
        }

        static void SetFloat(SerializedObject so, string path, float v)
        {
            var p = so.FindProperty(path);
            if (p != null) p.floatValue = v;
            else Debug.LogWarning("[Diorama] 속성 없음 " + path);
        }

        static void SetupUiImport()
        {
            foreach (var name in new[] { "bubble", "circle", "motive_hunger", "motive_social" })
            {
                string p = $"Assets/Art3D/UI/{name}.png";
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp == null) continue;
                var want = name == "bubble" ? new Vector4(22, 22, 22, 22) : Vector4.zero;
                if (imp.textureType == TextureImporterType.Sprite && imp.spriteBorder == want) continue;
                imp.textureType = TextureImporterType.Sprite;
                imp.alphaIsTransparency = true;
                imp.spriteBorder = want;
                imp.SaveAndReimport();
            }
        }
    }
}
