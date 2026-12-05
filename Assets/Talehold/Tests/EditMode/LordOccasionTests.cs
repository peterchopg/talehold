using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>
    /// 성주의 짬과 HoldOccasion 뼈대 (24장 단계 1a, 24.18). 세계는 인라인 정의로 만든다:
    /// 식당 한 곳(탁자 하나), 주민 넷, 금고, 창고 식량. 저장·불러오기만 실제 데이터의 새 런을 쓴다(저장은 NewRun 런만 받는다).
    /// </summary>
    public class LordOccasionTests
    {
        // ---------- 인라인 정의 ----------

        static string BalanceJson(int start = 2, int max = 6, int perDay = 2, int afterWave = 1) =>
            "{ \"lord\": { \"attentionMax\": " + max + ", \"attentionStart\": " + start + ", \"attentionPerDay\": " + perDay +
            ", \"attentionHour\": 6, \"attentionAfterWave\": " + afterWave + ", \"refilledImportance\": 1, \"cancelledImportance\": 2 } }";

        /// <summary>식탁: 2~4명, 짬 1, 한 사람 하루 한 번, 식당 탁자 하나, 하루 한 자리, 한 사람에 식량 2.</summary>
        const string OccasionsJson = @"[
            { ""id"": ""dinner"", ""labelKey"": ""occasion.dinner"", ""participants"": [2, 4], ""attention"": 1, ""dailyPerPerson"": 1,
              ""unavailableCategories"": [""breakdown""],
              ""gather"": { ""when"": ""hour"", ""hour"": 18, ""place"": ""canteen"", ""furniture"": ""table"", ""furnitureCount"": 1, ""perDay"": 1 },
              ""cost"": { ""foodPerGuest"": 2 } }
        ]";

        /// <summary>식량 값 3. 목표 재고 일수 0이라 부족 할증·남음 할인이 없다. 세금 0.</summary>
        const string EconomyJson = "{ \"prices\": { \"food\": 3 }, \"targetFoodStockDays\": 0 }";

        static FurnitureDef Table => new FurnitureDef
        {
            Id = "table", Name = "식탁", Activities = { "Eating" },
            Seats = { new SeatDef { Offset = new[] { -1, 0 }, Facing = "E" }, new SeatDef { Offset = new[] { 1, 0 }, Facing = "W" } },
        };

        static GameData Data(string balance = null)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(balance ?? BalanceJson()),
                Occasions = JsonData.Parse<List<OccasionDef>>(OccasionsJson),
                Economy = JsonData.Parse<EconomyDef>(EconomyJson),
            };
            data.Languages["ko"] = new Talehold.Data.Text.Strings(new Dictionary<string, string>
            {
                ["occasion.dinner"] = "식탁", ["item.food"] = "식량",
            });
            return data;
        }

        const long Morning = 8 * SimClock.MinutesPerHour; // 1일 08:00

        /// <summary>식당(탁자 하나)·금고 100·창고 식량·주민 넷. 손잡이를 붙인다.</summary>
        static World LordWorld(GameData data, long start = Morning, RunPhase phase = RunPhase.Life, int food = 10, ulong seed = 1UL, bool table = true)
        {
            var w = new World(seed, start, phase, data.Balance.Log);
            const int width = 8, height = 6;
            var grid = new WalkableGrid(width, height, Enumerable.Repeat(true, width * height).ToArray());
            var map = new MapDef { Id = "lord_test", Size = new[] { width, height }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["canteen"] = new List<int[]> { new[] { 3, 3 } };
            if (table) map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" });
            w.AttachMap(map, new[] { Table });
            w.AttachEconomy(new EconomyState(data.Economy, data.Balance.Log));
            Silver.Mint(w.Economy.Treasury, 100);
            w.Economy.Stockpile.Food = food;
            for (int i = 0; i < 4; i++) w.Characters.Add(new Character(w.Ids.NextCharacter(), "t", "T" + i, "human", "adult"));
            new LordSystem(data).Register(w);
            return w;
        }

        static CharacterId[] Guests(params int[] ids) => ids.Select(i => new CharacterId(i)).ToArray();

        static HoldOccasionCommand Dinner(params int[] ids) => new HoldOccasionCommand("dinner", Guests(ids));

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);

        static void TickUntil(World w, long tick)
        {
            while (w.Clock.Tick < tick) w.Tick();
        }

        static long At(int day, int hour) => (day - 1) * (long)SimClock.MinutesPerDay + hour * SimClock.MinutesPerHour;

        // ---------- 짬 (24.3) ----------

        [Test]
        public void Attention_Start_FromBalance()
        {
            Assert.AreEqual(2, LordWorld(Data()).Lord.Attention);
            Assert.AreEqual(5, LordWorld(Data(BalanceJson(start: 5))).Lord.Attention, "시작값은 balance lord.attentionStart");
        }

        [Test]
        public void Attention_DailyRefill_CapsAtMax()
        {
            var w = LordWorld(Data(BalanceJson(start: 5, max: 6, perDay: 2)), start: At(1, 5));
            TickUntil(w, At(1, 6) + 1);
            Assert.AreEqual(6, w.Lord.Attention, "5 + 2를 상한 6에서 자른다");
            var fact = Facts(w).Single(e => e.SubType == LordSystem.RefilledKind);
            CollectionAssert.AreEqual(new[] { "1" }, fact.TextArgs, "실제로 찬 양만 적는다");
        }

        [Test]
        public void Attention_DailyRefill_RecordsRefilledFact()
        {
            var w = LordWorld(Data(), start: At(1, 5));
            TickUntil(w, At(1, 6) + 1);
            Assert.AreEqual(4, w.Lord.Attention);
            var fact = Facts(w).Single(e => e.SubType == LordSystem.RefilledKind);
            Assert.AreEqual(LogType.Outcome, fact.Type);
            Assert.AreEqual(1, fact.Importance, "lord.refilledImportance");
            Assert.AreEqual(At(1, 6), fact.Tick, "06:00에 찬다");
            Assert.AreEqual("log.lord.AttentionRefilled", fact.TextKey);
            CollectionAssert.AreEqual(new[] { "2" }, fact.TextArgs);

            TickUntil(w, At(2, 6) + 1);
            Assert.AreEqual(6, w.Lord.Attention, "다음 날 06:00에 또 찬다");
            Assert.AreEqual(2, Facts(w).Count(e => e.SubType == LordSystem.RefilledKind));
        }

        [Test]
        public void Attention_AtMax_NoRefilledFact()
        {
            var w = LordWorld(Data(BalanceJson(start: 6)), start: At(1, 5));
            TickUntil(w, At(1, 6) + 1);
            Assert.AreEqual(6, w.Lord.Attention);
            Assert.IsFalse(Facts(w).Any(e => e.SubType == LordSystem.RefilledKind), "찬 양이 0이면 사실을 남기지 않는다");
        }

        [Test]
        public void Attention_AfterWave_AddsCausedByPhaseFact()
        {
            var w = LordWorld(Data(), phase: RunPhase.BattleResult);
            int before = w.Lord.Attention;
            Assert.IsTrue(Send(w, new AcknowledgeCommand()).Accepted);
            Assert.AreEqual(RunPhase.Life, w.Run.Phase);
            Assert.AreEqual(before + 1, w.Lord.Attention, "전투 보고서 → 생활에 lord.attentionAfterWave");
            var phase = Facts(w).Last(e => e.Type == LogType.Phase);
            Assert.AreEqual(nameof(RunPhase.Life), phase.SubType, "짬을 준 계기는 생활로 돌아온 단계 전환 사실이다");
            Assert.IsFalse(Facts(w).Any(e => e.SubType == LordSystem.RefilledKind), "전투 뒤 짬은 06:00 차기와 따로다");

            var capped = LordWorld(Data(BalanceJson(start: 6)), phase: RunPhase.BattleResult);
            Send(capped, new AcknowledgeCommand());
            Assert.AreEqual(6, capped.Lord.Attention, "상한을 넘지 않는다");
        }

        [Test]
        public void Attention_PrologueToLife_NoAfterWaveBonus()
        {
            var w = LordWorld(Data(), phase: RunPhase.Prologue);
            Assert.IsTrue(Send(w, new AcknowledgeCommand()).Accepted);
            Assert.AreEqual(RunPhase.Life, w.Run.Phase);
            Assert.AreEqual(2, w.Lord.Attention, "프롤로그에서 생활로 가는 첫 전환에는 주지 않는다");
        }

        [Test]
        public void Attention_Spend_RequiresFactId()
        {
            var w = LordWorld(Data());
            Assert.Throws<ArgumentException>(() => w.Lord.Spend(1, default));
            Assert.Throws<ArgumentException>(() => w.Lord.Gain(1, 6, default));
            Assert.AreEqual(2, w.Lord.Attention, "사실 없이는 바뀌지 않는다");
            var fact = w.Log.Record(w.Clock.Tick, LogType.Outcome, "test", 1, null);
            w.Lord.Spend(1, fact.Id);
            Assert.AreEqual(1, w.Lord.Attention);
            Assert.Throws<ArgumentOutOfRangeException>(() => w.Lord.Spend(2, fact.Id), "모자란 짬은 쓸 수 없다");
        }

        // ---------- 거절 순서 (24.4) ----------

        [Test]
        public void HoldOccasion_NotLife_RejectsWrongPhase()
        {
            var w = LordWorld(Data(), phase: RunPhase.Prologue);
            Assert.AreEqual("err.wrong_phase", Occasions.Check(w, Dinner(1, 2)));
            Assert.AreEqual("err.wrong_phase", Send(w, Dinner(1, 2)).ErrorKey, "처리기도 같은 판정");
            Assert.AreEqual(2, w.Lord.Attention);
        }

        [Test]
        public void HoldOccasion_SizeOutOfRange_RejectsOccasionSize()
        {
            var w = LordWorld(Data());
            w.Characters.Add(new Character(w.Ids.NextCharacter(), "t", "T4", "human", "adult"));
            Assert.AreEqual("err.occasion_size", Occasions.Check(w, Dinner(1)), "2명보다 적다");
            Assert.AreEqual("err.occasion_size", Occasions.Check(w, Dinner(1, 2, 3, 4, 5)), "4명보다 많다");
            Assert.AreEqual("err.occasion_size", Occasions.Check(w, Dinner(1, 1)), "같은 사람을 두 번 넣으면 한 명이다");
            Assert.IsNull(Occasions.Check(w, Dinner(1, 2)), "경계: 2명");
            Assert.IsNull(Occasions.Check(w, Dinner(1, 2, 3, 4)), "경계: 4명");
            Assert.AreEqual("err.unknown_occasion", Occasions.Check(w, new HoldOccasionCommand("feast", Guests(1, 2))));
            Assert.AreEqual("err.unknown_option", Occasions.Check(w, new HoldOccasionCommand("dinner", Guests(1), option: "drink")),
                "갈래 판정(3)이 인원(4)보다 먼저다");
        }

        [Test]
        public void HoldOccasion_SevereInjuredGuest_RejectsUnavailable()
        {
            var w = LordWorld(Data());
            w.Characters.Get(new CharacterId(2)).Injury = InjuryLevel.Severe;
            Assert.AreEqual("err.occasion_unavailable", Occasions.Check(w, Dinner(1, 2)));
            w.Characters.Get(new CharacterId(2)).Injury = InjuryLevel.Light;
            Assert.IsNull(Occasions.Check(w, Dinner(1, 2)), "가벼운 부상은 올 수 있다");
            Assert.AreEqual("err.occasion_unavailable", Occasions.Check(w, Dinner(1, 9)), "없는 주민");
        }

        [Test]
        public void HoldOccasion_SleepingGuest_RejectsUnavailable()
        {
            var w = LordWorld(Data());
            w.Characters.Get(new CharacterId(3)).Activity = Activity.Sleeping;
            Assert.AreEqual("err.occasion_unavailable", Occasions.Check(w, Dinner(3, 4)));
            Assert.AreEqual("err.occasion_unavailable", Send(w, Dinner(3, 4)).ErrorKey);
            Assert.AreEqual(10, w.Economy.Stockpile.Food, "거절은 아무것도 내지 않는다");
        }

        [Test]
        public void HoldOccasion_SameGuestTwiceADay_RejectsDailyLimit()
        {
            var w = LordWorld(Data());
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            Assert.AreEqual("err.occasion_daily_limit", Occasions.Check(w, Dinner(2, 3)), "하루 상한(6)이 장소(7)보다 먼저다");
            TickUntil(w, At(1, 19));
            Assert.AreEqual(2, Occasions.GatherDay(w, w.Occasions.Def("dinner")), "18시가 지나 연 자리는 다음 날 차린다");
            Assert.IsNull(Occasions.Check(w, Dinner(2, 3)), "다음 날 자리는 다른 날로 센다");
        }

        [Test]
        public void HoldOccasion_SecondDinnerSameDay_RejectsPlace()
        {
            var w = LordWorld(Data());
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            Assert.AreEqual("err.occasion_place", Occasions.Check(w, Dinner(3, 4)), "식당의 하루 자리 수(perDay 1)");

            var bare = LordWorld(Data(), table: false);
            Assert.AreEqual("err.occasion_place", Occasions.Check(bare, Dinner(1, 2)), "막을 탁자가 없다");
            var damaged = LordWorld(Data());
            damaged.DamagedFacilities.Add("canteen");
            Assert.AreEqual("err.occasion_place", Occasions.Check(damaged, Dinner(1, 2)), "파손된 시설");
        }

        [Test]
        public void HoldOccasion_PlaceBlockedAndNoAttention_RejectsPlaceFirst()
        {
            var w = LordWorld(Data(BalanceJson(start: 1)));
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            Assert.AreEqual(0, w.Lord.Attention);
            Assert.AreEqual("err.occasion_place", Occasions.Check(w, Dinner(3, 4)), "장소(7)가 짬(13)보다 먼저다");
        }

        [Test]
        public void HoldOccasion_NoAttention_RejectsNoAttention()
        {
            var w = LordWorld(Data(BalanceJson(start: 0)));
            Assert.AreEqual("err.no_attention", Occasions.Check(w, Dinner(1, 2)));
            Assert.AreEqual("err.no_attention", Send(w, Dinner(1, 2)).ErrorKey);
            Assert.IsEmpty(w.Occasions.All);
        }

        [Test]
        public void HoldOccasion_NoFood_RejectsNoFood()
        {
            var w = LordWorld(Data(), food: 3);
            Assert.AreEqual("err.no_food", Occasions.Check(w, Dinner(1, 2)), "창고 3 + 시장 0 < 4");
            w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Food, 1);
            Assert.IsNull(Occasions.Check(w, Dinner(1, 2)), "시장에 한 개 있으면 사서 채운다");
            Assert.AreEqual(2, w.Lord.Attention, "판정은 상태를 바꾸지 않는다");
            Assert.AreEqual(3, w.Economy.Stockpile.Food);
        }

        [Test]
        public void HoldOccasion_MarketFoodTooDear_RejectsNoSilver()
        {
            var w = LordWorld(Data(), food: 1);
            w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Food, 5);
            Assert.IsTrue(Silver.Burn(w.Economy.Treasury, w.Economy.Treasury.Balance - 8));
            Assert.AreEqual("err.no_silver", Occasions.Check(w, Dinner(1, 2)), "모자란 3 × 값 3 = 9 > 금고 8");
            Assert.AreEqual("err.no_silver", Send(w, Dinner(1, 2)).ErrorKey, "처리기도 같은 판정");
            Assert.AreEqual(2, w.Lord.Attention, "거절은 아무것도 내지 않는다");
            Assert.AreEqual(1, w.Economy.Stockpile.Food);
            Assert.AreEqual(5, w.Economy.Market.Stock(ItemIds.Food));
            Assert.AreEqual(8, w.Economy.Treasury.Balance);
            Assert.IsEmpty(w.Occasions.All);
            Silver.Mint(w.Economy.Treasury, 1);
            Assert.IsNull(Occasions.Check(w, Dinner(1, 2)), "경계: 금고 9면 산다");
        }

        // ---------- 검증기 (24.11) ----------

        /// <summary>검증기 시험용 정의: 식당(Lv1에 탁자 하나, 자리 넷)과 식탁(2~4명).</summary>
        static GameData ValidatorData(string occasionsJson = OccasionsJson, string balance = null)
        {
            var table = Table;
            table.Seats.Add(new SeatDef { Offset = new[] { 0, -1 }, Facing = "S" });
            table.Seats.Add(new SeatDef { Offset = new[] { 0, 1 }, Facing = "N" });
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(balance ?? BalanceJson()),
                Occasions = JsonData.Parse<List<OccasionDef>>(occasionsJson),
                Furniture = new List<FurnitureDef> { table },
            };
            data.Facilities["lord_test"] = new List<FacilityDef>
            {
                new FacilityDef { Id = "canteen", Levels = { new FacilityLevelDef { Furniture = { new FacilityFurnitureDef { Type = "table", Pos = new[] { 3, 3 } } } } } },
            };
            return data;
        }

        static List<string> Errors(GameData data, string source)
        {
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return errors.Where(e => e.Source == source).Select(e => e.Message).ToList();
        }

        [Test]
        public void OccasionValidator_GoodData_NoErrors()
        {
            CollectionAssert.IsEmpty(Errors(ValidatorData(), "occasions.json"), "시험 정의 자체는 맞다");
            Assert.IsFalse(Errors(ValidatorData(), "balance.json").Any(m => m.StartsWith("lord:")));
        }

        [Test]
        public void OccasionValidator_MaxAboveSeats_Error()
        {
            var errors = Errors(ValidatorData(OccasionsJson.Replace("[2, 4]", "[2, 5]")), "occasions.json");
            Assert.IsTrue(errors.Any(m => m.Contains("최대 인원 5이 막는 가구의 자리 수 4보다 많습니다")), string.Join("\n", errors));
        }

        [Test]
        public void OccasionValidator_NegativeOutsideMinutes_Error()
        {
            var errors = Errors(ValidatorData(OccasionsJson.Replace("\"perDay\": 1", "\"perDay\": 1, \"returnMarginMinutes\": -1")), "occasions.json");
            Assert.IsTrue(errors.Any(m => m.Contains("noNewOutsideMinutes·returnMarginMinutes는 0 이상")), string.Join("\n", errors));
            var none = Errors(ValidatorData(OccasionsJson.Replace("\"perDay\": 1", "\"perDay\": 1, \"noNewOutsideMinutes\": 0, \"returnMarginMinutes\": 0")), "occasions.json");
            Assert.IsFalse(none.Any(m => m.Contains("returnMarginMinutes")), "경계: 0은 받는다");
        }

        [Test]
        public void OccasionValidator_UnknownPlace_Error()
        {
            var errors = Errors(ValidatorData(OccasionsJson.Replace("\"canteen\"", "\"nowhere\"")), "occasions.json");
            Assert.IsTrue(errors.Any(m => m.Contains("gather.place 'nowhere'가 시설 ID가 아닙니다")), string.Join("\n", errors));
        }

        [Test]
        public void LordBalanceValidator_StartAboveMax_Error()
        {
            var errors = Errors(ValidatorData(balance: BalanceJson(start: 7, max: 6)), "balance.json");
            Assert.IsTrue(errors.Any(m => m.StartsWith("lord:")), string.Join("\n", errors));
        }

        // ---------- 수락·구매·접기 ----------

        [Test]
        public void Dinner_Accepted_SpendsAttentionAndFood()
        {
            var w = LordWorld(Data());
            var cmd = Dinner(2, 1);
            Assert.IsTrue(Send(w, cmd).Accepted);
            Assert.AreEqual(1, w.Lord.Attention, "짬 2 − 1");
            Assert.AreEqual(6, w.Economy.Stockpile.Food, "식량 10 − 2 × 2");
            Assert.AreEqual(100, w.Economy.Treasury.Balance, "창고로 충분하면 사지 않는다");

            var record = w.Occasions.All.Single();
            Assert.AreEqual(cmd.Occasion, record.Id);
            Assert.AreEqual(OccasionStatus.Booked, record.Status);
            CollectionAssert.AreEqual(Guests(1, 2), record.Participants, "참석자는 CharacterId 순");
            Assert.AreEqual("canteen", record.Place);
            Assert.AreEqual(1, record.Day);
            Assert.AreEqual(1, record.AttentionPaid);
            Assert.AreEqual(4, record.FoodPaid);

            var fact = w.Log.Get(record.CommandFact);
            Assert.AreEqual(cmd.Fact, fact.Id, "명령 사실은 하나");
            Assert.AreEqual(LogType.Command, fact.Type);
            Assert.AreEqual("HoldOccasion", fact.SubType);
            Assert.AreEqual("log.command.HoldOccasion.dinner", fact.TextKey);
            string names = w.Characters.Get(new CharacterId(1)).Name + "·" + w.Characters.Get(new CharacterId(2)).Name;
            CollectionAssert.AreEqual(new[] { names, "1", "4", "0", "0" }, fact.TextArgs, "참석자·짬·식량·술·은화");
            CollectionAssert.AreEqual(Guests(1, 2), fact.Actors);
            Assert.AreEqual(1, Facts(w).Count(e => e.Type == LogType.Command && e.SubType == "HoldOccasion"));
        }

        [Test]
        public void Dinner_StockpileShort_BuysFromMarket()
        {
            var w = LordWorld(Data(), food: 1);
            var seller = w.Characters.Get(new CharacterId(4));
            w.Economy.Market.Deposit(w, seller.Id, ItemIds.Food, 5);
            int wallet = seller.Wallet.Balance;

            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            Assert.AreEqual(0, w.Economy.Stockpile.Food, "창고 1 + 산 3 − 4");
            Assert.AreEqual(2, w.Economy.Market.Stock(ItemIds.Food), "모자란 3만 산다");
            Assert.AreEqual(100 - 9, w.Economy.Treasury.Balance, "식량 값 3 × 3");
            Assert.AreEqual(wallet + 9, seller.Wallet.Balance, "맡긴 사람이 번다 (세금 0)");

            var record = w.Occasions.All.Single();
            Assert.AreEqual(4, record.FoodPaid);
            Assert.AreEqual(9, record.SilverPaid);
            var command = w.Log.Get(record.CommandFact);
            Assert.AreEqual("9", command.TextArgs[4], "명령 문장에 산 값이 든다");
            var bought = Facts(w).Single(e => e.SubType == StockpileOrders.BoughtKind);
            Assert.AreEqual(record.CommandFact, bought.Causes.Single().Entry, "산 사실의 원인은 명령 사실");
            Assert.AreEqual(CauseKind.Command, bought.Causes.Single().Kind);
            CollectionAssert.AreEqual(new[] { "3", "식량", "9" }, bought.TextArgs);
        }

        [Test]
        public void WaveAlert_BookedDinner_FoldsAndRefunds()
        {
            var w = LordWorld(Data());
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            var record = w.Occasions.All.Single();

            w.Run.TransitionTo(w, RunPhase.WaveAlert);
            Assert.AreEqual(OccasionStatus.Cancelled, record.Status);
            Assert.AreEqual(2, w.Lord.Attention, "짬을 돌려받는다");
            Assert.AreEqual(10, w.Economy.Stockpile.Food, "식량을 돌려받는다");

            var cancel = Facts(w).Single(e => e.SubType == Occasions.CancelledKind);
            var alert = Facts(w).Last(e => e.Type == LogType.Phase);
            Assert.AreEqual(nameof(RunPhase.WaveAlert), alert.SubType);
            Assert.AreEqual(2, cancel.Importance, "lord.cancelledImportance");
            Assert.AreEqual("log.occasion.Cancelled", cancel.TextKey);
            CollectionAssert.AreEqual(new[] { "식탁" }, cancel.TextArgs);
            CollectionAssert.AreEqual(Guests(1, 2), cancel.Actors);
            CollectionAssert.AreEquivalent(new[] { record.CommandFact, alert.Id }, cancel.Causes.Select(c => c.Entry), "원인 = 명령 사실 + 경보 전환");
            Assert.AreEqual(CauseKind.Command, cancel.Causes.Single(c => c.Entry == record.CommandFact).Kind);
            Assert.AreEqual(CauseKind.Trigger, cancel.Causes.Single(c => c.Entry == alert.Id).Kind);
            Assert.Less(alert.Id.Value, cancel.Id.Value, "경보 전환 사실 뒤에 접힌다");
            Assert.AreEqual("err.wrong_phase", Occasions.Check(w, Dinner(1, 2)), "경보 중에는 자리를 열 수 없다");
        }

        // ---------- 저장·해시 (24.14) ----------

        [Test]
        public void Occasion_SameSeedSameInputs_SameHash()
        {
            string Run(ulong seed)
            {
                var w = LordWorld(Data(), seed: seed, food: 4);
                w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Food, 6);
                Send(w, Dinner(3, 1));
                TickUntil(w, At(1, 20));
                Send(w, Dinner(2, 4));
                TickUntil(w, At(2, 7));
                w.Run.TransitionTo(w, RunPhase.WaveAlert);
                return StateHasher.Dump(w);
            }

            string a = Run(7UL), b = Run(7UL);
            Assert.AreEqual(a, b, "같은 시드·같은 입력 → 같은 덤프");
            StringAssert.Contains("lord attention ", a);
            StringAssert.Contains("occasion 1 dinner - guests 1,3 ", a);
            StringAssert.Contains("occasion 2 dinner - guests 2,4 ", a);
            StringAssert.Contains(" Cancelled ", a, "접힌 자리도 남는다");
            StringAssert.Contains("reserved-seats\n", a);
            StringAssert.Contains("promises kept 0 broken 0\n", a);
        }

        // 저장은 NewRun으로 만든 런만 받으므로 실제 데이터를 쓴다.
        static GameData _real;

        static GameData Real()
        {
            if (_real != null) return _real;
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            return _real = result.Data;
        }

        static World RoundTrip(World w)
        {
            var json = SaveSerializer.ToJson(SaveBuilder.Build(w, Real()));
            return SaveBuilder.Load(Real(), SaveSerializer.FromJson(json));
        }

        static CharacterId[] Available(World w, int n, IEnumerable<CharacterId> except = null)
        {
            var def = w.Occasions.Def("dinner");
            var skip = new HashSet<CharacterId>(except ?? Enumerable.Empty<CharacterId>());
            return w.Characters.All.Where(c => !skip.Contains(c.Id) && Occasions.CanAttend(w, def, c))
                .OrderBy(c => c.Id.Value).Take(n).Select(c => c.Id).ToArray();
        }

        [Test]
        public void Occasion_SaveLoad_SameHash()
        {
            var data = Real();
            var a = NewRun.Create(data, 18UL, "first_winter", RunPhase.Life); // 상태를 직접 바꾸지 않는다: 불러오기는 입력만 다시 돌린다

            // 선택 인자 없이: 받는다.
            var first = Available(a, 2);
            var bare = new HoldOccasionCommand("dinner", first.Reverse().ToArray());
            Assert.IsNull(Occasions.Check(a, bare), "전제: 시작 런의 식당에서 식탁을 받는다");
            Assert.IsTrue(Send(a, bare).Accepted);
            // 선택 인자를 모두(갈래 빼고): 다음 날 자리로 받는다. 시설·인용·약속·다른 주민은 기록만 한다.
            TickUntil(a, At(1, 19));
            var second = Available(a, 2, first);
            var full = new HoldOccasionCommand("dinner", second, "canteen", null, bare.Fact, "raise", first[0]);
            Assert.IsNull(Occasions.Check(a, full));
            Assert.IsTrue(Send(a, full).Accepted);
            // 일곱 인자 모두: 없는 갈래라 거절되지만 입력 기록에는 남는다(식탁의 갈래는 drink뿐이다, 단계 2a).
            var all = new HoldOccasionCommand("dinner", second, "canteen", "wine", bare.Fact, "raise", first[0]);
            Assert.AreEqual("err.unknown_option", Send(a, all).ErrorKey);

            var saved = a.Inputs.Items.Where(i => i.Kind == nameof(HoldOccasionCommand)).ToList();
            Assert.AreEqual(3, saved.Count);
            Assert.AreEqual("", saved[0].Args[saved[0].Args.Count - 1], "없는 인자는 빈 칸");
            var record = a.Occasions.All.Last();
            Assert.AreEqual("canteen", record.Facility);
            Assert.AreEqual(bare.Fact, record.Cite);
            Assert.AreEqual("raise", record.Promise);
            Assert.AreEqual(first[0], record.Subject);

            var b = RoundTrip(a);
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b), "불러온 직후 같은 상태");
            Assert.AreEqual(a.Lord.Attention, b.Lord.Attention);
            Assert.AreEqual(a.Occasions.All.Count, b.Occasions.All.Count);

            TickUntil(a, At(2, 8)); // 06:00 짬 차기를 지난다
            TickUntil(b, At(2, 8));
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b), "저장 → 불러오기 후 이어 실행이 같은 해시");
        }

        [Test]
        public void Dinner_SaveLoadWhileGatheringAndHeld_SameHash()
        {
            // 단계 1b (24.14): 식탁이 모이는 중·차려진 틱에서 저장하고 불러온다. 막힌 자리 줄이 채워진 상태다.
            // 실제 데이터 의존: SaveBuilder는 NewRun으로 만든 런만 저장하므로 LordDinnerTests의 인라인 세계(DinnerWorld)를 쓸 수 없다.
            // 전제 단언(18시 Gathering, 120틱 안 Held, 21시 Done)은 occasions.json dinner의 gather.hour 18·durationMinutes 70과
            // first_winter 시드 18의 시작 주민 배치에 기댄다. 그 값이 바뀌어 전제가 깨지면 시각·한도를 맞춘다(규칙 자체의 실패가 아니다).
            var data = Real();
            var a = NewRun.Create(data, 18UL, "first_winter", RunPhase.Life);
            Assert.IsTrue(Send(a, new HoldOccasionCommand("dinner", Available(a, 3))).Accepted);
            var record = a.Occasions.All.Last();
            TickUntil(a, At(1, 18) + 1);
            Assert.AreEqual(OccasionStatus.Gathering, record.Status, "전제: 18시에 모이기 시작");
            StringAssert.Contains("reserved-seats\nseat ", StateHasher.Dump(a), "막힌 자리 줄이 해시에 든다");
            var gathering = RoundTrip(a);
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(gathering), "모이는 중에 불러온 직후 같은 상태");

            for (int i = 0; i < 120 && record.Status == OccasionStatus.Gathering; i++) a.Tick();
            Assert.AreEqual(OccasionStatus.Held, record.Status, "전제: 손님이 모두 와서 차려졌다");
            var held = RoundTrip(a);
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(held), "차려진 동안 불러온 직후 같은 상태");

            long end = At(1, 21);
            TickUntil(a, end);
            TickUntil(gathering, end);
            TickUntil(held, end);
            Assert.AreEqual(OccasionStatus.Done, record.Status);
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(gathering), "모이는 중 저장 → 이어 실행이 같은 해시");
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(held), "차려진 동안 저장 → 이어 실행이 같은 해시");
        }
    }
}
