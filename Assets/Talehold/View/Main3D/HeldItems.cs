using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 손에 든 물건 (20.3 보기): 생활 동작 → 손 소품 모델을 Humanoid 뼈(오른손·왼손·가슴)에 붙인다.
    /// 보기만 한다. 무엇을 드는지는 동작(Sim 행동에서 나온 것)이 정한다.
    /// </summary>
    public static class HeldItems
    {
        /// <summary>쥐는 곳 이름 → 뼈. both(두 손 앞)·shoulder는 가슴에 붙이고 위치 보정으로 맞춘다.</summary>
        public static HumanBodyBones BoneOf(string grip)
        {
            switch (grip)
            {
                case "left": return HumanBodyBones.LeftHand;
                case "both":
                case "shoulder": return HumanBodyBones.Chest;
                default: return HumanBodyBones.RightHand;
            }
        }

        /// <summary>
        /// 규칙대로 모델을 뼈 밑에 놓는다. 크기는 세계 높이 rule.height(유닛), 위치는 뼈 기준 rule.offset(유닛), 회전은 rule.euler.
        /// 모델·뼈가 없으면 null.
        /// </summary>
        public static GameObject Attach(Animator animator, Main3DArt art, Main3DConfig.HeldItem rule)
        {
            // art는 ReferenceEquals로 본다: 에디터 도구가 새 장면을 열면 자산이 "가짜 null"이 되지만 모델 목록은 쓸 수 있다
            if (animator == null || ReferenceEquals(art, null) || rule == null || !animator.isHuman) return null;
            var model = art.Find(rule.model);
            var bone = Bone(animator, BoneOf(rule.grip));
            if (model == null || bone == null) return null;
            var go = Object.Instantiate(model.prefab, bone);
            go.name = "Held_" + rule.model;
            if (model.material != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = model.material;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            // 쥐는 점(모델 자기 좌표): 회전 없이 세운 상태의 범위에서 비율로 고른다
            Vector3 gripLocal = Vector3.zero;
            if (rule.HasGrip)
            {
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                var mb = Bounds(go);
                var p = new Vector3(Mathf.Lerp(mb.min.x, mb.max.x, rule.gripAt[0]), Mathf.Lerp(mb.min.y, mb.max.y, rule.gripAt[1]), Mathf.Lerp(mb.min.z, mb.max.z, rule.gripAt[2]));
                gripLocal = go.transform.InverseTransformPoint(p);
            }
            go.transform.localRotation = Quaternion.Euler(rule.Euler);
            go.transform.localScale = Vector3.one;
            var b = Bounds(go);
            float k = rule.height / Mathf.Max(0.0001f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
            go.transform.localScale = Vector3.one * k;
            float s = Mathf.Max(0.0001f, bone.lossyScale.x);
            // 쥐는 점(gripAt)이 있으면 그 점을, 없으면 모델 가운데(center) 또는 원점(pivot)을 뼈 + 보정 위치에 둔다
            if (rule.HasGrip)
            {
                go.transform.localPosition = rule.Offset / s - go.transform.localRotation * (gripLocal * k);
                return go;
            }
            if (rule.anchor != "pivot")
            {
                b = Bounds(go);
                go.transform.localPosition -= bone.InverseTransformPoint(b.center);
            }
            go.transform.localPosition += rule.Offset / s;
            return go;
        }

        /// <summary>
        /// Humanoid 뼈. 애니메이터가 아직 초기화되지 않았으면(에디트 모드 등) GetBoneTransform이 null이라
        /// 아바타 설명의 사람 뼈 이름 → 모델 뼈 이름으로 찾는다.
        /// </summary>
        public static Transform Bone(Animator animator, HumanBodyBones which)
        {
            var t = animator.GetBoneTransform(which);
            if (t != null || animator.avatar == null) return t;
            string human = HumanTrait.BoneName[(int)which];
            foreach (var hb in animator.avatar.humanDescription.human)
                if (hb.humanName == human) return Find(animator.transform, hb.boneName);
            return null;
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = Find(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
