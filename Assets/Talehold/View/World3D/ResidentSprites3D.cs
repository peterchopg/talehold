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
            public Character Character;
            public Transform Root, Quad, Ring;
            public Material Mat;
            public Vector2 From, To;
            public Vector3 Facing;
            public float Phase;
            public ResidentMotion Atlas;
            public System.Func<string, bool> Has; // 매 프레임 메서드 그룹 대리자를 만들지 않게 한 번만
        }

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

        public void Build(World world, PixelCamera cam, World3dBalance b, GameData data)
        {
            _b = b;
            _data = data;
            _cam = cam;
            _size = ResidentPose.QuadSize(b);
            _lit = Shader.Find("Universal Render Pipeline/Lit");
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
            if (sheet == null) return; // 경고는 등록부가 한 번 남긴다
            var root = new GameObject($"Resident {c.Id.Value} {c.Name}").transform;
            root.SetParent(transform, false);

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Sprite";
            Kill(quad.GetComponent<Collider>());
            quad.transform.SetParent(root, false);
            quad.transform.localScale = new Vector3(_size.x, _size.y, 1f);
            var mat = new Material(_lit) { name = "Resident " + c.ArchetypeId };
            mat.SetTexture("_BaseMap", sheet);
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

            var p = Position(c);
            _figures.Add(new Figure
            {
                Character = c, Root = root, Quad = quad.transform, Ring = ring.transform, Mat = mat,
                From = p, To = p, Facing = _toCam, Phase = c.Id.Value * 0.37f,
                Atlas = new ResidentMotion(Art.ArtRegistry.Current, c.ArchetypeId, _data.Motions, _b.Residents.Columns),
            });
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
        public void Refresh(World world, float alpha, CharacterId? selected)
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
                var feet = World3dPlan.ToWorld(p.x, p.y);
                f.Root.position = feet;

                // 보는 방향: 상호작용 상대 → 움직이는 쪽 → 마지막 방향
                var move = World3dPlan.ToWorld(f.To.x, f.To.y) - World3dPlan.ToWorld(f.From.x, f.From.y);
                bool walking = move.sqrMagnitude > 1e-6f && !down;
                var partner = c.Action != null && !c.Action.Completed && c.Action.Target.HasValue ? FigureOf(c.Action.Target.Value) : null;
                var seat = battle == null && c.Action != null && c.Action.Performing ? world.Map?.Seats.Of(c.Id) : null; // 자리의 방향 (15.3)
                if (partner != null && partner.Root.gameObject.activeSelf && (partner.Root.position - feet).sqrMagnitude > 1e-4f) f.Facing = partner.Root.position - feet;
                else if (walking) f.Facing = move;
                else if (seat != null) f.Facing = World3dPlan.ToWorld(seat.Facing.X, seat.Facing.Y);

                var activity = battle != null ? Activity.Battle : c.Activity;
                int col = ResidentPose.Column(activity, walking, down, now + f.Phase, _b.Residents);
                var (row, flip) = ResidentPose.Facing(f.Facing, _b.Yaw);
                var (scale, offset) = ResidentPose.Uv(row, col, flip, _b.Residents);
                // 전투의 순간 동작은 9.17 단계 4에서 잇는다. 생활은 MotionPlan을 쓴다.
                if (battle == null)
                {
                    var state = ResidentMotion.State(world, c, _data, walking);
                    if (f.Has == null) f.Has = f.Atlas.Has;
                    var id = MotionPlan.Choose(state, _data.Motions, f.Has);
                    var motion = _data.Motions.Motion(id);
                    if (motion != null)
                    {
                        int frame = MotionPlan.Frame(motion, _data.Motions, now + f.Phase, now + f.Phase);
                        var cell = MotionPlan.Cell(motion, _data.Motions, row == 1, frame);
                        f.Mat.SetTexture("_BaseMap", f.Atlas.Sheet(cell.sheet));
                        (scale, offset) = ResidentPose.Uv(cell.row, cell.col, flip, _b.Residents.Columns, _data.Motions.Sheets[cell.sheet].Rows);
                    }
                }
                else f.Mat.SetTexture("_BaseMap", f.Atlas.Sheet("base"));
                f.Mat.SetTextureScale("_BaseMap", scale);
                f.Mat.SetTextureOffset("_BaseMap", offset);
                f.Mat.SetColor("_BaseColor", down ? new Color(0.55f, 0.55f, 0.55f) : Color.white);

                f.Quad.rotation = rot;
                f.Quad.position = feet + toCam * _b.Residents.Lift + Vector3.up * (_size.y / 2f);
                f.Ring.gameObject.SetActive(selected.HasValue && selected.Value == c.Id);
            }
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
                float d = Vector2.Distance(screen, _cam.ToScreen(f.Quad.position));
                if (d < bestDist) { bestDist = d; best = f.Character.Id; }
            }
            return best;
        }

        public int Count => _figures.Count;

        /// <summary>그리는 주민 ID (시트가 있는 원형만).</summary>
        /// <summary>그려지는 주민의 발 위치 (가림 걷기, 09 9.17).</summary>
        public IEnumerable<Vector3> VisibleFeet { get { foreach (var f in _figures) if (f.Root.gameObject.activeSelf) yield return f.Root.position; } }

        /// <summary>그려지는 주민의 발 위치를 buffer에 채운다(할당 없음, 가림 걷기가 매 프레임 부른다).</summary>
        public void FillVisibleFeet(List<Vector3> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < _figures.Count; i++)
                if (_figures[i].Root.gameObject.activeSelf) buffer.Add(_figures[i].Root.position);
        }

        public IEnumerable<CharacterId> Ids { get { foreach (var f in _figures) yield return f.Character.Id; } }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
