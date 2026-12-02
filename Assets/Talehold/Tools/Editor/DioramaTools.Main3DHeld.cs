using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.View.Main3D;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 손 도구 점검(09-resident-motion-3d 이동과 농사): 주민 모델에 생활 동작을 입히고 view3d.json heldItems 규칙대로 도구를 쥐여
    /// 동작의 네 순간 × 두 방향을 크게 찍어 동작마다 한 장으로 모은다. 빌드 없이 규칙 숫자를 고치며 본다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.HeldCheckMain3D -heldOut &lt;폴더&gt; -quit
    /// 선택: -heldMotions dig,sow,water,harvest · -heldModels garon,ella,albert
    /// 동작 후보 비교: -heldClips 이름,이름 (컨트롤러 상태 · Trial2 공유 클립 · Motions/{이름}.anim) → 첫 모델로 줄마다 클립을 바꾸고
    /// 도구는 -heldMotions 첫 규칙(동작 또는 품목 이름). 결과 held_clips.png
    /// </summary>
    public static partial class DioramaTools
    {
        static float[] HeldTimes = { 0.1f, 0.35f, 0.6f, 0.85f };
        static float[] HeldYaws = { 200f, 290f };
        const int HeldW = 240, HeldH = 300;

        [MenuItem("Talehold/Main3D/손 도구 점검")]
        public static void HeldCheckMain3D()
        {
            HeldCheckMain3D(Arg("-heldOut") ?? "Temp/HeldCheck");
        }

        public static void HeldCheckMain3D(string outDir)
        {
            // -heldTimes 0.1,0.3 · -heldYaws 200: 찍을 순간(클립 길이 비율)과 방향
            HeldTimes = (Arg("-heldTimes") ?? "0.1,0.35,0.6,0.85").Split(',').Select(float.Parse).ToArray();
            HeldYaws = (Arg("-heldYaws") ?? "200,290").Split(',').Select(float.Parse).ToArray();
            var motions = (Arg("-heldMotions") ?? "dig,sow,water,harvest,harvest_pull,practice").Split(',');
            var models = (Arg("-heldModels") ?? "garon,ella,albert").Split(',');
            // -heldAxis "1,0,0;-1,0,0": 첫 모델로 줄마다 축 후보를 바꿔 본다(규칙의 aimDir가 있을 때)
            var axes = Arg("-heldAxis")?.Split(';').Select(a => a.Split(',').Select(float.Parse).ToArray()).ToArray();
            if (axes != null) models = Enumerable.Repeat(models[0], axes.Length).ToArray();
            // -heldEuler "x,y,z;x,y,z": 첫 모델·첫 클립으로 줄마다 한 손 회전 후보(euler)를 바꿔 본다
            var eulers = Arg("-heldEuler")?.Split(';').Select(a => a.Split(',').Select(float.Parse).ToArray()).ToArray();
            Directory.CreateDirectory(outDir);
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var art = AssetDatabase.LoadAssetAtPath<Main3DArt>(M3Dir + "/Main3DArt.asset");
            var cfg = Main3DConfig.Load();
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(M3Dir + "/Resident.controller");
            var cam = Object.FindFirstObjectByType<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.6f, 0.55f);
            cam.orthographic = false;
            cam.fieldOfView = 30f;
            var rt = new RenderTexture(HeldW, HeldH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.aspect = (float)HeldW / HeldH;
            var log = new System.Text.StringBuilder("[Main3D] 손 도구 점검\n");

            var clipNames = Arg("-heldClips")?.Split(',');
            if (clipNames != null)
            {
                PrepareTrial2Animations();
                var rule0 = cfg.HeldOf(motions[0]) ?? cfg.HeldOfItem(motions[0]);
                var picked = clipNames.Select(n =>
                    ctrl.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == n)?.motion as AnimationClip
                    ?? T2Clip(n) ?? AssetDatabase.LoadAssetAtPath<AnimationClip>($"{M3Motions}/{n}.anim")
                    ?? (n.EndsWith(".fbx") ? AssetDatabase.LoadAllAssetsAtPath(n).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__")) : null)).ToArray();
                for (int i = 0; i < clipNames.Length; i++) log.AppendLine($"줄 {i + 1}: {clipNames[i]} → {(picked[i] != null ? picked[i].name + $" {picked[i].length:F2}초 사람형 {picked[i].humanMotion}" : "없음")}");
                if (eulers != null)
                    RenderRows(Path.Combine(outDir, "held_euler.png"), art, cfg, ctrl, cam, rt, Enumerable.Repeat(models[0], eulers.Length).ToArray(),
                        Enumerable.Repeat(picked[0], eulers.Length).ToArray(), null, rule0, log, null, eulers);
                else
                    RenderRows(Path.Combine(outDir, "held_clips.png"), art, cfg, ctrl, cam, rt, Enumerable.Repeat(models[0], picked.Length).ToArray(), picked, null, rule0, log);
                motions = new string[0];
            }
            foreach (var motion in motions)
            {
                string stateName = Main3DPlan.Lookup(cfg.Clips, motion, cfg.defaultClip);
                var state = ctrl.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == stateName);
                var clip = state?.motion as AnimationClip;
                var rule = cfg.HeldOf(motion) ?? (motion == "practice" ? cfg.HeldOfItem("sword") : null);
                log.AppendLine($"{motion}: 상태 {stateName} 클립 {(clip != null ? clip.name : "없음")} 도구 {(rule != null ? rule.model + "@" + rule.grip : "없음")}");
                if (axes != null && rule != null) { RenderAxes(Path.Combine(outDir, "held_" + motion + ".png"), art, cfg, ctrl, cam, rt, models, clip, state, rule, axes, log); continue; }
                RenderRows(Path.Combine(outDir, "held_" + motion + ".png"), art, cfg, ctrl, cam, rt, models, Enumerable.Repeat(clip, models.Length).ToArray(), state, rule, log);
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(outDir, "held_check.txt"), log.ToString());
        }

        /// <summary>줄마다 (모델, 클립)을 네 순간 × 두 방향으로 찍어 한 장에 모은다. axes가 있으면 줄마다 규칙 축을 바꾼다.</summary>
        static void RenderRows(string path, Main3DArt art, Main3DConfig cfg, AnimatorController ctrl, Camera cam, RenderTexture rt,
            string[] models, AnimationClip[] clips, AnimatorState state, Main3DConfig.HeldItem rule, System.Text.StringBuilder log, float[][] axes = null, float[][] eulers = null)
        {
            var sheet = new Texture2D(HeldW * HeldTimes.Length * HeldYaws.Length, HeldH * models.Length, TextureFormat.RGB24, false);
            for (int row = 0; row < models.Length; row++)
            {
                var model = art.Resident(models[row]);
                var clip = clips[row];
                if (model == null || clip == null) continue;
                var root = new GameObject("Held_" + models[row]).transform;
                var body = (GameObject)Object.Instantiate(model.prefab, root);
                if (model.material != null)
                    foreach (var r in body.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => model.material).ToArray();
                var anim = body.GetComponent<Animator>() ?? body.AddComponent<Animator>();
                foreach (var smr in body.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.forceMatrixRecalculationPerRender = true; // 에디터 연속 렌더에서 스킨이 낡은 자세로 남지 않게
                anim.applyRootMotion = false;
                anim.runtimeAnimatorController = ctrl;
                body.transform.localRotation = Quaternion.Euler(0, cfg.modelYaw, 0);
                float h = cfg.HeightOf(models[row]);
                var b = RenderBounds(body);
                body.transform.localScale = Vector3.one * (h / Mathf.Max(0.01f, b.size.y));
                b = RenderBounds(body);
                body.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
                if (axes != null) rule.axis = axes[row];
                if (eulers != null) rule.euler = eulers[row];
                var held = rule != null ? HeldItems.Attach(anim, art, rule) : null;
                for (int ti = 0; ti < HeldTimes.Length; ti++)
                {
                    var graph = PlayableGraph.Create("held");
                    var output = AnimationPlayableOutput.Create(graph, "out", anim);
                    var play = AnimationClipPlayable.Create(graph, clip);
                    output.SetSourcePlayable(play);
                    float t = state != null && state.speed == 0f ? state.cycleOffset : HeldTimes[ti];
                    play.SetTime(clip.length * t);
                    graph.Evaluate();
                    graph.Evaluate(); // 에디터에서 첫 평가는 자세가 안 먹을 때가 있다
                    graph.Destroy();
                    HeldItems.Aim(held, anim, rule, t);
                    // 걸어 나가는 동작(루트 이동)은 엉덩이를 가운데로 당겨 화면 안에 둔다
                    root.position = Vector3.zero;
                    var hips = HeldItems.Bone(anim, HumanBodyBones.Hips).position;
                    log.AppendLine($"   {clip.name} t{HeldTimes[ti]:F2} 엉덩이 앞뒤 {hips.z:F2} 좌우 {hips.x:F2}");
                    root.position = new Vector3(-hips.x, 0, -hips.z);
                    // -heldClose: 오른손을 가까이(쥐는 자리 보기)
                    bool close = Arg("-heldClose") != null;
                    var target = close ? HeldItems.Bone(anim, HumanBodyBones.RightHand).position : new Vector3(0, h * 0.5f, 0);
                    for (int yi = 0; yi < HeldYaws.Length; yi++)
                    {
                        bool top = Arg("-heldTop") != null; // 누운 자세: 위에서 엉덩이를 내려다본다
                        if (top) target = HeldItems.Bone(anim, HumanBodyBones.Hips).position;
                        var rot = Quaternion.Euler(top ? 65f : 12f, HeldYaws[yi], 0);
                        cam.transform.SetPositionAndRotation(target + rot * new Vector3(0, 0, close ? -1.4f : -h * 2.1f), rot);
                        cam.Render();
                        RenderTexture.active = rt;
                        int x = (yi * HeldTimes.Length + ti) * HeldW, y = (models.Length - 1 - row) * HeldH;
                        sheet.ReadPixels(new Rect(0, 0, HeldW, HeldH), x, y);
                        RenderTexture.active = null;
                    }
                    if (ti == 1 && held != null)
                    {
                        var hand = HeldItems.Bone(anim, HumanBodyBones.LeftHand).position;
                        var right = HeldItems.Bone(anim, HumanBodyBones.RightHand).position;
                        var hb = RenderBounds(held);
                        log.AppendLine($"   {models[row]} t{HeldTimes[ti]:F2}: 도구 가운데-오른손 {(hb.center - right).magnitude:F2} 왼손-오른손 {(hand - right).magnitude:F2} 도구 크기 {hb.size.magnitude:F2}");
                    }
                }
                Object.DestroyImmediate(root.gameObject);
            }
            sheet.Apply();
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
        }

        static void RenderAxes(string path, Main3DArt art, Main3DConfig cfg, AnimatorController ctrl, Camera cam, RenderTexture rt,
            string[] models, AnimationClip clip, AnimatorState state, Main3DConfig.HeldItem rule, float[][] axes, System.Text.StringBuilder log) =>
            RenderRows(path, art, cfg, ctrl, cam, rt, models, Enumerable.Repeat(clip, models.Length).ToArray(), state, rule, log, axes);

        /// <summary>
        /// 손 축 재기: 서 있기(Idle) 자세에서 오른손 뼈의 자체 축으로 본 손가락 방향(아래팔 → 손)과 몸 앞쪽.
        ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.HandAxesMain3D -quit
        /// </summary>
        public static void HandAxesMain3D()
        {
            var art = AssetDatabase.LoadAssetAtPath<Main3DArt>(M3Dir + "/Main3DArt.asset");
            var cfg = Main3DConfig.Load();
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(M3Dir + "/Resident.controller");
            var clip = ctrl.layers[0].stateMachine.states.Select(s => s.state).First(s => s.name == cfg.defaultClip).motion as AnimationClip;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("[Main3D] 오른손 축 (손 뼈 자체 좌표)");
            foreach (var m in art.residents)
            {
                var root = new GameObject("Probe").transform;
                var body = (GameObject)Object.Instantiate(m.prefab, root);
                var anim = body.GetComponent<Animator>();
                anim.runtimeAnimatorController = ctrl;
                body.transform.localRotation = Quaternion.Euler(0, cfg.modelYaw, 0);
                var graph = PlayableGraph.Create("probe");
                var output = AnimationPlayableOutput.Create(graph, "out", anim);
                var play = AnimationClipPlayable.Create(graph, clip);
                output.SetSourcePlayable(play);
                play.SetTime(clip.length * 0.3f);
                graph.Evaluate(); graph.Evaluate(); graph.Destroy();
                var hand = HeldItems.Bone(anim, HumanBodyBones.RightHand);
                var fore = HeldItems.Bone(anim, HumanBodyBones.RightLowerArm);
                var finger = hand.InverseTransformDirection((hand.position - fore.position).normalized);
                var front = hand.InverseTransformDirection(root.forward);
                var side = hand.InverseTransformDirection(-root.right);
                sb.AppendLine($"{m.id}: 손가락 {finger.x:F2},{finger.y:F2},{finger.z:F2} · 앞 {front.x:F2},{front.y:F2},{front.z:F2} · 몸 바깥(오른쪽) {side.x:F2},{side.y:F2},{side.z:F2} · 손 길이 {(hand.position - fore.position).magnitude * 0.0f:F2}");
                Object.DestroyImmediate(root.gameObject);
            }
            Debug.Log(sb.ToString());
            File.WriteAllText("Temp/hand_axes.txt", sb.ToString());
        }

        /// <summary>
        /// 새 동작만 더하기: -motionsIn 폴더에서 동작을 뽑고(ImportVarcoMotions), 주민 컨트롤러에 없는 상태만 덧붙인다.
        /// 장면 만들기(BuildMain3D)와 달리 컨트롤러를 지우지 않아 GUID·장면이 그대로다.
        ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.AddMain3DMotions -motionsIn &lt;폴더&gt; -quit
        /// </summary>
        [MenuItem("Talehold/Main3D/새 동작만 더하기")]
        public static void AddMain3DMotions()
        {
            if (Arg("-motionsIn") != null) ImportVarcoMotions();
            var cfg = Main3DConfig.Load();
            // source가 "KayKit 이름"이고 .anim이 없으면 Trial2 공유 클립(사람형)에서 뽑는다
            foreach (var m in cfg.motionClips)
            {
                string outPath = $"{M3Motions}/{m.file}.anim";
                if (m.source == null || !m.source.StartsWith("KayKit ") || AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath) != null) continue;
                PrepareTrial2Animations();
                var src = T2Clip(m.source.Substring("KayKit ".Length));
                if (src == null) { Debug.LogWarning("[Main3D] KayKit 클립 없음: " + m.source); continue; }
                var copy = Object.Instantiate(src);
                copy.name = m.file;
                var set = AnimationUtility.GetAnimationClipSettings(copy);
                set.loopTime = m.loop; set.loopBlend = m.loop;
                set.loopBlendOrientation = true; set.loopBlendPositionY = true; set.loopBlendPositionXZ = true;
                set.keepOriginalOrientation = true; set.keepOriginalPositionY = true; set.keepOriginalPositionXZ = true;
                AnimationUtility.SetAnimationClipSettings(copy, set);
                AssetDatabase.CreateAsset(copy, outPath);
                Debug.Log($"[Main3D] 동작 {m.file} ← {m.source}");
            }
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(M3Dir + "/Resident.controller");
            var sm = ctrl.layers[0].stateMachine;
            foreach (var m in cfg.motionClips)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{M3Motions}/{m.file}.anim");
                if (clip == null) { Debug.LogWarning($"[Main3D] 동작 없음: {m.state}({m.file})"); continue; }
                var have = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == m.state);
                if (have != null) { have.motion = clip; continue; } // 다시 뽑은 클립은 새 GUID라 다시 가리킨다
                var st = sm.AddState(m.state);
                st.motion = clip;
                st.speed = m.hold >= 0 ? 0f : m.speed;
                if (m.hold >= 0) st.cycleOffset = m.hold;
                Debug.Log($"[Main3D] 상태 더함: {m.state} ← {m.file}");
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
        }

        /// <summary>세계 범위. 스킨 메시는 구워서 꼭짓점으로 잰다(에디터 배치모드의 스킨 범위 상자는 실제보다 크다).</summary>
        static Bounds RenderBounds(GameObject go)
        {
            bool any = false;
            var b = new Bounds(go.transform.position, Vector3.zero);
            void Add(Vector3 p) { if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p); }
            var baked = new Mesh();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.BakeMesh(baked, true);
                    foreach (var v in baked.vertices) Add(smr.transform.TransformPoint(v));
                }
                else { Add(r.bounds.min); Add(r.bounds.max); }
            }
            Object.DestroyImmediate(baked);
            return b;
        }
    }
}
