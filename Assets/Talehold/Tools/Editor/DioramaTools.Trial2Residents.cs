using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 2차 시험 주민(H2): VARCO AI 리깅(사람형) 주민 3명에 KayKit 동작을 Humanoid로 다시 가져와 공유한다.
    /// 1차의 KayKit 주민은 연출 코드가 그대로 쓰도록 남겨 두고 숨긴다.
    /// </summary>
    public static partial class DioramaTools
    {
        const string T2Anim = T2Art + "/Animations";
        /// <summary>VARCO 주민 FBX의 앞 방향 보정(축 변환 뒤 등을 보고 선다).</summary>
        const float VarcoForwardYaw = 0f;
        static readonly string[] SharedAnimFiles = { "Rig_Medium_General", "Rig_Medium_MovementBasic", "Rig_Medium_Simulation", "Rig_Medium_Tools" };

        /// <summary>시험 주민 한 명: 원형 ID, 화면 높이(유닛), 시작 동작.</summary>
        static readonly (string id, float height)[] T2Residents = { ("garon", 1.85f), ("bron", 1.35f), ("mira", 1.62f) };

        public sealed class T2Resident
        {
            public string Id;
            public GameObject Go;
            public Animator Animator;
        }

        static readonly Dictionary<string, AnimationClip> T2Clips = new Dictionary<string, AnimationClip>();

        /// <summary>KayKit 동작 FBX를 Trial2/Animations로 복사(없을 때만)해 Humanoid로 가져오게 한다.</summary>
        static void PrepareTrial2Animations()
        {
            EnsureFolder(T2Anim);
            bool copied = false;
            foreach (var f in SharedAnimFiles)
            {
                string dst = $"{T2Anim}/{f}.fbx";
                if (File.Exists(dst)) continue;
                File.Copy($"{KayKit}/Animations/{f}.fbx", dst);
                copied = true;
            }
            if (copied) AssetDatabase.Refresh();
            T2Clips.Clear();
            foreach (var f in SharedAnimFiles)
                foreach (var c in AssetDatabase.LoadAllAssetsAtPath($"{T2Anim}/{f}.fbx").OfType<AnimationClip>())
                    if (!c.name.StartsWith("__preview__") && !T2Clips.ContainsKey(c.name)) T2Clips[c.name] = c;
            foreach (var (id, _) in T2Residents)
                foreach (var c in AssetDatabase.LoadAllAssetsAtPath($"{T2Art}/Characters/{id}/{id}.fbx").OfType<AnimationClip>())
                    if (!c.name.StartsWith("__preview__")) T2Clips[$"varco_walk_{id}"] = c;
            var avatar = AssetDatabase.LoadAllAssetsAtPath($"{T2Anim}/Rig_Medium_General.fbx").OfType<Avatar>().FirstOrDefault();
            var probe = T2Clip("Cheering");
            Debug.Log($"[Trial2] 공유 클립 {T2Clips.Count}개, KayKit Humanoid 아바타 {(avatar != null && avatar.isHuman ? "정상" : "실패")}, Cheering humanMotion={(probe != null && probe.humanMotion)}");
        }

        static AnimationClip T2Clip(string name) => T2Clips.TryGetValue(name, out var c) ? c : null;

        static List<T2Resident> BuildVarcoResidents(Transform world)
        {
            var list = new List<T2Resident>();
            var root = Group(world, "Trial2Residents");
            foreach (var (id, height) in T2Residents)
            {
                var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{T2Art}/Characters/{id}/{id}.fbx");
                if (src == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
                go.name = "T2_" + id;
                go.transform.SetParent(root, false);
                var m = VarcoMaterial($"Characters/{id}");
                if (m != null)
                    foreach (var r in go.GetComponentsInChildren<Renderer>())
                        r.sharedMaterials = r.sharedMaterials.Select(_ => m).ToArray();
                var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
                anim.applyRootMotion = false;
                var b = Bounds(go);
                go.transform.localScale = Vector3.one * (height / Mathf.Max(0.001f, b.size.y));
                list.Add(new T2Resident { Id = id, Go = go, Animator = anim });
                Debug.Log($"[Trial2] 주민 {id}: 아바타 {(anim.avatar != null && anim.avatar.isHuman ? "사람형" : "없음/일반")}, 원래 높이 {b.size.y:F2}");
            }
            return list;
        }

        /// <summary>Humanoid 클립을 에디트 모드에서 한 프레임 평가해 자세를 굳힌다(PlayableGraph).</summary>
        static void PoseHumanoid(T2Resident r, string clipName, float t01, Vector3 pos, float yaw)
        {
            r.Go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw + VarcoForwardYaw, 0));
            var clip = T2Clip(clipName);
            if (clip == null || r.Animator == null || r.Animator.avatar == null) { Debug.LogWarning($"[Trial2] 자세 실패 {r.Id} {clipName}"); return; }
            // 상태 하나짜리 컨트롤러를 붙이고 Animator를 직접 진행시킨다(에디트 모드에서도 Humanoid가 뼈에 쓰인다)
            LoopController(r, clipName);
            r.Animator.Rebind();
            r.Animator.Update(0f);
            r.Animator.Update(clip.length * t01);
            r.Go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw + VarcoForwardYaw, 0));
            // 발이 땅에 닿게: 가장 낮은 점을 y = 지형 높이로
            var b = Bounds(r.Go);
            r.Go.transform.position += new Vector3(0, pos.y - b.min.y, 0);
        }

        /// <summary>Play 모드에서도 제자리 반복 동작이 보이게 상태 하나짜리 컨트롤러를 붙인다.</summary>
        static void LoopController(T2Resident r, string clipName)
        {
            var clip = T2Clip(clipName);
            if (clip == null) return;
            EnsureFolder(T2Gen + "/Controllers");
            string path = $"{T2Gen}/Controllers/{r.Id}_{clipName}.controller";
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPathWithClip(path, clip);
            r.Animator.runtimeAnimatorController = ctrl;
        }

        static Transform HandSocket(T2Resident r, bool right)
            => r.Animator != null && r.Animator.isHuman ? r.Animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand) : null;
    }
}
