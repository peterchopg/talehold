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
            // 시설별 외관(건물·장소 3단계). 없으면 경고하고 외관 표가 다른 모델로 대신한다
            "Buildings/tavern", "Buildings/quarters", "Buildings/infirmary", "Buildings/storehouse", "Buildings/workshop", "Buildings/barracks", "Buildings/armory", "Buildings/shrine",
            "Props/wall", "Props/tower", "Props/fence", "Props/cabbage", "Props/cart", "Props/lantern", "Props/barrel", "Props/crate",
            "Props/woodpile", "Props/scarecrow", "Props/bucket", "Props/anvil",
            // 가구(09 9.0.12, furniture.json 종류와 같은 이름). 없으면 빌드가 경고하고 가구는 look 상자로 남는다
            // 조립 건물 부품(09 9.0.6 조립 건물 시험)
            "Props/piece_door", "Props/piece_door_frame", "Props/piece_door_leaf", "Props/piece_window", "Props/piece_chimney", "Props/piece_sign", "Props/piece_lantern",
            "Props/piece_sign_tavern", "Props/piece_sign_infirmary", "Props/piece_sign_smithy", "Props/piece_sign_storehouse", "Props/piece_sign_workshop", "Props/piece_sign_armory", "Props/piece_banner",
            // 실내 꾸밈(09 9.0.6, View 전용)
            "Props/stool", "Props/sacks", "Props/cauldron", "Props/vegcrate",
            "Props/keg_stack", "Props/chest", "Props/candle_stand", "Props/herb_shelf", "Props/washbasin", "Props/quench_trough", "Props/coal_pile", "Props/crate_stack", "Props/war_table", "Props/archery_target", "Props/produce_cart", "Props/piece_scaffold", "Props/material_pile", "Props/plot_sign", "Props/stall_empty", "Props/breadbasket",
            "Props/hand_mug", "Props/hand_bowl", "Props/hand_sword", "Props/hand_hammer", "Props/hand_saw", "Props/hand_ladle", "Props/hand_basket", "Props/hand_planks", "Props/hand_bandage", "Props/hand_sack", "Props/weapon_rack_empty", "Props/table_empty", "Props/bar_counter_empty",
            "Props/hand_shovel", "Props/hand_seedbag", "Props/hand_wateringcan", "Props/hand_sickle", "Props/plot_tilled", "Props/plot_sprout", "Props/plot_stubble", "Props/crop_turnip", "Props/crop_barley",
            "Props/dummy", "Props/bedroll", "Props/cot", "Props/table", "Props/bar_counter", "Props/stove", "Props/shelf", "Props/forge", "Props/stall", "Props/altar", "Props/workbench", "Props/weapon_rack",
            "Nature/pine", "Nature/oak", "Nature/maple", "Nature/maple_b", "Nature/rock", "Nature/grass_tuft",
        };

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
            // 땅 층(Main3DPlan.GroundNames 순). 마당 땅(모래·돌길)은 칠한 질감(Ground/{이름}.png)으로 처음 한 번 만든다.
            foreach (var n in Main3DPlan.GroundNames)
                if (AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{T2Gen}/Layer_{n}.terrainlayer") == null)
                    GroundLayer(n, new[] { "#b8a27a", "#a8916b" }, n.Length * 7, 4.0f);
            art.groundLayers = Main3DPlan.GroundNames
                .Select(n => AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{T2Gen}/Layer_{n}.terrainlayer")).ToArray();
            art.terrainMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{T2Gen}/TerrainLit.mat");
            art.post = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{T2Gen}/Trial2Post.asset");
            string selPath = M3Dir + "/Selection.mat";
            var sel = AssetDatabase.LoadAssetAtPath<Material>(selPath);
            if (sel == null) { sel = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(sel, selPath); }
            sel.SetColor("_BaseColor", new Color(0.95f, 0.79f, 0.3f));
            art.selection = sel;
            string phPath = M3Dir + "/Placeholder.mat";
            var ph = AssetDatabase.LoadAssetAtPath<Material>(phPath);
            if (ph == null) { ph = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(ph, phPath); }
            ph.SetFloat("_Smoothness", 0.15f);
            art.placeholder = ph;
            art.interiorFloor = InteriorMat("InteriorFloor", "furniture/tex_floor.png", new Color(0.55f, 0.38f, 0.24f));
            art.interiorWall = InteriorMat("InteriorWall", "furniture/tex_wall.png", new Color(0.86f, 0.8f, 0.68f));
            art.modularStone = InteriorMat("ModularStone", "modular/mod_tex_stone.png", new Color(0.55f, 0.53f, 0.5f));
            art.modularWood = InteriorMat("ModularWood", "modular/mod_tex_wood.png", new Color(0.36f, 0.24f, 0.15f));
            art.modularRoof = InteriorMat("ModularRoof", "modular/mod_tex_roof.png", new Color(0.45f, 0.3f, 0.22f));
            art.interiorRug = InteriorMat("InteriorRug", "modular/int_rug.png", new Color(0.6f, 0.25f, 0.18f));
            // 시설별 양식 재질(09 9.0.6): 질감 + 색조
            art.modularMaterials = Main3DConfig.Load().modularMaterials.Select(m =>
            {
                var mat = InteriorMat("Mod_" + m.id, m.texture, new Color(0.6f, 0.55f, 0.5f));
                var t = m.tint != null && m.tint.Length >= 3 ? new Color(m.tint[0], m.tint[1], m.tint[2]) : Color.white;
                if (mat.GetTexture("_BaseMap") != null) mat.SetColor("_BaseColor", t);
                float s = m.uvScale > 0f ? m.uvScale : 1f;
                mat.SetTextureScale("_BaseMap", new Vector2(s, s));
                EditorUtility.SetDirty(mat);
                return new Main3DArt.NamedMaterial { id = m.id, material = mat };
            }).ToArray();
            if (art.interiorRug.GetTexture("_BaseMap") is Texture2D rugTex)
            {
                var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(rugTex));
                if (imp != null && imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); } // 깔개는 한 장(반복 없음)
            }
            art.rendererIndex = EnsureRenderer();
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Main3D] 자산: 모델 {art.models.Length}, 주민 {art.residents.Length} ({string.Join(",", art.residents.Select(r => r.id))}), 땅 층 {art.groundLayers.Count(l => l != null)}/4, 후처리 {(art.post != null)}");
            return art;
        }

        /// <summary>열린 건물 재질: 칠한 질감 텍스처(원안 폴더)가 있으면 그것, 없으면 색만(15.2 3D 보기 규칙).</summary>
        static Material InteriorMat(string name, string concept, Color fallback)
        {
            string path = $"{M3Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            string texSrc = "docs/art/concepts/main3d/" + concept;
            string texDst = $"{T2Art}/Ground/{Path.GetFileName(concept)}";
            if (File.Exists(texSrc))
            {
                if (!File.Exists(texDst)) { File.Copy(texSrc, texDst); AssetDatabase.ImportAsset(texDst); }
                var imp = (TextureImporter)AssetImporter.GetAtPath(texDst);
                if (imp != null && imp.wrapMode != TextureWrapMode.Repeat) { imp.wrapMode = TextureWrapMode.Repeat; imp.SaveAndReimport(); }
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texDst));
                m.SetColor("_BaseColor", Color.white);
            }
            else m.SetColor("_BaseColor", fallback);
            m.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// 주민 컨트롤러(09 9.0.12): view3d.json motionClips 한 줄 = 상태 하나(Motions/{file}.anim).
        /// 동작은 VARCO 애니메이션 스튜디오의 사람 체형 동작이다(KayKit 동작은 머리 큰 꼬마 체형용이라 팔이 벌어지고 앉기가 뒤로 눕는다).
        /// </summary>
        static RuntimeAnimatorController BuildMain3DController()
        {
            var cfg = Main3DConfig.Load();
            string path = M3Dir + "/Resident.controller";
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            var missing = new List<string>();
            foreach (var m in cfg.motionClips)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{M3Motions}/{m.file}.anim");
                if (clip == null) { missing.Add(m.state + "(" + m.file + ")"); continue; }
                var st = sm.AddState(m.state);
                st.motion = clip;
                st.speed = m.hold >= 0 ? 0f : m.speed;
                if (m.hold >= 0) st.cycleOffset = m.hold;
                if (m.state == cfg.defaultClip) sm.defaultState = st;
            }
            if (missing.Count > 0) Debug.LogWarning("[Main3D] 동작 없음(기본 상태로 대신): " + string.Join(", ", missing));
            return ctrl;
        }

        const string M3Motions = T2Art + "/Motions";

        /// <summary>
        /// VARCO 애니메이션 스튜디오에서 받은 FBX(동작마다 한 개, 모델 포함)에서 동작만 .anim으로 뽑는다.
        ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.ImportVarcoMotions -motionsIn &lt;폴더&gt; -quit
        /// 폴더의 {file}.fbx를 view3d.json motionClips의 file과 맞춘다. 모델 FBX(수 MB)는 저장소에 남기지 않는다.
        /// </summary>
        /// <summary>클립의 [start, end] 구간만 남긴 새 클립(곡선 키를 잘라 0초로 당긴다). 사람형 근육 곡선도 같은 방법.</summary>
        static AnimationClip TrimClip(AnimationClip clip, float start, float end, bool pingPong = false)
        {
            var o = new AnimationClip { frameRate = clip.frameRate };
            foreach (var b in AnimationUtility.GetCurveBindings(clip))
            {
                var c = AnimationUtility.GetEditorCurve(clip, b);
                // 뿌리 수평 위치는 구간 처음을 0으로(걸어 와서 앉는 클립의 앉은 구간만 쓸 때 제자리로)
                float shift = b.propertyName == "RootT.x" || b.propertyName == "RootT.z" ? c.Evaluate(start) : 0f;
                var keys = new List<Keyframe>();
                keys.Add(new Keyframe(0f, c.Evaluate(start) - shift));
                foreach (var k in c.keys) if (k.time > start && k.time < end) keys.Add(new Keyframe(k.time - start, k.value - shift, k.inTangent, k.outTangent));
                keys.Add(new Keyframe(end - start, c.Evaluate(end) - shift));
                if (pingPong) // 갔다가 되돌아오기: 끝에서 처음으로 거꾸로 이어 반복이 끊기지 않게
                {
                    float len = end - start;
                    for (int i = keys.Count - 2; i >= 0; i--)
                        keys.Add(new Keyframe(2 * len - keys[i].time, keys[i].value, -keys[i].outTangent, -keys[i].inTangent));
                }
                AnimationUtility.SetEditorCurve(o, b, new AnimationCurve(keys.ToArray()));
            }
            return o;
        }

        [MenuItem("Talehold/Main3D/VARCO 동작 가져오기")]
        public static void ImportVarcoMotions()
        {
            string inDir = Arg("-motionsIn");
            if (string.IsNullOrEmpty(inDir) || !Directory.Exists(inDir)) { Debug.LogError("[Main3D] -motionsIn 폴더 없음: " + inDir); return; }
            ImportVarcoMotions(inDir, Array.IndexOf(Environment.GetCommandLineArgs(), "-motionsAll") >= 0);
        }

        public static void ImportVarcoMotions(string inDir, bool all)
        {
            var cfg = Main3DConfig.Load();
            EnsureFolder(M3Motions);
            string tmp = T2Anim + "/VarcoTmp"; // /Animations/ 아래라 DioramaImport가 Humanoid로 가져온다
            EnsureFolder(tmp);
            int done = 0;
            // -motionsAll: 폴더의 FBX를 모두 후보로(Motions/Candidates/{이름}.anim) 뽑는다 — 상황별 동작 비교표용
            string outDir = all ? M3Motions + "/Candidates" : M3Motions;
            EnsureFolder(outDir);
            var list = all
                ? Directory.GetFiles(inDir, "*.fbx").OrderBy(f => f, StringComparer.Ordinal)
                    .Select(f => new Main3DConfig.MotionClip { file = Path.GetFileNameWithoutExtension(f), source = Path.GetFileName(f) }).ToList()
                : cfg.motionClips.GroupBy(x => x.file).Select(g => g.First()).ToList();
            foreach (var m in list)
            {
                string src = Path.Combine(inDir, m.file + ".fbx");
                if (!File.Exists(src)) { Debug.LogWarning("[Main3D] 받은 동작 없음: " + src); continue; }
                string dst = $"{tmp}/{m.file}.fbx";
                File.Copy(src, dst, true);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate);
                var clip = AssetDatabase.LoadAllAssetsAtPath(dst).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                if (clip == null || !clip.humanMotion) { Debug.LogWarning($"[Main3D] {m.file}: 사람형 클립 없음"); continue; }
                var copy = m.end > m.start && m.end > 0 ? TrimClip(clip, m.start, m.end, m.pingPong) : Object.Instantiate(clip);
                copy.name = m.file;
                var set = AnimationUtility.GetAnimationClipSettings(copy);
                set.loopTime = m.loop;
                set.loopBlend = m.loop;
                set.loopBlendOrientation = true;   // 제자리: 뿌리 회전·높이·위치를 자세에 굽는다
                set.loopBlendPositionY = true;
                set.loopBlendPositionXZ = true;
                set.keepOriginalOrientation = true;
                set.orientationOffsetY = m.yaw;    // 옆을 보고 달리는 클립 보정
                set.keepOriginalPositionY = true;  // 누운 자세도 바닥 높이 그대로
                set.keepOriginalPositionXZ = true;
                AnimationUtility.SetAnimationClipSettings(copy, set);
                string outPath = $"{outDir}/{m.file}.anim";
                AssetDatabase.DeleteAsset(outPath);
                AssetDatabase.CreateAsset(copy, outPath);
                Debug.Log($"[Main3D] 동작 {m.file} ← {m.source}: {clip.length:F2}s, 반복 {m.loop}, 방향 {m.yaw}");
                done++;
            }
            AssetDatabase.DeleteAsset(tmp);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Main3D] VARCO 동작 {done}개 → {M3Motions}");
        }

        // ───────── 스냅샷(배치모드 확인용) ─────────

        [MenuItem("Talehold/Main3D/스냅샷")]
        public static void SnapshotMain3D()
        {
            var args = Environment.GetCommandLineArgs();
            CaptureMain3D(Arg("-protoOut") ?? "docs/art/main3d",
                rebuild: Array.IndexOf(args, "-noBuild") < 0,
                stageMind: Array.IndexOf(args, "-stageMind") >= 0,
                stageInjury: Array.IndexOf(args, "-stageInjury") >= 0,
                ticks: int.TryParse(Arg("-ticks"), out var ticks) ? ticks : null);
        }

        static void CaptureMain3D(string outDir, bool rebuild, bool stageMind, bool stageInjury, int? ticks)
        {
            Directory.CreateDirectory(outDir);
            if (rebuild) BuildMain3D();
            EditorSceneManager.OpenScene(M3Scene, OpenSceneMode.Single);
            var boot = Object.FindAnyObjectByType<Main3DBootstrap>();
            if (!BuildSnapshotWorld(boot)) { Debug.LogError("[Main3D] 캡처용 새 런을 만들 수 없다."); return; }
            var world = boot.Runner.World;
            foreach (var tr in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
                Debug.Log($"[Main3D] 지형 {tr.name} enabled={tr.enabled} active={tr.gameObject.activeInHierarchy} pos={tr.transform.position} size={tr.terrainData.size} layers={tr.terrainData.terrainLayers.Length} mat={(tr.materialTemplate != null ? tr.materialTemplate.shader.name : "null")} active={Terrain.activeTerrains.Length}");
            foreach (var tr in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None)) { tr.enabled = false; tr.enabled = true; }
            // 낮 장면: 아침부터 몇 시간 돌려 주민이 흩어져 일하게
            int ticksToMorning = ticks ?? (10 * 60 - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60); // 기본: 다음 오전 10시
            for (int i = 0; i < ticksToMorning; i++) world.Tick();
            void Settle() { boot.Refresh(true); boot.Residents.SnapFacing(); }
            Settle();
            var cam = boot.CameraRig;
            var start = world.Map.Def.Spawn ?? new[] { 32, 32 };
            var center = View.World3D.World3dPlan.ToWorld(start[0], start[1]);
            M3Shot(boot, outDir, "main3d_default", center, 25, cam.DefaultZoom01, hud: true);
            M3Shot(boot, outDir, "main3d_default_nohud", center, 25, cam.DefaultZoom01, hud: false);
            boot.Hud.ShowFoodPanel(true); // 식량 판(07 7.3 Main3D, 13.9 배급)
            M3Shot(boot, outDir, "main3d_food_panel", center, 25, cam.DefaultZoom01, hud: true);
            boot.Hud.ShowFoodPanel(false);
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
            // 마음에 걸리는 것 (07 7.8): 동기가 가장 강한 주민의 정보창 (-ticks로 며칠 돌린 뒤에 의미가 있다)
            Debug.Log($"[Main3D] 동기: {world.Characters.All.Sum(c => c.Motives.Items.Count)}개 · 단계 {world.Run.Phase} · {world.Clock.Day}일");
            if (stageMind && world.Characters.All.All(c => c.Motives.Items.Count == 0))
            {
                // 캡처용 연출: 실제 상호작용 결과 처리로 모욕 두 번(앙금 60, 원인 사실도 실제로 남는다)
                var pair = world.Characters.All.Where(c => boot.Residents.PositionOf(c.Id).HasValue).OrderBy(c => c.Id.Value).Take(2).ToList();
                if (pair.Count == 2)
                {
                    var talk = new Talehold.Sim.Social.InteractionSystem(boot.Runner.Data);
                    talk.ApplyOutcome(world, pair[0], pair[1], boot.Runner.Data.Interaction("insult"), true);
                    talk.ApplyOutcome(world, pair[0], pair[1], boot.Runner.Data.Interaction("insult"), true);
                    Debug.Log($"[Main3D] 연출: {pair[0].Name} → {pair[1].Name} 모욕 두 번");
                    world.Events.Flush(); // 말풍선이 사실을 받도록 (마음의 말풍선, 07)
                }
            }
            var troubled = world.Characters.All.Where(c => c.Motives.Items.Count > 0 && boot.Residents.PositionOf(c.Id).HasValue)
                .OrderByDescending(c => c.Motives.Items[0].Intensity).ThenBy(c => c.Id.Value).FirstOrDefault();
            if (troubled != null)
            {
                boot.Markers.Selected = troubled.Id;
                boot.Info.Show(troubled.Id);
                Settle();
                M3Shot(boot, outDir, "main3d_mind", boot.Residents.PositionOf(troubled.Id).Value, 25, 0.04f, hud: true);
                boot.Info.Close();
                boot.Markers.Selected = null;
            }
            // 치료 (04 단계 9b): 캡처용 연출 — 한 명은 빈사(쓰러짐), 한 명은 중상(의무실). 치유사가 달려가 치료하는 장면.
            if (stageInjury)
            {
                var data = boot.Runner.Data;
                var placed = world.Characters.Present().Where(c => boot.Residents.PositionOf(c.Id).HasValue).OrderBy(c => c.Id.Value).ToList();
                var healer = placed.FirstOrDefault(c => Talehold.Sim.AI.Treatment.CanTreat(data, c));
                if (healer == null && placed.Count > 0)
                {
                    healer = placed[0];
                    healer.Skills.Add(new Talehold.Sim.Characters.SkillState(data.Balance.Treatment.Skill, 5));
                    Debug.Log($"[Main3D] 연출: {healer.Name}에게 치유 기술 5");
                }
                var others = placed.Where(c => c != healer).ToList();
                // 치유사에게서 가장 먼 주민이 쓰러진다(달려가는 길이 보이게, 시한 안에 닿는 거리)
                var dying = others.OrderByDescending(c => Math.Abs(c.Position.X - healer.Position.X) + Math.Abs(c.Position.Y - healer.Position.Y)).ThenBy(c => c.Id.Value).Skip(others.Count / 2).FirstOrDefault();
                var severe = others.FirstOrDefault(c => c != dying);
                if (healer != null && dying != null)
                {
                    Talehold.Sim.Combat.Aftermath.Injure(world, data, dying, Talehold.Sim.Characters.InjuryLevel.Dying);
                    if (severe != null) Talehold.Sim.Combat.Aftermath.Injure(world, data, severe, Talehold.Sim.Characters.InjuryLevel.Severe);
                    Debug.Log($"[Main3D] 연출: {dying.Name} 빈사, {severe?.Name} 중상, 치유사 {healer.Name}");
                    for (int i = 0; i < 3; i++) world.Tick();
                    world.Events.Flush();
                    Settle(); world.Tick(); Settle();
                    M3Shot(boot, outDir, "main3d_dying_scene", boot.Residents.PositionOf(dying.Id).Value, 205, 0.04f, hud: true);
                    boot.Markers.Selected = dying.Id;
                    boot.Info.Show(dying.Id);
                    Settle();
                    M3Shot(boot, outDir, "main3d_dying", boot.Residents.PositionOf(dying.Id).Value, 25, 0.05f, hud: true);
                    boot.Info.Close();
                    boot.Markers.Selected = null;
                    // 치유사가 곁에 닿아 치료를 시작할 때까지
                    for (int i = 0; i < 6 * 60 && !(healer.Action?.Def.Exec?.Kind == Talehold.Data.ExecKinds.Treat && healer.Action.Performing); i++) world.Tick();
                    Debug.Log($"[Main3D] 치료 시작: {healer.Action?.Def.Id} 수행={healer.Action?.Performing} 대상={(healer.Action?.Target.HasValue == true ? world.Characters.Get(healer.Action.Target.Value)?.Name : "-")} {world.Clock.Day}일 {world.Clock.Hour}시");
                    world.Events.Flush();
                    Settle(); world.Tick(); Settle();
                    boot.Markers.Selected = healer.Id; // 발밑 고리로 치유사를 가리킨다
                    var hp = boot.Residents.PositionOf(healer.Id); var dp = boot.Residents.PositionOf(dying.Id);
                    Debug.Log($"[Main3D] 치료 자세: 치유사 클립={boot.Residents.ClipOf(healer.Id)} 환자 클립={boot.Residents.ClipOf(dying.Id)} 거리={(hp.HasValue && dp.HasValue ? Vector3.Distance(hp.Value, dp.Value) : -1f):0.0} 칸거리={Talehold.Sim.Social.InteractionSystem.Distance(healer, dying):0.0}");
                    M3Shot(boot, outDir, "main3d_treat_scene", boot.Residents.PositionOf(dying.Id) ?? boot.Residents.PositionOf(healer.Id).Value, 160, 0.0f, hud: true);
                    boot.Markers.Selected = healer.Id;
                    boot.Info.Show(healer.Id);
                    Settle();
                    M3Shot(boot, outDir, "main3d_treat", boot.Residents.PositionOf(dying.Id) ?? boot.Residents.PositionOf(healer.Id).Value, 25, 0.05f, hud: true);
                    boot.Info.Close();
                    boot.Markers.Selected = null;
                    var infirmary = boot.FacilityCenter(data.Balance.Treatment.Place);
                    if (severe != null && infirmary.HasValue)
                    {
                        Debug.Log($"[Main3D] 중상 {severe.Name}: {severe.Action?.Def.Id} 수행={severe.Action?.Performing} 활동={severe.Activity}");
                        boot.Markers.Selected = severe.Id;
                        boot.Info.Show(severe.Id);
                        Settle();
                        M3Shot(boot, outDir, "main3d_infirmary", infirmary.Value, 25, 0.06f, hud: true);
                        boot.Info.Close();
                        boot.Markers.Selected = null;
                    }
                }
            }
            // 식당 안(15.3 자리 고르기·걸상): 확인 캡처용으로 주민 여섯에게 식사를 시작시킨다(끼니 재고와 무관하게 자리 고르기·앉기만 본다)
            {
                var gd = Talehold.Data.DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
                var eat = gd.Actions.Find(a => a.Id == "L3_Eat");
                var cc = boot.FacilityCenter("canteen") ?? Vector3.zero;
                foreach (var x in world.Characters.Present().OrderBy(x => (View.World3D.World3dPlan.ToWorld(x.Position.X, x.Position.Y) - cc).sqrMagnitude).ThenBy(x => x.Id.Value).Take(6)) Talehold.Sim.AI.LifeActionSystem.Start(world, x, eat, gd);
                for (int i = 0; i < 600 && world.Characters.All.Count(x => x.Activity == Talehold.Sim.Characters.Activity.Eating) < 2; i++) world.Tick();
            }
            Settle(); world.Tick(); Settle(); // 보간 앞뒤를 지금 칸으로(틱을 많이 건너뛰었다)
            var canteen = boot.FacilityCenter("canteen");
            if (canteen.HasValue)
            {
                // 문 여닫기 (09 9.0.6): 닫힌 식당 문을 강제로 열어 한 장, 닫아 한 장
                var door = boot.MapView.Doors.FirstOrDefault();
                if (door != null)
                {
                    boot.MapView.UpdateDoors((p, r) => true, 10f);
                    M3Shot(boot, outDir, "main3d_door_open", door.Center, 20, 0.06f, hud: false);
                    boot.MapView.UpdateDoors((p, r) => false, 10f);
                    M3Shot(boot, outDir, "main3d_door_closed", door.Center, 20, 0.06f, hud: false);
                }
                boot.MapView.SetOpen("canteen", true);
                Settle();
                M3Shot(boot, outDir, "main3d_canteen_meal", canteen.Value, 25, 0.1f, hud: false);
                var sitter = world.Characters.All.FirstOrDefault(x => x.Activity == Talehold.Sim.Characters.Activity.Eating);
                if (sitter != null && boot.Residents.PositionOf(sitter.Id) is Vector3 sp)
                    M3Shot(boot, outDir, "main3d_canteen_meal_close", sp, 0, 0.02f, hud: false);
                boot.MapView.SetOpen("canteen", false);
                var eaters = world.Characters.All.Where(x => world.Map.Seats.Of(x.Id)?.Place == "canteen").Select(x => $"{x.Name}@{world.Map.Seats.Of(x.Id).Tile} {x.Activity} 동작 {boot.Residents.ClipOf(x.Id)}");
                Debug.Log($"[Main3D] 식당 (Day {world.Clock.Day} {world.Clock.Hour}:{world.Clock.Minute:00}): " + string.Join(", ", eaters));
                foreach (var x in world.Characters.All.Where(x => world.Map.Seats.Of(x.Id)?.Place == "canteen"))
                {
                    var seatTrace = x.Action?.Seat;
                    if (seatTrace != null) Debug.Log($"[Main3D]   {x.Name} 자리 {seatTrace.Seat.Tile}: " + string.Join(" ", seatTrace.Factors.Select(f => f.LabelKey + " " + f.Delta.ToString("+0.0;-0.0"))));
                }
            }
            // 밤: 시계를 저녁까지 돌린다
            int toNight = ((20 * 60) - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int i = 0; i < toNight; i++) world.Tick();
            Settle();
            M3Shot(boot, outDir, "main3d_night", center, 25, cam.DefaultZoom01, hud: false);
            Debug.Log($"[Main3D] 스냅샷 끝: {Path.GetFullPath(outDir)} (Day {world.Clock.Day} {world.Clock.Hour}시)");
        }

        static bool BuildSnapshotWorld(Main3DBootstrap boot)
        {
            if (boot == null) return false;
            using var runner = new SerializedObject(boot.GetComponent<SimRunner>());
            var resume = runner.FindProperty("resume");
            bool wasResuming = resume.boolValue;
            resume.boolValue = false;
            runner.ApplyModifiedPropertiesWithoutUndo();
            try { return boot.Build(); } // 편집 모드에서 새 런을 만들고 틱만 직접 진행한다.
            finally
            {
                runner.Update();
                resume.boolValue = wasResuming;
                runner.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static void M3Shot(Main3DBootstrap boot, string outDir, string name, Vector3 target, float yaw, float zoom01, bool hud)
        {
            var rig = boot.CameraRig;
            rig.Target = target; rig.Yaw = yaw; rig.SetZoom01(zoom01);
            boot.Refresh(true);
            boot.Residents.SnapFacing();
            boot.Residents.SampleSnapshotPoses();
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
