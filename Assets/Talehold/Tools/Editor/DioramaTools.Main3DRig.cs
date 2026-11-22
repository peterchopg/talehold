using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 주민 리그 점검(09 9.0.12): 사람형 아바타의 기준 자세(T자)가 맞는지, 동작을 입혔을 때 발이 뜨거나 묻히는지 숫자로 본다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.RigCheckMain3D -quit
    /// </summary>
    public static partial class DioramaTools
    {
        static readonly string[] RigCheckClips = { "Idle_A", "Sit_Chair_Idle", "Sit_Floor_Idle", "Hammering", "Digging", "Interact", "Lie_Idle", "Cheering" };

        [MenuItem("Talehold/Main3D/리그 점검")]
        public static void RigCheckMain3D()
        {
            PrepareTrial2Animations();
            var paths = new List<string> { T2Anim + "/Rig_Medium_General.fbx" };
            foreach (var dir in AssetDatabase.GetSubFolders(T2Art + "/Characters"))
            {
                string id = dir.Substring(dir.LastIndexOf('/') + 1);
                paths.Add($"{dir}/{id}.fbx");
            }
            var sb = new StringBuilder("[Main3D] 리그 점검\n");
            foreach (var p in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (prefab == null) continue;
                var go = (GameObject)Object.Instantiate(prefab);
                var anim = go.GetComponent<Animator>();
                if (anim == null || anim.avatar == null || !anim.avatar.isHuman) { sb.AppendLine($"{p}: 사람형 아바타 없음"); Object.DestroyImmediate(go); continue; }
                anim.applyRootMotion = false;
                anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(M3Dir + "/Resident.controller"); // 컨트롤러가 없으면 그래프 평가가 안 먹는다
                float bindL = ArmDrop(anim, true), bindR = ArmDrop(anim, false);
                float legL = LegTilt(anim, true);
                var handler = new HumanPoseHandler(anim.avatar, go.transform);
                var pose = new HumanPose();
                handler.GetHumanPose(ref pose);
                float muscleArmL = pose.muscles[System.Array.IndexOf(HumanTrait.MuscleName, "Left Arm Down-Up")];
                float muscleLegL = pose.muscles[System.Array.IndexOf(HumanTrait.MuscleName, "Left Upper Leg Front-Back")];
                // 모든 근육 0: 아바타가 바르면 어느 모델이든 같은 자세여야 한다
                var zero = pose;
                zero.muscles = new float[pose.muscles.Length];
                zero.bodyRotation = Quaternion.identity;
                handler.SetHumanPose(ref zero);
                float zeroL = ArmDrop(anim, true);
                float zeroElbow = Vector3.Angle(Bone(anim, HumanBodyBones.LeftLowerArm).position - Bone(anim, HumanBodyBones.LeftUpperArm).position,
                                                Bone(anim, HumanBodyBones.LeftHand).position - Bone(anim, HumanBodyBones.LeftLowerArm).position);
                handler.Dispose();
                float height = anim.humanScale;
                sb.AppendLine($"{System.IO.Path.GetFileNameWithoutExtension(p)}: 바인드 팔 아래로 L{bindL:F0}° R{bindR:F0}° 다리 기울기 {legL:F0}° | 바인드 근육 팔{muscleArmL:F2} 다리{muscleLegL:F2} | 근육0 팔 {zeroL:F0}° 팔꿈치 {zeroElbow:F0}° | humanScale {height:F2}");

                // 동작별 발·엉덩이 높이(뿌리 = 0)
                var line = new StringBuilder("   동작 ");
                foreach (var name in RigCheckClips)
                {
                    var clip = T2Clip(name);
                    if (clip == null) { line.Append($"{name}=없음 "); continue; }
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var graph = PlayableGraph.Create("rig");
                    var output = AnimationPlayableOutput.Create(graph, "out", anim);
                    var play = AnimationClipPlayable.Create(graph, clip);
                    output.SetSourcePlayable(play);
                    play.SetTime(clip.length * 0.3f);
                    graph.Evaluate();
                    graph.Destroy();
                    float hips = Bone(anim, HumanBodyBones.Hips).position.y;
                    float foot = Mathf.Min(Bone(anim, HumanBodyBones.LeftFoot).position.y, Bone(anim, HumanBodyBones.RightFoot).position.y);
                    float low = MinVertexY(go);
                    line.Append($"{name}[엉덩이 {hips:F2} 발 {foot:F2} 최저 {low:F2}] ");
                }
                sb.AppendLine(line.ToString());
                Object.DestroyImmediate(go);
            }
            Debug.Log(sb.ToString());
        }

        static Transform Bone(Animator a, HumanBodyBones b) => a.GetBoneTransform(b);

        /// <summary>위팔(어깨→팔꿈치)이 수평에서 아래로 몇 도인가. T자 ≈ 0, A자 ≈ 30~50.</summary>
        static float ArmDrop(Animator a, bool left)
        {
            var up = Bone(a, left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm).position;
            var lo = Bone(a, left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm).position;
            var d = (lo - up).normalized;
            return -Mathf.Asin(Mathf.Clamp(d.y, -1, 1)) * Mathf.Rad2Deg;
        }

        /// <summary>허벅지가 수직에서 몇 도 벌어졌나.</summary>
        static float LegTilt(Animator a, bool left)
        {
            var up = Bone(a, left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg).position;
            var lo = Bone(a, left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg).position;
            return Vector3.Angle(lo - up, Vector3.down);
        }

        static float MinVertexY(GameObject go)
        {
            float min = float.MaxValue;
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var m = new Mesh();
                smr.BakeMesh(m, true);
                var mat = smr.transform.localToWorldMatrix;
                foreach (var v in m.vertices) min = Mathf.Min(min, mat.MultiplyPoint3x4(v).y);
                Object.DestroyImmediate(m);
            }
            return min;
        }
    }
}
