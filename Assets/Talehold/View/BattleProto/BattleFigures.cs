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
