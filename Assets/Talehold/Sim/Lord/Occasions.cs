using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Lord
{
    /// <summary>
    /// 자리를 연다 (24.4, 07 7.11 HoldOccasion). 종류를 늘려도 Command는 하나다.
    /// 참석자는 넣은 순서 그대로 둔다(입력 기록). 처리기가 CharacterId 순으로 정렬해 자리 기록에 담는다.
    /// </summary>
    public sealed class HoldOccasionCommand : Command
    {
        public string Kind { get; }
        public IReadOnlyList<CharacterId> Participants { get; }
        public string Facility { get; }
        public string Option { get; }
        public EntryId Cite { get; }
        public string Promise { get; }
        public CharacterId? Subject { get; }
        /// <summary>수락하면 만든 자리의 ID.</summary>
        public OccasionId Occasion { get; internal set; }

        public HoldOccasionCommand(string kind, IReadOnlyList<CharacterId> participants, string facility = null, string option = null,
            EntryId cite = default, string promise = null, CharacterId? subject = null)
        {
            Kind = kind;
            Participants = participants?.ToArray() ?? Array.Empty<CharacterId>();
            Facility = string.IsNullOrEmpty(facility) ? null : facility;
            Option = string.IsNullOrEmpty(option) ? null : option;
            Cite = cite;
            Promise = string.IsNullOrEmpty(promise) ? null : promise;
            Subject = subject;
        }
    }

    /// <summary>
    /// 자리의 판정·수락·접기 (24.4, 단계 1a). 판정은 순수 함수 Check이고 화면의 미리보기와 봇이 같은 함수를 쓴다.
    /// 종류 ID·직무 ID·행동 ID로 가르지 않는다. 자리는 아직 모이지 않는다(Booked에서 접히기만 한다, 24.18).
    /// </summary>
    public static class Occasions
    {
        public const string CancelledKind = "OccasionCancelled";
        /// <summary>명령 문장에서 참석자 이름을 잇는 기호 (24.12 예문 "가론·미라·브론").</summary>
        const string NameSeparator = "·";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Register(World world, GameData data)
        {
            world.Occasions.SetDefs(data.Occasions);
            world.Commands.Register<HoldOccasionCommand>((w, cmd) => Hold(w, data, cmd));
        }

        /// <summary>받을 수 있는지: 거절 키, 받을 수 있으면 null (24.4 거절 순서). 상태를 바꾸지 않는다.</summary>
        public static string Check(World world, HoldOccasionCommand command) => Evaluate(world, command, out _);

        /// <summary>판정이 정한 값: 정의, 정렬한 참석자, 차리는 날, 식량(창고에서 낼 몫과 시장에서 살 몫).</summary>
        sealed class Plan
        {
            public OccasionDef Def;
            public List<CharacterId> Guests;
            public int Day;
            public int Food;
            public int Buy;
        }

        static string Evaluate(World w, HoldOccasionCommand cmd, out Plan plan)
        {
            plan = null;
            // 1. 생활 단계
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            // 2. 자리 종류
            var def = w.Occasions.Def(cmd.Kind);
            if (def == null) return "err.unknown_occasion";
            // 3. 갈래: 단계 1a의 정의에는 갈래가 없다. 빈 값이 아닌 갈래는 모두 없는 갈래다.
            if (cmd.Option != null) return "err.unknown_option";
            // 4. 인원과 겹침
            var given = cmd.Participants;
            var guests = given.Distinct().OrderBy(id => id.Value).ToList();
            if (guests.Count != given.Count || guests.Count < def.MinParticipants || guests.Count > def.MaxParticipants)
                return "err.occasion_size";
            // 5. 올 수 없는 사람
            foreach (var id in guests)
                if (!CanAttend(w, def, w.Characters.Get(id))) return "err.occasion_unavailable";
            // 6. 하루 상한 (잡힌 자리 포함, 차리는 날로 센다)
            int day = GatherDay(w, def);
            foreach (var id in guests)
            {
                int n = 0;
                foreach (var r in w.Occasions.All)
                    if (r.Kind == def.Id && r.Status != OccasionStatus.Cancelled && r.Day == day && Contains(r.Participants, id)) n++;
                if (n >= def.DailyPerPerson) return "err.occasion_daily_limit";
            }
            // 7. 장소
            if (!PlaceOpen(w, def, day)) return "err.occasion_place";
            // 8~12. 부를 시각(gather.slots)·대상 시설·인용 사실·약속: 단계 1a의 정의에는 해당 종류가 없어 지나간다.
            //       facility·cite·promise·subject는 받은 그대로 기록만 한다.
            // 13. 짬
            if (w.Lord.Attention < def.Attention) return "err.no_attention";
            // 14. 식량: 창고 + 시장
            int food = def.Cost.FoodPerGuest * guests.Count;
            var eco = w.Economy;
            int buy = Math.Max(0, food - (eco?.Stockpile.Food ?? 0));
            if (food > 0 && (eco == null || buy > eco.Market.Stock(ItemIds.Food))) return "err.no_food";
            // 15. 술: 단계 1a의 정의에는 술 갈래가 없다.
            // 16. 은화: 시장에서 사야 할 식량 값
            if (buy > 0 && eco.Treasury.Balance < (long)eco.Price(w, ItemIds.Food) * buy) return "err.no_silver";
            plan = new Plan { Def = def, Guests = guests, Day = day, Food = food, Buy = buy };
            return null;
        }

        /// <summary>
        /// 올 수 있는가 (24.4 5번). 상태·부상·잠·성 밖 일·행동 범주·다른 자리로 본다. 행동 ID·직무 ID로 가르지 않는다.
        /// Booked인 다른 자리는 막지 않는다.
        /// </summary>
        public static bool CanAttend(World w, OccasionDef def, Character c)
        {
            if (c == null || c.Status != CharacterStatus.Active) return false;
            if (c.Injury == InjuryLevel.Severe || c.Injury == InjuryLevel.Dying) return false;
            if (c.Activity == Activity.Sleeping) return false;
            if (OutsideWork.IsOut(w, c)) return false;
            string category = c.Action?.Def?.Category;
            if (category != null && def.UnavailableCategories != null && def.UnavailableCategories.Contains(category)) return false;
            foreach (var r in w.Occasions.All)
                if ((r.Status == OccasionStatus.Gathering || r.Status == OccasionStatus.Held) && Contains(r.Participants, c.Id)) return false;
            return true;
        }

        /// <summary>차리는 날: when이 hour면 그 시각 전에 연 자리는 그날, 그 시각이거나 뒤면 다음 날 (24.5 시각).</summary>
        public static int GatherDay(World w, OccasionDef def)
        {
            if (def.Gather.When == OccasionWhen.Hour && w.Clock.MinuteOfDay >= def.Gather.Hour * SimClock.MinutesPerHour)
                return w.Clock.Day + 1;
            return w.Clock.Day;
        }

        /// <summary>
        /// 장소를 쓸 수 있는가 (24.4 7번): 시설이 지어져 있고 공사·옮기는 중·파손이 아니다, 막을 가구가 맵에 있다,
        /// 그날 같은 장소에 잡힌 자리가 perDay보다 적다. 시설 목록에 없는 장소는 시설 상태를 보지 않는다.
        /// </summary>
        static bool PlaceOpen(World w, OccasionDef def, int day)
        {
            var g = def.Gather;
            if (w.Map == null || string.IsNullOrEmpty(g.Place)) return false;
            if (w.DamagedFacilities.Contains(g.Place)) return false;
            var facilities = w.Map.Facilities;
            var entry = facilities?.Find(g.Place);
            if (entry != null && (entry.Level <= 0 || facilities.Pending(g.Place) != null)) return false;
            int furniture = 0;
            foreach (var p in w.Map.Def.Furniture)
                if (p.Place == g.Place && p.Type == g.Furniture) furniture++;
            if (furniture < g.FurnitureCount) return false;
            int booked = 0;
            foreach (var r in w.Occasions.All)
                if (r.Place == g.Place && r.Day == day && r.Status != OccasionStatus.Cancelled) booked++;
            return booked < g.PerDay;
        }

        static bool Contains(IReadOnlyList<CharacterId> list, CharacterId id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == id) return true;
            return false;
        }

        /// <summary>
        /// 수락: 모자란 식량을 시장에서 사고(13.9 비축 구매와 같은 길), 명령 사실을 남기고, 짬과 식량을 내고, 자리 기록을 만든다.
        /// 사실 차례: 명령 사실 → StockpileBought(원인 = 명령 사실).
        /// </summary>
        static CommandResult Hold(World w, GameData data, HoldOccasionCommand cmd)
        {
            string error = Evaluate(w, cmd, out var plan);
            if (error != null) return CommandResult.Reject(error);
            var def = plan.Def;
            var eco = w.Economy;

            int spent = 0;
            Purchase bought = default;
            if (plan.Buy > 0)
            {
                int before = eco.Treasury.Balance;
                bought = eco.Buy(w, eco.Treasury, ItemIds.Food, plan.Buy);
                spent = before - eco.Treasury.Balance;
                if (bought.Quantity != plan.Buy) throw new InvalidOperationException("판정이 허락한 식량을 사지 못했습니다");
            }

            string names = string.Join(NameSeparator, plan.Guests.Select(id => w.Characters.Get(id).Name));
            var fact = w.CommandFact(cmd, "log.command.HoldOccasion." + def.Id,
                new[] { names, Num(def.Attention), Num(plan.Food), Num(0), Num(spent) }, plan.Guests);

            if (bought.Quantity > 0)
            {
                string item = Label(data, "item." + ItemIds.Food, ItemIds.Food);
                var boughtFact = w.Log.Record(w.Clock.Tick, LogType.Economy, StockpileOrders.BoughtKind, data.Economy.StockpileImportance, null,
                    new[] { new CauseCandidate(fact, CauseKind.Command, 1f) },
                    textKey: "log.economy.StockpileBought", textArgs: new[] { Num(bought.Quantity), item, Num(spent) });
                eco.Stockpile.Change(ItemIds.Food, bought.Quantity, boughtFact.Id);
                if (spent > 0) eco.Treasury.Ledger.Add(boughtFact.Id, -spent, w.Clock.Tick);
            }

            w.Lord.Spend(def.Attention, fact);
            if (plan.Food > 0) eco.Stockpile.Change(ItemIds.Food, -plan.Food, fact);

            var record = new OccasionRecord(w.Ids.NextOccasion(), def.Id, cmd.Option, plan.Guests, cmd.Facility, cmd.Cite, cmd.Promise,
                cmd.Subject, def.Gather.Place, w.Clock.Tick, plan.Day, def.Attention, plan.Food, 0, spent, fact);
            w.Occasions.Add(record);
            cmd.Occasion = record.Id;
            return CommandResult.Ok();
        }

        /// <summary>
        /// 열린(Booked·Gathering) 자리를 모두 접는다 (24.4 웨이브 경보). OccasionId 순. Held는 그대로 둔다.
        /// </summary>
        internal static void FoldOpen(World w, GameData data, EntryId trigger)
        {
            foreach (var r in w.Occasions.All)
                if (r.Open) Cancel(w, data, r, trigger);
        }

        /// <summary>
        /// 접기 (24.4): 사실 OccasionCancelled(원인 = 명령 사실 + 접은 계기)를 남기고, 그 사실로 짬과 식량을 돌려준다.
        /// 시장에서 산 몫도 창고로 간다(은화로 돌려주지 않는다). 짬은 상한에서 자른다.
        /// </summary>
        internal static void Cancel(World w, GameData data, OccasionRecord r, EntryId trigger)
        {
            var def = w.Occasions.Def(r.Kind);
            string label = Label(data, def?.LabelKey, r.Kind);
            var causes = new List<CauseCandidate> { new CauseCandidate(r.CommandFact, CauseKind.Command, 1f) };
            if (trigger.IsValid) causes.Add(new CauseCandidate(trigger, CauseKind.Trigger, 1f));
            var fact = w.Log.Record(w.Clock.Tick, LogType.Outcome, CancelledKind, data.Balance.Lord.CancelledImportance, r.Participants,
                causes, textKey: "log.occasion.Cancelled", textArgs: label);
            r.Status = OccasionStatus.Cancelled;
            if (r.AttentionPaid > 0) w.Lord.Gain(r.AttentionPaid, data.Balance.Lord.AttentionMax, fact.Id);
            if (r.FoodPaid > 0) w.Economy.Stockpile.Change(ItemIds.Food, r.FoodPaid, fact.Id);
        }

        static string Num(int v) => v.ToString(Inv);

        /// <summary>문구 인자로 넣을 이름: 문자열 표에 있으면 그 글, 없으면 ID 그대로.</summary>
        static string Label(GameData data, string key, string fallback) =>
            data.Strings != null && data.Strings.Has(key) ? data.Strings.Get(key) : fallback;
    }
}
