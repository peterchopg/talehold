using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Economy;

namespace Talehold.Sim.AI
{
    /// <summary>진행 중인 행동 (04 4.2 실행 계층). 이동 → 수행 → (timed·wander면) 완료.</summary>
    public sealed class ActionState
    {
        public ActionDef Def { get; }
        public long StartTick { get; }
        /// <summary>수행을 시작한 틱. 아직 이동 중이면 −1.</summary>
        public long PerformStartTick { get; internal set; } = -1;
        /// <summary>다음 재평가 시각. 이동 중이거나 최소 지속이 없으면 long.MaxValue (완료나 인터럽트 때만).</summary>
        public long NextReevalTick { get; internal set; } = long.MaxValue;
        public bool Completed { get; internal set; }

        /// <summary>이 행동을 고른 결정 사실 (의미 있는 결정일 때만). 결과 사실의 계기가 된다 (12.7 경로 C).</summary>
        public EntryId DecisionFact { get; internal set; }

        /// <summary>고른 자리와 그 이유 (15.3 사교적 자리 고르기). 자리가 없는 행동이면 null.</summary>
        public Fortress.SeatChoice Seat { get; internal set; }

        /// <summary>대상 행동의 대상 (04 4.8).</summary>
        public CharacterId? Target { get; internal set; }
        public FarmTask? FarmTask { get; internal set; }
        public bool HerbTreatment { get; internal set; }

        /// <summary>상호작용이 끝나는 틱 (interact). 시작 전에는 −1.</summary>
        public long InteractUntil { get; internal set; } = -1;

        /// <summary>걷기 전에 들를 걸이 (20.3 1b단계). 없으면 null.</summary>
        public ToolErrand Errand { get; internal set; }
        /// <summary>걸이 앞에서 손을 뻗기를 마치는 틱. 아직 닿지 않았으면 −1.</summary>
        public long ErrandUntil { get; internal set; } = -1;
        /// <summary>들른 뒤 걸어갈 칸 (정해 둔 자리). 없으면 그 자리에서 수행.</summary>
        public Tile? ThenTo { get; internal set; }

        /// <summary>나르기 (L16, 20.4 2단계): 계획, 단계(0 더미로, 1 내려놓는 곳으로), 손 뻗기를 마치는 틱, 걷기 시도 수.</summary>
        public HaulTask? Haul { get; internal set; }
        public int HaulPhase { get; internal set; }
        public long HaulUntil { get; internal set; } = -1;
        public int HaulMoves { get; internal set; }

        public bool Performing => PerformStartTick >= 0;

        public ActionState(ActionDef def, long startTick)
        {
            Def = def;
            StartTick = startTick;
        }

        /// <summary>수행 시작 뒤 첫 재평가까지 (04 4.13): 최소 지속(0이면 재평가 간격). 최소 지속이 없으면 재평가 없음.</summary>
        internal static long FirstReeval(ActionDef def, long performStart, int reevaluateMinutes)
        {
            if (!def.MinCommitMinutes.HasValue) return long.MaxValue;
            int wait = def.MinCommitMinutes.Value > 0 ? def.MinCommitMinutes.Value : reevaluateMinutes;
            return performStart + wait;
        }
    }

    public enum StartReason { Initial, Completed, Reevaluated, Interrupted }

    /// <summary>캐릭터가 새 행동을 시작했다 (04 4.13 결정 시스템).</summary>
    public sealed class ActionStarted : SimEvent
    {
        public CharacterId Character { get; }
        public string ActionId { get; }
        public string PreviousActionId { get; }
        public StartReason Reason { get; }

        public ActionStarted(CharacterId character, string actionId, string previousActionId, StartReason reason)
        {
            Character = character;
            ActionId = actionId;
            PreviousActionId = previousActionId;
            Reason = reason;
        }
    }

    /// <summary>
    /// 틱 4단계(행동 진행): 도착하면 수행을 시작하고, timed·wander는 시간이 차면 완료한다.
    /// 실행은 행동 ID가 아니라 exec의 실행 종류로 나눈다 (04 4.13, CLAUDE.md 규칙 12).
    /// </summary>
    public sealed class LifeActionSystem : ITickSystem
    {
        readonly int _reevaluateMinutes;
        readonly IReadOnlyList<MoodFactorDef> _moodFactors;
        readonly Social.InteractionSystem _interactions;
        readonly float _approach;
        readonly GameData _data;
        readonly Social.MealCompany _meals;

        public LifeActionSystem(GameData data, Social.InteractionSystem interactions = null)
        {
            _data = data;
            _reevaluateMinutes = data.Balance.Ai.ReevaluateMinutes;
            _moodFactors = data.MoodFactors;
            _interactions = interactions ?? new Social.InteractionSystem(data);
            _approach = data.Balance.Interactions.ApproachDistance;
            _meals = new Social.MealCompany(data, _interactions);
        }

        public void Tick(World world)
        {
            if (world.Run.Phase != RunPhase.Life) return;
            long now = world.Clock.Tick;
            world.Map?.Seats.Sweep(world.Characters, world.Clock.Tick); // 놓아야 할 자리, 떠난 단골 주인 (15.3)
            foreach (var c in world.Characters.Present())
            {
                var a = c.Action;
                if (c.Status != CharacterStatus.Active || a == null || a.Completed) continue;
                var exec = a.Def.Exec;

                // 걸이 들르기 (20.3 1b단계): 도구를 꺼내거나 돌려놓은 뒤 정해 둔 자리로 걷는다
                if (a.Errand != null)
                {
                    if (c.BusyUntilTick <= now) StepErrand(world, c, a, now);
                    continue;
                }

                if (a.FarmTask.HasValue && (!world.Farm.CanContinue(world, c, a.FarmTask.Value) ||
                    (!c.Move.Moving && c.Position != a.FarmTask.Value.Stand)))
                {
                    c.Move.Clear();
                    world.Map.Seats.Release(c.Id);
                    Finish(c, a);
                    continue;
                }

                if (exec.Kind == ExecKinds.Interact)
                {
                    StepInteract(world, c, a, now);
                    continue;
                }
                // 저녁 장이 끝나면(또는 좌판을 잃으면) 좌판을 접는다: 늦게 도착해 장 뒤까지 서 있지 않는다 (13.6 장터)
                if (exec.OwnStall && (world.Economy == null || !world.Economy.Stalls.Vending(world, c.Id)))
                {
                    c.Move.Clear();
                    world.Map?.Seats.Release(c.Id);
                    Finish(c, a);
                    continue;
                }
                // 남의 상호작용에 묶인 동안은 하던 행동이 멈춘다 (05 5.3 구현 규칙).
                if (c.BusyUntilTick > now) continue;
                if (exec.Kind == ExecKinds.Follow)
                {
                    StepFollow(world, c, a, now);
                    continue;
                }
                if (exec.Kind == ExecKinds.Treat)
                {
                    StepTreat(world, c, a, now);
                    continue;
                }
                if (exec.Kind == ExecKinds.Haul)
                {
                    StepHaul(world, c, a, now);
                    continue;
                }
                if (exec.Kind == ExecKinds.Desert)
                {
                    // 탈영 (04 단계 9c): 성문에 닿으면 떠나고, 걸음을 마쳤는데 닿지 못했으면 아무 일 없이 끝난다
                    if (c.Move.Moving) continue;
                    if (Desertion.AtGate(world, c)) Desertion.Leave(world, _data, c, a.DecisionFact);
                    else Finish(c, a);
                    continue;
                }

                if (exec.RequireTool && c.Tool?.Item != exec.Tool && !c.Move.Moving)
                {
                    c.Activity = Activity.Idle;
                    if (a.NextReevalTick == long.MaxValue) a.NextReevalTick = now + _reevaluateMinutes;
                    BeginErrand(world, c, a, _data, c.Position);
                    continue;
                }

                if (!a.Performing && !c.Move.Moving)
                {
                    if (a.Seat?.Seat is Seat reserved && c.Position != reserved.Tile)
                    {
                        if (reserved.Occupant != c.Id || !MovementSystem.StartMove(world, c, reserved.Tile))
                        {
                            world.Map.Seats.Release(c.Id);
                            Finish(c, a);
                        }
                        continue;
                    }
                    // 도착: 수행을 시작하고, 최소 지속은 여기서부터 센다 (이동 중에는 재평가하지 않는다).
                    a.PerformStartTick = now;
                    a.NextReevalTick = ActionState.FirstReeval(a.Def, now, _reevaluateMinutes);
                    c.Activity = ParseActivity(exec.Activity);
                    // 함께 먹는 자리 (05 5.4, 2026-12-05): 같은 가구에서 먼저 먹고 있던 사람과 밥상머리 이야기
                    if (a.Seat?.Seat is Seat seated) _meals.OnSeated(world, c, seated);
                }
                if (!a.Performing) continue;

                bool done;
                switch (exec.Kind)
                {
                    case ExecKinds.Timed:
                        int duration = a.FarmTask.HasValue ? world.Farm.WorkMinutes(world, c, exec.DurationMinutes) : exec.DurationMinutes;
                        done = now - a.PerformStartTick >= duration;
                        break;
                    case ExecKinds.Wander: done = now - a.StartTick >= exec.DurationMinutes; break;
                    default: done = false; break; // stay: 재평가에서 다른 행동이 이길 때까지
                }
                if (done)
                {
                    if (a.FarmTask.HasValue) world.Farm.Complete(world, c, a.FarmTask.Value);
                    Complete(world, c, a);
                    if (a.FarmTask.HasValue) world.Map.Seats.Release(c.Id);
                }
            }
        }

        /// <summary>
        /// interact (05 5.3 구현 규칙): 대상에게 걸어가, 접근 거리 안에서 대상이 대화 가능하면 상호작용을 시작한다.
        /// 대상이 대화할 수 없거나 걸음을 마쳤는데 멀어졌으면 아무 일 없이 끝난다. 시작하면 끝나는 틱까지 수행.
        /// </summary>
        void StepInteract(World world, Character c, ActionState a, long now)
        {
            if (a.Performing)
            {
                if (now >= a.InteractUntil) Finish(c, a);
                return;
            }
            var target = a.Target.HasValue ? world.Characters.Get(a.Target.Value) : null;
            if (target == null) { Finish(c, a); return; }

            if (Social.InteractionSystem.Distance(c, target) <= _approach)
            {
                _interactions.ObserveEncounter(world, c, target);
                c.Move.Clear();
                // 정해진 상호작용(돕기·폭발, 04 4.6 단계 9a): 대상은 묶여 있지만 않으면 된다. 원인 = 이 행동의 결정 사실.
                var forced = a.Def.Exec.Interaction != null ? _data.Interaction(a.Def.Exec.Interaction) : null;
                long? until = forced != null
                    ? (_interactions.IsAvailable(world, target)
                        ? _interactions.InteractAs(world, c, target, forced, a.DecisionFact.Value != 0 ? a.DecisionFact : (EntryId?)null)
                        : (long?)null)
                    : _interactions.IsTalkable(world, target) ? _interactions.Interact(world, c, target) : null;
                if (!until.HasValue) { Finish(c, a); return; }
                a.PerformStartTick = now;
                a.InteractUntil = until.Value;
                c.Activity = Activity.Socializing;
                return;
            }
            if (!c.Move.Moving) Finish(c, a); // 도착했는데 대상이 떠났다
        }

        /// <summary>
        /// follow (L13 찾아가기, 04 4.6): 대상 곁(followDistance)에 닿으면 durationMinutes 동안 머문다. 대상이 멀어지면 다시 따라간다.
        /// 대상이 없어지거나 Active가 아니면 끝난다.
        /// </summary>
        void StepFollow(World world, Character c, ActionState a, long now)
        {
            var target = a.Target.HasValue ? world.Characters.Get(a.Target.Value) : null;
            if (target == null || target.Status != CharacterStatus.Active) { c.Move.Clear(); Finish(c, a); return; }
            float near = _data.Balance.Ai.Targets.FollowDistance;
            float d = Social.InteractionSystem.Distance(c, target);
            if (!a.Performing)
            {
                if (d <= near)
                {
                    c.Move.Clear();
                    a.PerformStartTick = now;
                    a.NextReevalTick = ActionState.FirstReeval(a.Def, now, _reevaluateMinutes);
                    c.Activity = ParseActivity(a.Def.Exec.Activity);
                    return;
                }
                if (!c.Move.Moving && !MovementSystem.StartMove(world, c, target.Position)) Finish(c, a);
                return;
            }
            if (d > near + 2f && !c.Move.Moving) MovementSystem.StartMove(world, c, target.Position); // 따라간다
            if (now - a.PerformStartTick < a.Def.Exec.DurationMinutes) return;
            // 마치며 건네는 말 (L13 찾아가기 → 위로, 2026-11-30): 지금 그 상호작용의 조건·쿨다운이 맞을 때만. 원인 = 찾아가기 결정.
            var finish = a.Def.Exec.FinishInteraction != null ? _data.Interaction(a.Def.Exec.FinishInteraction) : null;
            if (finish != null && _interactions.IsAvailable(world, target) && _interactions.TendencyWeight(world, c, target, finish) > 0f)
                _interactions.InteractAs(world, c, target, finish, a.DecisionFact.Value != 0 ? a.DecisionFact : (EntryId?)null);
            Complete(world, c, a);
        }

        /// <summary>
        /// treat (L10 치료하기, 04 단계 9b): 환자 바로 곁(treatment.approachDistance)에 닿으면 치료 시간(03 3.9) 동안 Working.
        /// 환자가 죽거나 낫거나 다른 사람에게 치료받았으면 아무 일 없이 끝난다. 다 마치면 Treatment.Apply.
        /// </summary>
        void StepTreat(World world, Character c, ActionState a, long now)
        {
            var t = a.Target.HasValue ? world.Characters.Get(a.Target.Value) : null;
            if (t == null || t.Status != CharacterStatus.Active || t.Injury == InjuryLevel.None || t.InjuryTreated) { c.Move.Clear(); Finish(c, a); return; }
            float near = _data.Balance.Treatment.ApproachDistance; // 바로 곁에서 (04 단계 9b)
            if (!a.Performing)
            {
                if (Social.InteractionSystem.Distance(c, t) <= near)
                {
                    c.Move.Clear();
                    a.HerbTreatment = Treatment.TryUseHerb(world, _data, c, t);
                    a.PerformStartTick = now;
                    a.NextReevalTick = ActionState.FirstReeval(a.Def, now, _reevaluateMinutes);
                    c.Activity = ParseActivity(a.Def.Exec.Activity);
                    return;
                }
                if (!c.Move.Moving && !MovementSystem.StartMove(world, c, t.Position)) Finish(c, a);
                return;
            }
            if (now - a.PerformStartTick < Treatment.Minutes(_data, c, t, a.HerbTreatment)) return;
            Treatment.Apply(world, _data, c, t);
            Complete(world, c, a);
        }

        /// <summary>
        /// 나르기 (L16, 20.4 2단계): 더미 칸으로 걸어 손을 뻗고 짐을 집은 뒤, 내려놓는 곳으로 걸어 입고하고 완료한다.
        /// 걷기가 막히면 몇 번 다시 걷고, 그래도 닿지 못하면 끝낸다(짐은 손에 남는다).
        /// </summary>
        void StepHaul(World world, Character c, ActionState a, long now)
        {
            if (!a.Haul.HasValue || world.Haul == null) { Finish(c, a); return; }
            if (c.Move.Moving) return;
            var task = a.Haul.Value;
            var target = a.HaulPhase == 0 ? task.Pile : task.Dropoff;
            if (c.Position != target)
            {
                if (a.HaulMoves >= 3 || !MovementSystem.StartMove(world, c, target)) { Finish(c, a); return; }
                a.HaulMoves++;
                c.Activity = Activity.Idle;
                return;
            }
            if (a.HaulUntil < 0)
            {
                a.HaulUntil = now + _data.Balance.Tools.HandleMinutes;
                a.PerformStartTick = now;
                c.Activity = ParseActivity(a.Def.Exec.Activity);
                return;
            }
            if (now < a.HaulUntil) return;
            a.HaulUntil = -1;
            a.HaulMoves = 0;
            if (a.HaulPhase == 0)
            {
                if (world.Haul.Take(world, c, task.From) <= 0 && c.Carrying == null) { Complete(world, c, a); return; } // 그사이 남이 다 날랐다
                a.HaulPhase = 1;
                a.PerformStartTick = -1;
                if (c.Position != task.Dropoff && !MovementSystem.StartMove(world, c, task.Dropoff)) Finish(c, a);
                else a.HaulMoves = 1;
                c.Activity = Activity.Idle;
                return;
            }
            world.Haul.Deliver(world, c);
            Complete(world, c, a);
        }

        /// <summary>걸이 앞에 닿으면 handleMinutes 동안 손을 뻗고 도구를 옮긴다. 닿지 못했으면 건너뛴다.</summary>
        void StepErrand(World world, Character c, ActionState a, long now)
        {
            if (c.Move.Moving) return;
            var e = a.Errand;
            if (c.Position != e.Stand) { ToolRacks.Skip(c, e); NextLeg(world, c, a, _data, e.Kind == ToolErrandKind.Return); return; }
            if (a.ErrandUntil < 0)
            {
                a.ErrandUntil = now + _data.Balance.Tools.HandleMinutes;
                c.Activity = Activity.Idle;
                return;
            }
            if (now < a.ErrandUntil) return;
            ToolRacks.Apply(world, c, e);
            NextLeg(world, c, a, _data, e.Kind == ToolErrandKind.Return);
        }

        /// <summary>들르기 다음: 돌려놓은 뒤 꺼낼 곳이 있으면 또 들르고(꺼내기를 건너뛴 뒤에는 다시 꺼내러 가지 않는다), 아니면 정해 둔 자리로 걷는다.</summary>
        static void NextLeg(World world, Character c, ActionState a, GameData data, bool allowFetch)
        {
            a.Errand = null;
            a.ErrandUntil = -1;
            if (allowFetch && BeginErrand(world, c, a, data, a.ThenTo)) return;
            var to = a.ThenTo;
            a.ThenTo = null;
            if (to.HasValue && to.Value != c.Position)
            {
                if (MovementSystem.StartMove(world, c, to.Value)) return;
                if (NeedsWorkpoint(a.Def.Exec))
                {
                    world.Map.Seats.Release(c.Id);
                    Finish(c, a);
                }
            }
            c.Move.Clear();
        }

        /// <summary>
        /// 들를 걸이가 있으면 그쪽으로 걷기 시작한다 (20.3 1b단계). 길이 없으면 건너뛰고(돌려놓기는 돌아간 것으로 본다) 다음 들를 곳을 본다.
        /// 들르기를 시작했으면 참.
        /// </summary>
        static bool BeginErrand(World world, Character c, ActionState state, GameData data, Tile? then)
        {
            string tool = state.Def.Exec.Tool;
            string place = tool == null ? null : PlaceOf(world, state.Def.Exec, c, data);
            var e = ToolRacks.Plan(world, c, tool, place);
            while (e != null)
            {
                bool there = c.Position == e.Stand && !c.Move.Moving;
                if (there) c.Move.Clear();
                if (there || MovementSystem.StartMove(world, c, e.Stand))
                {
                    state.Errand = e;
                    state.ErrandUntil = -1;
                    state.ThenTo = then;
                    return true;
                }
                ToolRacks.Skip(c, e);
                if (e.Kind != ToolErrandKind.Return) return false;
                e = ToolRacks.Plan(world, c, tool, place);
            }
            return false;
        }

        static void Finish(Character c, ActionState a)
        {
            c.Activity = Activity.Idle;
            a.Completed = true;
        }

        void Complete(World world, Character c, ActionState a)
        {
            // 소비 (13.7): 식사는 식사 방법 순서로 먹고, 굶으면 회복이 없다. 경제가 없는 시스템 테스트에서는 먹은 것으로 친다.
            // 품목 소비(음주 등)는 그 품목 1개를 산다.
            string consume = a.Def.Exec.Consume;
            bool consumed = consume == null || world.Economy == null
                || (consume == ExecConsumes.Meal ? world.Economy.Eat(world, c, _moodFactors) : world.Economy.Consume(world, c, consume));
            if (consumed)
                foreach (var pair in a.Def.Exec.Restore)
            {
                int i = IndexOfNeed(pair.Key);
                c.Needs[i] = Math.Min(Character.NeedMax, c.Needs[i] + pair.Value);
            }
            if (consumed && a.Def.Exec.StressRelief > 0f) Relieve(world, c, a.Def.Exec);
            if (a.Def.Exec.BuyInput && world.Economy != null) ProductionSystem.ShopInput(world, _data, c); // 재료 장보기 (13.6)
            if (a.Def.Exec.MotiveRelief.Count > 0 && a.Target.HasValue) EaseMotives(world, c, a);
            c.Activity = Activity.Idle;
            a.Completed = true;
        }

        /// <summary>동기를 덜어 주는 행동의 완료 (L15 추모): 사실을 남기고 그 사실을 원인으로 대상에 대한 동기 강도를 줄인다.</summary>
        void EaseMotives(World world, Character c, ActionState a)
        {
            var subject = world.Characters.Get(a.Target.Value);
            var cause = a.DecisionFact.Value != 0 ? new[] { new CauseCandidate(a.DecisionFact, CauseKind.Trigger, 1f) } : null;
            var fact = world.Log.Record(world.Clock.Tick, LogType.StateChange, "MotiveEased", 2, new[] { c.Id, a.Target.Value }, cause,
                textKey: "log.motive.eased." + a.Def.Id, textArgs: new[] { c.Name, subject?.Name ?? "" });
            foreach (var pair in a.Def.Exec.MotiveRelief)
                MotiveEffects.Ease(c, pair.Key, a.Target.Value, pair.Value, fact.Id, world.Clock.Tick);
        }

        /// <summary>스트레스를 덜어 주는 행동의 완료 (16.5 단계 8): 사실을 남기고 그 사실을 원인으로 스트레스를 줄인다 (12.6).</summary>
        void Relieve(World world, Character c, ExecDef exec)
        {
            long now = world.Clock.Tick;
            LogEntry fact;
            if (exec.ReliefKey != null)
            {
                // 혼자 화풀이 (17.2 N1): 문구와 원인은 마음의 짐(가장 무거운 부정 기분 요인)
                var (burden, _) = Burden.Heaviest(c);
                string what = burden == null ? "" : _data.MoodFactors.Find(m => m.Id == burden.DefId)?.Name ?? burden.DefId;
                var causes = burden != null && burden.Source.Value != 0 ? new[] { new CauseCandidate(burden.Source, CauseKind.Condition, 1f) } : null;
                fact = world.Log.Record(now, LogType.StateChange, "StressRelieved", 1, new[] { c.Id }, causes,
                    textKey: exec.ReliefKey, textArgs: new[] { c.Name, what });
            }
            else
            {
                string place = PlaceOf(world, exec, c, _data);
                string placeName = place == null ? "" : FacilityOrders.PlaceName(_data, place);
                fact = world.Log.Record(now, LogType.StateChange, "StressRelieved", 1, new[] { c.Id },
                    textKey: "log.action.StressRelieved", textArgs: new[] { c.Name, placeName });
            }
            c.StressTrack.Change(fact.Id, -exec.StressRelief, now);
        }

        /// <summary>새 행동을 시작한다: 장소를 정하고 걷기 시작한다. 이동 중에는 Idle.</summary>
        public static ActionState Start(World world, Character c, ActionDef def, GameData data, CharacterId? actionTarget = null, FarmTask? farmTask = null)
        {
            var state = new ActionState(def, world.Clock.Tick) { Target = actionTarget, FarmTask = farmTask };
            c.Action = state;
            c.Activity = Activity.Idle;
            world.Map?.Seats.Release(c.Id); // 새 행동은 쥔 자리를 놓고 시작한다 (15.3)

            if (def.Exec.Place == ExecPlaces.Workplace && def.Exec.Activity == nameof(Activity.Working) &&
                world.Outdoor != null && data.Job(c.JobId ?? JobKinds.None)?.SearchesTimber == true &&
                world.Timber?.Worker != c.Id)
            {
                state.Completed = true;
                world.Outdoor.StartShift(world, c);
                return state;
            }

            if (farmTask.HasValue)
            {
                var task = farmTask.Value;
                if (world.Map.Seats.ReserveAt(world.Farm.Place, nameof(Activity.Working), task.Stand, c, state) &&
                    (BeginErrand(world, c, state, data, task.Stand) || MovementSystem.StartMove(world, c, task.Stand))) return state;
                c.Move.Clear();
                world.Map.Seats.Release(c.Id);
                Finish(c, state);
                return state;
            }

            if (def.Exec.Kind == ExecKinds.Haul)
            {
                // 나르기 (20.4 2단계): 지금 계획을 다시 세운다(결정과 같은 틱이라 같은 결과). 짐을 들었으면 곧장 내려놓는 곳으로.
                var haul = world.Haul?.Plan(world, c).task;
                if (!haul.HasValue) { Finish(c, state); return state; }
                state.Haul = haul;
                state.HaulPhase = c.Carrying != null ? 1 : 0;
                if (BeginErrand(world, c, state, data, null)) return state; // 든 도구가 있으면 먼저 돌려놓는다
                var go = state.HaulPhase == 0 ? haul.Value.Pile : haul.Value.Dropoff;
                if (go != c.Position && MovementSystem.StartMove(world, c, go)) state.HaulMoves = 1;
                else c.Move.Clear();
                return state;
            }
            if (def.Exec.Kind == ExecKinds.Desert)
            {
                var gate = Desertion.GateTile(world);
                if (!gate.HasValue || (gate.Value != c.Position && !MovementSystem.StartMove(world, c, gate.Value))) Finish(c, state);
                return state;
            }
            bool targeted = def.Exec.Kind == ExecKinds.Interact || def.Exec.Kind == ExecKinds.Follow || def.Exec.Kind == ExecKinds.Treat;
            var target = targeted
                ? (actionTarget.HasValue ? world.Characters.Get(actionTarget.Value)?.Position : null)
                : Destination(world, c, def.Exec, data, state);
            if (NeedsWorkpoint(def.Exec) && !target.HasValue)
            {
                c.Move.Clear();
                Finish(c, state);
                return state;
            }
            // 걸이 들르기 (20.3 1b단계): 대상에게 가는 행동은 든 도구를 그대로 들고 간다
            if (!targeted && BeginErrand(world, c, state, data, target)) return state;
            if (target.HasValue && target.Value != c.Position)
            {
                if (MovementSystem.StartMove(world, c, target.Value)) return state;
                if (NeedsWorkpoint(def.Exec))
                {
                    world.Map.Seats.Release(c.Id);
                    Finish(c, state);
                }
            }
            c.Move.Clear(); // 지금 자리에서 수행
            return state;
        }

        static Tile? Destination(World world, Character c, ExecDef exec, GameData data, ActionState state)
        {
            var map = world.Map;
            if (map == null) return null;
            if (exec.Kind == ExecKinds.Wander) return WanderTarget(world, c, exec.Radius);
            if (exec.Place == ExecPlaces.Workplace && exec.Activity == nameof(Activity.Working) &&
                (world.Timber?.WorkDestination(c.Id) ?? world.Timber?.SearchStand(world, c)) is Tile herbSite) return herbSite;

            string place = PlaceOf(world, exec, c, data);
            if (place == ExecPlaces.SubjectWorkplace) // 대상(고인)이 일하던 곳 (L15 추모)
            {
                var subject = state?.Target.HasValue == true ? world.Characters.Get(state.Target.Value) : null;
                place = subject == null ? null : data.Job(subject.JobId ?? JobKinds.None)?.Workplace;
            }
            if (place == null) return null;
            if (exec.Place == ExecPlaces.Occasion) // 성주의 자리 행동 (04 S18): 그 자리가 막은 자리에 앉는다 (15.3 자리 막기)
            {
                var blocked = Lord.Occasions.SeatFor(world, c, state);
                if (state != null) state.Seat = blocked == null ? null : new SeatChoice(blocked, Array.Empty<ScoreFactor>());
                if (blocked != null) return blocked.Tile;
                return Lord.Occasions.StandTarget(world, c); // 가구 없는 자리(부름, 24.6): 맵 workplaces[장소]의 지점, 차 있으면 붙은 칸에 선다 (24.4)
            }
            if (place == ConstructionSite.Place) return ConstructionSite.SpotFor(map, c.Id);
            if (exec.OwnStall) // 좌판 서기 (13.6 장터): 오늘 맡은 노점의 상인 자리
            {
                int? stall = world.Economy?.Stalls.StallOf(c.Id);
                var own = stall.HasValue ? map.Seats.ReserveOn(stall.Value, place, exec.Activity, c, state) : null;
                if (state != null) state.Seat = own == null ? null : new SeatChoice(own, Array.Empty<ScoreFactor>());
                return own?.Tile;
            }
            // 이 장소·활동에 자리가 있으면 가장 가까운 빈 자리를 쥐고 그 칸으로 (15.3)
            if (map.Seats.Covers(place, exec.Activity))
            {
                var choice = map.Seats.Reserve(world, place, exec.Activity, c, state, data.Balance.Seats, data);
                if (state != null) state.Seat = choice;
                return choice?.Seat.Tile;
            }
            if (!map.Def.Workplaces.TryGetValue(place, out var points) || points.Count == 0) return null;
            if (NeedsWorkpoint(exec))
                return FreeWorkpoint(world, c, points);
            return Tile.From(points[c.Id.Value % points.Count]);
        }

        internal static bool NeedsWorkpoint(ExecDef exec) => exec != null &&
            (exec.Place == ExecPlaces.Workplace || exec.Activity == nameof(Activity.Training));

        static Tile? FreeWorkpoint(World world, Character c, List<int[]> points)
        {
            for (int offset = 0; offset < points.Count; offset++)
            {
                var tile = Tile.From(points[(c.Id.Value + offset) % points.Count]);
                if (!c.Move.RetryLater(tile, world.Clock.Tick) && world.Map.Grid.IsWalkable(tile) && !WorkpointClaimed(world, tile, c.Id)) return tile;
            }
            return null;
        }

        internal static bool WorkpointClaimed(World world, Tile tile, CharacterId who)
        {
            foreach (var other in world.Characters.Present())
            {
                if (other.Id == who || other.Status != CharacterStatus.Active) continue;
                if ((other.Position == tile && !other.Move.Moving) || other.Move.Destination == tile ||
                    (other.Action is { Completed: false } action && action.ThenTo == tile)) return true;
            }
            return false;
        }

        /// <summary>행동의 장소 ID: here·wander·interact면 null, workplace면 직무의 작업장.</summary>
        public static string PlaceOf(World world, ExecDef exec, Character c, GameData data)
        {
            if (exec == null || exec.Kind == ExecKinds.Wander || exec.Kind == ExecKinds.Interact || exec.Kind == ExecKinds.Treat) return null;
            string place = exec.Place ?? ExecPlaces.Here;
            if (place == ExecPlaces.Here) return null;
            if (place == ExecPlaces.Occasion) return Lord.Occasions.PlaceFor(world, c.Id); // 성주의 자리 장소 (04 S18, 24.4)
            if (place == ExecPlaces.Workplace)
            {
                var job = data.Job(c.JobId ?? JobKinds.None);
                // 건설 직무는 공사가 있으면 공사 현장에서 일한다 (16.6 단계 9b)
                if (job != null && job.Builds && (world?.Map?.Facilities?.Queue.Count ?? 0) > 0) return ConstructionSite.Place;
                return job?.Workplace;
            }
            if (exec.JobBeds)
            {
                // 직무의 침상 시설 (16.5 단계 8c): 지어져 있고 빈 자리가 있으면 그곳, 아니면 원래 장소
                string beds = data.Job(c.JobId ?? JobKinds.None)?.Beds;
                var map = world?.Map;
                if (beds != null && map != null && (map.Facilities?.Find(beds)?.Level ?? 0) >= 1
                    && map.Seats.Covers(beds, exec.Activity) && map.Seats.AnyFree(beds, exec.Activity, c.Id))
                    return beds;
            }
            if (exec.RawMealPlace != null && world?.Economy != null && world.Map != null
                && world.Economy.MealMethodFor(world, c) == MealMethods.Raw
                && world.Map.Seats.Covers(exec.RawMealPlace, exec.Activity) && world.Map.Seats.AnyFree(exec.RawMealPlace, exec.Activity, c.Id))
                return exec.RawMealPlace; // 날식량은 노점에서 사서 먹는다 (13.6 장보기). 자리가 없으면 원래 장소
            return place;
        }

        /// <summary>자리가 있는 장소·활동인데 모두 남이 쥐고 있으면 후보가 아니다 (15.3).</summary>
        public static bool SeatBlocked(World world, Character c, ActionDef def, GameData data)
        {
            var seats = world.Map?.Seats;
            if (seats == null || def.Exec == null) return false;
            string place = PlaceOf(world, def.Exec, c, data);
            if (def.Exec.OwnStall) // 자기 노점 상인 자리만 본다 (13.6 장터)
            {
                int? stall = world.Economy?.Stalls.StallOf(c.Id);
                return place == null || !stall.HasValue || seats.FreeOn(stall.Value, place, def.Exec.Activity, c.Id) == null;
            }
            if (place == null) return false;
            if (seats.Covers(place, def.Exec.Activity))
                return NeedsWorkpoint(def.Exec)
                    ? !seats.AnyFreeWorkpoint(world, place, def.Exec.Activity, c)
                    : !seats.AnyFree(place, def.Exec.Activity, c.Id);
            return NeedsWorkpoint(def.Exec) && data.Job(c.JobId ?? JobKinds.None)?.SearchesTimber != true &&
                world.Map.Def.Workplaces.TryGetValue(place, out var points) && points.Count > 0 &&
                !FreeWorkpoint(world, c, points).HasValue;
        }

        /// <summary>반경 안에서 걸어서 닿는 칸을 AI 스트림으로 고른다. 몇 번 실패하면 제자리.</summary>
        static Tile? WanderTarget(World world, Character c, int radius)
        {
            const int attempts = 8;
            var rng = world.Rng[RngStream.AI];
            bool inside = world.Map.IsInside(c.Position); // 성 안에 있으면 성 안에서만 (06 6.2 gatePassage)
            for (int i = 0; i < attempts; i++)
            {
                var t = new Tile(c.Position.X + rng.Range(-radius, radius + 1), c.Position.Y + rng.Range(-radius, radius + 1));
                if (t == c.Position || !world.Map.Grid.IsWalkable(t) || (inside && !world.Map.IsInside(t))) continue;
                if (world.Map.Pathfinder.FindPath(c.Position, t) != null) return t;
            }
            return null;
        }

        public static Activity ParseActivity(string id) => (Activity)Enum.Parse(typeof(Activity), id);

        static int IndexOfNeed(string need)
        {
            for (int i = 0; i < NeedIds.All.Count; i++)
                if (NeedIds.All[i] == need) return i;
            throw new ArgumentException($"없는 욕구 '{need}'", nameof(need));
        }
    }
}
