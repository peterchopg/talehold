using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// Sim 주민 → VARCO Humanoid 모델(09 9.0.12). 위치는 틱 사이 보간, 방향은 상대·이동·자리 순,
    /// 동작은 ResidentMotion.State → MotionPlan.Choose → 클립 표(view3d.json).
    /// </summary>
    public sealed class Main3DResidents : MonoBehaviour
    {
        sealed class Figure
        {
            public Character Character;
            public Transform Root;
            public Animator Animator;
            public Vector2 From, To;
            public Vector3 Facing = Vector3.back;
            public string Clip;
            public float Height;
            /// <summary>손에 든 물건(20.3)과 그 동작.</summary>
            public GameObject Held;
            public string HeldMotion;
            public Main3DConfig.HeldItem HeldRule;
            /// <summary>침구에 누운 동안: 침구 칸 가운데와 머리 방향(베개 쪽). 없으면 null.</summary>
            public (Vector3 center, Vector3 head)? Bed;
        }

        readonly List<Figure> _figures = new List<Figure>();
        GameData _data;
        Main3DConfig _cfg;
        Main3DArt _art;
        Main3DCamera _cam;
        long _lastTick = long.MinValue;
        Transform _ring;

        public IEnumerable<CharacterId> Ids => _figures.Select(f => f.Character.Id);
        /// <summary>전투 중 그 유닛이 방금 공격했나 (전투 프로토타입이 채운다). 없으면 공격 동작 없음.</summary>
        public System.Func<Talehold.Sim.Combat.UnitKey, bool> Attacking;

        public void Build(World world, GameData data, Main3DArt art, Main3DConfig cfg, Main3DCamera cam)
        {
            _data = data; _cfg = cfg; _cam = cam; _art = art;
            foreach (var c in world.Characters.All.OrderBy(c => c.Id.Value))
            {
                string modelId = Main3DPlan.ModelOf(c.ArchetypeId, c.RaceId, id => art.Resident(id) != null, cfg.Species, cfg.defaultModel);
                var model = art.Resident(modelId);
                if (model == null) continue;
                var root = new GameObject("Resident_" + c.ArchetypeId).transform;
                root.SetParent(transform, false);
                var body = Instantiate(model.prefab, root);
                if (model.material != null)
                    foreach (var r in body.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => model.material).ToArray();
                var anim = body.GetComponent<Animator>() ?? body.AddComponent<Animator>();
                anim.applyRootMotion = false;
                anim.runtimeAnimatorController = art.residentController;
                anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                // 모델이 -Z를 보고 서므로 몸만 돌려 루트의 +Z(이동·시선 방향)와 맞춘다
                body.transform.localRotation = Quaternion.Euler(0, cfg.modelYaw, 0);
                // 키를 원형 값에 맞추고 발을 바닥(루트 원점)에
                float h = cfg.HeightOf(c.ArchetypeId);
                var b = BoundsOf(body);
                body.transform.localScale = Vector3.one * (h / Mathf.Max(0.01f, b.size.y));
                b = BoundsOf(body);
                body.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
                _figures.Add(new Figure { Character = c, Root = root, Animator = anim, Height = h });
            }
            _ring = new GameObject("SelectionRing", typeof(MeshFilter), typeof(MeshRenderer)).transform; // 얇은 놋쇠 고리(꽉 찬 원판은 땅을 가린다)
            _ring.GetComponent<MeshFilter>().sharedMesh = Main3DPlan.RingMesh(cfg.ringInner, cfg.ringOuter, 48);
            _ring.SetParent(transform, false);
            if (art.selection != null) _ring.GetComponent<Renderer>().sharedMaterial = art.selection;
            _ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring.gameObject.SetActive(false);
        }

        public void Refresh(World world, float alpha, CharacterId? selected)
        {
            bool life = world.Run.Phase == Talehold.Sim.Run.RunPhase.Life;
            var battle = world.Run.Phase == Talehold.Sim.Run.RunPhase.Battle ? world.Battle : null;
            long key = battle != null ? -1 - battle.StepCount : world.Clock.Tick;
            bool newTick = key != _lastTick;
            bool first = _lastTick == long.MinValue;
            _lastTick = key;
            _ring.gameObject.SetActive(false);
            foreach (var f in _figures)
            {
                var c = f.Character;
                bool present = c.Status == CharacterStatus.Active;
                f.Root.gameObject.SetActive(present);
                if (!present) continue;
                var unit = battle?.Unit(Talehold.Sim.Combat.UnitKey.Resident(c.Id));
                if (newTick)
                {
                    var (x, y) = MovementSystem.ContinuousPosition(c);
                    f.From = first ? new Vector2(x, y) : f.To;
                    f.To = unit != null ? new Vector2(unit.Position.X, unit.Position.Y) : new Vector2(x, y);
                }
                var p = Vector2.Lerp(f.From, f.To, alpha);
                var feet = World3dPlan.ToWorld(p.x, p.y);
                f.Root.position = feet;

                var move = World3dPlan.ToWorld(f.To.x, f.To.y) - World3dPlan.ToWorld(f.From.x, f.From.y);
                bool down = unit != null && unit.Down;
                bool walking = move.sqrMagnitude > 1e-6f && !down;
                var partner = c.Action != null && !c.Action.Completed && c.Action.Target.HasValue ? FigureOf(c.Action.Target.Value) : null;
                var seat = battle == null && c.Action != null && c.Action.Performing ? world.Map?.Seats.Of(c.Id) : null;
                var outdoor = battle == null ? world.Outdoor : null;
                bool gathering = outdoor?.IsWorking(c) == true;
                bool carryingResources = outdoor?.IsReturning(c.Id) == true;
                if (gathering) f.Facing = World3dPlan.ToWorld(outdoor.Resource.X, outdoor.Resource.Y) - feet;
                else if (partner != null && partner.Root.gameObject.activeSelf && (partner.Root.position - feet).sqrMagnitude > 1e-4f) f.Facing = partner.Root.position - feet;
                else if (walking) f.Facing = move;
                else if (battle == null && c.Action?.Errand != null && c.Action.ErrandUntil >= 0) // 걸이 앞에서 손을 뻗는 동안 걸이를 본다(20.3 1b단계)
                    f.Facing = World3dPlan.ToWorld(c.Action.Errand.Rack.X, c.Action.Errand.Rack.Y) - feet;
                else if (battle == null && c.Action?.FarmTask is Talehold.Sim.Economy.FarmTask task && c.Action.Performing)
                {
                    var target = world.Farm.PlotTile(world, task.Plot);
                    var facing = World3dPlan.ToWorld(target.X, target.Y) - feet;
                    if (facing.sqrMagnitude > 1e-4f) f.Facing = facing;
                }
                else if (seat != null) f.Facing = World3dPlan.ToWorld(seat.Facing.X, seat.Facing.Y);
                f.Facing.y = 0;
                if (f.Facing.sqrMagnitude > 1e-6f)
                    f.Root.rotation = Quaternion.Slerp(f.Root.rotation, Quaternion.LookRotation(f.Facing.normalized, Vector3.up), 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));

                string motion;
                if (battle != null) motion = unit != null
                    ? BattleProto.BattleMotion.Choose(battle, unit, walking, Attacking != null && Attacking(unit.Key)) // 공격·쓰러짐·도주 (전투 프로토타입)
                    : walking ? "walk" : "idle";
                else
                {
                    var state = ResidentMotion.State(world, c, _data, walking);
                    motion = life ? Main3DPlan.ResidentLifeMotion(state, _data.Motions, _ => true)
                        : MotionPlan.Choose(state, _data.Motions, _ => true);
                }
                if (gathering) motion = outdoor.Kind == "tree" ? "outdoor_chop" : "outdoor_mine";
                else if (carryingResources && walking) motion = outdoor.Kind == "rock" ? "outdoor_stone_load" : "carry";
                else if (carryingResources) motion = "idle";
                if (battle == null && motion == "practice" && c.Tool?.Item != "sword")
                    motion = "idle";
                if (battle == null && motion == "harvest" && c.Action?.FarmTask.HasValue == true)
                    motion = _cfg.farmPlots?.HarvestMotion(c.Action.FarmTask.Value.Crop, motion) ?? motion;
                string clip = Main3DPlan.Lookup(_cfg.Clips, motion, _cfg.defaultClip);
                if (seat != null && !walking) clip = Main3DPlan.ChairClip(motion, clip, seat.Furniture, _cfg.SeatModels, _cfg.ChairClips); // 걸상에 앉기
                // 침구에 누우면 그 밤의 자세를 고르고 몸을 침구에 맞춘다 (09-resident-motion-3d L4_Sleep)
                f.Bed = null;
                if (seat != null && !walking && _cfg.sleepPoses.Length > 0 && clip == _cfg.sleepPoses[0] && System.Array.IndexOf(_cfg.beds, seat.Furniture) >= 0)
                {
                    string pose = _cfg.SleepPose(c.Id.Value, world.Clock.Tick);
                    if (pose != null && f.Animator.HasState(0, Animator.StringToHash(pose))) clip = pose;
                    var head = -World3dPlan.ToWorld(seat.Facing.X, seat.Facing.Y) + World3dPlan.ToWorld(0, 0);
                    head.y = 0;
                    if (head.sqrMagnitude > 1e-6f) f.Bed = (World3dPlan.ToWorld(seat.Tile.X, seat.Tile.Y), head.normalized);
                }
                if (clip != f.Clip && f.Animator.runtimeAnimatorController != null)
                {
                    int hash = Animator.StringToHash(clip);
                    if (!f.Animator.HasState(0, hash)) { clip = _cfg.defaultClip; hash = Animator.StringToHash(clip); }
                    if (clip != f.Clip) f.Animator.CrossFadeInFixedTime(hash, f.Clip == null ? 0f : 0.2f);
                    f.Clip = clip;
                }
                // 손에 든 물건(20.3): 든 도구(1b단계)가 먼저, 없으면 동작 규칙. 바뀔 때만 바꿔 단다
                Main3DConfig.HeldItem held = null;
                if (gathering) held = _cfg.HeldOf(motion);
                else if (carryingResources) held = outdoor.Kind == "rock" ? _cfg.HeldOf("outdoor_stone_load") : _cfg.HeldOfItem(ItemIds.Material);
                else if (battle == null)
                    held = (c.Action?.Performing == true ? _cfg.HeldOf(motion) : null)
                        ?? _cfg.HeldOfItem(c.Tool?.Item) ?? _cfg.HeldOfItem(c.Carrying?.Item)
                        ?? (world.Timber?.IsReturning(c.Id) == true ? _cfg.HeldOfItem(ItemIds.Material) : null)
                        ?? _cfg.HeldOf(motion);
                string heldMotion = held == null ? null : held.item ?? held.motion;
                if (heldMotion != f.HeldMotion)
                {
                    if (f.Held != null) Destroy(f.Held);
                    f.Held = held != null ? HeldItems.Attach(f.Animator, _art, held) : null;
                    f.HeldMotion = heldMotion;
                    f.HeldRule = held;
                }
                if (selected == c.Id) { _ring.gameObject.SetActive(true); _ring.position = feet + new Vector3(0, 0.02f, 0); }
            }
        }

        /// <summary>양손 연장은 동작이 손을 옮긴 뒤 다른 손을 지나게 돌린다 (09-resident-motion-3d 밭 갈기).</summary>
        void LateUpdate()
        {
            foreach (var f in _figures)
            {
                if (f.Bed.HasValue && f.Root.gameObject.activeSelf) FitToBed(f);
                if (f.Held != null && f.HeldRule != null && f.HeldRule.Aims) HeldItems.Aim(f.Held, f.Animator, f.HeldRule);
            }
        }

        /// <summary>
        /// 누운 몸을 침구에 맞춘다: 머리·두 발 뼈의 루트 기준 위치로 몸 축과 중심을 재어, 축이 침구 머리 방향을 보게 돌리고
        /// 중심을 침구 칸 가운데에 둔다. 루트 기준으로 재므로 매 프레임 다시 해도 쌓이지 않는다.
        /// </summary>
        void FitToBed(Figure f)
        {
            var head = HeldItems.Bone(f.Animator, HumanBodyBones.Head);
            var lf = HeldItems.Bone(f.Animator, HumanBodyBones.LeftFoot);
            var rf = HeldItems.Bone(f.Animator, HumanBodyBones.RightFoot);
            if (head == null || lf == null || rf == null) return;
            var (yaw, center) = Main3DPlan.BedFit(f.Root.InverseTransformPoint(head.position),
                f.Root.InverseTransformPoint((lf.position + rf.position) * 0.5f), f.Bed.Value.head);
            if (float.IsNaN(yaw)) return;
            var rot = Quaternion.Euler(0, yaw, 0);
            f.Root.rotation = rot;
            var bed = f.Bed.Value.center;
            float y = f.Bed.Value.center.y;
            // 높이: 전환이 끝난 뒤에만, 가장 낮은 몸통 뼈를 침구 바로 위에 (선 자세가 섞인 동안 맞추면 몸이 바닥에 박힌다)
            if (!f.Animator.IsInTransition(0))
            {
                float low = float.MaxValue;
                foreach (var b in new[] { HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head })
                {
                    var t = HeldItems.Bone(f.Animator, b);
                    if (t != null) low = Mathf.Min(low, f.Root.InverseTransformPoint(t.position).y);
                }
                if (low < float.MaxValue) y += _cfg.bedRest - low;
            }
            f.Root.position = new Vector3(bed.x, y, bed.z) - rot * center;
        }

        /// <summary>바라보는 방향을 부드럽게 돌리지 않고 바로 맞춘다(확인 캡처용: 배치 모드에는 프레임 시간이 없다).</summary>
        public void SnapFacing()
        {
            foreach (var f in _figures)
                if (f.Root.gameObject.activeSelf && f.Facing.sqrMagnitude > 1e-6f)
                    f.Root.rotation = Quaternion.LookRotation(f.Facing.normalized, Vector3.up);
        }

#if UNITY_EDITOR
        /// <summary>프레임이 흐르지 않는 에디터 캡처에서 선택한 상태의 자세를 바로 적용한다.</summary>
        public void SampleSnapshotPoses()
        {
            foreach (var figure in _figures)
            {
                var animator = figure.Animator;
                if (!figure.Root.gameObject.activeInHierarchy || figure.Clip == null ||
                    animator.avatar == null || !animator.avatar.isValid) continue;

                var previousMode = animator.cullingMode;
                try
                {
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    var clip = System.Array.Find(_cfg.motionClips, motion => motion.state == figure.Clip);
                    float time = clip != null && clip.hold >= 0f ? 0f : 0.5f;
                    animator.Rebind();
                    animator.Play(figure.Clip, 0, time);
                    animator.Update(0.02f);
                }
                finally { animator.cullingMode = previousMode; }
            }
        }
#endif

        /// <summary>지금 걷기·뛰기 클립을 재생 중인 첫 주민(확인 캡처용).</summary>
        public CharacterId? FirstMoving()
        {
            string walk = Main3DPlan.Lookup(_cfg.Clips, "walk", _cfg.defaultClip), run = Main3DPlan.Lookup(_cfg.Clips, "run", _cfg.defaultClip);
            var f = _figures.FirstOrDefault(x => x.Root.gameObject.activeSelf && (x.Clip == walk || x.Clip == run));
            return f?.Character.Id;
        }

        /// <summary>보이는 주민의 발이 p에서 수평 거리 r 안에 있는가(문 여닫기, 09 9.0.6).</summary>
        public bool AnyNear(Vector3 p, float r)
        {
            float r2 = r * r;
            foreach (var f in _figures)
            {
                if (!f.Root.gameObject.activeSelf) continue;
                var d = f.Root.position - p;
                d.y = 0;
                if (d.sqrMagnitude <= r2) return true;
            }
            return false;
        }

        /// <summary>그 주민이 지금 재생 중인 클립 상태 이름(확인 캡처용).</summary>
        public string ClipOf(CharacterId id) => FigureOf(id)?.Clip;

        /// <summary>엉덩이 뼈 높이(확인 캡처용).</summary>
        public float HipsY(CharacterId id)
        {
            var f = FigureOf(id);
            var h = f != null ? HeldItems.Bone(f.Animator, HumanBodyBones.Hips) : null;
            return h != null ? h.position.y - f.Root.position.y : float.NaN;
        }

        /// <summary>그 주민이 손에 든 물건 규칙 이름(동작 또는 품목, 확인 캡처용).</summary>
        public string HeldOf(CharacterId id) => FigureOf(id)?.HeldMotion;

        /// <summary>손 도구 상태 한 줄(확인 캡처 로그용).</summary>
        public string HeldDebug(CharacterId id)
        {
            var f = FigureOf(id);
            if (f?.Held == null) return "없음";
            var r = HeldItems.Bone(f.Animator, HumanBodyBones.RightHand).position;
            var l = HeldItems.Bone(f.Animator, HumanBodyBones.LeftHand).position;
            var rs = f.Held.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds();
            foreach (var x in rs) b.Encapsulate(x.bounds);
            return $"{f.Held.name} 규칙 {f.HeldRule?.model}/{f.HeldMotion} 클립 {f.Clip} 오른손 {r} 왼손 {l} 도구 위치 {f.Held.transform.position} 범위 {b.center}±{b.extents} 활성 {f.Held.activeInHierarchy}";
        }

        Figure FigureOf(CharacterId id) => _figures.FirstOrDefault(f => f.Character.Id == id);

        public Vector3? PositionOf(CharacterId id)
        {
            var f = FigureOf(id);
            return f != null && f.Root.gameObject.activeSelf ? f.Root.position : (Vector3?)null;
        }

        /// <summary>머리 위 점(말풍선·이름표 자리).</summary>
        public Vector3? HeadOf(CharacterId id)
        {
            var f = FigureOf(id);
            return f != null && f.Root.gameObject.activeSelf ? f.Root.position + Vector3.up * (f.Height + 0.25f) : (Vector3?)null;
        }

        /// <summary>화면 점에서 가장 가까운 주민(몸 가운데 화면 거리 기준).</summary>
        public CharacterId? Pick(Vector2 screen)
        {
            CharacterId? best = null;
            float bestD = _cfg.pickRadius * _cfg.pickRadius;
            foreach (var f in _figures)
            {
                if (!f.Root.gameObject.activeSelf) continue;
                foreach (float k in new[] { 0.3f, 0.65f, 0.95f })
                {
                    var sp = _cam.ToScreen(f.Root.position + Vector3.up * f.Height * k);
                    if (sp.z <= 0) continue;
                    float d = ((Vector2)sp - screen).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = f.Character.Id; }
                }
            }
            return best;
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
