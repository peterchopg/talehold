using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;
using Talehold.Sim.Run;
using Talehold.Sim.Social;

namespace Talehold.Tests
{
    /// <summary>
    /// 성주의 하루 띠와 식탁 손님 고르기 (07 7.17, 24장 단계 1b의 화면). Sim 읽기 질의(Quote·AtDailyLimit·CheckOpen)와
    /// 화면 모델(View/Lord). 세계는 인라인 정의로 만든다(LordOccasionTests·LordDinnerTests와 같은 방식):
    /// 식당 한 곳(지어진 시설, 네 자리 탁자 하나), 주민 넷(가론·미라·브론·토르), 금고 100, 창고 식량.
    /// </summary>
    public class LordViewTests
    {
        // ---------- 인라인 정의 ----------

        const string BalanceJson = @"{ ""lord"": { ""attentionMax"": 6, ""attentionStart"": 2, ""attentionPerDay"": 2, ""attentionHour"": 6,
            ""attentionAfterWave"": 1, ""refilledImportance"": 1, ""cancelledImportance"": 2, ""heldImportance"": 3, ""hostileLabels"": [""hostile"", ""nemesis""] },
            ""hud"": { ""lord"": { ""pickerColumns"": 8, ""occasion"": ""dinner"", ""doneClearHour"": 6 } } }";

        /// <summary>식탁: 2~4명, 짬 1, 한 사람 하루 한 번, 18시 식당 탁자 하나, 하루 한 자리, 한 사람에 식량 2.</summary>
        const string OccasionsJson = @"[
            { ""id"": ""dinner"", ""labelKey"": ""occasion.dinner"", ""participants"": [2, 4], ""attention"": 1, ""dailyPerPerson"": 1,
              ""unavailableCategories"": [""breakdown""],
              ""gather"": { ""when"": ""hour"", ""hour"": 18, ""place"": ""canteen"", ""furniture"": ""table"", ""furnitureCount"": 1, ""perDay"": 1 },
              ""cost"": { ""foodPerGuest"": 2 } }
        ]";

        /// <summary>식량 값 3. 목표 재고 일수 0이라 부족 할증·남음 할인이 없다. 세금 0.</summary>
        const string EconomyJson = "{ \"prices\": { \"food\": 3 }, \"targetFoodStockDays\": 0 }";

        static readonly string[] Names = { "가론", "미라", "브론", "토르" };

        static FurnitureDef Table4 => new FurnitureDef
        {
            Id = "table", Name = "식탁", Activities = { "Eating" },
            Seats =
            {
                new SeatDef { Offset = new[] { -1, 0 }, Facing = "E" }, new SeatDef { Offset = new[] { 1, 0 }, Facing = "W" },
                new SeatDef { Offset = new[] { 0, -1 }, Facing = "S" }, new SeatDef { Offset = new[] { 0, 1 }, Facing = "N" },
            },
        };

        /// <summary>화면 문구: strings/ko/lord_view.json·lord.json에서 시험에 닿는 것만 옮겼다.</summary>
        static Dictionary<string, string> StringsTable() => new Dictionary<string, string>
        {
            ["occasion.dinner"] = "식탁", ["item.food"] = "식량",
            ["log.command.HoldOccasion.dinner"] = "성주가 {0:을/를} 저녁 식탁에 불렀다.",
            ["log.occasion.Cancelled"] = "{0} 자리를 접었다.",
            ["hud.lord.attention"] = "짬",
            ["hud.lord.attention.tip"] = "짬 {0}/{1}\n매일 {2}시에 {3}씩 찬다.",
            ["hud.lord.none"] = "잡힌 자리 없음",
            ["hud.lord.when.today"] = "오늘 {0}시", ["hud.lord.when.tomorrow"] = "내일 {0}시", ["hud.lord.when.day"] = "{0}일 {1}시",
            ["hud.lord.status.Booked"] = "잡힘", ["hud.lord.status.Gathering"] = "모이는 중", ["hud.lord.status.Held"] = "식사 중",
            ["hud.lord.status.Done"] = "끝남", ["hud.lord.status.Pending"] = "보내는 중",
            ["hud.lord.entry"] = "{0} · {1}", ["hud.lord.entry.tip"] = "{0}\n{1} · {2}",
            ["hud.lord.table.tip"] = "주민 {0}~{1}명을 저녁 식탁에 부른다 (T)",
            ["hud.lord.table.not_now"] = "지금은 자리를 열 수 없다",
            ["hud.lord.table.booked.today"] = "오늘 식탁은 이미 잡혔다", ["hud.lord.table.booked.tomorrow"] = "내일 식탁은 이미 잡혔다",
            ["err.no_attention"] = "짬이 모자랍니다.", ["err.no_food"] = "식량이 모자랍니다.", ["err.occasion_size"] = "부를 수 있는 인원이 아닙니다.",
            ["lord.pick.guide"] = "{0}~{1}명을 고른다 · 지금 {2}명", ["lord.pick.full"] = "{0}명까지 부를 수 있다",
            ["lord.pick.dropped"] = "{0:은/는} 이제 올 수 없어 뺐다", ["lord.pick.rejected"] = "차리지 못했다: {0}",
            ["lord.pick.who"] = "누가 · {0}", ["lord.pick.who.none"] = "누가 · 아직 고르지 않았다",
            ["lord.pick.when"] = "언제 · {0}", ["lord.pick.cost"] = "드는 것 · {0}",
            ["lord.pick.cost.attention"] = "짬 {0}", ["lord.pick.cost.food"] = "식량 {0}",
            ["lord.pick.cost.food.buy"] = "식량 {0}(창고 {1} · 시장에서 {2}, 은화 {3})",
            ["lord.pick.pair.same"] = "{0} ↔ {1}: {2}", ["lord.pick.pair.diff"] = "{0} → {1}: {2} · {1} → {0}: {3}",
            ["lord.pick.pair.strangers"] = "{0} ↔ {1}: 아직 서로 모른다",
            ["lord.pick.expect.quarrel"] = "{0:와/과} {1} 사이에 다툼이 날 수 있다",
            ["lord.pick.expect.away"] = "그 시각 {0:이/가} 일터를 비운다",
            ["lord.pick.expect.open"] = "무슨 이야기가 오갈지는 그들이 정한다",
            ["occasion.why.asleep"] = "자고 있다", ["occasion.why.daily_limit"] = "오늘은 이미 불렸다",
            ["relation.label.none"] = "보통 사이", ["relation.label.friend"] = "친구", ["relation.label.hostile"] = "적대",
            ["relation.label.rival"] = "맞수",
            ["log.backstory.old_feud"] = "{0:와/과} {1:은/는} 옛 원한이 있다.",
        };

        static GameData Data()
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(BalanceJson),
                Occasions = JsonData.Parse<List<OccasionDef>>(OccasionsJson),
                Economy = JsonData.Parse<EconomyDef>(EconomyJson),
                Jobs = new List<JobDef>
                {
                    new JobDef { Id = "cook", Name = "요리사", Kind = "employed", Workplace = "canteen" },
                    new JobDef { Id = "farmer", Name = "농부", Kind = "employed", Workplace = "farm" },
                },
            };
            data.Languages["ko"] = new Talehold.Data.Text.Strings(StringsTable());
            return data;
        }

        const long Morning = 8 * SimClock.MinutesPerHour; // 1일 08:00

        static long At(int day, int hour) => (day - 1) * (long)SimClock.MinutesPerDay + hour * SimClock.MinutesPerHour;

        /// <summary>식당(지어진 시설, 탁자 하나)·금고 100·창고 식량·주민 넷(서로 관계, 라벨 없음). 손잡이를 붙인다.</summary>
        static World LordWorld(GameData data, long start = Morning, int food = 10)
        {
            const int width = 10, height = 7;
            var grid = new WalkableGrid(width, height, Enumerable.Repeat(true, width * height).ToArray());
            var map = new MapDef { Id = "lord_view_test", Size = new[] { width, height }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["canteen"] = new List<int[]> { new[] { 6, 3 } };
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" });
            var w = new World(1UL, start, RunPhase.Life, data.Balance.Log);
            w.AttachMap(map, new[] { Table4 }, new[] { new FacilityDef { Id = "canteen", Start = FacilityStarts.Built } });
            w.AttachEconomy(new EconomyState(data.Economy, data.Balance.Log));
            Silver.Mint(w.Economy.Treasury, 100);
            w.Economy.Stockpile.Food = food;
            for (int i = 0; i < Names.Length; i++)
                w.Characters.Add(new Character(w.Ids.NextCharacter(), "t" + i, Names[i], "human", "adult", data.Balance.Log) { Position = new Tile(i * 2, 6) });
            foreach (var a in w.Characters.All)
                foreach (var b in w.Characters.All)
                    if (a.Id != b.Id) w.Relations.Add(new Relation(a.Id, b.Id, 1f, data.Balance.Log, 0));
            new LordSystem(data).Register(w);
            return w;
        }

        static CharacterId Id(int i) => new CharacterId(i);

        static CharacterId[] Guests(params int[] ids) => ids.Select(Id).ToArray();

        static HoldOccasionCommand Dinner(params int[] ids) => new HoldOccasionCommand("dinner", Guests(ids));

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        static void TickUntil(World w, long tick)
        {
            while (w.Clock.Tick < tick) w.Tick();
        }

        // ---------- Sim 읽기 질의 (24.4) ----------

        [Test]
        public void Occasions_Quote_MatchesAcceptedCommand()
        {
            // 창고로 충분: 사지 않는다
            var w = LordWorld(Data());
            var def = w.Occasions.Def("dinner");
            var q = Occasions.Quote(w, def, 3);
            Assert.AreEqual(1, q.Attention);
            Assert.AreEqual(6, q.Food, "3명 × 2");
            Assert.AreEqual(6, q.FromStock);
            Assert.AreEqual(0, q.Buy);
            Assert.AreEqual(0L, q.Silver);
            Assert.AreEqual(1, q.Day, "18시 전이라 그날");
            Assert.AreEqual(18, q.Hour);
            Assert.IsTrue(Send(w, Dinner(3, 1, 2)).Accepted);
            var r = w.Occasions.All.Single();
            Assert.AreEqual(q.Attention, r.AttentionPaid);
            Assert.AreEqual(q.Food, r.FoodPaid);
            Assert.AreEqual((int)q.Silver, r.SilverPaid);
            Assert.AreEqual(q.Day, r.Day);

            // 창고가 모자람: 맡긴 이가 주민이고 세금 0이면 금고에서 빠지는 값 = 미리본 은화
            var short_ = LordWorld(Data(), food: 1);
            short_.Economy.Market.Deposit(short_, Id(4), ItemIds.Food, 5);
            var q2 = Occasions.Quote(short_, def, 2);
            Assert.AreEqual(4, q2.Food);
            Assert.AreEqual(1, q2.FromStock);
            Assert.AreEqual(3, q2.Buy);
            Assert.AreEqual(9L, q2.Silver, "값 3 × 3");
            Assert.AreEqual(100, short_.Economy.Treasury.Balance, "미리보기는 상태를 바꾸지 않는다");
            Assert.AreEqual(1, short_.Economy.Stockpile.Food);
            Assert.IsTrue(Send(short_, Dinner(1, 2)).Accepted);
            var r2 = short_.Occasions.All.Single();
            Assert.AreEqual(q2.Food, r2.FoodPaid);
            Assert.AreEqual((int)q2.Silver, r2.SilverPaid);
            Assert.AreEqual(100 - q2.Silver, short_.Economy.Treasury.Balance);

            // 18시가 지나면 다음 날
            var evening = LordWorld(Data(), start: At(1, 19));
            Assert.AreEqual(2, Occasions.Quote(evening, def, 2).Day);
        }

        [Test]
        public void Occasions_DailyLimitQuery_MatchesCheck()
        {
            var w = LordWorld(Data());
            var def = w.Occasions.Def("dinner");
            Assert.IsFalse(Occasions.AtDailyLimit(w, def, Id(1), 1));
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            Assert.IsTrue(Occasions.AtDailyLimit(w, def, Id(1), 1));
            Assert.IsTrue(Occasions.AtDailyLimit(w, def, Id(2), 1));
            Assert.IsFalse(Occasions.AtDailyLimit(w, def, Id(3), 1));
            Assert.AreEqual("err.occasion_daily_limit", Occasions.Check(w, Dinner(2, 3)), "질의가 참인 사람이 들면 판정 6번");
            Assert.AreEqual("err.occasion_place", Occasions.Check(w, Dinner(3, 4)), "질의가 거짓인 사람만이면 6번을 지난다");

            TickUntil(w, At(1, 19));
            int day = Occasions.GatherDay(w, def);
            Assert.AreEqual(2, day);
            Assert.IsFalse(Occasions.AtDailyLimit(w, def, Id(2), day), "다음 날은 다른 날로 센다");
            Assert.IsNull(Occasions.Check(w, Dinner(2, 3)));

            var folded = LordWorld(Data());
            Assert.IsTrue(Send(folded, Dinner(1, 2)).Accepted);
            folded.Run.TransitionTo(folded, RunPhase.WaveAlert);
            Assert.IsFalse(Occasions.AtDailyLimit(folded, def, Id(1), 1), "접힌 자리는 세지 않는다");
        }

        [Test]
        public void Occasions_CheckOpen_PersonlessStepsInCheckOrder()
        {
            var w = LordWorld(Data());
            Assert.IsNull(Occasions.CheckOpen(w, "dinner"));
            Assert.AreEqual("err.unknown_occasion", Occasions.CheckOpen(w, "feast"));
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            Assert.AreEqual("err.occasion_place", Occasions.CheckOpen(w, "dinner"), "그날 식탁이 잡혔다");
            Assert.AreEqual(Occasions.Check(w, Dinner(3, 4)), Occasions.CheckOpen(w, "dinner"), "사람과 상관없는 거절은 판정과 같다");

            var poor = LordWorld(Data(), food: 3);
            Assert.AreEqual("err.no_food", Occasions.CheckOpen(poor, "dinner"), "최소 인원 2 × 2 = 4 > 창고 3 + 시장 0");
            Assert.AreEqual(Occasions.Check(poor, Dinner(1, 2)), Occasions.CheckOpen(poor, "dinner"));

            var tired = LordWorld(Data());
            Assert.IsTrue(Send(tired, Dinner(1, 2)).Accepted);
            TickUntil(tired, At(1, 19));
            Assert.IsTrue(Send(tired, Dinner(3, 4)).Accepted, "다음 날 자리");
            Assert.AreEqual(0, tired.Lord.Attention);
            Assert.AreEqual("err.occasion_place", Occasions.CheckOpen(tired, "dinner"), "장소(7)가 짬(13)보다 먼저");

            var alert = LordWorld(Data());
            alert.Run.TransitionTo(alert, RunPhase.WaveAlert);
            Assert.AreEqual("err.wrong_phase", Occasions.CheckOpen(alert, "dinner"));
            Assert.AreEqual(2, alert.Lord.Attention, "질의는 상태를 바꾸지 않는다");
        }

        [Test]
        public void HudLordValidator_UnknownOccasion_Error()
        {
            List<string> Errors(GameData data)
            {
                var errors = new List<DataError>();
                Validator.Validate(data, errors);
                return errors.Where(e => e.Source == "balance.json" && e.Message.StartsWith("hud.lord")).Select(e => e.Message).ToList();
            }

            CollectionAssert.IsEmpty(Errors(Data()), "시험 정의 자체는 맞다");
            var bad = Data();
            bad.Balance.Hud.Lord.Occasion = "feast";
            bad.Balance.Hud.Lord.PickerColumns = 0;
            bad.Balance.Hud.Lord.DoneClearHour = 24;
            var errors2 = Errors(bad);
            Assert.IsTrue(errors2.Any(m => m.Contains("자리 종류 'feast'가 없습니다")), string.Join("\n", errors2));
            Assert.IsTrue(errors2.Any(m => m.Contains("pickerColumns")), string.Join("\n", errors2));
            Assert.IsTrue(errors2.Any(m => m.Contains("doneClearHour")), string.Join("\n", errors2));
        }
    }
}
