using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>양손 연장의 쥐는 점(모델 자기 좌표). 겨누기가 매 프레임 쓴다.</summary>
    public sealed class HeldGrip : MonoBehaviour
    {
        public Vector3 Local;
        /// <summary>겨누지 않을 때 돌아갈 한 손 자세(손 뼈 기준).</summary>
        public Vector3 RestPosition;
        public Quaternion RestRotation;
        public Vector3 Spout;
        public LineRenderer Water;

        void OnDestroy()
        {
            if (Water != null) Main3DPlan.Kill(Water.sharedMaterial);
        }
    }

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

        static GameObject GatherTool(string model, Transform hand, Material material)
        {
            if (model != "hand_axe" && model != "hand_pickaxe") return null;
            var root = new GameObject(model);
            root.transform.SetParent(hand, false);
            var wood = new Color(0.33f, 0.19f, 0.09f);
            var metal = new Color(0.55f, 0.60f, 0.62f);
            void Part(string name, Vector3 at, Vector3 size, float angle, Color color)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = name;
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = at;
                part.transform.localScale = size;
                part.transform.localRotation = Quaternion.Euler(0, 0, angle);
                Main3DPlan.Kill(part.GetComponent<Collider>());
                var renderer = part.GetComponent<Renderer>();
                if (material != null) renderer.sharedMaterial = material;
                var properties = new MaterialPropertyBlock();
                properties.SetColor("_BaseColor", color);
                properties.SetColor("_Color", color);
                renderer.SetPropertyBlock(properties);
            }
            Part("Handle", new Vector3(0, 0.47f, 0), new Vector3(0.065f, 0.94f, 0.065f), 0, wood);
            Part("Socket", new Vector3(0, 0.84f, 0), new Vector3(0.15f, 0.09f, 0.11f), 0, metal);
            if (model == "hand_axe")
                Part("Blade", new Vector3(0.13f, 0.82f, 0), new Vector3(0.17f, 0.22f, 0.055f), -9, metal);
            else
            {
                Part("Point", new Vector3(0.16f, 0.80f, 0), new Vector3(0.25f, 0.05f, 0.08f), -19, metal);
                Part("Chisel", new Vector3(-0.15f, 0.80f, 0), new Vector3(0.21f, 0.06f, 0.09f), 17, metal);
            }
            return root;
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
            if (bone == null) return null;
            var go = model == null ? GatherTool(rule.model, bone, art.Find("hand_hammer")?.material) : Object.Instantiate(model.prefab, bone);
            if (go == null) return null;
            go.name = "Held_" + rule.model;
            if (model?.material != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = model.material;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            // 쥐는 점(모델 자기 좌표): 회전 없이 세운 상태의 범위에서 비율로 고른다
            Vector3 gripLocal = Vector3.zero, spout = Vector3.zero;
            if (rule.HasGrip)
            {
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                var mb = Bounds(go);
                gripLocal = go.transform.InverseTransformPoint(BoundsPoint(mb, rule.gripAt));
                if (rule.spoutAt?.Length >= 3)
                    spout = go.transform.InverseTransformPoint(BoundsPoint(mb, rule.spoutAt));
            }
            // 주먹 쥐기(rule.fist): 자루 축이 손가락과 직각으로 손바닥을 지나고, 날은 엄지 쪽으로 나간다
            Vector3 thumb = Vector3.zero, fingers = Vector3.zero;
            bool fist = rule.fist && rule.HasGrip && FistAxes(animator, rule.grip, out thumb, out fingers);
            go.transform.localRotation = fist
                ? AimRotation(Vector3.ProjectOnPlane(thumb, fingers).normalized, fingers, rule.Axis, rule.Face)
                : Quaternion.Euler(rule.Euler);
            go.transform.localScale = Vector3.one;
            var b = Bounds(go);
            float k = rule.height / Mathf.Max(0.0001f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
            go.transform.localScale = Vector3.one * k;
            float s = Mathf.Max(0.0001f, bone.lossyScale.x);
            // 쥐는 점(gripAt)이 있으면 그 점을, 없으면 모델 가운데(center) 또는 원점(pivot)을 뼈 + 보정 위치에 둔다
            if (rule.HasGrip)
            {
                go.transform.localPosition = rule.Offset / s - go.transform.localRotation * (gripLocal * k);
                if (fist) go.transform.localPosition += fingers.normalized * (rule.palm / s); // 손목이 아니라 손바닥 가운데
                if (rule.Aims || rule.model == "hand_ladle")
                {
                    var g = go.AddComponent<HeldGrip>();
                    g.Local = gripLocal;
                    if (rule.model == "hand_ladle")
                    {
                        var bounds = Bounds(go);
                        g.Spout = go.transform.InverseTransformPoint(2f * bounds.center - go.transform.TransformPoint(gripLocal));
                    }
                    g.RestPosition = go.transform.localPosition;
                    g.RestRotation = go.transform.localRotation;
                    if (rule.spoutAt?.Length >= 3)
                    {
                        g.Spout = spout;
                        var shader = Shader.Find("Sprites/Default");
                        if (shader != null)
                        {
                            g.Water = new GameObject("Water stream").AddComponent<LineRenderer>();
                            g.Water.transform.SetParent(go.transform, false);
                            g.Water.sharedMaterial = new Material(shader);
                            g.Water.positionCount = 5;
                            g.Water.startWidth = 0.025f;
                            g.Water.endWidth = 0.009f;
                            g.Water.startColor = new Color(0.55f, 0.8f, 0.94f, 0.85f);
                            g.Water.endColor = new Color(0.55f, 0.8f, 0.94f, 0.2f);
                            g.Water.enabled = false;
                        }
                    }
                }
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
        /// 양손 연장 겨누기(09-resident-motion-3d 밭 갈기): 동작이 끝난 손 자리에서, 쥐는 점을 grip 손에 두고
        /// 모델 축(rule.axis)이 다른 손(rule.aimAt)을 지나게 돌린다. 매 프레임 동작 평가 뒤(LateUpdate)에 부른다.
        /// </summary>
        public static void Aim(GameObject held, Animator animator, Main3DConfig.HeldItem rule, float? previewPhase = null)
        {
            if (held == null || animator == null || rule == null || !rule.Aims) return;
            var grip = held.GetComponent<HeldGrip>();
            var hand = Bone(animator, BoneOf(rule.grip));
            if (grip == null || hand == null) return;
            // 주민 기준 축: 앞 = 몸을 담은 루트의 +Z(몸 모델은 modelYaw만큼 돌아 있다)
            var basis = animator.transform.parent != null ? animator.transform.parent : animator.transform;
            var front = animator.transform.parent != null ? basis.forward : -basis.forward;
            Vector3 dir;
            float tilt = 0f;
            if (rule.AimsAtHand)
            {
                var other = Bone(animator, BoneOf(rule.aimAt));
                if (other == null) return;
                dir = other.position - hand.position;
                var side = Vector3.Cross(Vector3.up, front);
                if (dir.sqrMagnitude < 1e-6f || dir.y > 0f || Vector3.Dot(dir, front) < 0f ||
                    Mathf.Abs(Vector3.Dot(dir.normalized, side.normalized)) >= rule.aimMaxSide)
                {
                    if (rule.aimDir == null || rule.aimDir.Length < 3)
                    {
                        held.transform.localPosition = grip.RestPosition;
                        held.transform.localRotation = grip.RestRotation;
                        return;
                    }
                    dir = Quaternion.LookRotation(front, Vector3.up) * Direction(rule.aimDir);
                }
            }
            else
            {
                var aim = Direction(rule.aimDir);
                if (rule.pourDir?.Length >= 3)
                {
                    var state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
                    float phase = previewPhase ?? Mathf.Repeat(state.normalizedTime, 1f);
                    tilt = Mathf.SmoothStep(0f, 1f, Mathf.Min(Mathf.InverseLerp(0.2f, 0.4f, phase), Mathf.InverseLerp(0.9f, 0.65f, phase)));
                    aim = Vector3.Lerp(aim, Direction(rule.pourDir), tilt);
                }
                dir = Quaternion.LookRotation(front, Vector3.up) * aim;
            }
            if (dir.sqrMagnitude < 1e-6f) return;
            held.transform.rotation = AimRotation(dir, front, rule.Axis, rule.Face);
            held.transform.position = hand.position + held.transform.rotation * Vector3.Scale(rule.Offset, Vector3.one)
                - held.transform.rotation * Vector3.Scale(grip.Local, held.transform.lossyScale);

            if (grip.Water == null) return;
            grip.Water.enabled = tilt > 0.65f;
            if (!grip.Water.enabled) return;
            var nozzle = held.transform.TransformPoint(grip.Spout);
            for (int i = 0; i < grip.Water.positionCount; i++)
            {
                float progress = (float)i / (grip.Water.positionCount - 1);
                grip.Water.SetPosition(i, nozzle + dir.normalized * (0.3f * progress) +
                    Vector3.down * (0.5f * progress * progress));
            }
        }

        static Vector3 BoundsPoint(Bounds bounds, float[] position) =>
            bounds.min + Vector3.Scale(bounds.size, Direction(position));

        static Vector3 Direction(float[] xyz) => new Vector3(xyz[0], xyz[1], xyz[2]);

        static readonly System.Collections.Generic.Dictionary<(Avatar, string), (Vector3 thumb, Vector3 fingers)> _fistAxes =
            new System.Collections.Generic.Dictionary<(Avatar, string), (Vector3, Vector3)>();

        /// <summary>
        /// 손 뼈 자체 좌표의 엄지·손가락 방향. 주민 뼈대에는 손가락 뼈가 없고 모델마다 손 뼈의 비틀림이 달라(재 보니 엄지 쪽이 90° 다른 무리가 있다),
        /// 사람형 기준 자세(근육 0: 엄지가 몸 앞)에서 한 번 재 둔다. 손가락 = 아래팔 → 손.
        /// </summary>
        public static bool FistAxes(Animator animator, string grip, out Vector3 thumb, out Vector3 fingers)
        {
            thumb = fingers = Vector3.zero;
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return false;
            var key = (animator.avatar, grip);
            if (_fistAxes.TryGetValue(key, out var hit)) { thumb = hit.thumb; fingers = hit.fingers; return true; }
            bool left = grip == "left";
            var hand = Bone(animator, left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var fore = Bone(animator, left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            if (hand == null || fore == null) return false;
            // 아바타 기준 자세(humanDescription.skeleton, T자: 손바닥이 아래, 엄지가 몸 앞)로 뼈 사슬을 다시 짜서 잰다.
            // 실행 중 자세를 바꿔 재면 애니메이터가 덮어써 에디터와 결과가 달랐다.
            var rest = new System.Collections.Generic.Dictionary<string, SkeletonBone>();
            foreach (var sb in animator.avatar.humanDescription.skeleton) rest[sb.name] = sb;
            (Vector3 pos, Quaternion rot) Rest(Transform t)
            {
                if (t == null || t == animator.transform) return (Vector3.zero, Quaternion.identity);
                var parent = Rest(t.parent);
                var lp = rest.TryGetValue(t.name, out var b) ? b.position : t.localPosition;
                var lr = rest.TryGetValue(t.name, out b) ? b.rotation : t.localRotation;
                return (parent.pos + parent.rot * lp, parent.rot * lr);
            }
            var h = Rest(hand);
            var f = Rest(fore);
            var ru = Rest(Bone(animator, HumanBodyBones.RightUpperArm)).pos;
            var lu = Rest(Bone(animator, HumanBodyBones.LeftUpperArm)).pos;
            var up = Rest(Bone(animator, HumanBodyBones.Head)).pos - Rest(Bone(animator, HumanBodyBones.Hips)).pos;
            var front = Vector3.Cross(ru - lu, up); // 오른쪽 × 위 = 앞
            if (front.sqrMagnitude < 1e-8f || (h.pos - f.pos).sqrMagnitude < 1e-8f) return false;
            var inv = Quaternion.Inverse(h.rot);
            thumb = (inv * front).normalized;
            fingers = (inv * (h.pos - f.pos)).normalized;
            _fistAxes[key] = (thumb, fingers);
            return true;
        }

        /// <summary>모델 축 axis를 세계 방향 dir로, 모델 축 face를 되도록 세계 방향 forward로 돌리는 회전.</summary>
        public static Quaternion AimRotation(Vector3 dir, Vector3 forward, Vector3 axis, Vector3 face)
        {
            var world = Quaternion.LookRotation(dir.normalized, Vector3.ProjectOnPlane(forward, dir).sqrMagnitude > 1e-6f ? forward : Vector3.up);
            var model = Quaternion.LookRotation(axis.normalized, face);
            return world * Quaternion.Inverse(model);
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
