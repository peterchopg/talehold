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
    /// </summary>
    public static partial class DioramaTools
    {
        static readonly float[] HeldTimes = { 0.1f, 0.35f, 0.6f, 0.85f };
        static readonly float[] HeldYaws = { 200f, 290f };
        const int HeldW = 240, HeldH = 300;

        [MenuItem("Talehold/Main3D/손 도구 점검")]
        public static void HeldCheckMain3D()
        {
            string outDir = Arg("-heldOut") ?? "Temp/HeldCheck";
            var motions = (Arg("-heldMotions") ?? "dig,sow,water,harvest").Split(',');
            var models = (Arg("-heldModels") ?? "garon,ella,albert").Split(',');
            // -heldAxis "1,0,0;-1,0,0": 첫 모델로 줄마다 축 후보를 바꿔 본다(규칙의 aimDir가 있을 때)
            var axes = Arg("-heldAxis")?.Split(';').Select(a => a.Split(',').Select(float.Parse).ToArray()).ToArray();
            if (axes != null) models = Enumerable.Repeat(models[0], axes.Length).ToArray();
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

            foreach (var motion in motions)
            {
                string stateName = Main3DPlan.Lookup(cfg.Clips, motion, cfg.defaultClip);
                var state = ctrl.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == stateName);
                var clip = state?.motion as AnimationClip;
                var rule = cfg.HeldOf(motion);
                log.AppendLine($"{motion}: 상태 {stateName} 클립 {(clip != null ? clip.name : "없음")} 도구 {(rule != null ? rule.model + "@" + rule.grip : "없음")}");
                var sheet = new Texture2D(HeldW * HeldTimes.Length * HeldYaws.Length, HeldH * models.Length, TextureFormat.RGB24, false);
                for (int row = 0; row < models.Length; row++)
                {
                    var model = art.Resident(models[row]);
                    if (model == null || clip == null) continue;
                    var root = new GameObject("Held_" + models[row]).transform;
                    var body = (GameObject)Object.Instantiate(model.prefab, root);
                    if (model.material != null)
                        foreach (var r in body.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => model.material).ToArray();
                    var anim = body.GetComponent<Animator>() ?? body.AddComponent<Animator>();
                    anim.applyRootMotion = false;
                    anim.runtimeAnimatorController = ctrl;
                    body.transform.localRotation = Quaternion.Euler(0, cfg.modelYaw, 0);
                    float h = cfg.HeightOf(models[row]);
                    var b = RenderBounds(body);
                    body.transform.localScale = Vector3.one * (h / Mathf.Max(0.01f, b.size.y));
                    b = RenderBounds(body);
                    body.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
                    if (axes != null && rule != null) rule.axis = axes[row];
                    var held = rule != null ? HeldItems.Attach(anim, art, rule) : null;
                    for (int ti = 0; ti < HeldTimes.Length; ti++)
                    {
                        var graph = PlayableGraph.Create("held");
                        var output = AnimationPlayableOutput.Create(graph, "out", anim);
                        var play = AnimationClipPlayable.Create(graph, clip);
                        output.SetSourcePlayable(play);
                        float t = state.speed == 0f ? state.cycleOffset : HeldTimes[ti];
                        play.SetTime(clip.length * t);
                        graph.Evaluate();
                        graph.Evaluate(); // 에디터에서 첫 평가는 자세가 안 먹을 때가 있다
                        graph.Destroy();
                        HeldItems.Aim(held, anim, rule);
                        var target = new Vector3(0, h * 0.5f, 0);
                        for (int yi = 0; yi < HeldYaws.Length; yi++)
                        {
                            var rot = Quaternion.Euler(12f, HeldYaws[yi], 0);
                            cam.transform.SetPositionAndRotation(target + rot * new Vector3(0, 0, -h * 2.1f), rot);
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
                File.WriteAllBytes(Path.Combine(outDir, "held_" + motion + ".png"), sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(outDir, "held_check.txt"), log.ToString());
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
