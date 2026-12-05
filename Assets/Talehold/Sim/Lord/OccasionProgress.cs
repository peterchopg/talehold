using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;

namespace Talehold.Sim.Lord
{
    /// <summary>
    /// 자리의 진행 (24.4 자리의 진행, 24.5 식탁, 단계 1b): Booked → Gathering → Held → Done, 또는 접힘.
    /// 모이기 시작은 2단계 Daily의 gather.hour(when hour) 처리, 도착·차려짐·식탁의 대화·기다림 한도·끝은 틱 4단계 끝(OccasionId 순),
    /// 자리 사건과 바탕 효과는 9단계다(Events.OccasionStorylets). 종류 ID·행동 ID로 가르지 않는다: 자리 행동은 정의의 gather.action이 가리킨다.
    /// </summary>
    public sealed class OccasionProgress : ITickSystem
    {
        readonly GameData _data;
        readonly InteractionSystem _interactions;
        readonly Dictionary<string, ActionDef> _actions = new Dictionary<string, ActionDef>();
        readonly List<CharacterId> _members = new List<CharacterId>();

        public OccasionProgress(GameData data, InteractionSystem interactions = null)
        {
            _data = data;
            _interactions = interactions ?? new InteractionSystem(data);
            foreach (var a in data.Actions) _actions[a.Id] = a;
        }

        /// <summary>틱 4단계 끝(진행)과 9단계(자리 사건·바탕 효과)에 붙이고, 모이기 시각마다 2단계 Daily에 붙인다 (08 8.4).</summary>
        internal void Register(World world)
        {
            world.Pipeline.Register(TickStage.ActionProgress, this);
            world.Pipeline.Register(TickStage.FactReactions, new OccasionStep(_data)); // 자리 사건과 바탕 효과 (24.4)
            var hours = new SortedSet<int>();
            foreach (var def in world.Occasions.Defs)
                if (def.Gather != null && def.Gather.When == OccasionWhen.Hour && def.Gather.Action != null) hours.Add(def.Gather.Hour);
            foreach (int hour in hours)
            {
                int h = hour;
                world.Daily.At(h, 0, "occasion-gather-" + h, w => BeginDue(w, h));
            }
        }

        // ---------- 모이기 시작 (2단계 Daily, 24.5 자리 막기) ----------

        /// <summary>그날 그 시각에 모이는 잡힌 자리를 모이기 시작한다(OccasionId 순).</summary>
        void BeginDue(World w, int hour)
        {
            if (w.Run.Phase != RunPhase.Life) return;
            var all = w.Occasions.All;
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (r.Status != OccasionStatus.Booked || r.Day != w.Clock.Day) continue;
                var def = w.Occasions.Def(r.Kind);
                if (def?.Gather?.Action == null || def.Gather.When != OccasionWhen.Hour || def.Gather.Hour != hour) continue;
                Begin(w, def, r);
            }
        }

        /// <summary>
        /// 모이기 시작: 장소 가구를 고르고(맵 가구 순서로 앞에서 furnitureCount개) 그 자리를 이 자리 몫으로 막는다.
        /// 이미 앉아 있는 사람은 내쫓지 않는다. 그다음 참석자마다 자리 행동을 시작한다.
        /// </summary>
        void Begin(World w, OccasionDef def, OccasionRecord r)
        {
            if (Occasions.Standing(def)) // 가구 없는 자리(부름, 24.6): 막을 것이 없다. 서는 지점이 있어야 한다
            {
                if (!Occasions.PlaceUsable(w, def.Gather.Place) || !Occasions.HasStandPoint(w, def.Gather.Place)) { Occasions.Cancel(w, _data, r, default); return; }
                r.Status = OccasionStatus.Gathering;
                r.GatherTick = w.Clock.Tick;
                Gather(w, def, r);
                return;
            }
            var picks = PickFurniture(w, def, checkFacility: true);
            if (picks == null) { Occasions.Cancel(w, _data, r, default); return; }
            r.Furniture.Clear();
            r.Furniture.AddRange(picks);
            foreach (int fi in picks) w.Map.Seats.Block(fi, r.Id, r.AtTable);
            r.Status = OccasionStatus.Gathering;
            r.GatherTick = w.Clock.Tick;
            Gather(w, def, r);
        }

        /// <summary>
        /// 막을 가구: 장소 시설의 그 종류 가구 가운데 맵 가구 순서로 앞에서 furnitureCount개(24.5 장소 데이터). 모자라면 null.
        /// checkFacility면 장소 시설을 쓸 수 있는지(파손·공사·옮기는 중)도 본다.
        /// </summary>
        static List<int> PickFurniture(World w, OccasionDef def, bool checkFacility)
        {
            var g = def.Gather;
            if (w.Map == null || (checkFacility && !Occasions.PlaceUsable(w, g.Place))) return null;
            var picks = new List<int>(g.FurnitureCount);
            var furniture = w.Map.Def.Furniture;
            for (int i = 0; i < furniture.Count && picks.Count < g.FurnitureCount; i++)
                if (furniture[i].Place == g.Place && furniture[i].Type == g.Furniture) picks.Add(i);
            return picks.Count < g.FurnitureCount ? null : picks;
        }

        // ---------- 진행 (4단계 끝) ----------

        public void Tick(World w)
        {
            if (w.Run.Phase != RunPhase.Life) return;
            var all = w.Occasions.All;
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (r.Open) RecallOutside(w, r);
                if (r.Status == OccasionStatus.Booked)
                {
                    var booked = w.Occasions.Def(r.Kind);
                    if (booked?.Gather?.Action != null && booked.Gather.When == OccasionWhen.Now) Begin(w, booked, r); // when now: 바로 (24.4)
                    continue;
                }
                if (!r.Active) continue;
                var def = w.Occasions.Def(r.Kind);
                if (def == null) continue;
                if (r.Status == OccasionStatus.Gathering) StepGathering(w, def, r);
                if (r.Status == OccasionStatus.Held) StepHeld(w, def, r); // 차려진 틱에 첫 대화 (24.5 때)
            }
        }

        /// <summary>
        /// 성 밖의 손님 (24.4): 평소 채집 길에 나간 참석자는 모이기까지 남은 분이 돌아오는 시간 + gather.returnMarginMinutes 이하가 되면
        /// 불러들인다(참석자 CharacterId 순). 성주가 맡긴 성 밖 일은 건드리지 않는다.
        /// </summary>
        static void RecallOutside(World w, OccasionRecord r)
        {
            if (w.Outdoor == null) return;
            var def = w.Occasions.Def(r.Kind);
            if (def?.Gather == null) return;
            long left = Occasions.MinutesUntilGather(w, def, r);
            var guests = r.Participants;
            for (int k = 0; k < guests.Count; k++)
            {
                var c = w.Characters.Get(guests[k]);
                if (c == null || w.Outdoor.WorkOf(c.Id) == null) continue;
                int back = Occasions.ReturnMinutes(w, c);
                if (back < 0 || left > back + def.Gather.ReturnMarginMinutes) continue;
                w.Outdoor.Recall(w, c, r.CommandFact);
            }
        }

        void StepGathering(World w, OccasionDef def, OccasionRecord r)
        {
            if (Occasions.Standing(def))
            {
                // 선 자리는 막은 가구가 없다. 장소를 쓸 수 없게 되면(파손·공사) 접는다. 계기 = 그 시설의 가장 최근 바뀜 사실 (24.4 장소가 바뀌면).
                if (!Occasions.PlaceUsable(w, r.Place) || !Occasions.HasStandPoint(w, r.Place))
                {
                    Occasions.Cancel(w, _data, r, w.Map?.Facilities?.Find(r.Place)?.LastChangeFact ?? default);
                    return;
                }
            }
            else if (!Repick(w, def, r)) return;
            if (!Gather(w, def, r)) return;
            long now = w.Clock.Tick;
            int arrived = 0;
            foreach (var id in r.Participants) if (Arrived(w, def, r, w.Characters.Get(id))) arrived++;
            if (arrived == r.Participants.Count) { Hold(w, r); return; }
            if (now - r.GatherTick < def.Gather.TimeoutMinutes) return;
            // 기다림 한도 (24.4): 모인 사람이 최소 인원 이상이면 그대로 차리고, 아니면 접는다.
            if (arrived < def.MinParticipants) { Occasions.Cancel(w, _data, r, default); return; }
            foreach (var id in r.Participants.ToArrayCopy())
            {
                var c = w.Characters.Get(id);
                if (Arrived(w, def, r, c)) continue;
                EndScene(w, _data, def, r, c, fed: false);
                r.Drop(id);
            }
            Hold(w, r);
        }

        /// <summary>
        /// 모이는 동안: 올 수 없게 된 사람(24.4 5번 조건)과 자리 행동이 끊긴 사람은 명단에서 빠진다. 남은 인원이 최소보다 적으면 접는다.
        /// 아직 자리 행동을 시작하지 않은 사람은 다시 시도한다(상호작용에 묶였거나 앉을 자리가 아직 비지 않았다). 접혔으면 거짓.
        /// </summary>
        bool Gather(World w, OccasionDef def, OccasionRecord r)
        {
            // 명단을 바꾸며 돈다. 모이는 동안 매 틱 부르므로 복사본 버퍼를 다시 쓴다(08 8.11). 틱 안의 임시 값이라 상태가 아니다.
            _members.Clear();
            for (int k = 0; k < r.Participants.Count; k++) _members.Add(r.Participants[k]);
            foreach (var id in _members)
            {
                var c = w.Characters.Get(id);
                bool seated = r.Seated.Contains(id);
                if (seated && !InScene(w, def, r, c))
                {
                    // 다른 행동이 끼어들었으면(인터럽트·이야기 장면) 빠진다. 자리 행동이 그대로 끝나 있으면(가는 길이 막혀 자리를 놓았다) 다시 시도한다.
                    if (c?.Action != null && !c.Action.Completed && c.Action.Def.Id != def.Gather.Action) { r.Drop(id); continue; }
                    r.Seated.Remove(id);
                }
                string why = Occasions.UnavailableReason(w, def, c, r);
                if (why == null || (!r.Seated.Contains(id) && Waits(why))) continue;
                if (seated) EndScene(w, _data, def, r, c, fed: false);
                r.Drop(id);
            }
            if (r.Participants.Count < def.MinParticipants) { Occasions.Cancel(w, _data, r, default); return false; }
            foreach (var id in r.Participants)
            {
                if (r.Seated.Contains(id)) continue;
                var c = w.Characters.Get(id);
                if (Occasions.UnavailableReason(w, def, c, r) == null) TryStart(w, def, r, c);
            }
            return true;
        }

        /// <summary>
        /// 아직 오지 않은 손님이 이 까닭이면 빼지 않고 기다린다(기다림 한도 안에서 다시 시도): 성 밖 일에서 돌아오는 중, 자는 중,
        /// 붕괴 같은 지금 행동, 다른 자리. 상태가 바뀐 것(Active 아님, 중상)만 바로 빠진다.
        /// 기본안. 결정(PM 2026-12-05, 사용자 승인 전): 24.18 완료 기준 "접힘은 기다림 한도 안에서만 난다"와 맞춘다.
        /// </summary>
        static bool Waits(string why) => why != OccasionWhy.NotActive && why != OccasionWhy.Injured;

        /// <summary>
        /// 자리 행동을 시작한다 (24.4 모이기). 지금 상호작용에 묶여 있거나(BusyUntilTick) 막은 자리 가운데 빈 자리가 없으면 다음 틱에 다시.
        /// </summary>
        void TryStart(World w, OccasionDef def, OccasionRecord r, Character c)
        {
            long now = w.Clock.Tick;
            bool standing = Occasions.Standing(def);
            if (c == null || c.BusyUntilTick > now) return;
            if (standing ? Occasions.StandFor(w, c.Id) == null : w.Map.Seats.BlockedSeatFor(r.Id, c.Id) == null) return;
            if (!_actions.TryGetValue(def.Gather.Action, out var action)) return;
            // 풀린 묶임은 여기서 지운다: 결정 단계가 그것을 "묶임이 풀렸으니 하던 행동을 끝낸다"로 읽지 않게 (05 5.3 구현 규칙).
            if (c.BusyUntilTick >= 0) c.BusyUntilTick = -1;
            string previous = c.Action?.Def.Id;
            var state = LifeActionSystem.Start(w, c, action, _data);
            if (!standing && state.Seat == null) // 자리를 쥐지 못했다: 다음 틱에 다시
            {
                state.Completed = true;
                c.Activity = Activity.Idle;
                return;
            }
            state.DecisionFact = r.CommandFact;
            r.Seated.Add(c.Id);
            w.Raise(new ActionStarted(c.Id, action.Id, previous, StartReason.Interrupted));
        }

        /// <summary>
        /// 장소가 바뀌면 (24.4): 막은 가구가 지금 규칙(24.5 장소)으로 고른 가구와 다르면(15.3 Rebuild로 가구 번호가 바뀜) 다시 고른다.
        /// 고를 가구가 없으면 접는다. 자리를 잃은 손님은 자리 행동을 끝내고 다음 시도에서 새 자리로 간다. 접혔으면 거짓.
        /// </summary>
        bool Repick(World w, OccasionDef def, OccasionRecord r)
        {
            var picks = PickFurniture(w, def, checkFacility: false);
            if (picks != null && SameList(picks, r.Furniture) && BlockedExactly(w, r, picks)) return true;
            w.Map.Seats.Unblock(r.Id);
            if (picks == null)
            {
                // 고를 가구가 없으면 접는다. 계기 = 그 시설의 가장 최근 지음·옮김·성장 사실 (24.4 장소가 바뀌면).
                Occasions.Cancel(w, _data, r, w.Map.Facilities?.Find(r.Place)?.LastChangeFact ?? default);
                return false;
            }
            r.Furniture.Clear();
            r.Furniture.AddRange(picks);
            foreach (int fi in picks) w.Map.Seats.Block(fi, r.Id, r.AtTable);
            foreach (var id in r.Seated.ToArray())
            {
                var seat = w.Map.Seats.Of(id);
                if (seat == null || seat.ReservedFor != r.Id) EndScene(w, _data, def, r, w.Characters.Get(id), fed: false);
            }
            return true;
        }

        /// <summary>
        /// 이 자리가 막은 자리가 고른 가구의 자리와 꼭 같다. Rebuild는 막기를 같은 칸의 자리로 옮기므로,
        /// 가구가 끼어들어 번호가 밀리면 번호는 같아도 막힌 가구가 달라진다(15.3).
        /// </summary>
        static bool BlockedExactly(World w, OccasionRecord r, List<int> picks)
        {
            var seats = w.Map.Seats.All;
            for (int i = 0; i < seats.Count; i++)
                if (picks.Contains(seats[i].FurnitureIndex) != (seats[i].ReservedFor == r.Id)) return false;
            return true;
        }

        static bool SameList(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>
        /// 차려짐 (24.4): 사실 OccasionHeld(원인 = 명령 사실, 인용 사실이 있으면 계기). 바탕 효과는 9단계, 식탁의 대화는 같은 틱 바로 뒤.
        /// </summary>
        void Hold(World w, OccasionRecord r)
        {
            r.Status = OccasionStatus.Held;
            r.HeldTick = w.Clock.Tick;
            var causes = new List<CauseCandidate> { new CauseCandidate(r.CommandFact, CauseKind.Command, 1f) };
            if (r.Cite.IsValid) causes.Add(new CauseCandidate(r.Cite, CauseKind.Trigger, 1f));
            var fact = w.Log.Record(w.Clock.Tick, LogType.Outcome, Occasions.HeldKind, _data.Balance.Lord.HeldImportance, r.Participants.ToArrayCopy(),
                causes, textKey: "log.occasion." + r.Kind + ".held", textArgs: Occasions.Names(w, r.Participants));
            r.HeldFact = fact.Id;
            PayReward(w, r);
        }

        /// <summary>
        /// 상 (24.6 상을 준다): 갈래의 silver를 참석자마다 금고에서 지갑으로 옮긴다(CharacterId 순, 보존). 금고가 모자라면 모두에게 같은 몫으로
        /// 있는 만큼만 준다(판정 16번이 막으므로 드물다). 금고 장부에 OccasionHeld로 남긴다. 한 사람이 받은 값을 기록의 RewardPaid에 둔다.
        /// </summary>
        static void PayReward(World w, OccasionRecord r)
        {
            int silver = w.Occasions.Def(r.Kind)?.Option(r.Option)?.Silver ?? 0;
            var eco = w.Economy;
            int n = r.Participants.Count;
            if (silver <= 0 || eco == null || n == 0) return;
            int each = System.Math.Min(silver, eco.Treasury.Balance / n);
            if (each <= 0) return;
            int paid = 0;
            foreach (var id in r.Participants)
            {
                var c = w.Characters.Get(id);
                if (c != null && Economy.Silver.Transfer(eco.Treasury, c.Wallet, each)) paid += each;
            }
            r.RewardPaid = each;
            if (paid > 0) eco.Treasury.Ledger.Add(r.HeldFact, -paid, w.Clock.Tick);
        }

        void StepHeld(World w, OccasionDef def, OccasionRecord r)
        {
            // 인터럽트로 자리 행동이 끝난 손님은 자리를 뜬다(명단에는 남는다).
            for (int i = r.AtTable.Count - 1; i >= 0; i--)
            {
                var id = r.AtTable[i];
                if (!InScene(w, def, r, w.Characters.Get(id))) r.Leave(id);
            }
            long since = w.Clock.Tick - r.HeldTick;
            if (since >= def.Gather.DurationMinutes) { Finish(w, def, r); return; }
            int every = def.Gather.TalkEveryMinutes;
            if (every > 0 && since % every == 0) Talk(w, def, r);
        }

        /// <summary>끝 (24.4 Done): 손님의 자리 행동을 끝내고(배고픔을 채운다) 막은 자리를 푼다.</summary>
        void Finish(World w, OccasionDef def, OccasionRecord r)
        {
            foreach (var id in r.AtTable.ToArray()) EndScene(w, _data, def, r, w.Characters.Get(id), fed: true);
            w.Map?.Seats.Unblock(r.Id);
            r.Status = OccasionStatus.Done;
        }

        /// <summary>
        /// 식탁의 대화 (24.5): 자리에 앉아 있는 손님 쌍마다 한 번, CharacterId 순(작은 ID 쪽 먼저, 그다음 상대 ID 순).
        /// 쌍의 오늘 횟수가 interactions.dailyPairCap이면 건너뛴다. 건 쪽은 사교 욕구가 더 낮은 사람, 같으면 ID가 작은 사람.
        /// 악화(주먹다짐)가 나면 둘은 자리를 뜬다: 자리 행동을 끝내고 바로 다시 결정한다.
        /// </summary>
        void Talk(World w, OccasionDef def, OccasionRecord r)
        {
            int cap = _data.Balance.Interactions.DailyPairCap;
            var guests = r.AtTable.ToArray();
            for (int i = 0; i < guests.Length; i++)
                for (int j = i + 1; j < guests.Length; j++)
                {
                    if (!r.AtTable.Contains(guests[i]) || !r.AtTable.Contains(guests[j])) continue;
                    var a = w.Characters.Get(guests[i]);
                    var b = w.Characters.Get(guests[j]);
                    if (!InScene(w, def, r, a) || !InScene(w, def, r, b)) continue;
                    if (w.Interactions.Today(a.Id, b.Id) >= cap) continue;
                    var self = b.Need(NeedIds.Social) < a.Need(NeedIds.Social) ? b : a;
                    var other = self == a ? b : a;
                    var talk = _interactions.InteractAtOccasion(w, self, other, r.HeldFact);
                    if (talk?.Escalated == null) continue;
                    foreach (var x in new[] { self, other })
                    {
                        EndScene(w, _data, def, r, x, fed: false);
                        r.Leave(x.Id);
                    }
                }
        }

        // ---------- 자리 행동 ----------

        /// <summary>c가 그 자리의 자리 행동(정의의 gather.action)을 하고 있다: 시작한 사람이고, 행동이 끝나지 않았고, 그 행동이다.</summary>
        internal static bool InScene(World w, OccasionDef def, OccasionRecord r, Character c)
        {
            if (c == null || !r.Seated.Contains(c.Id)) return false;
            var a = c.Action;
            return a != null && !a.Completed && a.Def.Id == def.Gather.Action;
        }

        /// <summary>앉을 자리에 닿아 자리 행동을 수행하고 있다(막은 자리에 앉았다, 선 자리면 서는 칸에 섰다). 지표가 같은 함수를 쓴다.</summary>
        internal static bool Arrived(World w, OccasionDef def, OccasionRecord r, Character c)
        {
            if (!InScene(w, def, r, c) || !c.Action.Performing) return false;
            if (Occasions.Standing(def)) return Occasions.StandFor(w, c.Id) is Tile stand && c.Position == stand; // 선 자리 (24.6)
            var seat = w.Map.Seats.Of(c.Id);
            return seat != null && seat.ReservedFor == r.Id && c.Position == seat.Tile;
        }

        /// <summary>
        /// 자리 행동을 끝낸다 (24.4 끝·접기, 24.5 주먹다짐). fed면 행동의 restore를 채우고 exec.mealAs 식사 방법의 기분 요인을 붙인다(13.7 끼니 질).
        /// 재고·지갑은 쓰지 않는다(식량은 자리를 열 때 냈다). 자리를 놓는다.
        /// </summary>
        internal static void EndScene(World w, GameData data, OccasionDef def, OccasionRecord r, Character c, bool fed)
        {
            if (c == null) return;
            bool scene = InScene(w, def, r, c);
            r.Seated.Remove(c.Id);
            if (!scene) return;
            var a = c.Action;
            var exec = a.Def.Exec;
            if (fed)
            {
                foreach (var pair in exec.Restore)
                    for (int i = 0; i < NeedIds.All.Count; i++)
                        if (NeedIds.All[i] == pair.Key) c.Needs[i] = System.Math.Min(Character.NeedMax, c.Needs[i] + pair.Value);
                var method = exec.MealAs == null ? null : data.Economy?.MealMethods?.Find(m => m.Method == exec.MealAs);
                var factor = method?.MoodFactor == null ? null : data.MoodFactors.Find(m => m.Id == method.MoodFactor);
                if (factor != null) c.MoodFactors.Add(factor, w.Clock.Tick, 1f, 0, r.HeldFact);
            }
            c.Move.Clear();
            c.Activity = Activity.Idle;
            a.Completed = true;
            w.Map?.Seats.Release(c.Id);
        }

        // ---------- 자리 사건과 바탕 효과 (9단계) ----------

        /// <summary>
        /// 차려진 자리마다 한 번(OccasionId 순): 자리 사건 엔진(24.4)이 자리 사건을 고르고 바탕 효과와 함께 적용한다.
        /// 자리 사건이 맞지 않으면 바탕 효과만(단계 1b와 같다).
        /// </summary>
        sealed class OccasionStep : ITickSystem
        {
            readonly Talehold.Sim.Events.OccasionStorylets _engine;
            public OccasionStep(GameData data) => _engine = new Talehold.Sim.Events.OccasionStorylets(data);

            public void Tick(World w)
            {
                var all = w.Occasions.All;
                for (int i = 0; i < all.Count; i++)
                {
                    var r = all[i];
                    if (r.BaseApplied || !r.HeldFact.IsValid) continue;
                    r.BaseApplied = true;
                    var def = w.Occasions.Def(r.Kind);
                    if (def == null) continue;
                    _engine.Process(w, def, r);
                }
            }
        }
    }

    static class OccasionLists
    {
        /// <summary>명단을 바꾸며 돌 때 쓰는 복사본.</summary>
        internal static CharacterId[] ToArrayCopy(this IReadOnlyList<CharacterId> list)
        {
            var copy = new CharacterId[list.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = list[i];
            return copy;
        }
    }
}
