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
using Talehold.View.Lord;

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
            ["err.no_silver"] = "은화가 모자랍니다.", ["err.occasion_unavailable"] = "지금 올 수 없는 사람이 있습니다.",
            ["err.occasion_place"] = "그날 그 자리는 쓸 수 없습니다.",
            ["lord.pick.guide"] = "{0}~{1}명을 고른다 · 지금 {2}명", ["lord.pick.full"] = "{0}명까지 부를 수 있다",
            ["lord.pick.dropped"] = "{0:은/는} 이제 올 수 없어 뺐다", ["lord.pick.rejected"] = "차리지 못했다: {0}",
            ["lord.pick.who.none"] = "위 초상을 눌러 고른다", ["lord.pick.unknown"] = "-",
            ["lord.pick.cost.sep"] = " · ", ["lord.pick.err.occasion_size"] = "{0}명 이상 골라야 한다",
            ["lord.pick.cost.attention"] = "짬 {0}", ["lord.pick.cost.food"] = "식량 {0}",
            ["lord.pick.cost.food.buy"] = "식량 {0} (창고 {1} + 시장 {2}, 은화 {3})", ["hud.lord.table.next"] = "{0} 식탁을 잡는다",
            ["lord.pick.pair.same"] = "{0} ↔ {1}: {2}", ["lord.pick.pair.diff"] = "{0} → {1}: {2}, {1} → {0}: {3}",
            ["lord.pick.pair.strangers"] = "{0} ↔ {1}: 아직 서로 모른다",
            ["lord.pick.expect.quarrel"] = "{0:와/과} {1} 사이에 다툼이 날 수 있다",
            ["lord.pick.expect.away"] = "그 시각 {0:이/가} 일터를 비운다",
            ["lord.pick.expect.open"] = "무슨 이야기가 오갈지는 그들이 정한다",
            ["occasion.why.asleep"] = "자고 있다", ["occasion.why.daily_limit"] = "오늘은 이미 불렸다",
            ["relation.label.none"] = "보통 사이", ["relation.label.friend"] = "친구", ["relation.label.hostile"] = "적대",
            ["relation.label.rival"] = "맞수",
            ["log.backstory.old_feud"] = "{0:와/과} {1:은/는} 옛 원한이 있다.",
        };

        static GameData Data(int attentionStart = 2)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(BalanceJson.Replace("\"attentionStart\": 2", "\"attentionStart\": " + attentionStart)),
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

        /// <summary>앙숙 라벨(24.11 lord.hostileLabels)은 관계 라벨 정의에 있어야 한다. 고르기판의 앙숙 줄과 다툼 예상이 이 필드를 읽는다.</summary>
        [Test]
        public void Validator_HostileLabelUnknown_Error()
        {
            List<string> Errors(GameData data)
            {
                var errors = new List<DataError>();
                Validator.Validate(data, errors);
                return errors.Where(e => e.Source == "balance.json" && e.Message.StartsWith("lord.hostileLabels")).Select(e => e.Message).ToList();
            }

            GameData WithLabels()
            {
                var data = Data();
                data.Balance.Relations = new RelationsBalance
                {
                    Labels = new List<RelationLabelDef> { new RelationLabelDef { Id = "friend" }, new RelationLabelDef { Id = "hostile" }, new RelationLabelDef { Id = "nemesis" } },
                };
                return data;
            }

            CollectionAssert.IsEmpty(Errors(WithLabels()), "라벨이 모두 정의에 있으면 오류가 없다");
            var bad = WithLabels();
            bad.Balance.Lord.HostileLabels = new List<string> { "hostile", "frenemy" };
            var errors2 = Errors(bad);
            Assert.AreEqual(1, errors2.Count, string.Join("\n", errors2));
            StringAssert.Contains("'frenemy'", errors2[0]);
        }

        // ---------- 자리 행동의 상황 문장 (12.10 상황 표 4) ----------

        [Test]
        public void WhySentence_OccasionScene_SituationByKind()
        {
            var s = new Talehold.Data.Text.Strings(new Dictionary<string, string>
            {
                ["why.situation.occasion.dinner"] = "성주의 식탁에 불려 함께 저녁을 먹는다.",
                ["why.situation.occasion.dinner.go"] = "성주의 식탁에 불려 식당으로 간다.",
                ["why.situation.scene.bare"] = "{1}.",
                ["why.act.S18_SceneDine.do"] = "식탁에서 먹는다",
            });
            var n = new Talehold.View.Info.WhyNumbers();
            Talehold.View.Info.WhyContext Ctx(string kind, bool moving) => new Talehold.View.Info.WhyContext
            {
                ActionId = "S18_SceneDine", Scene = true, OccasionKind = kind, Moving = moving, PlaceName = "식당",
            };

            var at = Talehold.View.Info.WhySentence.Build(Ctx("dinner", false), s, n);
            Assert.AreEqual(Talehold.View.Info.WhyKind.Situation, at.Kind);
            Assert.AreEqual("성주의 식탁에 불려 함께 저녁을 먹는다.", at.Text);
            Assert.AreEqual("occasion.dinner", at.Situation);
            var going = Talehold.View.Info.WhySentence.Build(Ctx("dinner", true), s, n);
            Assert.AreEqual("성주의 식탁에 불려 식당으로 간다.", going.Text);
            Assert.AreEqual("occasion.dinner.go", going.Situation);
            var other = Talehold.View.Info.WhySentence.Build(Ctx("feast", false), s, n);
            Assert.AreEqual("scene.bare", other.Situation, "키가 없는 종류는 장면 줄로 간다");
            Assert.AreEqual("scene.bare", Talehold.View.Info.WhySentence.Build(Ctx(null, false), s, n).Situation, "자리 행동이 아니면 장면 줄");
        }

        [Test]
        public void ResidentInfo_EventMoodFactor_NameFromStringKey()
        {
            // 식탁이 붙이는 기분 요인 "event.occasion.dinner"는 데이터 정의가 없다. 정보창이 ID를 그대로 보이던 것을 캡처에서 봤다.
            var data = Data();
            data.MoodFactors.Add(new MoodFactorDef { Id = "warm_meal", Name = "따뜻한 끼니" });
            var table = StringsTable();
            table["mood.event.occasion.dinner"] = "성주의 식탁에 불렸다";
            data.Languages["ko"] = new Talehold.Data.Text.Strings(table);

            Assert.AreEqual("성주의 식탁에 불렸다", Talehold.View.Info.ResidentInfo.MoodFactorName(data, "event.occasion.dinner"), "정의가 없으면 붙일 때 쓴 문자열 키");
            Assert.AreEqual("따뜻한 끼니", Talehold.View.Info.ResidentInfo.MoodFactorName(data, "warm_meal"), "정의가 있으면 정의의 이름");
            Assert.AreEqual("event.unknown", Talehold.View.Info.ResidentInfo.MoodFactorName(data, "event.unknown"), "둘 다 없으면 ID");
        }

        // ---------- 띠 (07 7.17) ----------

        static LordStripModel Strip(World w, GameData data, HoldOccasionCommand pending = null)
        {
            var m = new LordStripModel();
            m.Update(w, data, pending);
            return m;
        }

        [Test]
        public void LordStripModel_AttentionDots_MatchAttention()
        {
            var data = Data();
            var w = LordWorld(data);
            var m = Strip(w, data);
            Assert.IsTrue(m.Visible);
            Assert.AreEqual(2, m.Attention);
            Assert.AreEqual(6, m.AttentionMax, "점 수 = lord.attentionMax");
            Assert.AreEqual("짬", m.AttentionLabel);
            Assert.AreEqual("짬 2/6\n매일 6시에 2씩 찬다.", m.AttentionTip);
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            Assert.IsTrue(m.Update(w, data), "짬이 바뀌면 다시 만든다");
            Assert.AreEqual(1, m.Attention);
        }

        [Test]
        public void LordStripModel_NoAttention_TableDisabledWithReason()
        {
            var data = Data(attentionStart: 0);
            var m = Strip(LordWorld(data), data);
            Assert.IsFalse(m.TableEnabled);
            Assert.AreEqual("err.no_attention", m.TableReasonKey);
            Assert.AreEqual("짬이 모자랍니다.", m.TableReason, "까닭은 단추 아래 한 줄로 보인다");
            Assert.AreEqual("주민 2~4명을 저녁 식탁에 부른다 (T)", m.TableTip);

            var ok = Strip(LordWorld(Data()), Data());
            Assert.IsTrue(ok.TableEnabled);
            Assert.IsNull(ok.TableReason);
            Assert.AreEqual("오늘 18시 식탁을 잡는다", ok.TableNext, "열 수 있으면 단추 아래에 잡을 날·시각");
            Assert.IsNull(m.TableNext);
        }

        [Test]
        public void LordStripModel_NotLife_TableDisabledWrongPhase()
        {
            var data = Data();
            var w = LordWorld(data);
            w.Run.TransitionTo(w, RunPhase.WaveAlert);
            var m = Strip(w, data);
            Assert.IsTrue(m.Visible, "경보 단계에는 띠를 보인다");
            Assert.IsFalse(m.TableEnabled);
            Assert.AreEqual("지금은 자리를 열 수 없다", m.TableReason);
            w.Run.TransitionTo(w, RunPhase.Muster);
            w.Run.TransitionTo(w, RunPhase.Battle);
            Assert.IsTrue(m.Update(w, data));
            Assert.IsFalse(m.Visible, "전투 단계에는 띠를 숨긴다");
        }

        [Test]
        public void LordStripModel_BookedDinner_ShowsGuestsAndHour()
        {
            var data = Data();
            var w = LordWorld(data);
            var m = Strip(w, data);
            Assert.IsEmpty(m.Entries);
            Assert.AreEqual("잡힌 자리 없음", m.EmptyText);

            // 보낸 명령이 아직 처리되지 않았다
            var cmd = Dinner(2, 1);
            w.Enqueue(cmd);
            Assert.IsTrue(m.Update(w, data, cmd));
            var pending = m.Entries.Single();
            Assert.IsTrue(pending.Pending);
            CollectionAssert.AreEqual(Guests(1, 2), pending.Guests);
            Assert.AreEqual("오늘 18시 · 보내는 중", pending.Text);
            Assert.IsFalse(m.TableEnabled, "결과를 기다리는 동안 [식탁]을 다시 누르지 않는다");

            w.Tick();
            Assert.IsTrue(w.Commands.History.Last().Result.Accepted);
            Assert.IsTrue(m.Update(w, data));
            var e = m.Entries.Single();
            Assert.IsFalse(e.Pending);
            CollectionAssert.AreEqual(Guests(1, 2), e.Guests, "명단 CharacterId 순");
            Assert.AreEqual(Id(1), e.Focus, "누르면 첫 손님을 고른다");
            Assert.AreEqual("canteen", e.Place);
            Assert.AreEqual(OccasionStatus.Booked, e.Status);
            Assert.AreEqual("오늘 18시 · 잡힘", e.Text);
            Assert.AreEqual("가론·미라\n오늘 18시 · 잡힘", e.Tip);
            Assert.AreEqual("오늘 식탁은 이미 잡혔다", m.TableReason);

            TickUntil(w, At(1, 19));
            Assert.IsTrue(Send(w, Dinner(3, 4)).Accepted, "18시 뒤에 연 자리는 다음 날");
            m.Update(w, data);
            Assert.AreEqual(2, m.Entries.Count);
            Assert.AreEqual("내일 18시 · 잡힘", m.Entries[1].Text);
            Assert.AreEqual("내일 식탁은 이미 잡혔다", m.TableReason);
        }

        [Test]
        public void LordStripModel_DoneDinner_ClearsNextMorning()
        {
            var data = Data();
            var w = LordWorld(data);
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            var r = w.Occasions.All.Single();
            r.Status = OccasionStatus.Done; // 진행을 거치지 않고 끝난 상태만 만든다(띠는 상태만 읽는다)
            var m = Strip(w, data);
            Assert.AreEqual("오늘 18시 · 끝남", m.Entries.Single().Text);
            TickUntil(w, At(2, 5));
            m.Update(w, data);
            Assert.AreEqual(1, m.Entries.Count, "그날 밤과 다음 날 새벽에도 남는다");
            StringAssert.Contains("끝남", m.Entries[0].Text);
            TickUntil(w, At(2, 6));
            Assert.IsTrue(m.Update(w, data));
            Assert.IsEmpty(m.Entries, "다음 날 hud.lord.doneClearHour시에 비운다");

            var folded = LordWorld(data);
            Assert.IsTrue(Send(folded, Dinner(1, 2)).Accepted);
            folded.Run.TransitionTo(folded, RunPhase.WaveAlert);
            Assert.IsEmpty(Strip(folded, data).Entries, "접힌 자리는 띠에서 뺀다");
        }

        [Test]
        public void LordStripModel_SameState_SameSignature()
        {
            var data = Data();
            var w = LordWorld(data);
            var m = Strip(w, data);
            int sig = m.Signature;
            Assert.IsFalse(m.Update(w, data), "같은 상태면 다시 만들지 않는다");
            Assert.AreEqual(sig, m.Signature);
            Assert.AreEqual(sig, LordStripModel.ComputeSignature(w, data, null));
            Assert.AreEqual(sig, Strip(LordWorld(data), data).Signature, "같은 상태의 다른 세계도 같은 서명");
            w.Tick();
            Assert.IsFalse(m.Update(w, data), "띠에 닿지 않는 변화(1분)는 서명을 바꾸지 않는다");
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            Assert.AreNotEqual(sig, LordStripModel.ComputeSignature(w, data, null));
        }

        // ---------- 손님 고르기판 (07 7.17) ----------

        static DinnerPickerModel Picker(World w, GameData data, params int[] picks)
        {
            var m = new DinnerPickerModel();
            m.Open(w, data);
            foreach (var i in picks) m.Toggle(w, data, Id(i));
            return m;
        }

        static void Label(World w, int from, int to, string label) => w.Relations.Get(Id(from), Id(to)).Label = label;

        [Test]
        public void DinnerPickerModel_ShowsRelationLabelsAsFacts()
        {
            var data = Data();
            var w = LordWorld(data);
            Label(w, 1, 2, "friend");
            Label(w, 2, 1, "friend");
            var m = Picker(w, data, 1, 2, 3);
            Assert.AreEqual(3, m.Pairs.Count, "고른 쌍마다 한 줄");
            Assert.AreEqual("가론 ↔ 미라: 친구", m.Pairs[0].Text);
            Assert.AreEqual("가론 ↔ 브론: 아직 서로 모른다", m.Pairs[1].Text);
            Assert.AreEqual("미라 ↔ 브론: 아직 서로 모른다", m.Pairs[2].Text);
            Assert.AreEqual("가론·미라·브론", m.Who, "이름표(누가)는 패널이 따로 굵게 붙인다");
            Assert.AreEqual("오늘 18시", m.When);
            Assert.AreEqual("2~4명을 고른다 · 지금 3명", m.Guide);
            Assert.IsFalse(m.GuideBad);
        }

        [Test]
        public void DinnerPickerModel_DifferentLabelsPerDirection_ShowsBoth()
        {
            var data = Data();
            var w = LordWorld(data);
            Label(w, 1, 2, "friend");
            var m = Picker(w, data, 2, 1);
            Assert.AreEqual("가론 → 미라: 친구, 미라 → 가론: 보통 사이", m.Pairs.Single().Text);
            Label(w, 2, 1, "rival");
            Assert.IsTrue(m.Refresh(w, data), "라벨이 바뀌면 다시 만든다");
            Assert.AreEqual("가론 → 미라: 친구, 미라 → 가론: 맞수", m.Pairs.Single().Text);
        }

        [Test]
        public void DinnerPickerModel_HostilePair_AddsQuarrelExpectation()
        {
            var data = Data();
            var w = LordWorld(data);
            var calm = Picker(w, data, 1, 2);
            CollectionAssert.AreEqual(new[] { "무슨 이야기가 오갈지는 그들이 정한다" }, calm.Expectations, "예상이 없으면 열린 말");
            Label(w, 2, 1, "hostile");
            var m = Picker(w, data, 1, 2, 3);
            Assert.IsTrue(m.Pairs[0].Hostile);
            Assert.IsFalse(m.Pairs[1].Hostile);
            CollectionAssert.AreEqual(new[] { "가론과 미라 사이에 다툼이 날 수 있다" }, m.Expectations, "한 방향만 앙숙이어도(lord.hostileLabels) 다툼 예상");
            Assert.AreEqual("가론 → 미라: 보통 사이, 미라 → 가론: 적대", m.Pairs[0].Text, "사실 칸은 라벨 그대로");
        }

        [Test]
        public void DinnerPickerModel_GuestWorksAtVenue_AddsAwayExpectation()
        {
            var data = Data();
            var w = LordWorld(data);
            w.Characters.Get(Id(3)).JobId = "cook";   // 일터 canteen = 자리의 장소
            w.Characters.Get(Id(4)).JobId = "farmer"; // 일터 farm
            var m = Picker(w, data, 3, 4);
            CollectionAssert.AreEqual(new[] { "그 시각 요리사가 일터를 비운다" }, m.Expectations);
            Assert.AreEqual("요리사", m.Candidates.Single(c => c.Id == Id(3)).Sub, "초상 아래 줄은 직무");
            Assert.AreEqual("농부", m.Candidates.Single(c => c.Id == Id(4)).Sub);
            CollectionAssert.AreEqual(new[] { "무슨 이야기가 오갈지는 그들이 정한다" }, Picker(w, data, 4, 1).Expectations, "일터가 다른 곳이면 예상이 없다");
        }

        [Test]
        public void DinnerPickerModel_PickBeyondMax_Ignored()
        {
            var data = Data();
            var w = LordWorld(data);
            w.Characters.Add(new Character(w.Ids.NextCharacter(), "t4", "토비", "human", "adult", data.Balance.Log) { Position = new Tile(9, 6) });
            var m = Picker(w, data, 1, 2, 3, 4);
            Assert.AreEqual(4, m.Picked.Count);
            Assert.IsFalse(m.Toggle(w, data, Id(5)), "상한(participants 최대 4)을 넘는 누름은 무시한다");
            CollectionAssert.AreEqual(Guests(1, 2, 3, 4), m.Picked);
            Assert.IsTrue(m.FullAlert);
            Assert.IsTrue(m.GuideBad);
            Assert.AreEqual("4명까지 부를 수 있다", m.Guide);
            m.ClearFull(w, data);
            Assert.AreEqual("2~4명을 고른다 · 지금 4명", m.Guide);
            Assert.IsFalse(m.GuideBad);
            Assert.IsTrue(m.Toggle(w, data, Id(4)), "고른 사람을 다시 누르면 뺀다");
            Assert.IsTrue(m.Toggle(w, data, Id(5)));
            CollectionAssert.AreEqual(Guests(1, 2, 3, 5), m.Picked);
        }

        [Test]
        public void DinnerPickerModel_UnavailableGuest_NotSelectableWithReason()
        {
            var data = Data();
            var w = LordWorld(data);
            w.Characters.Get(Id(3)).Activity = Activity.Sleeping;
            var m = Picker(w, data);
            var sleeper = m.Candidates.Single(c => c.Id == Id(3));
            Assert.IsFalse(sleeper.Available);
            Assert.AreEqual(OccasionWhy.Asleep, sleeper.ReasonKey);
            Assert.AreEqual("자고 있다", sleeper.Sub, "직무 자리에 까닭 한 줄");
            Assert.IsFalse(m.Toggle(w, data, Id(3)), "올 수 없는 사람은 누를 수 없다");
            CollectionAssert.IsEmpty(m.Picked);

            // 하루 상한 (24.4 6번)
            Assert.IsTrue(Send(w, Dinner(1, 2)).Accepted);
            m.Open(w, data);
            var called = m.Candidates.Single(c => c.Id == Id(1));
            Assert.AreEqual(OccasionWhy.DailyLimit, called.ReasonKey);
            Assert.AreEqual("오늘은 이미 불렸다", called.Sub);
            Assert.IsFalse(m.Toggle(w, data, Id(1)));

            // 고른 사람이 못 오게 되면 빼고 알린다
            var fresh = LordWorld(data);
            var p = Picker(fresh, data, 1, 4);
            fresh.Characters.Get(Id(4)).Activity = Activity.Sleeping;
            Assert.IsTrue(p.Refresh(fresh, data));
            CollectionAssert.AreEqual(Guests(1), p.Picked);
            Assert.AreEqual("토르는 이제 올 수 없어 뺐다", p.Guide);
            Assert.IsFalse(p.Candidates.Single(c => c.Id == Id(4)).Picked);
        }

        [Test]
        public void DinnerPickerModel_CostFromCheck_MatchesSim()
        {
            var data = Data();
            var w = LordWorld(data, food: 1);
            w.Economy.Market.Deposit(w, Id(4), ItemIds.Food, 5);
            var m = Picker(w, data, 1, 2);
            var q = Occasions.Quote(w, w.Occasions.Def("dinner"), 2);
            Assert.AreEqual(q.Food, m.Quote.Food);
            Assert.AreEqual(q.Buy, m.Quote.Buy);
            Assert.AreEqual(q.Silver, m.Quote.Silver);
            Assert.AreEqual(2, m.Cost.Count);
            Assert.AreEqual("짬 1", m.Cost[0].Text);
            Assert.AreEqual("식량 4 (창고 1 + 시장 3, 은화 9)", m.Cost[1].Text);
            Assert.IsFalse(m.Cost[1].Short);
            Assert.AreEqual("짬 1 · 식량 4 (창고 1 + 시장 3, 은화 9)", m.CostLine(data, "[", "]"));
            Assert.IsTrue(m.CanSubmit);
            Assert.IsNull(m.SubmitReason);

            Assert.IsTrue(Silver.Burn(w.Economy.Treasury, w.Economy.Treasury.Balance - 8));
            Assert.IsTrue(m.Refresh(w, data), "금고가 바뀌면 다시 만든다");
            Assert.IsTrue(m.Cost[1].Short, "은화 9 > 금고 8");
            Assert.AreEqual("짬 1 · [식량 4 (창고 1 + 시장 3, 은화 9)]", m.CostLine(data, "[", "]"));
            Assert.IsFalse(m.CanSubmit);
            Assert.AreEqual(Occasions.Check(w, Dinner(1, 2)), m.SubmitReasonKey, "단추 판정은 Sim 판정 그대로");
            Assert.AreEqual("err.no_silver", m.SubmitReasonKey);
            Assert.AreEqual("은화가 모자랍니다.", m.SubmitReason);

            var one = Picker(LordWorld(data), data, 1);
            Assert.IsFalse(one.CanSubmit, "한 명이면 인원이 모자란다");
            Assert.AreEqual("err.occasion_size", one.SubmitReasonKey);
            Assert.AreEqual("2명 이상 골라야 한다", one.SubmitReason, "판의 화면 문구(lord.pick.err.*)가 있으면 그것을 쓴다");
            Assert.AreEqual("식량 2", one.Cost[1].Text, "고른 만큼 셈한다");
        }

        [Test]
        public void DinnerPickerModel_Submit_SortsGuestsById()
        {
            var data = Data();
            var w = LordWorld(data);
            var m = Picker(w, data, 3, 1, 2);
            CollectionAssert.AreEqual(Guests(1, 2, 3), m.Picked);
            var cmd = m.Submit(w);
            Assert.IsNotNull(cmd);
            Assert.AreEqual("dinner", cmd.Kind);
            CollectionAssert.AreEqual(Guests(1, 2, 3), cmd.Participants, "참석자는 CharacterId 순");
        }

        [Test]
        public void DinnerPickerModel_Submit_EnqueuesHoldOccasionOnly()
        {
            var data = Data();
            var w = LordWorld(data);
            var m = Picker(w, data, 2, 1);
            int history = w.Commands.History.Count;
            string before = StateHasher.Dump(w);
            var cmd = m.Submit(w);
            Assert.AreEqual(before, StateHasher.Dump(w),"넣기만 하고 세계를 바꾸지 않는다");
            Assert.AreEqual(1, w.Commands.PendingCount);
            Assert.AreSame(cmd, m.Sent);
            Assert.IsNull(m.Submit(w), "결과를 읽기 전에는 다시 보내지 않는다");
            Assert.AreEqual(1, w.Commands.PendingCount);
            Assert.AreEqual(DinnerSent.Waiting, m.Poll(w, out _));

            w.Tick();
            Assert.AreEqual(history + 1, w.Commands.History.Count, "명령 하나만 처리됐다");
            Assert.AreSame(cmd, w.Commands.History.Last().Command);
            Assert.AreEqual(DinnerSent.Accepted, m.Poll(w, out var none));
            Assert.IsNull(none);
            Assert.IsNull(m.Sent);

            // 넣은 뒤 처리 전에 세계가 바뀌어 거절되면 그 키를 돌려준다
            var w2 = LordWorld(data);
            var m2 = Picker(w2, data, 3, 4);
            Assert.IsNotNull(m2.Submit(w2));
            w2.Characters.Get(Id(3)).Activity = Activity.Sleeping;
            w2.Tick();
            Assert.AreEqual(DinnerSent.Rejected, m2.Poll(w2, out var key));
            Assert.AreEqual("err.occasion_unavailable", key);
            Assert.IsEmpty(w2.Occasions.All);
        }

        [Test]
        public void DinnerPickerModel_BackstoryPair_ShowsBackstoryLine()
        {
            var data = Data();
            var w = LordWorld(data);
            w.Log.Record(0, LogType.StateChange, "Backstory", 3, new[] { Id(2), Id(1) },
                textKey: "log.backstory.old_feud", textArgs: new[] { "미라", "가론" });
            var m = Picker(w, data, 1, 2, 3);
            Assert.AreEqual("미라와 가론은 옛 원한이 있다.", m.Pairs[0].Backstory, "쌍의 순서와 상관없이 그 사실 문장 그대로");
            Assert.IsNull(m.Pairs[1].Backstory);
            Assert.IsNull(m.Pairs[2].Backstory);
        }
    }
}
