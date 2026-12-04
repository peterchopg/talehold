using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.View.BattleProto
{
    /// <summary>전투 유닛 하나의 3D 인물 (주민은 자기 모델, 적은 주민 모델을 어둡게 물들여 쓴다).</summary>
    public sealed class BattleFigure
    {
        public UnitKey Key;
        public Transform Root;
        public Animator Animator;
        public string Clip;
        public float Height;
        public Vector3 From, To;
        public bool Placed;
        public float AttackUntil;
    }

    /// <summary>
    /// 전투 인물 공장과 동작 재생 (전투 프로토타입 공통). Main3DResidents와 같은 방식으로 모델을 세운다:
    /// 모델 → 키 맞춤 → 발을 원점에 → 애니메이터(Resident.controller) → 동작 키를 view3d.json clips로 클립에.
    /// </summary>
    public sealed class BattleFigures
    {
        /// <summary>적 종류 → 빌려 쓸 주민 모델 (없으면 기본 모델). 프로토타입 값.</summary>
        static readonly Dictionary<string, string> EnemyModels = new Dictionary<string, string>
        {
            ["raider"] = "gruk", ["archer"] = "riel", ["siege"] = "thor",
        };
        static readonly Color EnemyTint = new Color(0.55f, 0.32f, 0.3f);
        const float EnemyHeight = 1.8f;

        readonly Main3DArt _art;
        readonly Main3DConfig _cfg;
        readonly Dictionary<string, Material> _enemyMaterials = new Dictionary<string, Material>();

        public BattleFigures(Main3DArt art, Main3DConfig cfg)
        {
            _art = art;
            _cfg = cfg;
        }

        public BattleFigure Create(Transform parent, BattleUnit u)
        {
            bool enemy = u.Key.Side == BattleSide.Enemy;
            string modelId;
            float height;
            if (!enemy && u.Character != null)
            {
                modelId = ResidentModel(u.Character.ArchetypeId, u.Character.RaceId);
                height = _cfg.HeightOf(u.Character.ArchetypeId);
            }
            else
            {
                string def = u.Enemy?.Def?.Id;
                modelId = def != null && EnemyModels.TryGetValue(def, out var m) && _art.Resident(m) != null ? m : _cfg.defaultModel;
                height = EnemyHeight;
            }
            var f = CreateModel(parent, (enemy ? "Enemy_" : "Ally_") + u.Key, modelId, height, enemy);
            f.Key = u.Key;
            return f;
        }

        /// <summary>주민 원형·종족 → 모델 ID (Main3DResidents와 같은 규칙).</summary>
        public string ResidentModel(string archetype, string race) =>
            Main3DPlan.ModelOf(archetype, race, id => _art.Resident(id) != null, _cfg.Species, _cfg.defaultModel);

        public float HeightOf(string archetype) => _cfg.HeightOf(archetype);

        /// <summary>모델 ID로 인물 하나를 세운다. enemy면 어둡게 물들인다. 모델이 없으면 캡슐.</summary>
        public BattleFigure CreateModel(Transform parent, string name, string modelId, float height, bool enemy, Color? tint = null)
        {
            var model = _art.Resident(modelId) ?? _art.Resident(_cfg.defaultModel);
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var f = new BattleFigure { Root = root, Height = height };
            if (model == null || model.prefab == null)
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                box.transform.SetParent(root, false);
                box.transform.localScale = new Vector3(0.6f, height * 0.5f, 0.6f);
                box.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
                Object.Destroy(box.GetComponent<Collider>());
                return f;
            }

            var body = Object.Instantiate(model.prefab, root);
            Material material = model.material;
            if (tint.HasValue) material = TintedMaterial(modelId + "|" + tint.Value, model.material, tint.Value);
            else if (enemy) material = EnemyMaterial(modelId, model.material);
            if (material != null)
                foreach (var r in body.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => material).ToArray();
            else if (enemy || tint.HasValue)
                foreach (var r in body.GetComponentsInChildren<Renderer>())
                    foreach (var mat in r.materials) Tint(mat, tint ?? EnemyTint);
            var anim = body.GetComponent<Animator>();
            if (anim == null) anim = body.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = _art.residentController;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            body.transform.localRotation = Quaternion.Euler(0f, _cfg.modelYaw, 0f); // 모델이 -Z를 보므로 몸만 돌려 루트 +Z와 맞춘다
            var b = BoundsOf(body);
            body.transform.localScale = Vector3.one * (height / Mathf.Max(0.01f, b.size.y));
            b = BoundsOf(body);
            body.transform.localPosition = new Vector3(-b.center.x + root.position.x, -b.min.y + root.position.y, -b.center.z + root.position.z);
            f.Animator = anim;
            return f;
        }

        Material EnemyMaterial(string modelId, Material source) => TintedMaterial(modelId, source, EnemyTint);

        Material TintedMaterial(string key, Material source, Color tint)
        {
            if (source == null) return null;
            if (_enemyMaterials.TryGetValue(key, out var cached) && cached != null) return cached;
            var m = new Material(source);
            Tint(m, tint);
            _enemyMaterials[key] = m;
            return m;
        }

        static void Tint(Material m, Color tint)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * tint);
            else if (m.HasProperty("_Color")) m.color = m.color * tint;
        }

        /// <summary>동작 키 → 클립. 같은 클립이면 그대로 둔다.</summary>
        public void Play(BattleFigure f, string motion)
        {
            if (f.Animator == null || f.Animator.runtimeAnimatorController == null) return;
            string clip = Main3DPlan.Lookup(_cfg.Clips, motion, _cfg.defaultClip);
            if (clip == f.Clip) return;
            int hash = Animator.StringToHash(clip);
            if (!f.Animator.HasState(0, hash)) { clip = _cfg.defaultClip; hash = Animator.StringToHash(clip); }
            if (clip == f.Clip) return;
            f.Animator.CrossFadeInFixedTime(hash, f.Clip == null ? 0f : 0.15f);
            f.Clip = clip;
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>프로토타입 무대·화살용 단색 재질. art.placeholder(URP Lit)를 복사해 칠한다.</summary>
        public Material Solid(Color c)
        {
            Material m;
            if (_art.placeholder != null) m = new Material(_art.placeholder);
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                m = new Material(shader);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.color = c;
            return m;
        }

        /// <summary>단색 기본 도형 하나(원기둥·구 등, 콜라이더 없음). 나무·바위·건초 더미 같은 작전판 장식용.</summary>
        public GameObject Shape(Transform parent, PrimitiveType type, string name, Vector3 center, Vector3 size, Material mat, float yaw = 0f)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            Object.Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        public bool HasProp(string id) => _art != null && _art.Find(id)?.prefab != null;

        /// <summary>세계 화면의 소품·건물 모델(Main3DArt.models)을 높이 height로 맞춰 pos(바닥 중심)에 세운다. 없으면 null.</summary>
        public GameObject Prop(Transform parent, string id, Vector3 pos, float yaw, float height, bool shadows = true)
        {
            var go = SpawnProp(parent, id);
            if (go == null) return null;
            var b = BoundsOf(go);
            go.transform.localScale = Vector3.one * (height / Mathf.Max(0.001f, b.size.y));
            Main3DMap.Settle(go, pos, yaw + _cfg.ModelYawFix(id));
            if (!shadows) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>소품 모델을 바닥 넓이(가로 x · 세로 z)와 높이에 맞춰 늘려 세운다(작전판 건물: 칸 넓이에 맞춤).</summary>
        public GameObject PropFit(Transform parent, string id, Vector3 pos, Vector3 size, float yaw = 0f)
        {
            var go = SpawnProp(parent, id);
            if (go == null) return null;
            go.transform.rotation = Quaternion.Euler(0f, yaw + _cfg.ModelYawFix(id), 0f);
            var b = BoundsOf(go);
            go.transform.localScale = new Vector3(size.x / Mathf.Max(0.001f, b.size.x), size.y / Mathf.Max(0.001f, b.size.y), size.z / Mathf.Max(0.001f, b.size.z));
            Main3DMap.Settle(go, pos, yaw + _cfg.ModelYawFix(id));
            return go;
        }

        /// <summary>
        /// 성벽 모델을 from→to 직선으로 잇는다. 한 모델을 길게 늘이면 판자처럼 보이므로(main3d.md 함정 5) 제 길이 토막으로 나눠 잇는다.
        /// 토막 수를 돌려준다(모델이 없으면 0).
        /// </summary>
        public int PropRun(Transform parent, string id, Vector3 from, Vector3 to, float height, float thickness)
        {
            var probe = SpawnProp(parent, id);
            if (probe == null) return 0;
            var b0 = BoundsOf(probe);
            Object.Destroy(probe);
            bool longZ = b0.size.z > b0.size.x;
            float s = height / Mathf.Max(0.001f, b0.size.y);
            float natural = Mathf.Max(b0.size.x, b0.size.z) * s, deep = Mathf.Min(b0.size.x, b0.size.z) * s;
            var d = to - from;
            float length = new Vector2(d.x, d.z).magnitude;
            if (length < 0.01f) return 0;
            int n = Mathf.Max(1, Mathf.RoundToInt(length / Mathf.Max(0.3f, natural)));
            float seg = length / n, k = seg / Mathf.Max(0.01f, natural) * 1.03f, t = thickness / Mathf.Max(0.01f, deep);
            float baseYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; // +z 기준
            for (int i = 0; i < n; i++)
            {
                var go = SpawnProp(parent, id);
                go.transform.localScale = longZ ? new Vector3(s * t, s, s * k) : new Vector3(s * k, s, s * t);
                float yaw = baseYaw + (longZ ? 0f : 90f) + (i % 2 == 0 ? 0f : 180f);
                Main3DMap.Settle(go, Vector3.Lerp(from, to, (i + 0.5f) / n), yaw);
            }
            return n;
        }

        GameObject SpawnProp(Transform parent, string id)
        {
            var model = _art?.Find(id);
            if (model?.prefab == null) return null;
            var go = Object.Instantiate(model.prefab, parent);
            go.name = id;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                if (model.material != null) r.sharedMaterials = r.sharedMaterials.Select(_ => model.material).ToArray();
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            return go;
        }

        /// <summary>단색 상자 하나(콜라이더 없음).</summary>
        public GameObject Block(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = size;
            Object.Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return go;
        }
    }
}
