using System;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.View.Main3D;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 조립 건물 시험(09 9.0.6): 식당 레벨 1~3을 조립으로, 레벨 2를 통짜 외관으로 나란히 세워 찍는다.
    /// 위 줄 = 닫힌 모습, 아래 줄 = 연 모습(지붕·위 벽 숨김 + 바닥·가구). 결정용 비교 그림.
    ///   -executeMethod Talehold.Tools.Editor.DioramaTools.ModularTrialMain3D -protoOut docs/art/main3d/modular [-modularPlace canteen]
    /// </summary>
    public static partial class DioramaTools
    {
        [MenuItem("Talehold/Main3D/조립 건물 시험")]
        public static void ModularTrialMain3D()
        {
            string outDir = Arg("-protoOut") ?? "docs/art/main3d/modular";
            string placeId = Arg("-modularPlace") ?? "canteen";
            Directory.CreateDirectory(outDir);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-noBuild") < 0) { ExtractVarcoTextures(); BuildMain3DArt(); }
            var art = AssetDatabase.LoadAssetAtPath<Main3DArt>(M3Dir + "/Main3DArt.asset");
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var load = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            if (!load.IsValid) { Debug.LogError("[Main3D] 조립 시험: 데이터 오류"); return; }
            var data = load.Data;
            var fac = data.Facilities.Values.SelectMany(l => l).FirstOrDefault(f => f.Id == placeId);
            if (fac == null) { Debug.LogError("[Main3D] 조립 시험: 시설 없음 " + placeId); return; }
            var look = cfg.LookOf(placeId) ?? new Main3DConfig.BuildingLook { place = placeId, style = "modular", door = "piece_door", window = "piece_window" };

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.25f;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.transform.rotation = Quaternion.Euler(48, 140, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.58f, 0.6f, 0.66f);
            if (art.post != null)
            {
                var vol = new GameObject("Post").AddComponent<Volume>();
                vol.isGlobal = true; vol.sharedProfile = art.post;
            }
            // 땅: 풀 층 텍스처를 깐 큰 판
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(14, 1, 10);
            ground.transform.position = new Vector3(30, 0, -30);
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var grass = art.groundLayers.FirstOrDefault(l => l != null)?.diffuseTexture;
            if (grass != null) { gm.SetTexture("_BaseMap", grass); gm.SetTextureScale("_BaseMap", new Vector2(35, 25)); }
            else gm.SetColor("_BaseColor", new Color(0.45f, 0.55f, 0.3f));
            gm.SetFloat("_Smoothness", 0f);
            ground.GetComponent<Renderer>().sharedMaterial = gm;

            const float colStep = 18f, rowStep = 19f;
            int levels = fac.Levels.Count;
            for (int row = 0; row < 2; row++)
            {
                bool open = row == 1;
                for (int i = 0; i <= levels; i++)
                {
                    bool facade = i == levels; // 마지막 칸: 통짜 외관(레벨 2 범위, 없으면 마지막 레벨)
                    var lv = facade ? fac.Level(Math.Min(2, levels)) : fac.Levels[i];
                    var def = lv?.Building;
                    if (def == null || !def.Valid) continue;
                    def.Place = placeId;
                    var lot = new GameObject($"{(open ? "Open" : "Closed")}_{(facade ? "facade" : "L" + (i + 1))}").transform;
                    // 각 레벨 범위 왼쪽 위를 칸 원점에 맞춘다
                    lot.position = new Vector3(i * colStep - def.Rect[0], 0, -row * rowStep + def.Rect[1]);
                    if (facade)
                    {
                        if (!open)
                        {
                            var model = art.Find(Main3DPlan.Lookup(cfg.Facades, placeId, cfg.defaultFacade)) ?? art.Find(cfg.defaultFacade);
                            if (model == null) continue;
                            var go = SpawnModel(lot, model);
                            var r = new RectInt(def.Rect[0], def.Rect[1], def.Rect[2], def.Rect[3]);
                            Main3DMap.FitFacade(go, r, Main3DMap.FacingYaw(def, r), cfg);
                            go.transform.position += lot.position;
                        }
                        else
                        {
                            AddMesh(lot, "Floor", Main3DPlan.FloorMesh(def, 0.03f), art.interiorFloor);
                            AddMesh(lot, "Walls", Main3DPlan.ShellMesh(def, cfg.interiorWallHeight, cfg.interiorWallThickness), art.interiorWall);
                            PlaceLevelFurniture(lot, lv, data, art, cfg);
                        }
                        continue;
                    }
                    var chimneys = lv.Furniture.Where(f => f.Type == look.chimneyOver && f.Pos != null && f.Pos.Length >= 2).Select(f => new Tile(f.Pos[0], f.Pos[1])).ToList();
                    var built = ModularBuilding.Build(lot, def, cfg.modular, look, art, chimneys, (parent, id, pos, yaw, h) => PlacePiece(parent, art, id, pos, yaw, h), cfg.wainscotThickness);
                    if (open)
                    {
                        built.Upper.gameObject.SetActive(false);
                        AddMesh(lot, "Floor", Main3DPlan.FloorMesh(def, 0.03f), art.interiorFloor);
                        PlaceLevelFurniture(lot, lv, data, art, cfg);
                        var lvPlaced = lv.Furniture.Where(f => f.Pos != null && f.Pos.Length >= 2).Select(f => new FurniturePlacementDef { Type = f.Type, Pos = f.Pos, Place = placeId }).ToList();
                        var lvRule = data.Decor.FirstOrDefault(r => r.Place == placeId);
                        if (lvRule != null) lvPlaced.AddRange(DecorPlanner.Plan(def, lvPlaced, data.Furniture, lvRule));
                        var inside = lvPlaced.Select(f => (f.Type, new Tile(f.Pos[0], f.Pos[1]))).ToList();
                        var dress = InteriorDressing.Build(def, inside, data.Furniture, cfg);
                        foreach (var it in dress.Items) PlacePiece(lot, art, it.Model, it.Pos, it.Yaw, it.Height);
                        if (dress.Rug.HasValue) AddMesh(lot, "Rug", InteriorDressing.RugMesh(dress.Rug.Value, cfg.rugLift), art.interiorRug);
                        Debug.Log($"[Main3D] 조립 시험 실내 L{i + 1}: 꾸밈 {dress.Items.Count}개 ({string.Join(",", dress.Items.Select(x => x.Kind + ":" + x.Model))}), 깔개 {dress.Rug.HasValue}");
                    }
                }
            }

            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.fieldOfView = 30;
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.72f, 0.78f);
            var camData = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            if (art.rendererIndex >= 0) camData.SetRenderer(art.rendererIndex);
            camData.renderPostProcessing = art.post != null;

            int n = levels + 1;
            float midX = (n - 1) * colStep * 0.5f + 6f;
            // 전체: 위 줄 닫힘 · 아래 줄 열림
            ShootAt(cam, outDir, "modular_all", new Vector3(midX, 1.5f, -rowStep * 0.5f - 5f), 25, 40, 95f, 2400, 1350);
            // 닫힌 줄만, 열린 줄만(가까이)
            ShootAt(cam, outDir, "modular_closed", new Vector3(midX, 1.5f, -5f), 25, 40, 70f, 2400, 1000);
            ShootAt(cam, outDir, "modular_open", new Vector3(midX, 0.5f, -rowStep - 5f), 25, 50, 70f, 2400, 1000);
            // 레벨마다 게임 기본 시점 거리(카메라 distDefault)로
            for (int i = 0; i < n; i++)
            {
                string tag = i == levels ? "facade" : "L" + (i + 1);
                ShootAt(cam, outDir, $"modular_{tag}_closed", new Vector3(i * colStep + 6.5f, 1.2f, -5f), 25, cfg.camera.pitchDefault, cfg.camera.distDefault * 1.15f, 1600, 1000);
                ShootAt(cam, outDir, $"modular_{tag}_open", new Vector3(i * colStep + 6.5f, 0.3f, -rowStep - 5f), 25, 52, cfg.camera.distDefault * 1.15f, 1600, 1000);
                if (i < levels) // 실내 가까이: 게임에서 실내가 열리는 확대(interiorZoom)쯤
                {
                    var r = fac.Levels[i].Building.Rect; // 칸 원점 기준 그 레벨 건물 가운데
                    ShootAt(cam, outDir, $"modular_{tag}_interior", new Vector3(i * colStep + (r[2] - 1) * 0.5f, 0.3f, -rowStep - (r[3] - 1) * 0.5f), 25, 50, cfg.camera.distDefault * 0.6f, 1600, 1000);
                }
            }
            Debug.Log($"[Main3D] 조립 건물 시험 끝: {Path.GetFullPath(outDir)}");
        }

        static GameObject SpawnModel(Transform parent, Main3DArt.Model model)
        {
            var go = (GameObject)Object.Instantiate(model.prefab, parent);
            go.name = model.id;
            if (model.material != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => model.material).ToArray();
            return go;
        }

        /// <summary>Main3DMap.Place와 같은 규칙(높이 맞춤, 바닥 가운데를 pos에). pos는 parent 기준.</summary>
        static GameObject PlacePiece(Transform parent, Main3DArt art, string id, Vector3 pos, float yaw, float height)
        {
            var model = art.Find(id);
            if (model == null) { Debug.LogWarning("[Main3D] 조립 시험: 부품 모델 없음 " + id); return null; }
            var go = SpawnModel(parent, model);
            go.transform.localScale = Vector3.one;
            go.transform.rotation = Quaternion.identity;
            var b = Main3DMap.BoundsOf(go);
            go.transform.localScale = Vector3.one * (height / Mathf.Max(0.001f, b.size.y));
            Main3DMap.Settle(go, parent.TransformPoint(pos), yaw + parent.eulerAngles.y + Main3DConfig.Load().ModelYawFix(id));
            return go;
        }

        static void PlaceLevelFurniture(Transform lot, FacilityLevelDef lv, GameData data, Main3DArt art, Main3DConfig cfg)
        {
            var b = lv.Building;
            var placed = lv.Furniture.Where(f => f.Pos != null && f.Pos.Length >= 2).Select(f => new FurniturePlacementDef { Type = f.Type, Pos = f.Pos, Place = b?.Place }).ToList();
            var rule = data.Decor.FirstOrDefault(r => r.Place == b?.Place);
            if (b != null && rule != null) placed.AddRange(DecorPlanner.Plan(b, placed, data.Furniture, rule)); // 막는 꾸밈 (15.3)
            foreach (var f in placed)
            {
                if (f.Pos == null || f.Pos.Length < 2) continue;
                var def = data.Furniture.FirstOrDefault(d => d.Id == f.Type);
                if (def == null) continue;
                string id = Main3DPlan.Lookup(cfg.FurnitureModels, f.Type, null);
                if (id == null) continue;
                var size = def.Look?.Size ?? new[] { 0.8f, 0.4f, 0.8f };
                float yaw = Main3DPlan.FurnitureYaw(def.Seats.Count > 0 ? def.Seats[0].Offset : null);
                var pos = new Vector3(f.Pos[0], 0, -f.Pos[1]);
                if (def.Seats.Count == 0 && Main3DPlan.DecorLean(b, new Tile(f.Pos[0], f.Pos[1]), cfg.decorInset) is var lean && lean.HasValue) { yaw = lean.Value.yaw; pos += lean.Value.offset; }
                PlacePiece(lot, art, id, pos, yaw, cfg.FurnitureHeight(f.Type, size[1]));
            }
        }

        static void AddMesh(Transform parent, string name, Mesh mesh, Material mat)
        {
            if (mat == null) return;
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static void ShootAt(Camera cam, string outDir, string name, Vector3 target, float yaw, float pitch, float dist, int w, int h)
        {
            var rot = Quaternion.Euler(pitch, yaw, 0);
            cam.transform.SetPositionAndRotation(target - rot * Vector3.forward * dist, rot);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.aspect = (float)w / h;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            Object.DestroyImmediate(rt);
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[Main3D] 조립 시험 그림 " + name);
        }
    }
}
