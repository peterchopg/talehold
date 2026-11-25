using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.View.Main3D;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
// 시점별 자세는 PlayableGraph로 직접 평가한다(에디트 모드에서 Animator.Play/Update는 상태가 안 바뀐다)
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 주민 동작 확인 시트(09 9.0.12): 주민 모델에 동작 클립을 몇 시점씩 입혀 옆·앞에서 찍는다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.MotionSheetMain3D -quit
    /// 주민은 +Z(게임에서 "이동 방향")를 보게 둔다. 옆 줄은 오른쪽(+Z)으로 걸어야 정상.
    /// </summary>
    public static partial class DioramaTools
    {
        [MenuItem("Talehold/Main3D/동작 시트")]
        public static void MotionSheetMain3D()
        {
            string outDir = Arg("-protoOut") ?? "docs/art/main3d";
            Directory.CreateDirectory(outDir);
            var art = AssetDatabase.LoadAssetAtPath<Main3DArt>(M3Dir + "/Main3DArt.asset");
            if (art == null) { Debug.LogError("[Main3D] Main3DArt 없음"); return; }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(40, 30, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);

            var yawQ = Quaternion.Euler(0, Main3DConfig.Load().modelYaw, 0); // 게임과 같은 앞 방향 보정
            PrepareTrial2Animations(); // 컨트롤러에 없는 KayKit 클립도 이름으로 비교
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); // 발이 뜨는지 보이게 바닥판
            ground.transform.localScale = new Vector3(3f, 0.02f, 3f);
            ground.transform.position = new Vector3(0, -0.01f, 0);
            string[] ids = (Arg("-sheetIds") ?? "garon,gruk,mira").Split(',');
            string[] clips = (Arg("-sheetClips") ?? "Idle_A,Walk").Split(',');
            float[] times = { 0f, 0.25f, 0.5f, 0.75f };
            const int cell = 256;
            var views = new[] { ("side", Quaternion.Euler(0, -90, 0)), ("front", Quaternion.Euler(0, 180, 0)) };
            int cols = clips.Length * times.Length;
            int rows = ids.Length * views.Length;
            var sheet = new Texture2D(cols * cell, rows * cell, TextureFormat.RGB24, false);

            var camGo = new GameObject("SheetCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.82f, 0.8f, 0.74f);
            cam.orthographic = true;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            if (art.rendererIndex >= 0) data.SetRenderer(art.rendererIndex);
            var rt = new RenderTexture(cell, cell, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            var read = new Texture2D(cell, cell, TextureFormat.RGB24, false);

            foreach (var cl in art.residentController.animationClips)
            {
                var binds = AnimationUtility.GetCurveBindings(cl);
                var sb = new System.Text.StringBuilder();
                foreach (var bd in binds.Where(x => x.propertyName.Contains("Upper Leg Front-Back") || x.propertyName.Contains("Arm Down-Up") || x.propertyName.StartsWith("RootQ") || x.propertyName.Contains("Lower Leg Stretch")))
                {
                    var cv = AnimationUtility.GetEditorCurve(cl, bd);
                    float lo = cv.keys.Min(k => k.value), hi = cv.keys.Max(k => k.value);
                    sb.Append($" [{bd.propertyName} {lo:F2}~{hi:F2}]");
                }
                Debug.Log($"[Main3D] 클립 {cl.name}: humanMotion={cl.humanMotion} 곡선 {binds.Length}개{sb}");
            }
            for (int i = 0; i < ids.Length; i++)
            {
                var model = ids[i].StartsWith("kaykit:") ? SheetKayKit(ids[i].Substring(7)) : art.Resident(ids[i]);
                if (model == null) { Debug.LogWarning("[Main3D] 시트: 모델 없음 " + ids[i]); continue; }
                var body = (GameObject)Object.Instantiate(model.prefab);
                if (model.material != null)
                    foreach (var r in body.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => model.material).ToArray();
                var anim = body.GetComponent<Animator>() ?? body.AddComponent<Animator>();
                anim.applyRootMotion = false;
                anim.runtimeAnimatorController = art.residentController;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var b0 = SheetBounds(body);
                float h = b0.size.y;
                cam.orthographicSize = h * 0.62f;
                for (int c = 0; c < clips.Length; c++)
                {
                    int hash = Animator.StringToHash(clips[c]);
                    var clip = clips[c].StartsWith("fbx:")
                        ? AssetDatabase.LoadAllAssetsAtPath(clips[c].Substring(4)).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__preview__"))
                        : art.residentController.animationClips.FirstOrDefault(x => x.name == clips[c]) ?? T2Clip(clips[c]);
                    if (clip != null && i == 0) Debug.Log($"[Main3D] 시트 클립 {clips[c]} → {clip.name} {clip.length:F2}s human={clip.humanMotion}");
                    float len = clip != null ? clip.length : 1f;
                    for (int t = 0; t < times.Length; t++)
                    {
                        body.transform.SetPositionAndRotation(Vector3.zero, yawQ);
                        if (clip != null)
                        {
                            var graph = UnityEngine.Playables.PlayableGraph.Create("sheet");
                            var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "out", anim);
                            var play = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
                            output.SetSourcePlayable(play);
                            play.SetTime(len * times[t]);
                            graph.Evaluate();
                            graph.Destroy();
                        }
                        body.transform.SetPositionAndRotation(Vector3.zero, yawQ);
                        // 배치모드에선 스킨이 한 박자 늦게 그려지므로 현재 뼈 자세를 메시로 구워 그린다
                        var baked = new List<GameObject>();
                        foreach (var smr in body.GetComponentsInChildren<SkinnedMeshRenderer>())
                        {
                            var mesh = new Mesh();
                            smr.BakeMesh(mesh, true);
                            var go = new GameObject("baked");
                            go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                            go.AddComponent<MeshFilter>().sharedMesh = mesh;
                            go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                            smr.enabled = false;
                            baked.Add(go);
                        }
                        for (int v = 0; v < views.Length; v++)
                        {
                            var rot = views[v].Item2;
                            var center = new Vector3(0, h * 0.5f, 0);
                            cam.transform.SetPositionAndRotation(center - rot * Vector3.forward * 10f, rot);
                            cam.Render();
                            RenderTexture.active = rt;
                            read.ReadPixels(new Rect(0, 0, cell, cell), 0, 0);
                            read.Apply();
                            RenderTexture.active = null;
                            int col = c * times.Length + t;
                            int row = rows - 1 - (i * views.Length + v);
                            sheet.SetPixels(col * cell, row * cell, cell, cell, read.GetPixels());
                        }
                        foreach (var go in baked) { Object.DestroyImmediate(go.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(go); }
                        foreach (var smr in body.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.enabled = true;
                    }
                }
                Debug.Log($"[Main3D] 시트 {ids[i]}: 아바타 {(anim.avatar != null && anim.avatar.isHuman ? "사람형" : "없음")}, 높이 {h:F2}");
                Object.DestroyImmediate(body);
            }
            sheet.Apply();
            string path = Path.Combine(outDir, Arg("-sheetName") ?? "motion_sheet.png");
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Debug.Log("[Main3D] 동작 시트 " + Path.GetFullPath(path) + " (열: " + string.Join(",", clips) + " × " + times.Length + "시점, 줄: 주민별 옆/앞)");
        }

        /// <summary>
        /// 움직이는 동작 확인(09 9.0.12): 한 주민에 동작을 입혀 3/4 앞에서 프레임을 찍는다(파이썬이 GIF로 묶는다).
        ///   -frameId mira -frameClips idle,Candidates/m_idle_happy -frameCount 24 -protoOut 폴더
        /// 클립 이름은 Motions/ 아래 .anim 경로(확장자 없이).
        /// </summary>
        [MenuItem("Talehold/Main3D/동작 프레임")]
        public static void MotionFramesMain3D()
        {
            string outDir = Arg("-protoOut") ?? "Temp/motion_frames";
            var art = AssetDatabase.LoadAssetAtPath<Main3DArt>(M3Dir + "/Main3DArt.asset");
            string id = Arg("-frameId") ?? "mira";
            int count = int.TryParse(Arg("-frameCount"), out var n) ? n : 72;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(45, 150, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ground.transform.localScale = new Vector3(1.6f, 0.01f, 1.6f);
            ground.transform.position = new Vector3(0, -0.01f, 0);
            var model = art.Resident(id);
            var body = (GameObject)Object.Instantiate(model.prefab);
            if (model.material != null)
                foreach (var r in body.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => model.material).ToArray();
            var anim = body.GetComponent<Animator>() ?? body.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = art.residentController;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; // 안 보이는 것으로 쳐서 평가를 건너뛰지 않게
            var yawQ = Quaternion.Euler(0, Main3DConfig.Load().modelYaw, 0);
            body.transform.SetPositionAndRotation(Vector3.zero, yawQ);
            float h = SheetBounds(body).size.y;
            const int size = 320;
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.86f, 0.84f, 0.78f);
            cam.fieldOfView = 30;
            var data = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            if (art.rendererIndex >= 0) data.SetRenderer(art.rendererIndex);
            var rot = Quaternion.Euler(18, 215, 0); // 앞(+Z)에서 오른쪽으로 비낀 3/4
            // -frameFocus: 볼 높이(키 비율), -frameDist: 거리 배수(작을수록 가까이) — 손 소품 확인용
            float focus = float.TryParse(Arg("-frameFocus"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fy) ? fy : 0.5f;
            float distK = float.TryParse(Arg("-frameDist"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fd) ? fd : 2.2f;
            cam.transform.SetPositionAndRotation(new Vector3(0, h * focus, 0) - rot * Vector3.forward * (h * distK), rot);
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            var read = new Texture2D(size, size, TextureFormat.RGB24, false);
            // -frameHeld: 클립마다 손 소품 동작 이름(20.3, 쉼표로 클립과 같은 순서, 빈 칸이면 없음)
            var heldNames = (Arg("-frameHeld") ?? "").Split(',');
            var cfgHeld = Main3DConfig.Load();
            int clipIndex = -1;
            GameObject heldGo = null;
            foreach (var name in (Arg("-frameClips") ?? "idle,walk").Split(','))
            {
                clipIndex++;
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{M3Motions}/{name}.anim");
                if (clip == null) { Debug.LogWarning("[Main3D] 프레임: 클립 없음 " + name); continue; }
                if (heldGo != null) Object.DestroyImmediate(heldGo);
                heldGo = clipIndex < heldNames.Length ? HeldItems.Attach(anim, art, cfgHeld.HeldOf(heldNames[clipIndex]) ?? cfgHeld.HeldOfItem(heldNames[clipIndex])) : null;
                string heldTag = clipIndex < heldNames.Length && !string.IsNullOrEmpty(heldNames[clipIndex]) ? "_" + heldNames[clipIndex] : "";
                string dir = Path.Combine(outDir, name.Replace('/', '_') + heldTag);
                Directory.CreateDirectory(dir);
                var set = AnimationUtility.GetAnimationClipSettings(clip);
                // 초당 12장으로 실제 속도대로, 길면 앞 count장(기본 72 = 6초)까지. 멈춘 자세(hold)는 한 장.
                int frames = Mathf.Clamp(Mathf.CeilToInt(clip.length * 12f), 2, count);
                for (int f = 0; f < frames; f++)
                {
                    body.transform.SetPositionAndRotation(Vector3.zero, yawQ);
                    var graph = PlayableGraph.Create("frames");
                    var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "out", anim);
                    var play = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
                    output.SetSourcePlayable(play);
                    play.SetTime(f / 12f);
                    graph.Evaluate();
                    graph.Destroy();
                    body.transform.SetPositionAndRotation(Vector3.zero, yawQ);
                    var baked = new List<GameObject>();
                    foreach (var smr in body.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        var mesh = new Mesh();
                        smr.BakeMesh(mesh, true);
                        var go = new GameObject("baked");
                        go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                        smr.enabled = false;
                        baked.Add(go);
                    }
                    cam.Render();
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    read.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, $"f{f:00}.png"), read.EncodeToPNG());
                    foreach (var go in baked) { Object.DestroyImmediate(go.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(go); }
                    foreach (var smr in body.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.enabled = true;
                }
                Debug.Log($"[Main3D] 프레임 {name}: {frames}장 {clip.length:F2}s");
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
        }

        /// <summary>비교용: KayKit 캐릭터를 임시 폴더에 복사해 Humanoid로 가져온다.</summary>
        static Main3DArt.Model SheetKayKit(string name)
        {
            const string dir = "Assets/_SheetTmp";
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets", "_SheetTmp");
            string dst = $"{dir}/{name}.fbx";
            if (!File.Exists(dst)) { File.Copy($"{KayKit}/Characters/{name}.fbx", dst); AssetDatabase.ImportAsset(dst); }
            var imp = (ModelImporter)AssetImporter.GetAtPath(dst);
            if (imp.animationType != ModelImporterAnimationType.Human) { imp.animationType = ModelImporterAnimationType.Human; imp.SaveAndReimport(); }
            return new Main3DArt.Model { id = name, prefab = AssetDatabase.LoadAssetAtPath<GameObject>(dst) };
        }

        static Bounds SheetBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.one);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
