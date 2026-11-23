using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.View.Map;
using UnityEngine;
using UnityEngine.Rendering;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 도트 3D 화면의 주민 (09 9.17 2단계): 원형 시트를 세운 판으로 그린다. Sim 상태는 읽기만 한다.
    /// 위치 보간은 2D 표시(CharacterMarkers)와 같다: 새 틱(전투 중 새 스텝)마다 직전 끝점 → 이번 위치.
    /// </summary>
    public sealed class ResidentSprites3D : MonoBehaviour
    {
        sealed class Figure
        {
            public Animator Rig;
            public Transform Hoe, Hammer, Bucket;
            public SettlementArt.Pose CurrentPose;
            public Character Character;
            public Transform Root, Quad, Ring;
            public Material Mat;
            public Vector2 From, To;
            public Tile LastFootTile;
            public Vector3 Facing;
            public int Row;
            public bool Flip;
            public float Phase;
            public ResidentMotion Atlas;
            public System.Func<string, bool> Has; // 매 프레임 메서드 그룹 대리자를 만들지 않게 한 번만
            public Mesh FlatMesh; // 2D 비교 화면: 스프라이트 셰이더는 재질 타일링을 쓰지 않아 칸을 메시 UV로 고른다
            public SpriteRenderer Tool;   // 손에 얹는 도구·무기 (09 9.18.11)
            public Transform Fist;        // 도구 위에 다시 그리는 주먹 조각
            public Mesh FistMesh;
            public string Weapon;
        }

        readonly Dictionary<string, Sprite> _toolSprites = new Dictionary<string, Sprite>();
        static readonly int FarmPlantProgress = Animator.StringToHash("farmPlantProgress");
        static readonly int FarmPlantState = Animator.StringToHash("Base Layer.farm_plant");
        static readonly int[] FarmCanGrip = { 5, 4 };
        // Baked serving frames share a standard 32x48 cup position.
        static readonly int[][] BakedFarmHands = { new[] { 23, 29 }, new[] { 24, 28 } };
        readonly Vector2[] _fistUv = new Vector2[4];
        Material _toolMat;

        static readonly Vector2[] QuadUv = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
        readonly Vector2[] _uv = new Vector2[4];

        readonly List<Figure> _figures = new List<Figure>();
        World3dBalance _b;
        GameData _data;
        PixelCamera _cam;
        long _lastTick = long.MinValue;
        Vector2 _size;
        Shader _lit;
        Material _ringMat;
        Vector3 _toCam;
        int _seenCharacters;

        SettlementArt _art;
        readonly Dictionary<string, SettlementArt.Pose> _poses = new Dictionary<string, SettlementArt.Pose>();
        bool _flat;
        string _tex = "_BaseMap";

        public void Build(World world, PixelCamera cam, World3dBalance b, GameData data, SettlementArt art = null)
        {
            _b = b;
            _data = data;
            _art = art;
            if (art != null) foreach (var pose in art.poses) _poses.Add(pose.motion, pose);
            _cam = cam;
            _flat = cam != null && cam.Flat; // 등각 도트 2D 비교 시험 (09 9.19): 세우지 않고 화면 평면에 그린다
            _size = _flat ? new Vector2(b.Residents.CellW, b.Residents.CellH) * b.UnitsPerTexel : ResidentPose.QuadSize(b);
            _lit = Shader.Find(_flat ? "Universal Render Pipeline/2D/Sprite-Unlit-Default" : "Universal Render Pipeline/Lit");
            _tex = _flat ? "_MainTex" : "_BaseMap";
            _ringMat = new Material(_lit) { name = "Resident Ring" };
            _ringMat.SetColor("_BaseColor", PlaceholderArt.Hex(b.Residents.Ring));
            _ringMat.EnableKeyword("_EMISSION");
            _ringMat.SetColor("_EmissionColor", PlaceholderArt.Hex(b.Residents.Ring) * 0.6f);
            _toCam = -(Quaternion.Euler(0f, b.Yaw, 0f) * Vector3.forward);

            foreach (var c in world.Characters.All) AddFigure(c);
            _seenCharacters = world.Characters.All.Count;
        }

        void AddFigure(Character c)
        {
            var sheet = Art.ArtRegistry.Current?.CharacterSheet(c.ArchetypeId);
            if (_art == null && sheet == null) return; // 경고는 등록부가 한 번 남긴다
            var root = new GameObject($"Resident {c.Id.Value} {c.Name}").transform;
            root.SetParent(transform, false);

            if (_art != null)
            {
                var rig = SettlementArt.Spawn(_art.Resident(c.ArchetypeId), root);
                Transform hand = rig.isHuman ? rig.GetBoneTransform(HumanBodyBones.RightHand) :
                    System.Array.Find(rig.GetComponentsInChildren<Transform>(), t => t.name == "handslot.r");
                var hoe = WorkTool(hand, false);
                var hammer = WorkTool(hand, true);
                Transform bucket = null;
                if (hand != null)
                {
                    var prop = Instantiate(_art.bucket);
                    var parts = prop.GetComponentsInChildren<Renderer>();
                    if (parts.Length > 0)
                    {
                        var bounds = parts[0].bounds;
                        foreach (var part in parts) { bounds.Encapsulate(part.bounds); part.sharedMaterial = _art.bucketMaterial; }
                        prop.transform.localScale *= 0.38f / Mathf.Max(bounds.size.y, 0.01f);
                    }
                    bucket = prop.transform;
                    bucket.position = hand.position - Vector3.up * 0.32f;
                    bucket.SetParent(hand, true);
                    prop.SetActive(false);
                }
                var selection = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Kill(selection.GetComponent<Collider>());
                selection.transform.SetParent(root, false);
                selection.transform.localPosition = Vector3.up * 0.035f;
                selection.transform.localScale = new Vector3(0.75f, 0.012f, 0.75f);
                selection.GetComponent<Renderer>().sharedMaterial = _ringMat;
                var at = Position(c);
                _figures.Add(new Figure { Rig = rig, Ring = selection.transform, Hoe = hoe, Hammer = hammer, Bucket = bucket, Character = c, Root = root, From = at, To = at,
                    Facing = _toCam, LastFootTile = c.Position, Has = _poses.ContainsKey });
                return;
            }
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Sprite";
            Kill(quad.GetComponent<Collider>());
            quad.transform.SetParent(root, false);
            quad.transform.localScale = new Vector3(_size.x, _size.y, 1f);
            var mat = new Material(_lit) { name = "Resident " + c.ArchetypeId };
            mat.SetTexture(_tex, sheet);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0f);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", (float)CullMode.Off);
            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Ring";
            Kill(ring.GetComponent<Collider>());
            ring.transform.SetParent(root, false);
            ring.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            ring.transform.localScale = new Vector3(0.8f, 0.01f, 0.8f);
            ring.GetComponent<MeshRenderer>().sharedMaterial = _ringMat;
            ring.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            ring.SetActive(false);

            SpriteRenderer tool = null;
            Transform fist = null;
            Mesh fistMesh = null;
            if (_flat) // 도구 얹기 (09 9.18.11 단계 ②): 도트 2D 화면만
            {
                if (_toolMat == null) _toolMat = new Material(_lit) { name = "Resident Tool" };
                tool = new GameObject("Tool").AddComponent<SpriteRenderer>();
                tool.transform.SetParent(root, false);
                tool.sharedMaterial = _toolMat;
                tool.gameObject.SetActive(false);
                var fq = GameObject.CreatePrimitive(PrimitiveType.Quad);
                fq.name = "Fist";
                Kill(fq.GetComponent<Collider>());
                fq.transform.SetParent(root, false);
                fq.GetComponent<MeshRenderer>().sharedMaterial = mat;
                fq.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                fistMesh = fq.GetComponent<MeshFilter>().mesh;
                fist = fq.transform;
                fq.SetActive(false);
            }

            var p = Position(c);
            _figures.Add(new Figure
            {
                Tool = tool, Fist = fist, FistMesh = fistMesh, Weapon = ToolOverlay.WeaponOf(c.ArchetypeId, _data),
                Character = c, Root = root, Quad = quad.transform, Ring = ring.transform, Mat = mat,
                From = p, To = p, LastFootTile = c.Position, Facing = _toCam, Phase = c.Id.Value * 0.37f,
                Atlas = new ResidentMotion(Art.ArtRegistry.Current, c.ArchetypeId, _data.Motions, _b.Residents.Columns),
                FlatMesh = _flat ? quad.GetComponent<MeshFilter>().mesh : null,
            });
        }

        Transform WorkTool(Transform hand, bool hammer)
        {
            if (hand == null) return null;
            var root = new GameObject(hammer ? "Hammer" : "Hoe").transform;
            root.position = hand.position;
            root.rotation = hand.rotation;
            root.SetParent(hand, true);
            void Part(string name, Vector3 at, Vector3 size, Material material)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                Kill(go.GetComponent<Collider>());
                go.transform.SetParent(root, false);
                go.transform.localPosition = at;
                go.transform.localScale = size;
                go.GetComponent<Renderer>().sharedMaterial = material;
            }
            float length = hammer ? 0.48f : 0.94f;
            Part("Haft", Vector3.up * length * 0.2f, new Vector3(0.04f, length, 0.04f), _art.timber);
            Part("Head", new Vector3(hammer ? 0f : 0.075f, length * 0.67f, 0f),
                hammer ? new Vector3(0.23f, 0.11f, 0.12f) : new Vector3(0.18f, 0.055f, 0.14f), _art.stone);
            root.gameObject.SetActive(false);
            return root;
        }

        static Vector2 Position(Character c)
        {
            var (x, y) = MovementSystem.ContinuousPosition(c);
            return new Vector2(x, y);
        }

        Figure FigureOf(CharacterId id)
        {
            foreach (var f in _figures) if (f.Character.Id == id) return f;
            return null;
        }

        /// <summary>그리기만. alpha(0~1)는 틱 사이 보간.</summary>
        public void Refresh(World world, float alpha, CharacterId? selected, MapView2D map = null, bool paused = false, float speed = 1f)
        {
            while (_seenCharacters < world.Characters.All.Count)
                AddFigure(world.Characters.All[_seenCharacters++]);
            var battle = world.Run.Phase == Talehold.Sim.Run.RunPhase.Battle ? world.Battle : null;
            long key = battle != null ? -1 - battle.StepCount : world.Clock.Tick;
            bool newTick = key != _lastTick;
            _lastTick = key;
            float now = Time.unscaledTime;
            var rot = Quaternion.Euler(0f, _b.Yaw, 0f);
            var toCam = -(rot * Vector3.forward);

            foreach (var f in _figures)
            {
                var c = f.Character;
                bool present = c.Status == CharacterStatus.Active;
                f.Root.gameObject.SetActive(present);
                if (!present) continue;
                var unit = battle?.Unit(Talehold.Sim.Combat.UnitKey.Resident(c.Id));
                if (newTick)
                {
                    f.From = f.To;
                    f.To = unit != null ? new Vector2(unit.Position.X, unit.Position.Y) : Position(c);
                }
                bool down = unit != null && unit.Down;
                var p = Vector2.Lerp(f.From, f.To, alpha);
                var feet = World3dPlan.ToWorld(p.x, p.y); // 방향 계산은 3D 좌표로(두 화면이 같은 방위)
                var drawn = _flat ? World2dPlan.ToWorld(p.x, p.y) : feet;
                f.Root.position = drawn;

                // 보는 방향: 상호작용 상대 → 움직이는 쪽 → 마지막 방향
                var move = World3dPlan.ToWorld(f.To.x, f.To.y) - World3dPlan.ToWorld(f.From.x, f.From.y);
                bool walking = move.sqrMagnitude > 1e-6f && !down;
                if (newTick && c.Position != f.LastFootTile)
                {
                    if (!paused && walking && battle == null) map?.BrushFarmCrop(c.Position, move.x - move.z);
                    f.LastFootTile = c.Position;
                }
                var farm = walking || battle != null ? null : map?.PoseForFarmer(c);
                var partner = c.Action != null && !c.Action.Completed && c.Action.Target.HasValue ? FigureOf(c.Action.Target.Value) : null;
                var seat = battle == null && c.Action != null && c.Action.Performing ? world.Map?.Seats.Of(c.Id) : null; // 자리의 방향 (15.3)
                if (partner != null && partner.Root.gameObject.activeSelf && (partner.Root.position - feet).sqrMagnitude > 1e-4f) f.Facing = partner.Root.position - feet;
                else if (walking) f.Facing = move;
                else if (seat != null) f.Facing = World3dPlan.ToWorld(seat.Facing.X, seat.Facing.Y);
                else if (farm.HasValue) f.Facing = farm.Value.Facing;

                if (f.Rig != null)
                {
                    var state = ResidentMotion.State(world, c, _data, walking);
                    state.Down |= down;
                    var task = c.Action?.FarmTask;
                    bool watering = !walking && battle == null && c.Action?.Performing == true &&
                        !c.Action.Completed && task?.Work == Talehold.Sim.Economy.FarmWork.Water;
                    if (watering) state.Action = "serve";
                    if (f.Bucket != null) f.Bucket.gameObject.SetActive(watering);
                    string motion = MotionPlan.Choose(state, _data.Motions, f.Has);
                    if (motion == "tend" && !walking && battle == null &&
                        c.Action?.Performing == true && !c.Action.Completed &&
                        task?.Work == Talehold.Sim.Economy.FarmWork.Plant &&
                        _poses.ContainsKey("farm_plant") && f.Rig.HasState(0, FarmPlantState))
                    {
                        motion = "farm_plant";
                        var plot = task.Value.Plot;
                        var stand = task.Value.Stand;
                        f.Facing = World3dPlan.ToWorld(plot.X - stand.X, plot.Y - stand.Y);
                        int duration = world.Farm.WorkMinutes(world, c, c.Action.Def.Exec.DurationMinutes);
                        float elapsed = world.Clock.Tick - c.Action.PerformStartTick + alpha;
                        f.Rig.SetFloat(FarmPlantProgress, Mathf.Clamp01(elapsed / duration));
                    }
                    if (!_poses.TryGetValue(motion ?? "idle", out var pose))
                    {
                        var definition = _data.Motions.Motion(motion);
                        string shared = definition == null ? "idle" : MotionPlan.Drawn(definition, _data.Motions).Id;
                        if (!_poses.TryGetValue(shared, out pose)) pose = _poses["idle"];
                    }
                    if (pose != f.CurrentPose)
                    {
                        f.Rig.CrossFadeInFixedTime(pose.stance, 0.12f, 0);
                        bool arms = !string.IsNullOrEmpty(pose.arms);
                        f.Rig.SetLayerWeight(1, arms ? 1f : 0f);
                        if (arms) f.Rig.CrossFadeInFixedTime(pose.arms, 0.12f, 1);
                        if (f.Hoe != null) f.Hoe.gameObject.SetActive(pose.stance == "dig");
                        if (f.Hammer != null) f.Hammer.gameObject.SetActive(pose.stance == "hammer");
                        f.CurrentPose = pose;
                    }
                    f.Ring.gameObject.SetActive(selected == c.Id);
                    f.Rig.speed = paused ? 0f : speed;
                    var facing = Vector3.ProjectOnPlane(f.Facing, Vector3.up);
                    if (facing.sqrMagnitude > 0.0001f) f.Root.rotation = Quaternion.LookRotation(facing);
                    continue;
                }
                bool toolShown = false;
                var activity = battle != null ? Activity.Battle : c.Activity;
                int col = ResidentPose.Column(activity, walking, down, now + f.Phase, _b.Residents);
                (f.Row, f.Flip) = ResidentPose.Facing(f.Facing, _b.Yaw, f.Row, f.Flip, _b.Residents.FacingHold);
                int row = f.Row;
                bool flip = f.Flip;
                var (scale, offset) = ResidentPose.Uv(row, col, flip, _b.Residents);
                // 전투의 순간 동작은 9.17 단계 4에서 잇는다. 생활은 MotionPlan을 쓴다.
                if (battle == null)
                {
                    var state = ResidentMotion.State(world, c, _data, walking);
                    if (farm.HasValue) state.Action = farm.Value.Motion;
                    if (f.Has == null) f.Has = f.Atlas.Has;
                    var id = MotionPlan.Choose(state, _data.Motions, f.Has);
                    var motion = _data.Motions.Motion(id);
                    if (motion != null)
                    {
                        var cells = MotionPlan.Drawn(motion, _data.Motions);
                        int frame = farm.HasValue && farm.Value.Progress >= 0f
                            ? Mathf.Min(cells.Frames - 1, Mathf.FloorToInt(farm.Value.Progress * cells.Frames))
                            : MotionPlan.Frame(motion, _data.Motions, now + f.Phase, now + f.Phase);
                        var cell = MotionPlan.Cell(motion, _data.Motions, row == 1, frame);
                        f.Mat.SetTexture(_tex, f.Atlas.Sheet(cell.sheet));
                        (scale, offset) = ResidentPose.Uv(cell.row, cell.col, flip, _b.Residents.Columns, _data.Motions.Sheets[cell.sheet].Rows);
                        toolShown = _flat && PlaceTool(f, motion, cell, flip, drawn, scale, offset,
                            farm?.Motion == "serve", frame == cells.Frames - 1);
                    }
                }
                else f.Mat.SetTexture(_tex, f.Atlas.Sheet("base"));
                if (f.FlatMesh != null)
                {
                    for (int k = 0; k < 4; k++) _uv[k] = offset + Vector2.Scale(QuadUv[k], scale);
                    f.FlatMesh.uv = _uv;
                }
                else
                {
                    f.Mat.SetTextureScale(_tex, scale);
                    f.Mat.SetTextureOffset(_tex, offset);
                }
                var tint = down ? new Color(0.55f, 0.55f, 0.55f) : Color.white;
                f.Mat.SetColor(_flat ? "_Color" : "_BaseColor", tint);

                if (!toolShown && f.Tool != null && f.Tool.gameObject.activeSelf)
                {
                    f.Tool.gameObject.SetActive(false);
                    f.Fist.gameObject.SetActive(false);
                }
                if (_flat)
                {
                    f.Quad.rotation = Quaternion.identity;
                    f.Quad.position = new Vector3(drawn.x, drawn.y + _size.y / 2f, drawn.y * _b.Pixel2d.ZPerY - 0.001f);
                    f.Ring.gameObject.SetActive(false);
                    continue;
                }
                f.Quad.rotation = rot;
                f.Quad.position = feet + toCam * _b.Residents.Lift + Vector3.up * (_size.y / 2f);
                f.Ring.gameObject.SetActive(selected.HasValue && selected.Value == c.Id);
            }
        }

        /// <summary>
        /// 손에 도구를 얹는다 (09 9.18.11 단계 ②): 동작의 tool · 그 칸의 기준점 · 각도 그림 3장이 모두 있을 때만.
        /// 도구는 몸 앞(behind면 뒤), 주먹 조각은 도구 앞에 그린다. 그렸으면 참.
        /// </summary>
        bool PlaceTool(Figure f, MotionDef motion, (string sheet, int row, int col) cell,
            bool flip, Vector3 drawn, Vector2 scale, Vector2 offset, bool watering, bool contactFrame)
        {
            if (f.Tool == null) return false;
            _data.Anchors.TryGetValue(f.Character.ArchetypeId, out var anchors);
            var a = anchors?.At(cell.sheet, cell.row, cell.col);
            bool bakedWatering = watering && cell.sheet == "life" && cell.row == 1 && cell.col < BakedFarmHands.Length;
            if (a == null && !bakedWatering) return false;
            Sprite sprite;
            int[] grip;
            if (watering)
            {
                sprite = ToolSprite(contactFrame ? "farm_can_tipped" : "farm_can_upright");
                grip = FarmCanGrip;
            }
            else
            {
                var tool = ToolOverlay.ToolFor(motion, f.Weapon, _data);
                if (tool == null) return false;
                var angle = tool.Angles[a.Angle];
                sprite = ToolSprite(ToolOverlay.SpriteName(angle, anchors.ToolSet, true)) ?? ToolSprite(angle.Sprite);
                grip = angle.Grip;
            }
            if (sprite == null) return false;

            int cw = _b.Residents.CellW, ch = _b.Residents.CellH;
            float unit = _size.x / cw;
            float bodyZ = drawn.y * _b.Pixel2d.ZPerY - 0.001f;
            var handPixels = a?.Hand ?? BakedFarmHands[cell.col];
            var hand = ToolOverlay.HandWorld(new Vector2(drawn.x, drawn.y), handPixels, flip, cw, ch, unit);
            var pivot = ToolOverlay.ToolPivot(hand, grip, flip, unit);
            f.Tool.sprite = sprite;
            f.Tool.flipX = flip;
            f.Tool.transform.localScale = Vector3.one * (unit * sprite.pixelsPerUnit); // 그림 한 픽셀 = 칸 한 픽셀
            f.Tool.transform.position = new Vector3(pivot.x, pivot.y, bodyZ + (a?.Behind == true ? 0.0002f : -0.0002f));
            f.Tool.gameObject.SetActive(true);

            // 주먹 조각: 몸과 같은 시트·칸의 fist 영역만 같은 자리에 (도구 위로)
            bool fistOn = a != null && !a.Behind;
            f.Fist.gameObject.SetActive(fistOn);
            if (fistOn)
            {
                var r = ToolOverlay.FistLocal(a.Fist, flip, cw, ch);
                _fistUv[0] = offset + Vector2.Scale(new Vector2(r.x, r.z), scale);
                _fistUv[1] = offset + Vector2.Scale(new Vector2(r.y, r.z), scale);
                _fistUv[2] = offset + Vector2.Scale(new Vector2(r.x, r.w), scale);
                _fistUv[3] = offset + Vector2.Scale(new Vector2(r.y, r.w), scale);
                f.FistMesh.uv = _fistUv;
                float w = (r.y - r.x) * _size.x, h = (r.w - r.z) * _size.y;
                float x0 = drawn.x - _size.x / 2f + r.x * _size.x, y0 = drawn.y + r.z * _size.y;
                f.Fist.rotation = Quaternion.identity;
                f.Fist.localScale = new Vector3(w, h, 1f);
                f.Fist.position = new Vector3(x0 + w / 2f, y0 + h / 2f, bodyZ - 0.0004f);
            }
            return true;
        }

        Sprite ToolSprite(string name)
        {
            if (_toolSprites.TryGetValue(name, out var s)) return s;
            s = Resources.Load<Sprite>("Pixel2D/Tools/" + name);
            _toolSprites[name] = s;
            return s;
        }

        /// <summary>그 주민의 지금 발 위치(월드). 없거나 안 보이면 null.</summary>
        public Vector3? PositionOf(CharacterId id)
        {
            var f = FigureOf(id);
            return f != null && f.Root.gameObject.activeSelf ? f.Root.position : (Vector3?)null;
        }

        /// <summary>화면 점(픽셀)에서 가장 가까운 주민: 판 가운데까지 화면 거리가 pickRadius 렌더 칸 안.</summary>
        public CharacterId? Pick(Vector2 screen)
        {
            CharacterId? best = null;
            float bestDist = _b.Residents.PickRadius * Mathf.Max(1, _cam.Scale);
            foreach (var f in _figures)
            {
                if (!f.Root.gameObject.activeSelf) continue;
                float d = Vector2.Distance(screen, _cam.ToScreen(f.Rig != null ? f.Root.position + Vector3.up * 0.85f : f.Quad.position));
                if (d < bestDist) { bestDist = d; best = f.Character.Id; }
            }
            return best;
        }

        public int Count => _figures.Count;

        /// <summary>그리는 주민 ID (시트가 있는 원형만).</summary>
        public IEnumerable<CharacterId> Ids { get { foreach (var f in _figures) yield return f.Character.Id; } }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
