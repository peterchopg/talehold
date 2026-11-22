using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Proto.Diorama;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 2차 아트 시험(docs/art/scouring-trial-2.md, 09 9.0.3 "땅"): 1차 장면 위에
    /// 칠한 지형(섞임 지도 4층) + 풀·꽃 흩뿌리기 + 숲 띠 + 절제된 후처리를 얹는다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.BuildTrial2 -quit
    /// 에셋이 Assets/Art3D/Trial2 에 있으면 그것을 쓰고, 없으면 임시(KayKit·생성 텍스처)로 채운다.
    /// </summary>
    public static partial class DioramaTools
    {
        const string T2Dir = "Assets/Talehold/Proto/Trial2";
        const string T2Scene = T2Dir + "/Trial2.unity";
        const string T2Gen = T2Dir + "/Generated";
        const string T2Art = "Assets/Art3D/Trial2";
        /// <summary>2차 장면 수치(1차 diorama.json 복사본. 카메라 기울기 32°/40°/52°는 09 9.0.2에 반영됨).</summary>
        const string T2Json = T2Dir + "/diorama_trial2.json";

        // 지형 범위: 마을 판(0..BoardW, 0..BoardH)을 가운데 두고 사방으로 숲 띠
        const float TOx = -22f, TOz = -14f, TW = 72f, TH = 62f, TerrainBase = 0.6f, TerrainHeight = 6f;
        const int AlphaRes = 512, DetailRes = 256, HeightRes = 257;

        static readonly Vector2[] PathPts =
        {
            new Vector2(12.4f, -6f), new Vector2(12.4f, -0.2f), new Vector2(12.1f, 3f), new Vector2(12.0f, 6.5f),
            new Vector2(12.2f, 10f), new Vector2(12.0f, 14f), new Vector2(12.4f, 20.2f), new Vector2(13.2f, 26f),
        };
        static readonly (Vector2 a, Vector2 b, float w)[] PathBranches =
        {
            (new Vector2(9.6f, 6.3f), new Vector2(12.0f, 6.4f), 0.75f),   // 식당 문
            (new Vector2(12.2f, 10.0f), new Vector2(13.4f, 10.0f), 0.7f), // 대장간 문
            (new Vector2(12.2f, 9.6f), new Vector2(18.8f, 9.9f), 0.55f),  // 밭 문으로 가는 오솔길
        };
        static readonly Rect FieldRect = new Rect(19.0f, 5.6f, 6.4f, 7.4f); // 2b: 원안처럼 밭을 넓힌다
        static readonly Rect SmithyYard = new Rect(12.4f, 6.6f, 6.0f, 6.4f);
        static readonly Rect[] Footprints = { new Rect(3.6f, 6.6f, 7.8f, 5.8f), new Rect(12.6f, 7.6f, 5.8f, 4.8f) };

        [MenuItem("Talehold/2차 아트 시험/장면 만들기")]
        public static void BuildTrial2()
        {
            AssetDatabase.Refresh();
            EnsureFolder(GenDir);
            EnsureFolder(T2Gen);
            _data = DioramaData.Parse(File.ReadAllText(T2Json));
            Mats.Clear();
            ExtractVarcoTextures();
            int rendererIndex = EnsureRenderer();
            SetupUiImport();
            var controller = BuildController();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var world = new GameObject("Trial2").transform;

            var weights = BuildPaintedTerrain(world);
            var buildings = new List<DioramaBuilding> { BuildCanteen(world), BuildSmithy(world) };
            BuildField(world);
            BuildForestRing(world);
            BuildScatter(world);
            BuildYardProps(world);
            BuildVarcoLayer(world, buildings);
            var anchors = BuildAnchors(world);
            var glows = new List<Renderer>();
            var lamps = BuildLamps(world, glows).Concat(BuildDress(world)).ToArray();

            var residentsRoot = new GameObject("Residents").transform;
            residentsRoot.SetParent(world, false);
            var residents = _data.residents.Select(r => BuildResident(residentsRoot, r, controller)).ToArray();
            var enemy = BuildEnemyTemplate(residentsRoot, controller);
            PrepareTrial2Animations();
            var t2 = BuildVarcoResidents(world);
            if (t2.Count > 0) foreach (var r in residents) r.gameObject.SetActive(false);
            PoseWorkScene(world, t2);
            GiveTools(t2);
            BuildVarcoCrowd(world, t2);

            var sun = BuildSun();
            var volume = BuildVolumeTrial2();
            var cam = BuildCamera(rendererIndex, volume);
            var hud = BuildHud(cam.GetComponent<Camera>());
            cam.GetComponent<Camera>().backgroundColor = new Color(0.16f, 0.19f, 0.14f);

            var sky = new GameObject("Sky").AddComponent<DioramaSky>();
            sky.Sun = sun;
            sky.Lamps = lamps;
            sky.LampGlows = glows.ToArray();
            sky.GlowOn = Mat("glow_on", "#f3c66a", emission: 2.2f);
            sky.GlowOff = Mat("glow_off", "#4a525c");
            sky.Hour = _data.time.start;
            sky.NightSwaps = CollectNightSwaps(world);
            cam.GetComponent<DioramaBackground>().Sky = sky;

            var director = new GameObject("Director").AddComponent<DioramaDirector>();
            director.DataJson = AssetDatabase.LoadAssetAtPath<TextAsset>(T2Json);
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

            director.Init();
            sky.Apply();
            cam.SetZoomImmediate(cam.DefaultZoom01);
            cam.Apply();
            director.PlaceStart();
            foreach (var b in buildings) b.Tick(10f);
            foreach (var r in residents) r.Pose(r.BaseMotion, "", 0.3f);

            EditorSceneManager.SaveScene(scene, T2Scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Trial2] 장면 저장: {T2Scene}. 빈 풀밭 비율(마을 판) {weights:P0}");
        }

        // ───────────────────────────── 지형 ─────────────────────────────

        /// <summary>섞임 지도 4층(짧은 풀·짙은 풀·흙·밭흙) + 높낮이 + 흩뿌리기. 반환: 마을 판 안에서 "짧은 풀이 지배적인" 칸 비율.</summary>
        static float BuildPaintedTerrain(Transform world)
        {
            string tdPath = T2Gen + "/Terrain.asset";
            AssetDatabase.DeleteAsset(tdPath);
            var td = new TerrainData { heightmapResolution = HeightRes, alphamapResolution = AlphaRes, baseMapResolution = 512 };
            td.SetDetailResolution(DetailRes, 16);
            td.size = new Vector3(TW, TerrainHeight, TH);
            AssetDatabase.CreateAsset(td, tdPath); // 섞임 지도·디테일은 자산이 된 뒤에 넣어야 하위 자산으로 저장된다

            // 높낮이: 마을 판(+2칸)은 평평(y=0), 밖으로 갈수록 완만한 언덕
            var h = new float[HeightRes, HeightRes];
            var flat = Expand(new Rect(0, 0, BoardW, BoardH), 2f);
            for (int z = 0; z < HeightRes; z++)
                for (int x = 0; x < HeightRes; x++)
                {
                    var p = new Vector2(TOx + x / (float)(HeightRes - 1) * TW, TOz + z / (float)(HeightRes - 1) * TH);
                    float d = OutsideDist(flat, p);
                    float hill = d <= 0 ? 0 : Smooth(0, 1, d / 9f) * (0.5f + 0.9f * Mathf.PerlinNoise(p.x * 0.09f + 3, p.y * 0.09f + 7)) * 1.8f;
                    h[z, x] = (TerrainBase + hill) / TerrainHeight;
                }
            td.SetHeights(0, 0, h);

            td.terrainLayers = new[]
            {
                GroundLayer("grass", new[] { "#7f9a3e", "#93a64a", "#86993f", "#a7a957", "#6f8a38" }, 11, 6.0f),
                GroundLayer("darkgrass", new[] { "#4d6a2c", "#5b7531", "#435f28", "#66803a" }, 17, 5.0f),
                GroundLayer("dirt", new[] { "#a57a4f", "#b48a5c", "#97704a", "#c0a072", "#8c6a48" }, 23, 4.0f),
                GroundLayer("soil", new[] { "#6e4a31", "#7a5338", "#5f412c", "#865d3e" }, 29, 3.0f),
            };

            var a = new float[AlphaRes, AlphaRes, 4];
            int villageCells = 0, grassCells = 0;
            for (int z = 0; z < AlphaRes; z++)
                for (int x = 0; x < AlphaRes; x++)
                {
                    var p = new Vector2(TOx + (x + 0.5f) / AlphaRes * TW, TOz + (z + 0.5f) / AlphaRes * TH);
                    var w = SplatWeights(p);
                    for (int i = 0; i < 4; i++) a[z, x, i] = w[i];
                    if (p.x >= 0 && p.x <= BoardW && p.y >= 0 && p.y <= BoardH && !Footprints.Any(f => f.Contains(p)))
                    {
                        villageCells++;
                        if (w[0] > 0.6f) grassCells++;
                    }
                }
            td.SetAlphamaps(0, 0, a);

            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "PaintedTerrain";
            go.transform.SetParent(world, false);
            go.transform.position = new Vector3(TOx, -TerrainBase, TOz);
            var t = go.GetComponent<Terrain>();
            t.materialTemplate = TerrainMaterial();
            t.drawInstanced = true;
            t.detailObjectDistance = 70f;
            t.detailObjectDensity = 1f;
            t.heightmapPixelError = 3f;
            t.shadowCastingMode = ShadowCastingMode.On;
            Object.DestroyImmediate(go.GetComponent<TerrainCollider>());
            return villageCells == 0 ? 0 : grassCells / (float)villageCells;
        }

        /// <summary>한 점의 섞임 가중치 [짧은 풀, 짙은 풀, 흙, 밭흙] (합 1).</summary>
        static float[] SplatWeights(Vector2 p)
        {
            float n1 = Mathf.PerlinNoise(p.x * 0.33f + 11.3f, p.y * 0.33f + 4.1f);
            float n2 = Mathf.PerlinNoise(p.x * 1.6f + 2.7f, p.y * 1.6f + 9.9f);
            float n3 = Mathf.PerlinNoise(p.x * 4.1f + 7.7f, p.y * 4.1f + 1.3f);
            var w = new float[] { 1, 0, 0, 0 };

            // 짙은 풀: 마을 밖으로 갈수록 + 마을 안 얼룩
            float out_ = OutsideDist(Expand(new Rect(0, 0, BoardW, BoardH), -1.5f), p);
            float dark = Smooth(0, 1, (out_ + (n1 - 0.5f) * 5f) / 4f);
            dark = Mathf.Max(dark, Smooth(0.62f, 0.8f, n1) * 0.7f);
            Blend(w, 1, dark);

            // 흙: 길(굽은 폭) + 갈래길 + 대장간 마당 + 식당 문 앞
            float dirt = 0;
            float width = 0.8f + 0.35f * (n2 - 0.5f);
            dirt = Mathf.Max(dirt, Band(PolylineDist(PathPts, p), width, 0.45f, n3));
            foreach (var (pa, pb, bw) in PathBranches)
                dirt = Mathf.Max(dirt, Band(SegDist(pa, pb, p), bw + 0.25f * (n2 - 0.5f), 0.4f, n3));
            float yard = 1f - Smooth(-0.2f, 0.9f, RectSd(SmithyYard, p) + (n2 - 0.5f) * 1.4f);
            dirt = Mathf.Max(dirt, yard * (0.75f + 0.25f * n3));
            dirt = Mathf.Max(dirt, 1f - Smooth(0.6f, 1.6f, Vector2.Distance(p, new Vector2(9.8f, 6.0f)) + (n2 - 0.5f)));
            Blend(w, 2, dirt);

            // 밭흙: 밭 사각형, 가장자리를 흐림
            float soil = 1f - Smooth(-0.15f, 0.35f, RectSd(FieldRect, p) + (n3 - 0.5f) * 0.3f);
            Blend(w, 3, soil);
            return w;
        }

        /// <summary>GLSL smoothstep(e0, e1, x). Mathf.SmoothStep은 보간이라 경계 함수로 쓰면 안 된다.</summary>
        static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3 - 2 * t);
        }

        static float Band(float d, float width, float soft, float n) => 1f - Smooth(width - soft * 0.5f, width + soft, d + (n - 0.5f) * 0.25f);

        static void Blend(float[] w, int layer, float amount)
        {
            amount = Mathf.Clamp01(amount);
            for (int i = 0; i < w.Length; i++) w[i] *= 1 - amount;
            w[layer] += amount;
        }

        static float PolylineDist(Vector2[] pts, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < pts.Length - 1; i++) best = Mathf.Min(best, SegDist(pts[i], pts[i + 1], p));
            return best;
        }

        static float SegDist(Vector2 a, Vector2 b, Vector2 p)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>사각형 부호 거리(안쪽 음수).</summary>
        static float RectSd(Rect r, Vector2 p)
        {
            var d = new Vector2(Mathf.Abs(p.x - r.center.x) - r.width / 2, Mathf.Abs(p.y - r.center.y) - r.height / 2);
            return new Vector2(Mathf.Max(d.x, 0), Mathf.Max(d.y, 0)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0);
        }

        static float OutsideDist(Rect r, Vector2 p) => Mathf.Max(0, RectSd(r, p));

        static Rect Expand(Rect r, float m) => new Rect(r.x - m, r.y - m, r.width + 2 * m, r.height + 2 * m);

        /// <summary>지형 층: Assets/Art3D/Trial2/Ground/{id}.png(칠한 텍스처)가 있으면 그것, 없으면 생성 텍스처. 마스크 B = 높이(밝기).</summary>
        static TerrainLayer GroundLayer(string id, string[] fallbackHexes, int seed, float tile)
        {
            string art = $"{T2Art}/Ground/{id}.png";
            var diffuse = AssetDatabase.LoadAssetAtPath<Texture2D>(art);
            if (diffuse == null) diffuse = GroundTexture("t2_ground_" + id, fallbackHexes, seed);
            MakeReadable(diffuse);
            var mask = HeightMask(diffuse, id);
            string path = $"{T2Gen}/Layer_{id}.terrainlayer";
            AssetDatabase.DeleteAsset(path);
            var layer = new TerrainLayer
            {
                diffuseTexture = diffuse,
                maskMapTexture = mask,
                tileSize = new Vector2(tile, tile),
                metallic = 0,
                smoothness = 0,
            };
            AssetDatabase.CreateAsset(layer, path);
            return layer;
        }

        static void MakeReadable(Texture2D t)
        {
            var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;
            if (imp == null || (imp.isReadable && imp.wrapMode == TextureWrapMode.Repeat)) return;
            imp.isReadable = true;
            imp.wrapMode = TextureWrapMode.Repeat; // 지형 층은 반복해야 한다
            imp.SaveAndReimport();
        }

        /// <summary>URP 지형 마스크: R 금속 0, G 가림 1, B 높이(밝기), A 매끈함 0.</summary>
        static Texture2D HeightMask(Texture2D src, string id)
        {
            int w = src.width, hgt = src.height;
            var px = src.GetPixels();
            var outPx = new Color[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                float l = px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f;
                outPx[i] = new Color(0, 1, Mathf.Clamp01(l * 1.4f), 0);
            }
            var tex = SaveTexture($"{T2Gen}/Mask_{id}.png", w, hgt, outPx, true);
            var imp = AssetImporter.GetAtPath($"{T2Gen}/Mask_{id}.png") as TextureImporter;
            if (imp != null && imp.sRGBTexture) { imp.sRGBTexture = false; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{T2Gen}/Mask_{id}.png") ?? tex;
        }

        static Material TerrainMaterial()
        {
            string path = T2Gen + "/TerrainLit.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetFloat("_EnableHeightBlend", 1f);
            mat.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            mat.SetFloat("_HeightTransition", 0.35f);
            mat.EnableKeyword("_MASKMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ───────────────────────────── 흩뿌리기 (지형 디테일) ─────────────────────────────

        static void PlaceDetails(TerrainData td)
        {
            var protos = new List<DetailPrototype>();
            var maps = new List<int[,]>();
            void Add(string id, string fallbackRel, float minW, float maxW, System.Func<Vector2, float[], float, int> density)
            {
                var prefab = DetailPrefab(id, fallbackRel);
                if (prefab == null) return;
                protos.Add(new DetailPrototype
                {
                    usePrototypeMesh = true,
                    prototype = prefab,
                    renderMode = DetailRenderMode.VertexLit,
                    useInstancing = true,
                    minWidth = minW, maxWidth = maxW, minHeight = minW, maxHeight = maxW,
                    noiseSpread = 0.4f,
                    healthyColor = Color.white, dryColor = new Color(0.92f, 0.88f, 0.78f),
                });
                var m = new int[DetailRes, DetailRes];
                for (int z = 0; z < DetailRes; z++)
                    for (int x = 0; x < DetailRes; x++)
                    {
                        var p = new Vector2(TOx + (x + 0.5f) / DetailRes * TW, TOz + (z + 0.5f) / DetailRes * TH);
                        if (Footprints.Any(f => Expand(f, 0.3f).Contains(p))) continue;
                        float r = Hash01(x, z, protos.Count * 131);
                        m[z, x] = density(p, SplatWeights(p), r);
                    }
                maps.Add(m);
            }

            bool Clear(float[] w) => w[2] < 0.12f && w[3] < 0.1f;
            // 짧은 풀 덩어리: 짧은 풀 위에 드문드문, 길 가장자리에 조금 더
            Add("grass_tuft", "Forest/Grass_1_A_Color1", 0.5f, 0.85f, (p, w, r) => Clear(w) && w[0] > 0.4f && r > 0.86f ? 1 : 0);
            // 키 큰 짙은 풀: 짙은 풀 위, 숲 가장자리에 모임
            Add("grass_tall", "Forest/Grass_2_A_Color1", 0.7f, 1.15f, (p, w, r) => Clear(w) && w[1] > 0.5f && r > 0.8f ? 1 : 0);
            // 꽃·잔풀: 아주 드물게, 길에서 조금 떨어진 곳
            Add("flowers", "Forest/Grass_1_C_Color1", 0.5f, 0.8f, (p, w, r) => Clear(w) && w[0] > 0.5f && r > 0.965f ? 1 : 0);
            // 잔돌: 흙 가장자리
            Add("pebbles", "Forest/Rock_3_A_Color1", 0.12f, 0.22f, (p, w, r) => w[2] > 0.25f && w[2] < 0.8f && r > 0.94f ? 1 : 0);

            td.detailPrototypes = protos.ToArray();
            for (int i = 0; i < maps.Count; i++) td.SetDetailLayer(0, 0, i, maps[i]);
        }

        /// <summary>
        /// 풀·꽃·잔돌 흩뿌리기(09 9.0.3). 지형 디테일은 배치모드 캡처에 그려지지 않아 인스턴싱 오브젝트로 놓는다.
        /// 위치는 섞임 가중치와 고정 해시로 정한다(같은 장면이면 같은 자리).
        /// </summary>
        static void BuildScatter(Transform world)
        {
            var root = Group(world, "Scatter");
            const float step = 0.55f;
            int n = 0;
            for (float z = -3f; z < BoardH + 3f; z += step)
                for (float x = -3f; x < BoardW + 3f; x += step)
                {
                    int ix = Mathf.RoundToInt(x * 100), iz = Mathf.RoundToInt(z * 100);
                    var p = new Vector2(x + (Hash01(ix, iz, 21) - 0.5f) * step, z + (Hash01(ix, iz, 22) - 0.5f) * step);
                    if (Footprints.Any(f => Expand(f, 0.35f).Contains(p))) continue;
                    var w = SplatWeights(p);
                    float r = Hash01(ix, iz, 23);
                    bool clear = w[2] < 0.12f && w[3] < 0.1f;
                    string id = null; float sc = 1f;
                    if (clear && w[1] > 0.45f && r > 0.72f) { id = "grass_tall"; sc = 0.8f + Hash01(ix, iz, 24) * 0.4f; }
                    else if (clear && w[0] > 0.4f && r > 0.88f) { id = "grass_tuft"; sc = 0.6f + Hash01(ix, iz, 24) * 0.4f; }
                    else if (clear && w[0] > 0.5f && r > 0.955f) { id = "flowers"; sc = 0.7f; }
                    else if (w[2] > 0.2f && w[2] < 0.75f && r > 0.93f) { id = "pebbles"; sc = 0.18f + Hash01(ix, iz, 24) * 0.1f; }
                    if (id == null) continue;
                    var prefab = ScatterPrefab(id);
                    if (prefab == null) continue;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    go.transform.SetParent(root, false);
                    go.transform.SetPositionAndRotation(new Vector3(p.x, TerrainY(p), p.y), Quaternion.Euler(0, Hash01(ix, iz, 25) * 360f, 0));
                    go.transform.localScale = Vector3.one * sc * ScatterScale(id);
                    var rend = go.GetComponent<Renderer>();
                    if (rend != null && id != "pebbles") rend.shadowCastingMode = ShadowCastingMode.Off;
                    n++;
                }
            Debug.Log($"[Trial2] 흩뿌리기 {n}개");
        }

        static readonly Dictionary<string, GameObject> ScatterCache = new Dictionary<string, GameObject>();

        static GameObject ScatterPrefab(string id)
        {
            if (ScatterCache.TryGetValue(id, out var p) && p != null) return p;
            string fallback = id switch
            {
                "grass_tall" => "Forest/Grass_2_A_Color1",
                "flowers" => "Forest/Grass_1_C_Color1",
                "pebbles" => "Forest/Rock_3_A_Color1",
                _ => "Forest/Grass_1_A_Color1",
            };
            string varcoId = id == "grass_tall" ? "grass_tuft" : id;
            p = DetailPrefab(id, fallback, varcoId);
            ScatterCache[id] = p;
            return p;
        }

        /// <summary>VARCO 풀 모델은 원래 크기가 다르므로 높이 기준으로 맞춘다(풀 약 0.5).</summary>
        static float ScatterScale(string id)
        {
            var prefab = ScatterCache.TryGetValue(id, out var p) ? p : null;
            var mf = prefab != null ? prefab.GetComponent<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) return 1f;
            float h = mf.sharedMesh.bounds.size.y;
            if (h <= 0.0001f) return 1f;
            float target = id switch { "grass_tall" => 0.42f, "flowers" => 0.3f, "pebbles" => 1.2f, _ => 0.26f };
            return id == "pebbles" ? 1f : target / h;
        }

        static float Hash01(int x, int z, int seed)
        {
            uint h = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(seed * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xffffff) / (float)0x1000000;
        }

        /// <summary>디테일 프리팹(뿌리에 MeshFilter·MeshRenderer). Art3D/Trial2/Nature/{id}.fbx가 있으면 그것, 없으면 KayKit.</summary>
        static GameObject DetailPrefab(string id, string fallbackRel, string varcoId = null)
        {
            string path = $"{T2Gen}/Detail_{id}.prefab";
            var src = VarcoModel($"Nature/{varcoId ?? id}")
                      ?? AssetDatabase.LoadAssetAtPath<GameObject>($"{KayKit}/{fallbackRel}.fbx");
            if (src == null) { Debug.LogWarning("[Trial2] 디테일 모델 없음 " + id); return null; }
            var mf = src.GetComponentInChildren<MeshFilter>();
            var mr = src.GetComponentInChildren<MeshRenderer>();
            if (mf == null || mr == null) return null;
            var go = new GameObject("Detail_" + id);
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            var varcoMat = VarcoMaterial($"Nature/{varcoId ?? id}");
            var orig = varcoMat != null ? varcoMat : src.name.StartsWith("Grass") || src.name.StartsWith("Rock") || src.name.StartsWith("Bush") ? KayKitOriginalMat(fallbackRel) : null;
            var mats = mr.sharedMaterials.Select(mm => orig ?? InstancedCopy(mm)).ToArray();
            r.sharedMaterials = mats;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// <summary>KayKit 팩의 원래 아틀라스(재칠 없음, 9.0.1)를 쓴 인스턴싱 재질. 임시 에셋용.</summary>
        static Material KayKitOriginalMat(string rel)
        {
            string pack = rel.Split('/')[0];
            string texPath = Directory.GetFiles($"{KayKit}/{pack}", "*.png").Select(f => f.Replace('\\', '/')).FirstOrDefault(f => !f.EndsWith(".meta"));
            var m = Mat("orig_" + pack.ToLowerInvariant(), "#ffffff", texPath == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            m.enableInstancing = true;
            return m;
        }

        /// <summary>VARCO FBX는 텍스처를 안에 담아 온다. 아직 꺼내지 않은 FBX만 같은 폴더로 꺼낸다(재질은 코드가 만든다).</summary>
        static void ExtractVarcoTextures()
        {
            if (!Directory.Exists(T2Art)) return;
            foreach (var f in Directory.GetFiles(T2Art, "*.fbx", SearchOption.AllDirectories))
            {
                string path = f.Replace(Path.DirectorySeparatorChar, '/');
                string dir = Path.GetDirectoryName(path).Replace(Path.DirectorySeparatorChar, '/');
                bool has = Directory.GetFiles(dir).Any(x => x.EndsWith(".png") || x.EndsWith(".jpg") || x.EndsWith(".jpeg"));
                if (has) continue;
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                bool ok = imp.ExtractTextures(dir);
                Debug.Log($"[Trial2] 텍스처 꺼내기 {path}: {ok}");
            }
            AssetDatabase.Refresh();
        }

        /// <summary>VARCO 모델: Assets/Art3D/Trial2/{rel}/{이름}.fbx (rel = "Nature/pine" 등).</summary>
        static GameObject VarcoModel(string rel)
        {
            string name = rel.Substring(rel.LastIndexOf('/') + 1);
            return AssetDatabase.LoadAssetAtPath<GameObject>($"{T2Art}/{rel}/{name}.fbx");
        }

        /// <summary>VARCO 모델 폴더의 첫 텍스처로 만든 칠한 질감 재질(재칠 없음, 9.0.1). 없으면 null.</summary>
        static Material VarcoMaterial(string rel)
        {
            string dir = $"{T2Art}/{rel}";
            if (!Directory.Exists(dir)) return null;
            string tex = Directory.GetFiles(dir).Select(f => f.Replace(Path.DirectorySeparatorChar, '/'))
                .Where(f => f.EndsWith(".png") || f.EndsWith(".jpg") || f.EndsWith(".jpeg"))
                .OrderBy(f => f.Contains("normal") || f.Contains("Normal") ? 1 : 0).FirstOrDefault();
            if (tex == null) return null;
            var m = Mat("varco_" + rel.Replace('/', '_'), "#ffffff", AssetDatabase.LoadAssetAtPath<Texture2D>(tex));
            m.enableInstancing = true;
            return m;
        }

        static Material InstancedCopy(Material m)
        {
            if (m == null) return null;
            string path = $"{T2Gen}/Inst_{m.name}.mat";
            var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (copy == null)
            {
                copy = new Material(m) { enableInstancing = true };
                AssetDatabase.CreateAsset(copy, path);
            }
            return copy;
        }

        // ───────────────────────────── 숲 띠·마당 소품 ─────────────────────────────

        static void BuildForestRing(Transform world)
        {
            var root = Group(world, "ForestRing");
            string[] kinds = { "Tree_1_A", "Tree_2_A", "Tree_3_A", "Tree_4_A", "Tree_1_A", "Tree_3_A", "Tree_Bare_1_A" };
            var inner = Expand(new Rect(0, 0, BoardW, BoardH), 0.3f);
            const float step = 2.0f;
            int n = 0;
            for (float z = TOz + 1; z < TOz + TH - 1; z += step)
                for (float x = TOx + 1; x < TOx + TW - 1; x += step)
                {
                    int ix = Mathf.RoundToInt(x * 10), iz = Mathf.RoundToInt(z * 10);
                    var p = new Vector2(x + (Hash01(ix, iz, 1) - 0.5f) * step * 0.9f, z + (Hash01(ix, iz, 2) - 0.5f) * step * 0.9f);
                    float d = OutsideDist(inner, p);
                    if (d <= 0) continue;
                    // 가장자리 가까이는 듬성, 멀어질수록 빽빽(마을 쪽으로 시선을 모은다)
                    float keep = Mathf.Lerp(0.35f, 0.97f, Smooth(0, 1, d / 7f));
                    if (Hash01(ix, iz, 3) > keep) continue;
                    if (PolylineDist(PathPts, p) < 1.6f) continue; // 길은 숲을 뚫고 나간다
                    string kind = kinds[(int)(Hash01(ix, iz, 4) * kinds.Length) % kinds.Length];
                    float y = TerrainY(p);
                    float s = _data.scale.forest * (0.85f + Hash01(ix, iz, 5) * 0.55f) * (1f + Mathf.Clamp01(d / 10f) * 0.35f);
                    string varcoTree = Hash01(ix, iz, 4) < 0.62f ? "Nature/pine" : "Nature/oak";
                    var t = VarcoModel(varcoTree) != null
                        ? PlaceT2(root, varcoTree, new Vector3(p.x, y, p.y), Hash01(ix, iz, 6) * 360f, (varcoTree.EndsWith("pine") ? 4.2f : 3.6f) * (0.8f + Hash01(ix, iz, 5) * 0.5f) * (1f + Mathf.Clamp01(d / 10f) * 0.3f))
                        : ModelRaw(root, "Forest/" + kind + "_Color1", new Vector3(p.x, y, p.y), Hash01(ix, iz, 6) * 360f, s);
                    if (d < 2.5f && Hash01(ix, iz, 7) > 0.6f)
                        ModelRaw(root, "Forest/Bush_" + (1 + (int)(Hash01(ix, iz, 8) * 3)) + "_A_Color1", new Vector3(p.x + 0.8f, y, p.y - 0.6f), Hash01(ix, iz, 9) * 360f, _data.scale.forest * 0.8f);
                    n++;
                }
            // 바위 노두: 언덕 쪽
            for (int i = 0; i < 26; i++)
            {
                var p = new Vector2(TOx + Hash01(i, 91, 10) * TW, TOz + Hash01(i, 92, 11) * TH);
                if (OutsideDist(inner, p) < 3f) continue;
                if (VarcoModel("Nature/rock") != null) PlaceT2(root, "Nature/rock", new Vector3(p.x, TerrainY(p) - 0.1f, p.y), i * 47f, 0.9f + Hash01(i, 93, 12) * 1.1f);
                else ModelRaw(root, "Forest/Rock_" + (1 + i % 3) + "_A_Color1", new Vector3(p.x, TerrainY(p) - 0.1f, p.y), i * 47f, _data.scale.forest * (1.0f + Hash01(i, 93, 12) * 1.2f));
            }
            Debug.Log($"[Trial2] 숲 띠 나무 {n}그루");
        }

        /// <summary>대장간·밭·식당 바깥 소품 묶음(09 9.0.7 소품 밀도). 임시는 KayKit 중세 팩.</summary>
        static void BuildYardProps(Transform world)
        {
            var root = Group(world, "YardProps");
            float ms = _data.scale.medieval;
            var props = new (string, Vector3, float, float)[]
            {
                ("Medieval/barrel", new Vector3(18.1f, 0, 7.2f), 20, 1.0f), ("Medieval/crate", new Vector3(17.4f, 0, 6.9f), 10, 1.0f),
                ("Medieval/wood_pile", new Vector3(3.9f, 0, 5.9f), 90, 1.0f), ("Medieval/barrel", new Vector3(10.9f, 0, 12.6f), 0, 1.0f),
                ("Medieval/sack", new Vector3(23.6f, 0, 12.6f), 40, 1.3f), ("Medieval/crate", new Vector3(23.8f, 0, 7.2f), 30, 0.9f),
                ("Medieval/bucket", new Vector3(18.6f, 0, 8.6f), 0, 1.2f),
            };
            foreach (var (rel, p, yaw, sc) in props)
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>($"{KayKit}/{rel}.fbx") == null) continue;
                Model(root, rel, p, yaw, ms * sc, "medieval");
            }
        }

        /// <summary>
        /// VARCO 층: Art3D/Trial2에 모델이 있으면 1차 임시물을 가리고 그 자리에 칠한 질감 모델을 놓는다.
        /// 건물 외관은 시험의 화풍 비교용이다(실내 걷기는 1차에서 확인, docs/art/scouring-trial-2.md).
        /// </summary>
        static void BuildVarcoLayer(Transform world, List<DioramaBuilding> buildings)
        {
            var root = Group(world, "VarcoLayer");
            void ReplaceBuilding(string id, string rel, Rect r, float yaw, float height)
            {
                if (VarcoModel(rel) == null) return;
                var b = buildings.FirstOrDefault(x => x.Id == id);
                if (b != null) b.gameObject.SetActive(false);
                PlaceT2Fit(root, rel, new Vector3(r.center.x, 0, r.center.y), yaw, new Vector2(r.width, r.height), height);
            }
            foreach (Transform c in world)
                if (c.name == "wheelbarrow" || c.name == "crate_A_big") c.gameObject.SetActive(false);
            ReplaceBuilding("canteen", "Buildings/canteen", new Rect(4, 7, 7, 5), 0, 4.2f); // 2b: 문·창이 남쪽(카메라·길)을 본다
            ReplaceBuilding("smithy", "Buildings/smithy", new Rect(13, 8, 5, 4), 0, 3.6f);
            if (VarcoModel("Props/anvil") != null)
            {
                foreach (Transform c in world.Find("YardProps") ?? world) if (c.parent != world) c.gameObject.SetActive(false);
            }
            var props = new (string rel, Vector3 p, float yaw, float h)[]
            {
                ("Props/anvil", new Vector3(15.4f, 0, 6.85f), 200, 0.6f),
                ("Props/barrel", new Vector3(18.0f, 0, 7.0f), 20, 0.9f),
                ("Props/crate", new Vector3(17.2f, 0, 6.6f), 10, 0.7f),
                ("Props/woodpile", new Vector3(3.6f, 0, 5.9f), 90, 1.0f),
                ("Props/barrel", new Vector3(10.9f, 0, 12.7f), 0, 0.9f),
                ("Props/scarecrow", new Vector3(21.6f, 0, 11.4f), 200, 1.9f),
                ("Props/bucket", new Vector3(18.6f, 0, 8.4f), 0, 0.45f),
                ("Props/crate", new Vector3(26.3f, 0, 6.6f), 30, 0.65f),
                ("Props/woodpile", new Vector3(11.2f, 0, 13.4f), 0, 0.9f),
            };
            foreach (var (rel, p, yaw, h) in props)
                if (VarcoModel(rel) != null) PlaceT2(root, rel, p, yaw, h);
            // 밭 울타리: 1차 KayKit 울타리를 VARCO 울타리 토막으로 바꾼다
            if (VarcoModel("Props/fence") != null)
            {
                var field = world.Find("Field");
                if (field != null) foreach (Transform c in field) if (c.name.StartsWith("fence")) c.gameObject.SetActive(false);
                for (float z = FieldRect.yMin + 0.6f; z < FieldRect.yMax; z += 1.2f)
                {
                    bool gate = Mathf.Abs(z - 9.9f) < 0.6f;
                    if (!gate) PlaceT2Length(root, "Props/fence", new Vector3(FieldRect.xMin - 0.3f, 0, z), 90, 1.2f);
                    PlaceT2Length(root, "Props/fence", new Vector3(FieldRect.xMax + 0.3f, 0, z), 90, 1.2f);
                }
                for (float x = FieldRect.xMin + 0.3f; x < FieldRect.xMax; x += 1.2f)
                {
                    PlaceT2Length(root, "Props/fence", new Vector3(x + 0.3f, 0, FieldRect.yMin - 0.3f), 0, 1.2f);
                    PlaceT2Length(root, "Props/fence", new Vector3(x + 0.3f, 0, FieldRect.yMax + 0.3f), 0, 1.2f);
                }
            }
        }

        /// <summary>VARCO 모델을 높이 기준으로 맞춰 바닥에 세운다.</summary>
        static Transform PlaceT2(Transform parent, string rel, Vector3 pos, float yaw, float height)
        {
            var go = InstantiateVarco(parent, rel);
            if (go == null) return null;
            var b = Bounds(go);
            float s = b.size.y > 0.0001f ? height / b.size.y : 1f;
            return Settle(go, pos, yaw, s);
        }

        /// <summary>바닥 넓이(가로·세로)에 맞추되 높이 상한을 둔다. 건물용.</summary>
        static Transform PlaceT2Fit(Transform parent, string rel, Vector3 pos, float yaw, Vector2 footprint, float maxHeight)
        {
            var go = InstantiateVarco(parent, rel);
            if (go == null) return null;
            var b = Bounds(go);
            float sx = footprint.x / Mathf.Max(0.001f, b.size.x), sz = footprint.y / Mathf.Max(0.001f, b.size.z);
            float s = Mathf.Min(Mathf.Max(sx, sz) * 0.95f, maxHeight / Mathf.Max(0.001f, b.size.y));
            return Settle(go, pos, yaw, s);
        }

        /// <summary>긴 쪽 길이 기준(울타리 토막).</summary>
        static Transform PlaceT2Length(Transform parent, string rel, Vector3 pos, float yaw, float length)
        {
            var go = InstantiateVarco(parent, rel);
            if (go == null) return null;
            var b = Bounds(go);
            float s = length / Mathf.Max(0.001f, Mathf.Max(b.size.x, b.size.z));
            return Settle(go, pos, yaw, s);
        }

        static GameObject InstantiateVarco(Transform parent, string rel)
        {
            var src = VarcoModel(rel);
            if (src == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            go.transform.SetParent(parent, false);
            var m = VarcoMaterial(rel);
            if (m != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                    r.sharedMaterials = r.sharedMaterials.Select(_ => m).ToArray();
            return go;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>크기를 정하고 바닥 가운데가 pos에 오게 옮긴다(피벗이 어디든).</summary>
        static Transform Settle(GameObject go, Vector3 pos, float yaw, float scale)
        {
            var t = go.transform;
            t.localScale = Vector3.one * scale;
            t.rotation = Quaternion.Euler(0, yaw, 0);
            t.position = Vector3.zero;
            var b = Bounds(go);
            t.position = pos + new Vector3(-b.center.x, -b.min.y, -b.center.z);
            return t;
        }

        /// <summary>대표 장면의 한 순간: 가론은 밭일, 브론은 모루 망치질, 미라는 빵 바구니를 들고 길을 걷는다.</summary>
        static void PoseWorkScene(Transform world, List<T2Resident> t2)
        {
            foreach (var r in t2)
            {
                switch (r.Id)
                {
                    case "garon": PoseHumanoid(r, "Digging", 0.35f, new Vector3(20.2f, 0, 9.0f), 75); break;
                    case "bron": PoseHumanoid(r, "Hammering", 0.15f, new Vector3(15.4f, 0, 7.55f), 20); break;
                    case "mira":
                        PoseHumanoid(r, "Walking_A", 0.3f, new Vector3(12.2f, 0, 4.6f), 190);
                        var hand = HandSocket(r, true);
                        if (hand != null && VarcoModel("Props/breadbasket") != null)
                        {
                            var basket = PlaceT2(world, "Props/breadbasket", hand.position, 0, 0.32f);
                            basket.SetParent(hand, true);
                            basket.localPosition = new Vector3(0, -0.12f / Mathf.Max(0.01f, hand.lossyScale.y), 0);
                        }
                        break;
                }
            }
        }

        /// <summary>성능 측정(H4): VARCO 주민을 16명까지 복제해 마을 곳곳에서 제자리 동작을 반복시킨다. 측정 때만 켠다(-dioramaPerf).</summary>
        static void BuildVarcoCrowd(Transform world, List<T2Resident> t2)
        {
            if (t2.Count == 0) return;
            var root = Group(world, "PerfCrowd");
            root.gameObject.AddComponent<Talehold.Proto.Diorama.DioramaPerfCrowd>();
            string[] loops = { "Idle_A", "Hammering", "Digging", "Walking_A", "Interact" };
            int need = Mathf.Max(0, _data.perf.residents - t2.Count);
            for (int i = 0; i < need; i++)
            {
                var src = t2[i % t2.Count];
                var go = Object.Instantiate(src.Go, root);
                go.name = $"Crowd_{src.Id}_{i}";
                var p = new Vector2(3.5f + Hash01(i, 401, 31) * 21f, 2.5f + Hash01(i, 402, 32) * 4.5f + (i % 2) * 9f);
                go.transform.SetPositionAndRotation(new Vector3(p.x, 0, p.y), Quaternion.Euler(0, Hash01(i, 403, 33) * 360f, 0));
                var r = new T2Resident { Id = src.Id, Go = go, Animator = go.GetComponent<Animator>() };
                LoopController(r, loops[i % loops.Length]);
                go.SetActive(false); // 측정 때만 DioramaPerfCrowd가 켠다
            }
        }

        [MenuItem("Talehold/2차 아트 시험/개발 빌드")]
        public static void BuildPlayerTrial2()
        {
            string dir = "Builds/Trial2";
            Directory.CreateDirectory(dir);
            var report = UnityEditor.BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { T2Scene },
                locationPathName = dir + "/Trial2.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            });
            Debug.Log($"[Trial2] 빌드 {report.summary.result} {report.summary.totalSize / 1048576f:F0}MB");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        static float TerrainY(Vector2 p)
        {
            var flat = Expand(new Rect(0, 0, BoardW, BoardH), 2f);
            float d = OutsideDist(flat, p);
            if (d <= 0) return 0;
            return Smooth(0, 1, d / 9f) * (0.5f + 0.9f * Mathf.PerlinNoise(p.x * 0.09f + 3, p.y * 0.09f + 7)) * 1.8f;
        }

        /// <summary>KayKit 모델을 원래 재질 그대로(재칠 없이, 9.0.1) 인스턴싱 재질로 놓는다.</summary>
        static Transform ModelRaw(Transform parent, string rel, Vector3 pos, float yaw, float scale)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{KayKit}/{rel}.fbx");
            if (src == null) return Group(parent, "missing_" + rel);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            go.transform.localScale = Vector3.one * scale;
            var m = KayKitOriginalMat(rel);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                r.sharedMaterials = r.sharedMaterials.Select(_ => m).ToArray();
            return go.transform;
        }

        // ───────────────────────────── 후처리 (09 9.0.3: 블룸·심도 약하게) ─────────────────────────────

        static Volume BuildVolumeTrial2()
        {
            string path = T2Gen + "/Trial2Post.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.1f);
            ca.contrast.Override(10f);
            ca.saturation.Override(-10f);
            ca.colorFilter.Override(new Color(0.97f, 0.98f, 1.0f));
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.92f, 0.96f, 1.12f, -0.02f));
            smh.highlights.Override(new Vector4(1.07f, 1.01f, 0.92f, 0f));
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.25f);
            bloom.intensity.Override(0.12f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.08f);
            vig.color.Override(new Color(0.12f, 0.1f, 0.08f));
            var lut = profile.Add<ColorLookup>(true);
            lut.texture.Override(MakeLut());
            lut.contribution.Override(0.25f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            var go = new GameObject("PostVolume");
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.sharedProfile = profile;
            return v;
        }
    }
}
