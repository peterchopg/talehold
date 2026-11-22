using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.View;
using Talehold.View.Main3D;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// Main3D(09 9.0.12) 준비 도구: Art3D/Trial2의 VARCO 모델·재질·동작으로 Main3DArt 자산과 주민 컨트롤러, 장면을 만든다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.BuildMain3D -quit
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.SnapshotMain3D -quit
    /// </summary>
    public static partial class DioramaTools
    {
        const string M3Dir = "Assets/Talehold/Main3D";
        const string M3Scene = "Assets/Scenes/Main3D.unity";
        static readonly string[] M3Models =
        {
            "Buildings/canteen", "Buildings/smithy",
            "Props/wall", "Props/tower", "Props/fence", "Props/cabbage", "Props/cart", "Props/lantern", "Props/barrel", "Props/crate",
            "Props/woodpile", "Props/scarecrow", "Props/bucket", "Props/anvil",
            "Nature/pine", "Nature/oak", "Nature/maple", "Nature/maple_b", "Nature/rock", "Nature/grass_tuft",
        };
        static readonly string[] M3Clips = { "Idle_A", "Hammering", "Digging", "Sit_Chair_Idle", "Lie_Idle", "Interact", "Cheering" };

        [MenuItem("Talehold/Main3D/장면 만들기")]
        public static void BuildMain3D()
        {
            AssetDatabase.Refresh();
            EnsureFolder(M3Dir);
            Mats.Clear();
            ExtractVarcoTextures();
            AssetDatabase.Refresh();
            var art = BuildMain3DArt();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Talehold");
            root.AddComponent<SimRunner>();
            var boot = root.AddComponent<Main3DBootstrap>();
            boot.Art = art;
            BakeMain3DTerrain(boot, art);
            root.AddComponent<Main3DAutoShot>(); // -main3dShot 인수가 있을 때만 동작
            EditorSceneManager.SaveScene(scene, M3Scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Main3D] 장면 저장: {M3Scene}");
        }

        /// <summary>시작 맵의 지형을 자산으로 구워 장면에 둔다(빌드에 지형 셰이더가 남게, 실행 때 만드는 시간도 던다).</summary>
        static void BakeMain3DTerrain(Main3DBootstrap boot, Main3DArt art)
        {
            var result = Talehold.Data.DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            if (!result.IsValid) { Debug.LogWarning("[Main3D] 데이터 오류로 지형을 굽지 못함"); return; }
            var data = result.Data;
            var map = data.Map("first_winter") ?? data.Maps.FirstOrDefault(); // SimRunner 기본 맵(다른 맵이면 부트스트랩이 실행 때 만든다)
            if (map == null) return;
            var layout = Talehold.Data.MapScenery.Analyze(map, data.Balance.PlaceholderArt);
            string path = $"{M3Dir}/Terrain_{map.Id}.asset";
            AssetDatabase.DeleteAsset(path);
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var t = Main3DMap.CreateTerrain(map, layout, art, cfg, boot.transform, td => AssetDatabase.CreateAsset(td, path));
            EditorUtility.SetDirty(t.terrainData);
            AssetDatabase.SaveAssets();
            t.gameObject.name = "Baked Terrain";
            // 켜 둔 채 저장한다: 빌드가 장면의 지형을 보고 지형 셰이더 변형을 남긴다(꺼 두면 빠진다). 맵이 다르면 부트스트랩이 끈다.
            boot.BakedTerrain = t;
            boot.BakedMapId = map.Id;
            Debug.Log($"[Main3D] 지형 굽기: {map.Id} → {path}");
        }

        /// <summary>개발 빌드(Main3D 장면만). 실행: Builds/Main3D/Main3D.exe -main3dShot docs/art/main3d</summary>
        [MenuItem("Talehold/Main3D/개발 빌드")]
        public static void BuildPlayerMain3D()
        {
            string dir = "Builds/Main3D";
            Directory.CreateDirectory(dir);
            var report = UnityEditor.BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { M3Scene },
                locationPathName = dir + "/Main3D.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            });
            Debug.Log($"[Main3D] 빌드 {report.summary.result} {report.summary.totalSize / 1048576f:F0}MB");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        static Main3DArt BuildMain3DArt()
        {
            string path = M3Dir + "/Main3DArt.asset";
            var art = AssetDatabase.LoadAssetAtPath<Main3DArt>(path);
            if (art == null) { art = ScriptableObject.CreateInstance<Main3DArt>(); AssetDatabase.CreateAsset(art, path); }

            var models = new List<Main3DArt.Model>();
            foreach (var rel in M3Models)
            {
                var prefab = VarcoModel(rel);
                if (prefab == null) { Debug.LogWarning($"[Main3D] 모델 없음: {rel}"); continue; }
                var mat = VarcoMaterial(rel);
                models.Add(new Main3DArt.Model { id = rel.Substring(rel.IndexOf('/') + 1), prefab = prefab, material = mat, night = mat != null ? NightMaterial(mat) : null });
            }
            art.models = models.ToArray();

            var residents = new List<Main3DArt.Model>();
            foreach (var dir in Directory.GetDirectories(T2Art + "/Characters").Select(d => d.Replace('\\', '/')).OrderBy(d => d, StringComparer.Ordinal))
            {
                string id = Path.GetFileName(dir);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{dir}/{id}.fbx");
                if (prefab == null) continue;
                var anim = prefab.GetComponent<Animator>();
                if (anim == null || anim.avatar == null || !anim.avatar.isHuman) { Debug.LogWarning($"[Main3D] 사람형 아바타 없음: {id}"); continue; }
                residents.Add(new Main3DArt.Model { id = id, prefab = prefab, material = VarcoMaterial($"Characters/{id}") });
            }
            art.residents = residents.ToArray();
            art.residentController = BuildMain3DController();
            art.groundLayers = new[] { "grass", "darkgrass", "dirt", "soil" }
                .Select(n => AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{T2Gen}/Layer_{n}.terrainlayer")).ToArray();
            art.terrainMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{T2Gen}/TerrainLit.mat");
            art.post = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{T2Gen}/Trial2Post.asset");
            string selPath = M3Dir + "/Selection.mat";
            var sel = AssetDatabase.LoadAssetAtPath<Material>(selPath);
            if (sel == null) { sel = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(sel, selPath); }
            sel.SetColor("_BaseColor", new Color(0.95f, 0.79f, 0.3f));
            art.selection = sel;
            art.rendererIndex = EnsureRenderer();
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Main3D] 자산: 모델 {art.models.Length}, 주민 {art.residents.Length} ({string.Join(",", art.residents.Select(r => r.id))}), 땅 층 {art.groundLayers.Count(l => l != null)}/4, 후처리 {(art.post != null)}");
            return art;
        }

        /// <summary>클립 이름 = 상태 이름. 모두 반복, 기본 상태 Idle_A.</summary>
        static RuntimeAnimatorController BuildMain3DController()
        {
            PrepareTrial2Animations();
            string path = M3Dir + "/Resident.controller";
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            var missing = new List<string>();
            foreach (var name in M3Clips)
            {
                var clip = T2Clip(name);
                if (clip == null) { missing.Add(name); continue; }
                var st = sm.AddState(name);
                st.motion = clip;
                if (name == "Idle_A") sm.defaultState = st;
            }
            // 걷기·뛰기: VARCO가 리깅과 함께 준 걷기(팔을 내리고 흔든다). KayKit 걷기는 작은 몸 비율용이라 팔이 벌어진다.
            var cfg = Main3DConfig.Load();
            var walk = VarcoWalkClip(cfg.walkSource);
            if (walk != null)
            {
                sm.AddState("Walk").motion = walk;
                var run = sm.AddState("Run");
                run.motion = walk;
                run.speed = cfg.runSpeed;
            }
            else missing.Add("Walk/Run(" + cfg.walkSource + ")");
            if (missing.Count > 0) Debug.LogWarning("[Main3D] 클립 없음(Idle_A로 대신): " + string.Join(", ", missing));
            return ctrl;
        }

        /// <summary>VARCO 주민 FBX의 걷기(Take 001). 반복·Loop Pose·뿌리 굽기는 DioramaImport가 가져올 때 켠다(옛 가져오기면 다시 가져온다).</summary>
        static AnimationClip VarcoWalkClip(string id)
        {
            string path = $"{T2Art}/Characters/{id}/{id}.fbx";
            AnimationClip Load() => AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            var clip = Load();
            if (clip != null && !clip.isLooping) { AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); clip = Load(); }
            if (clip != null && !clip.isLooping) Debug.LogWarning($"[Main3D] 걷기 클립 {id}가 반복이 아니다(DioramaImport 확인)");
            return clip;
        }

        // ───────── 스냅샷(배치모드 확인용) ─────────

        [MenuItem("Talehold/Main3D/스냅샷")]
        public static void SnapshotMain3D()
        {
            string outDir = Arg("-protoOut") ?? "docs/art/main3d";
            Directory.CreateDirectory(outDir);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-noBuild") < 0) BuildMain3D();
            EditorSceneManager.OpenScene(M3Scene, OpenSceneMode.Single);
            var boot = Object.FindAnyObjectByType<Main3DBootstrap>();
            if (!boot.Build()) { Debug.LogError("[Main3D] Build 실패"); return; }
            var world = boot.Runner.World;
            foreach (var tr in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
                Debug.Log($"[Main3D] 지형 {tr.name} enabled={tr.enabled} active={tr.gameObject.activeInHierarchy} pos={tr.transform.position} size={tr.terrainData.size} layers={tr.terrainData.terrainLayers.Length} mat={(tr.materialTemplate != null ? tr.materialTemplate.shader.name : "null")} active={Terrain.activeTerrains.Length}");
            foreach (var tr in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None)) { tr.enabled = false; tr.enabled = true; }
            // 낮 장면: 아침부터 몇 시간 돌려 주민이 흩어져 일하게
            int ticks = int.TryParse(Arg("-ticks"), out var t) ? t : (10 * 60 - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60); // 기본: 다음 오전 10시
            for (int i = 0; i < ticks; i++) world.Tick();
            var anims = Object.FindObjectsByType<Animator>(FindObjectsSortMode.None);
            void Settle() { boot.Refresh(true); foreach (var a in anims) a.Update(0.4f); boot.Refresh(true); }
            Settle();
            var cam = boot.CameraRig;
            var start = world.Map.Def.Spawn ?? new[] { 32, 32 };
            var center = View.World3D.World3dPlan.ToWorld(start[0], start[1]);
            M3Shot(boot, outDir, "main3d_default", center, 25, cam.DefaultZoom01, hud: true);
            M3Shot(boot, outDir, "main3d_default_nohud", center, 25, cam.DefaultZoom01, hud: false);
            M3Shot(boot, outDir, "main3d_far", new Vector3(31.5f, 0, -31.5f), 25, 1f, hud: false);
            // 주민 가까이: 첫 활동 주민
            var someone = world.Characters.All.OrderBy(c => c.Id.Value).FirstOrDefault(c => boot.Residents.PositionOf(c.Id).HasValue);
            if (someone != null)
            {
                boot.Markers.Selected = someone.Id;
                Settle();
                M3Shot(boot, outDir, "main3d_close", boot.Residents.PositionOf(someone.Id).Value, 25, 0.04f, hud: true);
                boot.Markers.Selected = null;
            }
            // 밤: 시계를 저녁까지 돌린다
            int toNight = ((20 * 60) - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int i = 0; i < toNight; i++) world.Tick();
            Settle();
            M3Shot(boot, outDir, "main3d_night", center, 25, cam.DefaultZoom01, hud: false);
            Debug.Log($"[Main3D] 스냅샷 끝: {Path.GetFullPath(outDir)} (Day {world.Clock.Day} {world.Clock.Hour}시)");
        }

        static void M3Shot(Main3DBootstrap boot, string outDir, string name, Vector3 target, float yaw, float zoom01, bool hud)
        {
            var rig = boot.CameraRig;
            rig.Target = target; rig.Yaw = yaw; rig.SetZoom01(zoom01);
            boot.Refresh(true);
            var cam = rig.Camera;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            // 화면 오버레이 캔버스(HUD·말풍선)는 RT에 그려지지 않으므로 잠시 카메라 캔버스로
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
            foreach (var c in canvases)
            {
                if (!hud) { c.enabled = false; continue; }
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f;
            }
            cam.targetTexture = rt;
            cam.aspect = (float)W / H;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            foreach (var c in canvases) { c.enabled = true; c.renderMode = RenderMode.ScreenSpaceOverlay; }
            Object.DestroyImmediate(rt);
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[Main3D] 스냅샷 " + name);
        }
    }
}
