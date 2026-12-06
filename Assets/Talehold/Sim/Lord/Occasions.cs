using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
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
    /// 종류 ID·직무 ID·행동 ID로 가르지 않는다. 모이기·차려짐·끝은 OccasionProgress가 한다(단계 1b).
    /// </summary>
    public static class Occasions
    {
        public const string CancelledKind = "OccasionCancelled";
        public const string HeldKind = "OccasionHeld";
        /// <summary>근심을 털어놓음 (24.6 근심 고르기, 24.12).</summary>
        public const string ConcernKind = "ConcernHeard";
        /// <summary>명령 문장에서 참석자 이름을 잇는 기호 (24.12 예문 "가론·미라·브론").</summary>
        const string NameSeparator = "·";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Register(World world, GameData data)
        {
            world.Occasions.SetDefs(data.Occasions);
            world.Occasions.SetWalk(data.Balance.Movement.LifeSpeedBase, data.Balance.Movement.LifeSpeedPerAgi, data.Balance.Haul.CarrySpeed);
            if (data.Schedule?.Variants != null && data.Schedule.Variants.Count > 0) world.Occasions.SetSchedule(new Schedule(data.Schedule)); // 부름의 gather.slots (24.6)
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
            public int Drink;
            public int DrinkBuy;
        }

        static string Evaluate(World w, HoldOccasionCommand cmd, out Plan plan)
        {
            plan = null;
            // 1. 생활 단계
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            // 2. 자리 종류
            var def = w.Occasions.Def(cmd.Kind);
            if (def == null) return "err.unknown_occasion";
            // 3. 갈래 (단계 2a): 그 종류의 options에 있어야 한다.
            //    갈래가 필요한 종류(optionRequired, 부름)는 갈래 없이 열 수 없다 (단계 3).
            OccasionOptionDef option = null;
            if (cmd.Option != null && (option = def.Option(cmd.Option)) == null) return "err.unknown_option";
            if (option == null && def.OptionRequired) return "err.unknown_option";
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
                if (AtDailyLimit(w, def, id, day)) return "err.occasion_daily_limit";
            // 7. 장소
            if (!PlaceOpen(w, def, day)) return "err.occasion_place";
            // 8. 부를 시각 (24.6 gather.slots): 참석자마다 모이는 시각의 일과 칸이 slots 안이어야 한다.
            foreach (var id in guests)
                if (!SlotOpen(w, def, w.Characters.Get(id))) return "err.occasion_time";
            // 9. 대상 시설(둘러보기, 24.10): 아직 그 종류가 없어 지나간다. facility는 받은 그대로 기록만 한다.
            // 10. 인용 사실 (24.6): 인용이 필요한 갈래면 cite가 그 갈래로 인용할 수 있는 사실이어야 한다.
            if (option != null && option.NeedsCite && !IsCitable(w, def, option, guests, cmd.Cite)) return "err.no_cite";
            // 11·12. 약속(24.7, 단계 5): 아직 없다. promise·subject는 받은 그대로 기록만 한다.
            // 13. 짬
            if (w.Lord.Attention < def.Attention) return "err.no_attention";
            // 14·15·16. 식량·술(창고 + 시장)과 시장에서 살 몫·상의 은화. 셈은 Quote 한 곳에만 있다(화면 미리보기와 같다).
            var quote = Quote(w, def, guests.Count, option?.Id);
            string cost = CostError(w, quote);
            if (cost != null) return cost;
            plan = new Plan { Def = def, Guests = guests, Day = quote.Day, Food = quote.Food, Buy = quote.Buy, Drink = quote.Drink, DrinkBuy = quote.DrinkBuy };
            return null;
        }

        /// <summary>
        /// 드는 것의 셈 (24.4 14·16번, 24.5 비용): 손님 수만큼의 식량, 창고에서 낼 몫, 시장에서 살 몫, 그 은화 값(지금 시세 × 살 몫),
        /// 차리는 날과 시각. 손님이 최소 인원보다 적어도 값을 낸다(화면이 고르는 중에 보인다). 판정(Check)이 같은 함수를 쓴다.
        /// 상태를 바꾸지 않는다. 은화 값은 금고에 있어야 하는 액수다(실제로 금고에서 빠지는 값은 맡긴 이가 요새면 더 작다).
        /// option을 주면 그 갈래의 술(손님 수 × drinkPerGuest)도 같은 길로 센다(24.5 술 갈래, 단계 2a). 은화는 식량과 술의 시장 몫 합.
        /// </summary>
        public static OccasionQuote Quote(World w, OccasionDef def, int guests, string option = null)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            int n = Math.Max(0, guests);
            int food = def.Cost.FoodPerGuest * n;
            var eco = w.Economy;
            int buy = Math.Max(0, food - (eco?.Stockpile.Food ?? 0));
            long silver = buy > 0 && eco != null ? (long)eco.Price(w, ItemIds.Food) * buy : 0;
            int drink = (def.Option(option)?.DrinkPerGuest ?? 0) * n;
            int drinkBuy = Math.Max(0, drink - (eco?.Stockpile.Count(ItemIds.Drink) ?? 0));
            if (drinkBuy > 0 && eco != null) silver += (long)eco.Price(w, ItemIds.Drink) * drinkBuy;
            long reward = (long)(def.Option(option)?.Silver ?? 0) * n; // 상 (24.6): 손님 수 × 갈래의 silver
            return new OccasionQuote(def.Attention, food, food - buy, buy, silver, GatherDay(w, def), def.Gather.Hour, drink, drink - drinkBuy, drinkBuy, reward);
        }

        /// <summary>드는 것을 낼 수 없는 까닭 (24.4 14·15·16번): err.no_food, err.no_drink, err.no_silver, 낼 수 있으면 null.</summary>
        static string CostError(World w, OccasionQuote q)
        {
            var eco = w.Economy;
            if (q.Food > 0 && (eco == null || q.Buy > eco.Market.Stock(ItemIds.Food))) return "err.no_food";
            if (q.Drink > 0 && (eco == null || q.DrinkBuy > eco.Market.Stock(ItemIds.Drink))) return "err.no_drink";
            if (q.Reward > 0 && eco == null) return "err.no_silver";
            if ((q.Buy > 0 || q.DrinkBuy > 0 || q.Reward > 0) && eco.Treasury.Balance < q.Silver + q.Reward) return "err.no_silver";
            return null;
        }

        /// <summary>
        /// 하루 상한에 닿았는가 (24.4 6번): 그 사람이 그날(차리는 날) 그 종류 자리에 dailyPerPerson번 이상 들었다(잡힌 자리 포함, 접힌 자리 빼고).
        /// 판정 6번이 같은 함수를 쓴다. 화면의 사람별 까닭은 OccasionWhy.DailyLimit. 상태를 바꾸지 않는다.
        /// </summary>
        public static bool AtDailyLimit(World w, OccasionDef def, CharacterId id, int day)
        {
            int n = 0;
            foreach (var r in w.Occasions.All)
                if (r.Kind == def.Id && r.Status != OccasionStatus.Cancelled && r.Day == day && Contains(r.Participants, id)) n++;
            return n >= def.DailyPerPerson;
        }

        /// <summary>
        /// 사람과 상관없이 지금 그 종류 자리를 열 수 있는가 (07 7.17 띠의 [식탁]): 판정 1·2·7·13번, 그리고 최소 인원의 14·16번을
        /// 판정과 같은 차례로 본다. 열 수 있으면 null, 아니면 거절 키. 상태를 바꾸지 않는다.
        /// </summary>
        public static string CheckOpen(World w, string kind)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            var def = w.Occasions.Def(kind);
            if (def == null) return "err.unknown_occasion";
            if (!PlaceOpen(w, def, GatherDay(w, def))) return "err.occasion_place";
            if (w.Lord.Attention < def.Attention) return "err.no_attention";
            return CostError(w, Quote(w, def, def.MinParticipants));
        }

        /// <summary>올 수 있는가 (24.4 5번). 까닭은 UnavailableReason이 정한다.</summary>
        public static bool CanAttend(World w, OccasionDef def, Character c) => UnavailableReason(w, def, c) == null;

        /// <summary>
        /// 올 수 없는 까닭의 문자열 키(OccasionWhy), 올 수 있으면 null (24.4 5번의 여섯 갈래, 그 순서로 본다).
        /// 상태·부상·잠·성 밖 일·행동 범주·다른 자리. 행동 ID·직무 ID로 가르지 않는다. Booked인 다른 자리는 막지 않는다.
        /// except: 이 자리의 진행이 자기 참석자를 볼 때 그 자리 자체와 그 자리의 자리 행동은 까닭으로 치지 않는다.
        /// 화면(손님 고르기)이 사람마다 부른다. 상태를 바꾸지 않는다.
        /// </summary>
        public static string UnavailableReason(World w, OccasionDef def, Character c, OccasionRecord except = null)
        {
            if (c == null || c.Status != CharacterStatus.Active) return OccasionWhy.NotActive;
            if (c.Injury == InjuryLevel.Severe || c.Injury == InjuryLevel.Dying) return OccasionWhy.Injured;
            if (c.Activity == Activity.Sleeping) return OccasionWhy.Asleep;
            // AI 쪽 열거형 OutsideWork와 이름이 겹친다. 고를 때(except 없음)는 평소 채집 길에서 제때 돌아올 수 있으면 "오는 중"이다 (24.4 5번).
            if (Economy.OutsideWork.IsOut(w, c) && (except != null || !ComesBack(w, def, c))) return OccasionWhy.Outside;
            string category = c.Action?.Def?.Category;
            if (category != null && def.UnavailableCategories != null && def.UnavailableCategories.Contains(category)
                && !(except != null && OccasionProgress.InScene(w, def, except, c))) return OccasionWhy.Category;
            foreach (var r in w.Occasions.All)
                if (r != except && r.Active && Contains(r.Participants, c.Id)) return OccasionWhy.OtherOccasion;
            return null;
        }

        /// <summary>
        /// 고를 때의 "오는 중" (24.4 5번): 평소 채집 길(성주가 맡기지 않은 길)에 나가 있고, 돌아오는 시간이
        /// 지금부터 모이는 시각 + gather.timeoutMinutes까지 남은 분 안이다. 성주가 맡긴 성 밖 일은 거짓.
        /// </summary>
        static bool ComesBack(World w, OccasionDef def, Character c)
        {
            int back = ReturnMinutes(w, c);
            if (back < 0) return false;
            long left = (long)(GatherDay(w, def) - w.Clock.Day) * SimClock.MinutesPerDay + GatherMinute(w, def) - w.Clock.MinuteOfDay;
            return back <= left + def.Gather.TimeoutMinutes;
        }

        /// <summary>모이는 시각(하루 안의 분). when now면 지금.</summary>
        static int GatherMinute(World w, OccasionDef def) =>
            def.Gather.When == OccasionWhen.Hour ? def.Gather.Hour * SimClock.MinutesPerHour : w.Clock.MinuteOfDay;

        /// <summary>
        /// 평소 채집 길에서 돌아오는 시간(분, 올림, 24.4 5번): 남은 걸음 ÷ 생활 걸음 속도(짐을 지고 돌아오는 중이면 × carrySpeed). 남은 걸음은 나간 걸음 수,
        /// 돌아오는 중(짐을 졌거나 불려 오는 중)이면 그 가운데 아직 걷지 않은 몫. 길찾기를 하지 않는다.
        /// 성 밖에 없으면 0. 성주가 맡긴 성 밖 일(구역 명령·의뢰·탐색·지형 작업)이거나 속도가 없으면 −1(돌아오지 않는다).
        /// </summary>
        public static int ReturnMinutes(World w, Character c)
        {
            if (c == null || !Economy.OutsideWork.IsOut(w, c)) return 0;
            var work = w.Outdoor?.WorkOf(c.Id);
            if (work == null || !work.RoutineTrip || w.Timber?.Worker == c.Id || w.TerrainWork?.Worker == c.Id) return -1;
            int tiles = work.Returning || work.Recalled ? Math.Max(0, work.OutboundTiles - work.InboundTiles) : work.OutboundTiles;
            // 걸음 식은 MovementSystem.SpeedOf와 같다. 짐을 지고 돌아오는 길은 × carrySpeed (Movement의 걸음 예산과 같게).
            double speed = w.Occasions.WalkBase + c.Stats[StatId.Agi] * w.Occasions.WalkPerAgi;
            if (work.Returning) speed *= w.Occasions.CarrySpeed;
            if (speed <= 0) return -1;
            return (int)Math.Ceiling(tiles / speed - OccasionBook.CeilSlack); // 딱 떨어지는 값이 부동소수 오차로 1분 늘지 않게
        }

        /// <summary>
        /// 잡힌 자리의 손님이라 성 밖 일을 새로 잡지 않는가 (24.4 성 밖의 손님): c가 참석자인 Booked·Gathering 자리 가운데
        /// 모이는 시각까지 남은 분이 gather.noNewOutsideMinutes 이하인 것이 있다(모이는 중이면 늘 참). 결정 단계와 성 밖 채집이 부른다.
        /// 상태를 바꾸지 않는다.
        /// </summary>
        public static bool HoldsOutside(World w, CharacterId who)
        {
            if (w?.Occasions == null) return false;
            var all = w.Occasions.All;
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (!r.Open || !Contains(r.Participants, who)) continue;
                var def = w.Occasions.Def(r.Kind);
                if (def?.Gather == null) continue;
                if (MinutesUntilGather(w, def, r) <= def.Gather.NoNewOutsideMinutes) return true;
            }
            return false;
        }

        /// <summary>
        /// 자리 행동 중이라 이야기 장면(17.13)에 불리지 않는가 (24.4 이야기 장면은 자리에서 난 일만 끊는다).
        /// c가 모이는 중이거나 차려진 자리의 자리 행동을 하고 있으면 참이다. 다만 계기 사실(trigger)이 그 식탁에서 난 일이면 거짓:
        /// 자리가 차려진 뒤 기록됐고, 사실의 사람이 모두 지금 그 식탁에 앉은 손님이다(식탁의 대화). 상태를 바꾸지 않는다.
        /// </summary>
        public static bool KeepsFromScene(World w, Character c, LogEntry trigger)
        {
            if (w?.Occasions == null || c == null) return false;
            var all = w.Occasions.All;
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (!r.Active) continue;
                var def = w.Occasions.Def(r.Kind);
                if (def?.Gather == null || !OccasionProgress.InScene(w, def, r, c)) continue;
                return !FromTable(r, trigger);
            }
            return false;
        }

        /// <summary>계기 사실이 그 식탁에서 난 일인가: 차려진 뒤의 사실이고, 사람이 있고, 모두 지금 식탁에 앉은 손님이다.</summary>
        static bool FromTable(OccasionRecord r, LogEntry trigger)
        {
            if (trigger == null || r.Status != OccasionStatus.Held || trigger.Tick < r.HeldTick || trigger.Actors.Count == 0) return false;
            for (int i = 0; i < trigger.Actors.Count; i++)
                if (!r.AtTable.Contains(trigger.Actors[i])) return false;
            return true;
        }

        /// <summary>잡힌 자리가 모이기까지 남은 분. 모이는 중이거나 when now면 0 이하.</summary>
        internal static long MinutesUntilGather(World w, OccasionDef def, OccasionRecord r)
        {
            if (r.Status != OccasionStatus.Booked || def.Gather.When != OccasionWhen.Hour) return 0;
            return (long)(r.Day - w.Clock.Day) * SimClock.MinutesPerDay + def.Gather.Hour * SimClock.MinutesPerHour - w.Clock.MinuteOfDay;
        }

        /// <summary>
        /// 실행 장소 occasion (04 S18): c가 앉을 수 있는 모이는 중·차려진 자리의 장소 시설. 없으면 null.
        /// </summary>
        public static string PlaceFor(World w, CharacterId who)
        {
            if (w?.Occasions == null) return null;
            foreach (var r in w.Occasions.All)
                if (r.Active && r.AtTable.Contains(who)) return r.Place;
            return null;
        }

        /// <summary>차리는 날: when이 hour면 그 시각 전에 연 자리는 그날, 그 시각이거나 뒤면 다음 날 (24.5 시각).</summary>
        public static int GatherDay(World w, OccasionDef def)
        {
            if (def.Gather.When == OccasionWhen.Hour && w.Clock.MinuteOfDay >= def.Gather.Hour * SimClock.MinutesPerHour)
                return w.Clock.Day + 1;
            return w.Clock.Day;
        }

        /// <summary>
        /// 장소를 쓸 수 있는가 (24.4 7번): 시설이 지어져 있고 공사·옮기는 중·파손이 아니다, 막을 가구가 맵에 있다
        /// (선 자리는 서는 지점이 있고 같은 장소에 끝나지 않은 자리가 없다), 그날 같은 장소에 잡힌 자리가 perDay보다 적다.
        /// 시설 목록에 없는 장소는 시설 상태를 보지 않는다.
        /// </summary>
        static bool PlaceOpen(World w, OccasionDef def, int day)
        {
            var g = def.Gather;
            if (!PlaceUsable(w, g.Place)) return false;
            if (Standing(def))
            {
                // 가구 없는 자리(부름, 24.6): 막을 가구 대신 서는 지점(맵 workplaces[place])이 있어야 한다.
                if (!HasStandPoint(w, g.Place)) return false;
                // 성주는 한 번에 한 사람을 맞는다(24.6 하루에 부르는 수): 같은 장소의 앞 자리가 끝나거나 접히기 전에는 열지 않는다.
                // 서는 지점이 하나뿐인 맵(keep)에서 두 손님이 한 칸에 겹치지 않게 하는 뜻도 있다.
                foreach (var r in w.Occasions.All)
                    if (r.Place == g.Place && (r.Open || r.Active)) return false;
            }
            else
            {
                int furniture = 0;
                foreach (var p in w.Map.Def.Furniture)
                    if (p.Place == g.Place && p.Type == g.Furniture) furniture++;
                if (furniture < g.FurnitureCount) return false;
            }
            int booked = 0;
            foreach (var r in w.Occasions.All)
                if (r.Place == g.Place && r.Day == day && r.Status != OccasionStatus.Cancelled) booked++;
            return booked < g.PerDay;
        }

        /// <summary>장소 시설을 쓸 수 있는가: 맵이 있고, 파손이 아니고, 지어져 있고 공사·옮기는 중이 아니다. 시설 목록에 없는 장소는 시설 상태를 보지 않는다.</summary>
        internal static bool PlaceUsable(World w, string place)
        {
            if (w.Map == null || string.IsNullOrEmpty(place)) return false;
            if (w.DamagedFacilities.Contains(place)) return false;
            var facilities = w.Map.Facilities;
            var entry = facilities?.Find(place);
            return entry == null || (entry.Level > 0 && facilities.Pending(place) == null);
        }

        // ---------- 부름 (24.6, 단계 3) ----------

        /// <summary>가구를 막지 않고 서는 자리인가(gather.furniture가 없다, 부름).</summary>
        public static bool Standing(OccasionDef def) => def?.Gather != null && string.IsNullOrEmpty(def.Gather.Furniture);

        /// <summary>맵에 그 장소의 서는 지점(workplaces[place])이 있는가.</summary>
        internal static bool HasStandPoint(World w, string place) =>
            w.Map != null && place != null && w.Map.Def.Workplaces.TryGetValue(place, out var points) && points.Count > 0;

        /// <summary>
        /// 선 자리의 서는 칸 (24.6): c가 참석자인 모이는 중·차려진 선 자리의 장소에서 맵 workplaces[place]의 지점 가운데
        /// CharacterId % 지점 수 번째(일터 지점 고르기와 같은 식). 그런 자리가 없으면 null. 화면이 서는 곳을 그릴 때도 쓴다. 상태를 바꾸지 않는다.
        /// </summary>
        public static Tile? StandFor(World w, CharacterId who)
        {
            if (w?.Occasions == null || w.Map == null) return null;
            foreach (var r in w.Occasions.All)
            {
                if (!r.Active || !r.AtTable.Contains(who) || !Standing(w.Occasions.Def(r.Kind))) continue;
                if (!w.Map.Def.Workplaces.TryGetValue(r.Place, out var points) || points.Count == 0) return null;
                return Tile.From(points[who.Value % points.Count]);
            }
            return null;
        }

        /// <summary>
        /// 선 자리에서 c가 갈 칸 (24.4 서는 칸이 차 있으면): 서는 칸(StandFor)이 비었으면 그 칸. 서는 칸은 그 장소 일꾼의 일터 지점이기도 해서
        /// 다른 사람이 서 있거나 그리로 가는 중이면(LifeActionSystem.WorkpointClaimed, 일하는 사람은 길을 비키지 않는다), 또는 막혀서 다시 시도를
        /// 미룬 칸이면, 서는 칸에 붙은 칸에 선다: c가 이미 붙은 칸에 있으면 그 칸, 아니면 이웃 순서(WalkableGrid.Directions)로 처음 비고 걸을 수 있는 칸.
        /// 붙은 칸도 모두 차 있으면 서는 칸. 그런 자리가 없으면 null. 결정·행동 시작 때만 부른다. 상태를 바꾸지 않는다.
        /// </summary>
        internal static Tile? StandTarget(World w, Character c)
        {
            if (c == null || !(StandFor(w, c.Id) is Tile stand)) return null;
            long now = w.Clock.Tick;
            if (!c.Move.RetryLater(stand, now) && !LifeActionSystem.WorkpointClaimed(w, stand, c.Id)) return stand;
            var grid = w.Map.Grid;
            if (Beside(grid, stand, c.Position) && !LifeActionSystem.WorkpointClaimed(w, c.Position, c.Id)) return c.Position;
            for (int dir = 0; dir < WalkableGrid.Directions.Count; dir++)
            {
                var d = WalkableGrid.Directions[dir];
                var t = new Tile(stand.X + d.X, stand.Y + d.Y);
                if (Beside(grid, stand, t) && grid.IsWalkable(t) && !c.Move.RetryLater(t, now) && !LifeActionSystem.WorkpointClaimed(w, t, c.Id)) return t;
            }
            return stand;
        }

        /// <summary>선 자리에 닿았는가 (24.4·24.6): 서는 칸이거나, 서는 칸에서 한 걸음에 닿는 붙은 칸(StandTarget이 고르는 칸)이다.</summary>
        internal static bool AtStand(World w, Character c) =>
            c != null && StandFor(w, c.Id) is Tile stand && (c.Position == stand || Beside(w.Map.Grid, stand, c.Position));

        /// <summary>at이 stand에 붙은 칸이고 그 사이를 한 걸음에 오갈 수 있다(벽·막힌 모서리가 없다).</summary>
        static bool Beside(WalkableGrid grid, Tile stand, Tile at) => grid != null && at != stand && grid.CanMove(stand, at);

        /// <summary>
        /// 지금 c를 그 종류 자리에 부를 수 있는 일과 칸인가 (24.4 8번, 24.6 gather.slots). slots가 비었거나 일과표가 없으면 참.
        /// 모이는 시각(when now면 지금)의 칸을 본다. 화면이 사람마다 부른다. 상태를 바꾸지 않는다.
        /// </summary>
        public static bool SlotOpen(World w, OccasionDef def, Character c)
        {
            var slots = def?.Gather?.Slots;
            var schedule = w?.Occasions?.Schedule;
            if (slots == null || slots.Count == 0 || schedule == null || c == null) return true;
            return slots.Contains(schedule.SlotAt(c, GatherMinute(w, def)));
        }

        /// <summary>
        /// 인용할 수 있는 사실인가 (24.4 10번, 24.6 인용할 사실): 기록에 남아 있고, 첫 관련 캐릭터가 참석자이며, SubType이 갈래의 citeKinds에 들고,
        /// 오늘을 넣어 citeWindowDays 안에 기록됐고, 같은 인용 묶음의 갈래로 접히지 않은 자리에 아직 인용되지 않았다. 상태를 바꾸지 않는다.
        /// </summary>
        public static bool IsCitable(World w, OccasionDef def, OccasionOptionDef option, IReadOnlyList<CharacterId> guests, EntryId cite)
        {
            if (option == null || !option.NeedsCite || !cite.IsValid) return false;
            var e = w.Log.Get(cite);
            if (e == null || e.Actors.Count == 0 || !Contains(guests, e.Actors[0])) return false;
            return Fits(w, def, option, e);
        }

        /// <summary>사람과 상관없는 인용 조건: 종류, 기간, 같은 묶음에 아직 인용되지 않음.</summary>
        static bool Fits(World w, OccasionDef def, OccasionOptionDef option, LogEntry e)
        {
            if (!option.CiteKinds.Contains(e.SubType)) return false;
            int day = (int)(e.Tick / SimClock.MinutesPerDay) + 1;
            if (day <= w.Clock.Day - option.CiteWindowDays) return false;
            string group = option.CiteGroupOrId;
            foreach (var r in w.Occasions.All)
            {
                if (r.Kind != def.Id || r.Status == OccasionStatus.Cancelled || r.Cite != e.Id) continue;
                if (def.Option(r.Option)?.CiteGroupOrId == group) return false;
            }
            return true;
        }

        /// <summary>
        /// 인용 후보 (24.6, 화면의 갈래 고르기·봇): who가 첫 관련 캐릭터이고 그 갈래로 지금 인용할 수 있는 사실, 최근(사실 ID가 큰 것)부터.
        /// 갈래가 인용을 요구하지 않으면 빈 목록. 상태를 바꾸지 않는다.
        /// </summary>
        public static List<LogEntry> CiteCandidates(World w, OccasionDef def, OccasionOptionDef option, CharacterId who)
        {
            var list = new List<LogEntry>();
            if (option == null || !option.NeedsCite || w?.Log == null) return list;
            AddCandidates(w, def, option, who, w.Log.Permanent, list);
            AddCandidates(w, def, option, who, w.Log.Volatile, list);
            list.Sort((a, b) => b.Id.Value.CompareTo(a.Id.Value));
            return list;
        }

        static void AddCandidates(World w, OccasionDef def, OccasionOptionDef option, CharacterId who, IReadOnlyList<LogEntry> entries, List<LogEntry> into)
        {
            long from = (long)(w.Clock.Day - option.CiteWindowDays) * SimClock.MinutesPerDay; // 이 틱 전은 기간 밖
            // 영구 목록은 승격된 사실이 뒤에 붙어 틱 순이 아닐 수 있다: 끝까지 본다.
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.Tick < from || e.Actors.Count == 0 || e.Actors[0] != who) continue;
                if (Fits(w, def, option, e)) into.Add(e);
            }
        }

        /// <summary>
        /// 갈래마다 지금 열 수 있는지 (24.6 잠긴 갈래는 까닭을 보인다, 화면·봇): who 한 사람을 그 종류 자리에 그 갈래로 부를 때의 판정.
        /// 인용이 필요한 갈래는 가장 최근 인용 후보로 묻는다. 결과는 (갈래 ID, 거절 키 또는 null), 정의 차례. 상태를 바꾸지 않는다.
        /// </summary>
        public static List<(string option, string error)> OptionStates(World w, string kind, CharacterId who)
        {
            var result = new List<(string, string)>();
            var def = w?.Occasions?.Def(kind);
            if (def?.Options == null) return result;
            foreach (var o in def.Options) result.Add((o.Id, OptionCheck(w, def, o, who)));
            return result;
        }

        /// <summary>그 갈래로 who를 부를 때의 거절 키, 받을 수 있으면 null (OptionStates의 한 칸). 인용은 가장 최근 후보.</summary>
        public static string OptionCheck(World w, OccasionDef def, OccasionOptionDef option, CharacterId who)
        {
            EntryId cite = default;
            if (option.NeedsCite)
            {
                var candidates = CiteCandidates(w, def, option, who);
                if (candidates.Count > 0) cite = candidates[0].Id;
            }
            return Check(w, new HoldOccasionCommand(def.Id, new[] { who }, option: option.Id, cite: cite));
        }

        /// <summary>
        /// 지금 who를 그 갈래로 부르면 되풀이 효과(repeatEffects)를 쓰는가 (24.6 되풀이, 화면의 예상 줄). 차려질 때의 판정과 같은 함수를
        /// 오늘 기준으로 묻는다. 갈래에 되풀이 창이 없으면 거짓. 상태를 바꾸지 않는다.
        /// </summary>
        public static bool WouldRepeat(World w, OccasionDef def, OccasionOptionDef option, CharacterId who) =>
            w?.Occasions != null && def != null && option != null && option.RepeatWindowDays > 0
            && Events.OccasionStorylets.Repeated(w, def, option, null, who);

        static bool Contains(IReadOnlyList<CharacterId> list, CharacterId id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == id) return true;
            return false;
        }

        /// <summary>
        /// 수락: 모자란 식량·술을 시장에서 사고(13.9 비축 구매와 같은 길), 명령 사실을 남기고, 짬과 식량·술을 내고, 자리 기록을 만든다.
        /// 사실 차례: 명령 사실 → 식량의 StockpileBought → 술의 StockpileBought(원인 = 명령 사실).
        /// </summary>
        static CommandResult Hold(World w, GameData data, HoldOccasionCommand cmd)
        {
            string error = Evaluate(w, cmd, out var plan);
            if (error != null) return CommandResult.Reject(error);
            var def = plan.Def;
            var eco = w.Economy;

            var (food, foodSpent) = BuyFor(w, ItemIds.Food, plan.Buy, "식량");
            var (drink, drinkSpent) = BuyFor(w, ItemIds.Drink, plan.DrinkBuy, "술");
            int spent = foodSpent + drinkSpent;

            string names = string.Join(NameSeparator, plan.Guests.Select(id => w.Characters.Get(id).Name));
            var fact = w.CommandFact(cmd, "log.command.HoldOccasion." + def.Id,
                new[] { names, Num(def.Attention), Num(plan.Food), Num(plan.Drink), Num(spent) }, plan.Guests);

            Stock(w, data, ItemIds.Food, food, foodSpent, fact);
            Stock(w, data, ItemIds.Drink, drink, drinkSpent, fact);

            w.Lord.Spend(def.Attention, fact);
            if (plan.Food > 0) eco.Stockpile.Change(ItemIds.Food, -plan.Food, fact);
            if (plan.Drink > 0) eco.Stockpile.Change(ItemIds.Drink, -plan.Drink, fact);

            var record = new OccasionRecord(w.Ids.NextOccasion(), def.Id, cmd.Option, plan.Guests, cmd.Facility, cmd.Cite, cmd.Promise,
                cmd.Subject, def.Gather.Place, w.Clock.Tick, plan.Day, def.Attention, plan.Food, plan.Drink, spent, fact);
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
            // 문구는 돌려주는 것에 맞춘다: 식량·술을 내지 않은 자리(부름)는 짬만 돌려받는다.
            string textKey = r.FoodPaid > 0 || r.DrinkPaid > 0 ? "log.occasion.Cancelled" : "log.occasion.CancelledAttentionOnly";
            var fact = w.Log.Record(w.Clock.Tick, LogType.Outcome, CancelledKind, data.Balance.Lord.CancelledImportance, r.Participants.ToArray(),
                causes, textKey: textKey, textArgs: label);
            // 모이는 중이었으면 자리 행동을 끝내고(먹지 않은 채) 막은 자리를 푼다 (24.4 접기).
            if (r.Status == OccasionStatus.Gathering && def != null)
                foreach (var id in r.AtTable.ToArray())
                    OccasionProgress.EndScene(w, data, def, r, w.Characters.Get(id), fed: false);
            w.Map?.Seats.Unblock(r.Id);
            r.Status = OccasionStatus.Cancelled;
            if (r.AttentionPaid > 0) w.Lord.Gain(r.AttentionPaid, data.Balance.Lord.AttentionMax, fact.Id);
            if (r.FoodPaid > 0) w.Economy.Stockpile.Change(ItemIds.Food, r.FoodPaid, fact.Id);
            if (r.DrinkPaid > 0) w.Economy.Stockpile.Change(ItemIds.Drink, r.DrinkPaid, fact.Id); // 술도 돌려준다 (24.5 술 갈래)
        }

        /// <summary>판정이 허락한 몫을 시장에서 산다. 산 수와 금고에서 빠진 은화.</summary>
        static (int quantity, int spent) BuyFor(World w, string item, int quantity, string what)
        {
            if (quantity <= 0) return (0, 0);
            var eco = w.Economy;
            int before = eco.Treasury.Balance;
            var bought = eco.Buy(w, eco.Treasury, item, quantity);
            if (bought.Quantity != quantity) throw new InvalidOperationException($"판정이 허락한 {what}을(를) 사지 못했습니다");
            return (bought.Quantity, before - eco.Treasury.Balance);
        }

        /// <summary>산 몫을 사실 StockpileBought(원인 = 명령 사실)와 함께 창고에 넣고 금고 장부에 남긴다 (13.9 비축 구매와 같은 길).</summary>
        static void Stock(World w, GameData data, string item, int quantity, int spent, EntryId command)
        {
            if (quantity <= 0) return;
            var eco = w.Economy;
            string label = Label(data, "item." + item, item);
            var boughtFact = w.Log.Record(w.Clock.Tick, LogType.Economy, StockpileOrders.BoughtKind, data.Economy.StockpileImportance, null,
                new[] { new CauseCandidate(command, CauseKind.Command, 1f) },
                textKey: "log.economy.StockpileBought", textArgs: new[] { Num(quantity), label, Num(spent) });
            eco.Stockpile.Change(item, quantity, boughtFact.Id);
            if (spent > 0) eco.Treasury.Ledger.Add(boughtFact.Id, -spent, w.Clock.Tick);
        }

        static string Num(int v) => v.ToString(Inv);

        /// <summary>문구 인자로 넣을 이름: 문자열 표에 있으면 그 글, 없으면 ID 그대로.</summary>
        internal static string Label(GameData data, string key, string fallback) =>
            data.Strings != null && data.Strings.Has(key) ? data.Strings.Get(key) : fallback;

        /// <summary>참석자 이름을 잇는다 (24.12 예문 "가론·미라·브론").</summary>
        internal static string Names(World w, IReadOnlyList<CharacterId> ids)
        {
            var names = new List<string>(ids.Count);
            foreach (var id in ids) names.Add(w.Characters.Get(id)?.Name ?? id.Value.ToString(Inv));
            return string.Join(NameSeparator, names);
        }

        /// <summary>
        /// c가 앉을 막힌 자리를 쥔다 (04 S18 실행 장소 occasion, 24.5 모이기): c가 참석자인 모이는 중·차려진 자리가 막은 자리 가운데
        /// c가 이미 쥔 자리, 아니면 빈 자리(번호 순). 빈 자리 가운데 다른 사람이 서 있는 칸은 뒤로 미룬다
        /// (쉬는 사람은 길을 비키지 않아 그 칸에 닿지 못한다, 15.3). 없으면 null.
        /// </summary>
        public static Seat SeatFor(World w, Character c, ActionState holder)
        {
            if (w?.Occasions == null || w.Map == null || c == null) return null;
            foreach (var r in w.Occasions.All)
                if (r.Active && r.AtTable.Contains(c.Id))
                    return w.Map.Seats.ReserveBlocked(r.Id, c, holder, w.Characters.All);
            return null;
        }

        /// <summary>
        /// 사이가 나쁜 쌍인가 (24.5 손님 고르기의 "다툼이 날 수 있다", 24.15 HostileDinnerSplit): 두 사람 가운데 어느 한 방향이라도
        /// 관계 라벨이 balance.json lord.hostileLabels에 든다. 라벨 ID를 코드에 두지 않는다. 상태를 바꾸지 않는다.
        /// </summary>
        public static bool HostilePair(World w, CharacterId a, CharacterId b)
        {
            var labels = w?.Occasions?.HostileLabels;
            if (labels == null || labels.Count == 0 || a == b) return false;
            return HasLabel(w.Relations.Get(a, b)?.Label, labels) || HasLabel(w.Relations.Get(b, a)?.Label, labels);
        }

        static bool HasLabel(string label, IReadOnlyList<string> labels)
        {
            if (label == null) return false;
            for (int i = 0; i < labels.Count; i++) if (labels[i] == label) return true;
            return false;
        }
    }

    /// <summary>
    /// 근심 고르기 (24.6 듣는다, 효과식 revealConcerns). 후보: 스트레스 장부의 + 기여, 충성 장부의 − 기여(장부 무게), 동기(강도 × listen.motiveWeight,
    /// 출처 = 동기를 만든 사실), 바라는 직무(JobRequested 사실, listen.requestWeight), concern 표시가 있고 지금 켜진 음수 기분 요인
    /// (|값| × listen.factorWeight, 출처 사실 없음). 점수 내림차순, 같으면 출처 사실이 있는 쪽 → 사실 ID가 큰 것 → 기분 요인은 moodFactors.json 차례.
    /// 같은 출처 사실은 한 번만. 자리의 명령·차려짐 사실은 근심이 아니다. 근심마다 사실 ConcernHeard(원인 = 효과의 원인 사실, 출처 사실이 있으면 Condition).
    /// </summary>
    public static class Concerns
    {
        /// <summary>근심 후보 하나. Source가 무효면 기분 요인 근심이다(FactorId).</summary>
        public readonly struct Candidate
        {
            public readonly float Score;
            public readonly EntryId Source;
            public readonly string FactorId;
            /// <summary>기분 요인의 moodFactors.json 차례. 사실 근심은 -1.</summary>
            public readonly int FactorOrder;
            /// <summary>후보 갈래: ledger·motive·request·factor (지표가 센다).</summary>
            public readonly string Kind;

            public Candidate(float score, EntryId source, string factorId, int factorOrder, string kind)
            {
                Score = score; Source = source; FactorId = factorId; FactorOrder = factorOrder; Kind = kind;
            }
        }

        public const string FromLedger = "ledger";
        public const string FromMotive = "motive";
        public const string FromRequest = "request";
        public const string FromFactor = "factor";
        const string RequestKind = "JobRequested";

        /// <summary>
        /// c의 근심 후보를 고른 차례로 (최대 n개, n이 0 이하면 전부). 상태를 바꾸지 않는다. exclude의 사실(자리의 명령·차려짐)은 뺀다.
        /// </summary>
        public static List<Candidate> Pick(World w, GameData data, Character c, int n, EntryId exclude1 = default, EntryId exclude2 = default)
        {
            var all = new List<Candidate>();
            if (c == null) return all;
            var b = data.Balance.Listen;
            long now = w.Clock.Tick;
            foreach (var item in c.StressTrack.Ledger.Items)
                if (item.Delta > 0f) all.Add(new Candidate(c.StressTrack.Ledger.Weight(item, now), item.Entry, null, -1, FromLedger));
            foreach (var item in c.LoyaltyTrack.Ledger.Items)
                if (item.Delta < 0f) all.Add(new Candidate(c.LoyaltyTrack.Ledger.Weight(item, now), item.Entry, null, -1, FromLedger));
            foreach (var m in c.Motives.Items)
                if (m.CauseEntry.IsValid) all.Add(new Candidate(m.Intensity * b.MotiveWeight, m.CauseEntry, null, -1, FromMotive));
            if (c.RequestedJob != null)
            {
                var req = LatestRequest(w, c.Id);
                if (req.IsValid) all.Add(new Candidate(b.RequestWeight, req, null, -1, FromRequest));
            }
            for (int i = 0; i < data.MoodFactors.Count; i++)
            {
                var def = data.MoodFactors[i];
                if (!def.Concern) continue;
                foreach (var f in c.MoodFactors.Items)
                {
                    if (f.DefId != def.Id || f.Value >= 0) continue;
                    // 출처 사실이 있는 요인이면 그 사실을 Condition 원인으로 담는다 (24.6). 지금 표시한 다섯은 모두 출처가 없다.
                    all.Add(new Candidate(Math.Abs(f.Value) * b.FactorWeight, f.Source.IsValid ? f.Source : default, def.Id, i, FromFactor));
                    break; // 쌓이는 요인도 근심은 하나
                }
            }
            all.Sort(Compare);
            var picked = new List<Candidate>();
            var seen = new HashSet<long>();
            foreach (var x in all)
            {
                if (n > 0 && picked.Count >= n) break;
                if (x.Source.IsValid)
                {
                    if (x.Source == exclude1 || x.Source == exclude2) continue;
                    if (x.FactorId == null && w.Log.Get(x.Source) == null) continue; // 지워진 사실은 말할 수 없다
                    if (!seen.Add(x.Source.Value)) continue;
                }
                picked.Add(x);
            }
            return picked;
        }

        static int Compare(Candidate a, Candidate b)
        {
            int s = b.Score.CompareTo(a.Score);
            if (s != 0) return s;
            bool af = a.FactorId == null, bf = b.FactorId == null; // 출처 사실이 있는 근심(장부·동기·직무)이 먼저
            if (af != bf) return af ? -1 : 1;
            if (af) return b.Source.Value.CompareTo(a.Source.Value); // 최근(사실 ID가 큰 것)부터
            return a.FactorOrder.CompareTo(b.FactorOrder);
        }

        /// <summary>c가 첫 관련 캐릭터인 가장 최근 JobRequested 사실. 없으면 무효.</summary>
        static EntryId LatestRequest(World w, CharacterId who)
        {
            EntryId best = default;
            Scan(w.Log.Permanent, who, ref best);
            Scan(w.Log.Volatile, who, ref best);
            return best;
        }

        static void Scan(IReadOnlyList<LogEntry> entries, CharacterId who, ref EntryId best)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.SubType == RequestKind && e.Actors.Count > 0 && e.Actors[0] == who && e.Id.Value > best.Value) best = e.Id;
            }
        }

        /// <summary>
        /// revealConcerns(role, n) (24.6): c의 근심 n개마다 사실 ConcernHeard를 남긴다. 문구 인자 = [이름, 근심 문장, 기분 요인 ID(사실 근심이면 빈 값)].
        /// 근심 문장은 출처 사실의 문장, 기분 요인이면 [왜?] 문구 mood.why.{요인 ID}.
        /// </summary>
        public static void Reveal(Events.Dsl.EffectScope s, Character c, int n)
        {
            if (c == null || n <= 0) return;
            var w = s.World;
            var data = s.Data;
            var r = s.Occasion;
            var picked = Pick(w, data, c, n, r?.CommandFact ?? default, r?.HeldFact ?? default);
            foreach (var x in picked)
            {
                var causes = new List<CauseCandidate> { new CauseCandidate(s.Cause, CauseKind.Trigger, 1f) };
                if (x.Source.IsValid && x.Source != s.Cause) causes.Add(new CauseCandidate(x.Source, CauseKind.Condition, 1f));
                w.Log.Record(w.Clock.Tick, LogType.Outcome, Occasions.ConcernKind, data.Balance.Lord.ConcernImportance, new[] { c.Id }, causes,
                    textKey: "log.occasion.Concern", textArgs: new[] { c.Name, Sentence(w, data, x), x.FactorId ?? "" });
            }
        }

        /// <summary>근심 문장: 출처 사실의 문장, 기분 요인이면 mood.why.{요인 ID}. 문자열 표가 없으면 키 그대로.</summary>
        public static string Sentence(World w, GameData data, Candidate x)
        {
            if (x.FactorId != null) return Occasions.Label(data, "mood.why." + x.FactorId, x.FactorId);
            var e = w.Log.Get(x.Source);
            if (e?.TextKey == null) return "";
            return data.Strings != null && data.Strings.Has(e.TextKey) ? data.Strings.Get(e.TextKey, e.TextArgs ?? Array.Empty<string>()) : e.TextKey;
        }
    }

    /// <summary>
    /// 사람이 자리에 올 수 없는 까닭의 문자열 키 (24.4 거절 5번의 여섯 갈래, strings/ko/lord.json).
    /// Occasions.UnavailableReason이 돌려주고, 화면(손님 고르기)이 그대로 문구로 바꾼다.
    /// </summary>
    public static class OccasionWhy
    {
        /// <summary>상태가 Active가 아니다(Away·사망·탈영 등).</summary>
        public const string NotActive = "occasion.why.not_active";
        /// <summary>부상이 Severe·Dying이다.</summary>
        public const string Injured = "occasion.why.injured";
        /// <summary>자고 있다.</summary>
        public const string Asleep = "occasion.why.asleep";
        /// <summary>성 밖 일에 묶여 있다(OutsideWork.IsOut).</summary>
        public const string Outside = "occasion.why.outside";
        /// <summary>지금 행동의 범주가 자리 종류의 unavailableCategories에 든다.</summary>
        public const string Category = "occasion.why.category";
        /// <summary>다른 자리에 Gathering·Held로 잡혀 있다.</summary>
        public const string OtherOccasion = "occasion.why.other_occasion";

        /// <summary>모든 까닭 키 (판정 순서).</summary>
        public static readonly IReadOnlyList<string> All = new[] { NotActive, Injured, Asleep, Outside, Category, OtherOccasion };

        /// <summary>
        /// 그날 그 종류 자리에 이미 하루 상한만큼 들었다(24.4 6번, Occasions.AtDailyLimit). 5번(올 수 없는 사람)의 갈래가 아니라
        /// UnavailableReason은 돌려주지 않는다. 화면(손님 고르기)이 5번 다음에 따로 묻는다.
        /// </summary>
        public const string DailyLimit = "occasion.why.daily_limit";
    }

    /// <summary>
    /// 자리에 드는 것의 셈 (Occasions.Quote, 24.4 14·16번). 화면의 미리보기와 판정이 같은 값을 쓴다.
    /// </summary>
    public readonly struct OccasionQuote
    {
        /// <summary>짬 (자리 종류의 attention).</summary>
        public readonly int Attention;
        /// <summary>식량 = 손님 수 × cost.foodPerGuest.</summary>
        public readonly int Food;
        /// <summary>창고에서 낼 몫.</summary>
        public readonly int FromStock;
        /// <summary>창고가 모자라 시장에서 살 몫.</summary>
        public readonly int Buy;
        /// <summary>시장에서 살 몫의 은화 값(지금 시세 × 살 몫). 금고에 있어야 하는 액수.</summary>
        public readonly long Silver;
        /// <summary>차리는 날 (Occasions.GatherDay).</summary>
        public readonly int Day;
        /// <summary>모이는 시각(시, gather.hour).</summary>
        public readonly int Hour;

        /// <summary>술 = 손님 수 × 갈래의 drinkPerGuest (24.5 술 갈래). 갈래가 없으면 0.</summary>
        public readonly int Drink;
        /// <summary>술 가운데 창고에서 낼 몫.</summary>
        public readonly int DrinkFromStock;
        /// <summary>술 가운데 시장에서 살 몫. 은화 값은 Silver에 든다.</summary>
        public readonly int DrinkBuy;

        public OccasionQuote(int attention, int food, int fromStock, int buy, long silver, int day, int hour)
            : this(attention, food, fromStock, buy, silver, day, hour, 0, 0, 0) { }

        /// <summary>상 = 손님 수 × 갈래의 silver (24.6, 단계 3). 금고에서 지갑으로 간다. 판정 16번은 Silver + Reward를 본다.</summary>
        public readonly long Reward;

        public OccasionQuote(int attention, int food, int fromStock, int buy, long silver, int day, int hour, int drink, int drinkFromStock, int drinkBuy)
            : this(attention, food, fromStock, buy, silver, day, hour, drink, drinkFromStock, drinkBuy, 0) { }

        public OccasionQuote(int attention, int food, int fromStock, int buy, long silver, int day, int hour, int drink, int drinkFromStock, int drinkBuy, long reward)
        {
            Attention = attention; Food = food; FromStock = fromStock; Buy = buy; Silver = silver; Day = day; Hour = hour;
            Drink = drink; DrinkFromStock = drinkFromStock; DrinkBuy = drinkBuy; Reward = reward;
        }
    }
}
