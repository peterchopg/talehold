using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Social;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>
    /// 성주의 식탁이 모이고, 차려지고, 손님들이 이야기한다 (24장 단계 1b, 24.18).
    /// 세계는 인라인 정의로 만든다(LordOccasionTests와 같은 방식): 식당 한 곳(식탁 하나, 자리 넷), 주민 넷.
    /// </summary>
    public class LordDinnerTests
    {
        // ---------- 인라인 정의 ----------

        /// <summary>잡담·밥상 이야기(식탁 전용)·언쟁(호감 −10 이하, 실패하면 주먹다짐)·주먹다짐·가르침·마찰·밥상머리 이야기.</summary>
        const string InteractionsJson = @"[
            { ""id"": ""chat"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""잡담"", ""importance"": 1, ""durationMinutes"": 10, ""cooldownHours"": 1,
              ""tendency"": { ""base"": 10 }, ""successChance"": 0.85,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 2 }, { ""who"": ""both"", ""axis"": ""trust"", ""delta"": 1 } ],
              ""failure"": [ { ""who"": ""selfToTarget"", ""axis"": ""affinity"", ""delta"": -2 } ] },
            { ""id"": ""argue"", ""motion"": ""shout"", ""targetMotion"": ""shout"", ""name"": ""언쟁"", ""importance"": 2, ""durationMinutes"": 20, ""cooldownHours"": 6,
              ""condition"": ""relation(self, target).affinity <= -10"", ""tendency"": { ""base"": 3 }, ""successChance"": 0.3, ""fixedChance"": true,
              ""restoresSocialOnSuccess"": false,
              ""success"": [ { ""who"": ""both"", ""axis"": ""respect"", ""delta"": 4 } ],
              ""failure"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -6 } ],
              ""escalate"": { ""to"": ""brawl"", ""chance"": 0.2 } },
            { ""id"": ""brawl"", ""motion"": ""punch"", ""targetMotion"": ""punch"", ""name"": ""주먹다짐"", ""importance"": 3, ""durationMinutes"": 10, ""cooldownHours"": 6, ""selectable"": false,
              ""restoresSocialOnSuccess"": false, ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -12 } ] },
            { ""id"": ""passive_teach"", ""name"": ""가르침"", ""importance"": 2, ""durationMinutes"": 1, ""cooldownHours"": 0, ""selectable"": false,
              ""success"": [ { ""who"": ""targetToSelf"", ""axis"": ""respect"", ""delta"": 2.5 } ] },
            { ""id"": ""friction"", ""name"": ""마찰"", ""importance"": 1, ""durationMinutes"": 1, ""cooldownHours"": 0, ""selectable"": false,
              ""restoresSocialOnSuccess"": false, ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -2 } ] },
            { ""id"": ""meal_talk"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""밥상머리 이야기"", ""importance"": 1, ""durationMinutes"": 1, ""cooldownHours"": 3, ""selectable"": false,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 3 } ] },
            { ""occasionOnly"": true,
              ""id"": ""table_talk"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""밥상 이야기"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 12,
              ""tendency"": { ""base"": 12 }, ""successChance"": 0.8,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 6 }, { ""who"": ""both"", ""axis"": ""trust"", ""delta"": 3 } ],
              ""failure"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -2 } ] }
        ]";

        static readonly string[] InteractionIdsInData = { "chat", "argue", "brawl", "passive_teach", "friction", "meal_talk", "table_talk" };

        static GameData Data(string interactions = InteractionsJson)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>("{}"),
                Interactions = JsonData.Parse<List<InteractionDef>>(interactions),
            };
            var strings = new Dictionary<string, string>();
            foreach (var id in InteractionIdsInData)
            {
                strings["log.interaction." + id] = "{0:이/가} {1:와/과} " + id;
                strings["log.interaction." + id + ".fail"] = "{0:이/가} {1:와/과} " + id + " 실패";
            }
            data.Languages["ko"] = new Talehold.Data.Text.Strings(strings);
            Validator.Validate(data, new List<DataError>()); // 조건식 파싱 (05 5.3). 시험 정의의 빈칸 오류는 보지 않는다
            return data;
        }

        static World Pair(GameData data, ulong seed = 1UL, int n = 2)
        {
            var w = new World(seed, 18 * SimClock.MinutesPerHour, Talehold.Sim.Run.RunPhase.Life, data.Balance.Log);
            for (int i = 0; i < n; i++)
            {
                var c = new Character(w.Ids.NextCharacter(), "t", "T" + i, "human", "adult", data.Balance.Log);
                for (int s = 0; s < StatBlock.Count; s++) c.Stats[(StatId)s] = 10;
                c.Position = new Tile(2 + i, 2);
                c.Activity = Activity.Eating;
                w.Characters.Add(c);
            }
            foreach (var a in w.Characters.All)
                foreach (var b in w.Characters.All)
                    if (a.Id != b.Id)
                    {
                        var r = w.Relations.Add(new Relation(a.Id, b.Id, 1f, data.Balance.Log, 0));
                        r.Affinity.SetInitial(0f);
                        r.Trust.SetInitial(10f);
                        r.Respect.SetInitial(10f);
                    }
            return w;
        }

        static Character C(World w, int id) => w.Characters.Get(new CharacterId(id));

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);

        // ---------- 진입점 (24.5 확인한 사실) ----------

        [Test]
        public void Interact_L7Path_SkipsOccasionOnlyKinds()
        {
            var data = Data();
            var w = Pair(data);
            var sys = new InteractionSystem(data);
            var table = data.Interaction("table_talk");
            Assert.AreEqual(0f, sys.TendencyWeight(w, C(w, 1), C(w, 2), table), "L7 추첨에서는 후보가 아니다");
            Assert.Greater(sys.TendencyWeight(w, C(w, 1), C(w, 2), table, null, true), 0f, "차려진 자리의 판정에서는 후보다");

            // occasionOnly 종류가 있어도 L7 경로는 같은 순서로 같은 난수를 뽑는다: 그 종류가 없는 정의와 결과·난수 상태가 같다.
            var without = Data(InteractionsJson.Replace("\"table_talk\"", "\"table_talk_unused\"").Replace("\"occasionOnly\": true,", "\"selectable\": false,"));
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var a = Pair(data, seed);
                var b = Pair(without, seed);
                long? ua = new InteractionSystem(data).Interact(a, C(a, 1), C(a, 2));
                long? ub = new InteractionSystem(without).Interact(b, C(b, 1), C(b, 2));
                Assert.AreEqual(ub, ua);
                var fa = Facts(a).Single(e => e.Type == LogType.Interaction);
                var fb = Facts(b).Single(e => e.Type == LogType.Interaction);
                Assert.AreEqual(fb.SubType, fa.SubType, $"시드 {seed}: 같은 종류");
                Assert.AreEqual(fb.TextKey, fa.TextKey, $"시드 {seed}: 같은 성공·실패");
                Assert.AreNotEqual("table_talk", fa.SubType);
                Assert.AreEqual(b.Rng[RngStream.Social].NextDouble(), a.Rng[RngStream.Social].NextDouble(), $"시드 {seed}: 같은 수의 난수를 뽑았다");
            }
        }

        [Test]
        public void InteractAtOccasion_DoesNotBind()
        {
            var data = Data();
            var w = Pair(data);
            var a = C(w, 1);
            var b = C(w, 2);
            var trigger = w.Log.Record(w.Clock.Tick, LogType.Outcome, "OccasionHeld", 3, new[] { a.Id, b.Id });
            var talk = new InteractionSystem(data).InteractAtOccasion(w, a, b, trigger.Id);

            Assert.IsNotNull(talk);
            Assert.AreEqual(-1, a.BusyUntilTick, "묶지 않는다");
            Assert.AreEqual(-1, b.BusyUntilTick);
            Assert.AreEqual(Activity.Eating, a.Activity, "활동을 바꾸지 않는다");
            Assert.AreEqual(Activity.Eating, b.Activity);
            Assert.AreEqual(1, w.Interactions.Today(a.Id, b.Id), "오늘 횟수는 센다");
            Assert.AreEqual(w.Clock.Tick, w.Interactions.LastTick(a.Id, b.Id, talk.Kind.Id), "쿨다운 기록도 남는다");
            Assert.AreEqual(talk.Kind.Id, talk.Fact.SubType);
            CollectionAssert.AreEqual(new[] { a.Id, b.Id }, talk.Fact.Actors, "건 쪽 먼저");
        }

        [Test]
        public void InteractAtOccasion_CausesIncludeTrigger()
        {
            var data = Data();
            var w = Pair(data);
            var trigger = w.Log.Record(w.Clock.Tick, LogType.Outcome, "OccasionHeld", 3, new[] { new CharacterId(1), new CharacterId(2) });
            var talk = new InteractionSystem(data).InteractAtOccasion(w, C(w, 1), C(w, 2), trigger.Id);
            var link = talk.Fact.Causes.Single(c => c.Entry == trigger.Id);
            Assert.AreEqual(CauseKind.Trigger, link.Kind, "만남의 계기 (12.7 경로 D2)");
        }

        // ---------- 검증기 (24.11) ----------

        static List<string> InteractionErrors(GameData data)
        {
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return errors.Where(e => e.Source == "interactions.json").Select(e => e.Message).ToList();
        }

        [Test]
        public void Validator_OccasionOnlyNotSelectable_Error()
        {
            Assert.IsFalse(InteractionErrors(Data()).Any(m => m.Contains("occasionOnly")), "occasionOnly만 켠 정의는 맞다");
            var both = Data(InteractionsJson.Replace("\"occasionOnly\": true,", "\"occasionOnly\": true, \"selectable\": false,"));
            var errors = InteractionErrors(both);
            Assert.IsTrue(errors.Any(m => m.Contains("table_talk: occasionOnly와 selectable:false를 함께 켤 수 없습니다")), string.Join("\n", errors));
        }

        static List<string> OccasionErrors(GameData data)
        {
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return errors.Where(e => e.Source == "occasions.json").Select(e => e.Message).ToList();
        }

        [Test]
        public void OccasionValidator_GatherActionNotOccasionPlace_Error()
        {
            Assert.IsFalse(OccasionErrors(DinnerData()).Any(m => m.Contains("exec.place")), "자리 행동의 장소가 occasion이면 맞다");
            var data = DinnerData();
            data.Actions.Find(a => a.Id == "S18_SceneDine").Exec.Place = "canteen"; // 자리를 쥐어 줄 수 없는 장소
            var errors = OccasionErrors(data);
            Assert.IsTrue(errors.Any(m => m.Contains("dinner: gather.action 'S18_SceneDine'의 exec.place가 'occasion'이 아닙니다")), string.Join("\n", errors));
        }

        // ---------- 식탁이 모이고 차려진다 (24.4·24.5, 단계 1b) ----------

        const string DinnerBalanceJson = @"{ ""lord"": { ""attentionMax"": 6, ""attentionStart"": 2, ""attentionPerDay"": 2, ""attentionHour"": 6,
            ""attentionAfterWave"": 1, ""refilledImportance"": 1, ""cancelledImportance"": 2, ""heldImportance"": 3, ""hostileLabels"": [""hostile"", ""nemesis""] } }";

        /// <summary>식탁: 2~4명, 18시, 식당 첫 탁자, 기다림 90분, 길이 70분, 대화 20분마다, 바탕 효과 기분 +6.</summary>
        const string DinnerOccasionJson = @"[
            { ""id"": ""dinner"", ""labelKey"": ""occasion.dinner"", ""participants"": [2, 4], ""attention"": 1, ""dailyPerPerson"": 1,
              ""unavailableCategories"": [""breakdown""],
              ""gather"": { ""when"": ""hour"", ""hour"": 18, ""place"": ""canteen"", ""furniture"": ""table"", ""furnitureCount"": 1, ""perDay"": 1,
                          ""action"": ""S18_SceneDine"", ""timeoutMinutes"": 90, ""durationMinutes"": 70, ""talkEveryMinutes"": 20 },
              ""cost"": { ""foodPerGuest"": 2 },
              ""baseEffects"": [ ""guest.mood += 6 (1d)"" ] }
        ]";

        /// <summary>쉬기(제자리)·먹기(식당 자리)·성주의 식탁에서 먹기(S18, 자리가 길이를 정한다).</summary>
        const string ActionsJson = @"[
            { ""id"": ""T_Rest"", ""motion"": ""sit"", ""category"": ""life"", ""base"": 45, ""minCommitMinutes"": 60, ""labelKey"": ""action.rest"",
              ""exec"": { ""kind"": ""stay"", ""place"": ""here"", ""activity"": ""Resting"" } },
            { ""id"": ""T_Eat"", ""motion"": ""eat"", ""category"": ""life"", ""base"": 40, ""minCommitMinutes"": 30, ""labelKey"": ""action.eat"",
              ""exec"": { ""kind"": ""timed"", ""place"": ""canteen"", ""activity"": ""Eating"", ""durationMinutes"": 30 } },
            { ""id"": ""S18_SceneDine"", ""motion"": ""eat"", ""category"": ""scene"", ""base"": 0, ""labelKey"": ""action.scene.dine"",
              ""exec"": { ""kind"": ""stay"", ""activity"": ""Eating"", ""place"": ""occasion"", ""restore"": { ""hunger"": 40 }, ""mealAs"": ""canteen"" } }
        ]";

        const string DinnerEconomyJson = @"{ ""prices"": { ""food"": 3 }, ""targetFoodStockDays"": 0,
            ""mealMethods"": [ { ""method"": ""canteen"", ""item"": ""meal"", ""moodFactor"": ""good_meal"" }, { ""method"": ""own"", ""item"": ""food"", ""moodFactor"": ""rough_meal"" } ] }";

        const string ScheduleJson = @"{ ""variants"": { ""default"": [ { ""from"": 0, ""to"": 6, ""slot"": ""sleep"" }, { ""from"": 6, ""to"": 17, ""slot"": ""work"" }, { ""from"": 17, ""to"": 24, ""slot"": ""free"" } ] } }";

        /// <summary>언쟁만 고를 수 있다: 사이가 나쁜 쌍은 늘 언쟁하고, 늘 지고, 늘 주먹다짐으로 번진다.</summary>
        const string BrawlInteractionsJson = @"[
            { ""id"": ""argue"", ""motion"": ""shout"", ""targetMotion"": ""shout"", ""name"": ""언쟁"", ""importance"": 2, ""durationMinutes"": 20, ""cooldownHours"": 6,
              ""condition"": ""relation(self, target).affinity <= -10"", ""tendency"": { ""base"": 3 }, ""successChance"": 0.0, ""fixedChance"": true,
              ""restoresSocialOnSuccess"": false,
              ""success"": [ { ""who"": ""both"", ""axis"": ""respect"", ""delta"": 4 } ],
              ""failure"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -6 } ],
              ""escalate"": { ""to"": ""brawl"", ""chance"": 1.0 } },
            { ""id"": ""brawl"", ""motion"": ""punch"", ""targetMotion"": ""punch"", ""name"": ""주먹다짐"", ""importance"": 3, ""durationMinutes"": 10, ""cooldownHours"": 6, ""selectable"": false,
              ""restoresSocialOnSuccess"": false, ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -12 } ] }
        ]";

        static FurnitureDef Table4 => new FurnitureDef
        {
            Id = "table", Name = "식탁", Activities = { "Eating" },
            Seats =
            {
                new SeatDef { Offset = new[] { -1, 0 }, Facing = "E" }, new SeatDef { Offset = new[] { 1, 0 }, Facing = "W" },
                new SeatDef { Offset = new[] { 0, -1 }, Facing = "S" }, new SeatDef { Offset = new[] { 0, 1 }, Facing = "N" },
            },
        };

        static GameData DinnerData(string interactions = InteractionsJson)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(DinnerBalanceJson),
                Interactions = JsonData.Parse<List<InteractionDef>>(interactions),
                Occasions = JsonData.Parse<List<OccasionDef>>(DinnerOccasionJson),
                Actions = JsonData.Parse<List<ActionDef>>(ActionsJson),
                Economy = JsonData.Parse<EconomyDef>(DinnerEconomyJson),
                Schedule = JsonData.Parse<ScheduleDef>(ScheduleJson),
            };
            data.MoodFactors.Add(new MoodFactorDef { Id = "good_meal", Name = "제대로 된 식사", Value = 3, DurationHours = 4 });
            data.MoodFactors.Add(new MoodFactorDef { Id = "rough_meal", Name = "거친 끼니", Value = -2, DurationHours = 4 });
            var strings = new Dictionary<string, string>
            {
                ["occasion.dinner"] = "식탁", ["item.food"] = "식량", ["mood.event.occasion.dinner"] = "성주의 식탁에 불렸다",
                ["log.command.HoldOccasion.dinner"] = "성주가 {0:을/를} 저녁 식탁에 불렀다.", ["log.occasion.dinner.held"] = "{0:이/가} 성주의 식탁에 둘러앉았다.",
                ["log.occasion.Cancelled"] = "{0} 자리를 접었다.",
            };
            foreach (var x in data.Interactions)
            {
                strings["log.interaction." + x.Id] = "{0:이/가} {1:와/과} " + x.Id;
                strings["log.interaction." + x.Id + ".fail"] = "{0:이/가} {1:와/과} " + x.Id + " 실패";
            }
            data.Languages["ko"] = new Talehold.Data.Text.Strings(strings);
            Validator.Validate(data, new List<DataError>()); // 조건식·바탕 효과 파싱. 시험 정의의 빈칸 오류는 보지 않는다
            return data;
        }

        static long At(int day, int hour, int minute = 0) => (day - 1) * (long)SimClock.MinutesPerDay + hour * SimClock.MinutesPerHour + minute;

        /// <summary>
        /// 식당(지어진 시설) 하나, 네 자리 탁자 하나 (3,3): 자리 (2,3)·(4,3)·(3,2)·(3,4). 주민 n명은 아래 줄 (0,6)·(2,6)·…에 선다.
        /// 1일 17:00 시작. 행동 진행 → 자리 진행(LordSystem) 순으로 4단계에 붙인다. decisions면 결정 시스템, passive면 정시 수동 판정도 붙인다.
        /// </summary>
        static World DinnerWorld(GameData data, ulong seed = 1UL, int people = 4, bool decisions = false, bool passive = false)
        {
            const int width = 10, height = 7;
            var grid = new WalkableGrid(width, height, Enumerable.Repeat(true, width * height).ToArray());
            var map = new MapDef { Id = "dinner_test", Size = new[] { width, height }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["canteen"] = new List<int[]> { new[] { 6, 3 } };
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" });
            var w = new World(seed, At(1, 17), Talehold.Sim.Run.RunPhase.Life, data.Balance.Log);
            w.AttachMap(map, new[] { Table4 }, new[] { new FacilityDef { Id = "canteen", Start = FacilityStarts.Built } });
            w.AttachEconomy(new Talehold.Sim.Economy.EconomyState(data.Economy, data.Balance.Log));
            Talehold.Sim.Economy.Silver.Mint(w.Economy.Treasury, 100);
            w.Economy.Stockpile.Food = 10;
            for (int i = 0; i < people; i++)
            {
                var c = new Character(w.Ids.NextCharacter(), "t" + i, "T" + i, "human", "adult", data.Balance.Log) { Position = new Tile(i * 2, 6) };
                for (int s = 0; s < StatBlock.Count; s++) c.Stats[(StatId)s] = 10;
                for (int n = 0; n < c.Needs.Length; n++) c.Needs[n] = 80f;
                w.Characters.Add(c);
            }
            foreach (var a in w.Characters.All)
                foreach (var b in w.Characters.All)
                    if (a.Id != b.Id)
                    {
                        var r = w.Relations.Add(new Relation(a.Id, b.Id, 1f, data.Balance.Log, 0));
                        r.Affinity.SetInitial(0f);
                        r.Trust.SetInitial(10f);
                        r.Respect.SetInitial(10f);
                    }
            var inter = new InteractionSystem(data);
            w.Pipeline.Register(TickStage.ActionProgress, new Talehold.Sim.AI.LifeActionSystem(data, inter));
            new Talehold.Sim.Lord.LordSystem(data, inter).Register(w);
            if (decisions) w.Pipeline.Register(TickStage.Decisions, new Talehold.Sim.AI.DecisionSystem(data, inter));
            w.Pipeline.Register(TickStage.Movement, new Talehold.Sim.Fortress.MovementSystem(data));
            if (passive) w.Pipeline.Register(TickStage.Hourly, new PassiveInteractionSystem(data, inter));
            return w;
        }

        static CharacterId[] Ids(params int[] ids) => ids.Select(i => new CharacterId(i)).ToArray();

        /// <summary>식탁을 연다(명령은 다음 틱 1단계에 처리된다). 만든 자리 기록.</summary>
        static Talehold.Sim.Lord.OccasionRecord Open(World w, params int[] guests)
        {
            w.Enqueue(new Talehold.Sim.Lord.HoldOccasionCommand("dinner", Ids(guests)));
            w.Tick();
            var result = w.Commands.History.Last().Result;
            Assert.IsTrue(result.Accepted, result.ErrorKey);
            return w.Occasions.All.Last();
        }

        static void RunTo(World w, long tick)
        {
            while (w.Clock.Tick < tick) w.Tick();
        }

        /// <summary>자리가 그 상태가 될 때까지 돈다(한도 안에서).</summary>
        static void RunUntil(World w, System.Func<bool> done, int maxTicks = 400)
        {
            for (int i = 0; i < maxTicks && !done(); i++) w.Tick();
            Assert.IsTrue(done(), "한도 안에 그 상태가 되지 않았다");
        }

        static float Need(Character c, string need) => c.Needs[NeedIds.All.ToList().IndexOf(need)];

        static void SetNeed(Character c, string need, float v) => c.Needs[NeedIds.All.ToList().IndexOf(need)] = v;


        static List<LogEntry> TalksAt(World w, Talehold.Sim.Lord.OccasionRecord r) =>
            Facts(w).Where(e => e.Type == LogType.Interaction && e.Causes.Any(c => c.Entry == r.HeldFact)).ToList();

        static void Hostile(World w, int a, int b, float affinity = -50f)
        {
            w.Relations.Get(new CharacterId(a), new CharacterId(b)).Affinity.SetInitial(affinity);
            w.Relations.Get(new CharacterId(b), new CharacterId(a)).Affinity.SetInitial(affinity);
        }

        [Test]
        public void Dinner_AtHour_GuestsSitAtLordsTable()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 3, 1, 2);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Booked, r.Status);
            RunTo(w, At(1, 18) + 1);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Gathering, r.Status, "18시(gather.hour)에 모이기 시작");
            Assert.AreEqual(At(1, 18), r.GatherTick);
            CollectionAssert.AreEqual(new[] { 0 }, r.Furniture, "식당의 첫 탁자");
            Assert.AreEqual(4, w.Map.Seats.BlockedBy(r.Id), "탁자의 자리 넷을 막는다");
            foreach (var id in r.Participants) Assert.AreEqual("S18_SceneDine", w.Characters.Get(id).Action.Def.Id, "손님마다 자리 행동");

            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            foreach (var id in r.Participants)
            {
                var c = w.Characters.Get(id);
                var seat = w.Map.Seats.Of(id);
                Assert.IsNotNull(seat, $"{c.Name}: 자리를 쥐었다");
                Assert.AreEqual(0, seat.FurnitureIndex, "성주의 식탁에 앉았다");
                Assert.AreEqual(seat.Tile, c.Position);
                Assert.AreEqual(Activity.Eating, c.Activity);
            }
        }

        /// <summary>정보창의 상황 문장 (12.10 상황 표 4, 07 7.17): 자리 행동 중인 손님의 문맥이 자리 종류를 읽는다.</summary>
        [Test]
        public void WhyContext_DinnerGuest_ReadsOccasionKind()
        {
            var data = DinnerData();
            var w = DinnerWorld(data);
            var r = Open(w, 1, 2);
            var outsider = C(w, 3);
            RunTo(w, At(1, 18) + 1);
            var guest = C(w, 1);
            Assert.AreEqual("S18_SceneDine", guest.Action.Def.Id);
            Assert.AreEqual(r.CommandFact, guest.Action.DecisionFact, "자리 행동의 결정 사실 = 명령 사실 (24.4)");
            Assert.AreEqual("dinner", Talehold.View.Info.WhySentence.ContextOf(w, data, guest).OccasionKind);
            Assert.IsNull(Talehold.View.Info.WhySentence.ContextOf(w, data, outsider).OccasionKind, "손님이 아니면 없다");
        }

        [Test]
        public void Dinner_ReservedSeat_NotTakenByOthers()
        {
            var data = DinnerData();
            var w = DinnerWorld(data);
            var r = Open(w, 1, 2);
            RunTo(w, At(1, 18) + 1);
            var other = C(w, 4);
            Assert.IsFalse(w.Map.Seats.AnyFree("canteen", "Eating", other.Id), "참석자가 아닌 사람에게 막힌 자리는 없는 자리다");
            Assert.IsTrue(w.Map.Seats.AnyFree("canteen", "Eating", C(w, 1).Id), "참석자는 쥘 수 있다");
            Talehold.Sim.AI.LifeActionSystem.Start(w, other, data.Actions.Find(a => a.Id == "T_Eat"), data);
            Assert.IsNull(w.Map.Seats.Of(other.Id), "막힌 자리를 쥐지 못한다");
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.IsTrue(r.Participants.All(id => w.Map.Seats.Of(id)?.ReservedFor == r.Id), "손님은 모두 막힌 자리에 앉았다");
        }

        [Test]
        public void Dinner_EarlyGuest_WaitsWithoutReeval()
        {
            var w = DinnerWorld(DinnerData(), people: 2, decisions: true); // 손님 둘만: 다른 주민이 자리 칸에 서서 쉬지 않게
            var r = Open(w, 1, 2);
            var early = C(w, 1);
            var late = C(w, 2);
            RunTo(w, At(1, 18) - 1);
            late.BusyUntilTick = At(1, 18, 40); // 다른 상호작용에 묶여 늦게 온다: 매 틱 다시 시도한다
            RunTo(w, At(1, 18) + 1);
            var scene = early.Action;
            Assert.AreEqual("S18_SceneDine", scene.Def.Id);
            RunUntil(w, () => scene.Performing);
            Assert.AreEqual(long.MaxValue, scene.NextReevalTick, "자리 행동은 재평가 시각이 없다 (04 4.2 예외)");
            RunTo(w, At(1, 18, 39));
            Assert.AreSame(scene, early.Action, "먼저 온 손님은 행동을 바꾸지 않고 기다린다");
            Assert.IsFalse(scene.Completed);
            Assert.AreEqual(Activity.Eating, early.Activity);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Gathering, r.Status, "늦은 손님을 기다린다");
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.AreSame(scene, early.Action, "차려질 때까지 같은 행동");
            Assert.AreEqual(2, r.Participants.Count, "늦은 손님도 왔다");
        }

        /// <summary>
        /// 위급 욕구로는 끊기지 않는다 (24.4, 04 4.2): 자리로 걷거나 기다리는 손님의 배고픔이 위급 아래로 떨어져도
        /// 자리 행동을 놓고 다른 데로 먹으러 가지 않는다. 실제 데이터 진단(2026-12-05)에서 손님이 빠진 주된 까닭이었다.
        /// </summary>
        [Test]
        public void Dinner_GuestNeedTurnsCritical_StaysInScene()
        {
            var data = DinnerData();
            var w = DinnerWorld(data, people: 2, decisions: true);
            var r = Open(w, 1, 2);
            var walking = C(w, 1);
            var late = C(w, 2);
            RunTo(w, At(1, 18) - 1);
            late.BusyUntilTick = At(1, 18, 40); // 차려지지 않게 잡아 둔다
            RunTo(w, At(1, 18) + 1);
            var scene = walking.Action;
            Assert.AreEqual("S18_SceneDine", scene.Def.Id);
            SetNeed(walking, NeedIds.Hunger, data.Balance.State.CriticalNeedBelow - 1f); // 위급 아래로 새로 떨어진다
            RunTo(w, At(1, 18, 30));
            Assert.AreSame(scene, walking.Action, "자리 행동을 놓지 않는다");
            Assert.IsTrue(r.Participants.Contains(walking.Id), "명단에서 빠지지 않는다");
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.IsTrue(r.AtTable.Contains(walking.Id));
        }

        /// <summary>곱씹기 같은 이야기 장면 하나(제자리 20분)를 배역 victim에게 시키는 스토리렛. 행동 정의를 데이터에 더한다.</summary>
        static StoryletDef BroodStory(GameData data)
        {
            data.Actions.Add(JsonData.Parse<ActionDef>(@"{ ""id"": ""T_Brood"", ""motion"": ""sulk"", ""category"": ""scene"", ""base"": 0, ""minCommitMinutes"": 20,
                ""labelKey"": ""action.scene.brood"", ""exec"": { ""kind"": ""timed"", ""activity"": ""Resting"", ""durationMinutes"": 20, ""place"": ""here"" } }"));
            return new StoryletDef { Id = "t_brood", Scene = { new StorySceneDef { Role = "victim", Action = "T_Brood" } } };
        }

        [Test]
        public void Dinner_SeatedGuest_SceneFromOutsideTableSkipped()
        {
            var data = DinnerData();
            var story = BroodStory(data);
            var w = DinnerWorld(data, people: 3);
            var r = Open(w, 1, 2);
            var guest = C(w, 1);
            var roles = new Dictionary<string, Character> { ["victim"] = guest };
            RunTo(w, At(1, 18) + 1);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Gathering, r.Status);
            var walking = w.Log.Record(w.Clock.Tick, LogType.Interaction, "insult", 2, Ids(2, 1));
            Assert.IsFalse(Talehold.Sim.Events.StoryScenes.Play(w, data, story, roles, walking.Id, walking), "모이는 중에는 손님끼리의 일이어도 장면이 없다");
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            var scene = guest.Action;
            Assert.IsFalse(Talehold.Sim.Events.StoryScenes.Play(w, data, story, roles, walking.Id, null), "계기 사실이 없는 매시 사건");
            var outsider = w.Log.Record(w.Clock.Tick, LogType.Interaction, "insult", 2, Ids(3, 1));
            Assert.IsFalse(Talehold.Sim.Events.StoryScenes.Play(w, data, story, roles, outsider.Id, outsider), "식탁 밖 사람이 낀 일");
            w.Tick();
            Assert.AreSame(scene, guest.Action, "자리 행동을 놓지 않는다");
            Assert.IsTrue(r.AtTable.Contains(guest.Id), "자리를 뜨지 않는다");
        }

        [Test]
        public void Dinner_TableTalkTrigger_SceneLeavesTable()
        {
            var data = DinnerData();
            var story = BroodStory(data);
            var w = DinnerWorld(data, people: 3);
            var r = Open(w, 1, 2, 3);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            var guest = C(w, 1);
            var atTable = w.Log.Record(w.Clock.Tick, LogType.Interaction, "insult", 2, Ids(2, 1));
            Assert.IsTrue(Talehold.Sim.Events.StoryScenes.Play(w, data, story, new Dictionary<string, Character> { ["victim"] = guest }, atTable.Id, atTable),
                "식탁의 대화에서 난 일은 장면을 한다");
            Assert.AreEqual("T_Brood", guest.Action.Def.Id);
            w.Tick();
            Assert.IsTrue(r.Left.Contains(guest.Id), "곱씹으러 자리를 뜬다");
            Assert.IsTrue(r.Participants.Contains(guest.Id), "명단에는 남는다");
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Held, r.Status);
        }

        [Test]
        public void Dinner_Held_FactCausedByCommand()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 2, 1);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            var held = Facts(w).Single(e => e.SubType == Talehold.Sim.Lord.Occasions.HeldKind);
            Assert.AreEqual(r.HeldFact, held.Id);
            Assert.AreEqual(LogType.Outcome, held.Type);
            Assert.AreEqual(3, held.Importance, "lord.heldImportance: 피드에 보인다");
            CollectionAssert.AreEqual(Ids(1, 2), held.Actors, "참석자, CharacterId 순");
            Assert.AreEqual("log.occasion.dinner.held", held.TextKey);
            Assert.AreEqual(r.HeldTick, held.Tick);
            var link = held.Causes.Single(c => c.Entry == r.CommandFact);
            Assert.AreEqual(CauseKind.Command, link.Kind, "원인 = 자리를 연 명령 사실 (24.12)");
        }

        [Test]
        public void Dinner_Held_BaseMoodOnEveryGuest()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2, 3);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.IsTrue(r.BaseApplied, "차려진 틱의 9단계에 바탕 효과");
            foreach (var id in r.Participants)
            {
                var f = w.Characters.Get(id).MoodFactors.Items.Single(x => x.DefId == "event.occasion.dinner");
                Assert.AreEqual(6, f.Value, "guest.mood += 6");
                Assert.AreEqual(r.HeldFact, f.Source, "원인 = OccasionHeld");
            }
            Assert.IsFalse(C(w, 4).MoodFactors.Has("event.occasion.dinner"), "부르지 않은 사람에게는 없다");
        }

        [Test]
        public void Dinner_Held_NoRoughMeal()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2);
            foreach (var id in Ids(1, 2)) SetNeed(w.Characters.Get(id), "hunger", 30f);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
            foreach (var id in r.Participants)
            {
                var c = w.Characters.Get(id);
                Assert.IsTrue(c.MoodFactors.Has("good_meal"), "식당 끼니와 같은 질(mealAs canteen)");
                Assert.IsFalse(c.MoodFactors.Has("rough_meal"), "거친 끼니가 아니다");
                Assert.AreEqual(70f, Need(c, "hunger"), 0.001f, "배고픔을 채운다(restore hunger 40)");
            }
            Assert.AreEqual(6, w.Economy.Stockpile.Food, "식량은 열 때만 낸다(손님당 2), 끝에 더 쓰지 않는다");
        }

        [Test]
        public void Dinner_Held_GuestPairsTalk()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2, 3);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
            var talks = TalksAt(w, r);
            var offsets = new[] { 0L, 20L, 40L, 60L }; // talkEveryMinutes 20, 길이 70
            Assert.IsTrue(talks.All(e => offsets.Contains(e.Tick - r.HeldTick)), "차려진 틱과 그 뒤 20분마다, 끝 전까지");
            foreach (var (a, b) in new[] { (1, 2), (1, 3), (2, 3) })
            {
                var pair = talks.Where(e => e.Actors.Contains(new CharacterId(a)) && e.Actors.Contains(new CharacterId(b))).ToList();
                Assert.That(pair.Count, Is.InRange(1, offsets.Length), $"{a}·{b}: 쌍마다 판정");
                Assert.IsTrue(pair.Any(e => e.Tick == r.HeldTick), $"{a}·{b}: 차려진 틱에 첫 판정");
            }
        }

        [Test]
        public void Dinner_TableTalk_CitesOccasion()
        {
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var w = DinnerWorld(DinnerData(), seed);
                var r = Open(w, 1, 2);
                RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
                var table = Facts(w).FirstOrDefault(e => e.SubType == "table_talk");
                if (table == null) continue;
                var link = table.Causes.Single(c => c.Entry == r.HeldFact);
                Assert.AreEqual(CauseKind.Trigger, link.Kind, "만남의 계기 OccasionHeld (12.7 경로 D2)");
                return;
            }
            Assert.Fail("열 시드 안에 밥상 이야기가 한 번도 나지 않았다");
        }

        [Test]
        public void Dinner_TableTalk_RespectsDailyPairCap()
        {
            var data = DinnerData();
            var w = DinnerWorld(data);
            var r = Open(w, 1, 2, 3);
            var sys = new InteractionSystem(data);
            var chat = data.Interaction("chat");
            while (w.Interactions.Today(new CharacterId(1), new CharacterId(2)) < data.Balance.Interactions.DailyPairCap)
                sys.ApplyOutcome(w, C(w, 1), C(w, 2), chat, success: true);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
            var talks = TalksAt(w, r);
            Assert.IsFalse(talks.Any(e => e.Actors.Contains(new CharacterId(1)) && e.Actors.Contains(new CharacterId(2))), "상한에 닿은 쌍은 건너뛴다");
            Assert.IsTrue(talks.Any(e => e.Actors.Contains(new CharacterId(3))), "다른 쌍은 판정한다");
        }

        [Test]
        public void Dinner_TableTalk_KeepsGuestsEating()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.IsNotEmpty(TalksAt(w, r), "차려진 틱에 판정했다");
            foreach (var id in r.Participants)
            {
                var c = w.Characters.Get(id);
                Assert.AreEqual(Activity.Eating, c.Activity, "계속 먹는다");
                Assert.LessOrEqual(c.BusyUntilTick, w.Clock.Tick, "묶지 않는다");
                Assert.AreEqual("S18_SceneDine", c.Action.Def.Id);
                Assert.IsFalse(c.Action.Completed);
                Assert.IsFalse(c.Move.Moving);
            }
        }

        [Test]
        public void Dinner_TableTalk_LowerSocialInitiates()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2);
            SetNeed(C(w, 2), "social", 20f); // 사교 욕구가 더 낮은 쪽이 건다
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.AreEqual(new CharacterId(2), TalksAt(w, r).First().Actors[0]);

            var tie = DinnerWorld(DinnerData());
            var rt = Open(tie, 1, 2);
            RunUntil(tie, () => rt.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.AreEqual(new CharacterId(1), TalksAt(tie, rt).First().Actors[0], "같으면 CharacterId가 작은 사람");
        }

        [Test]
        public void Dinner_HostilePair_ArgueIsCandidate()
        {
            var data = DinnerData();
            var sys = new InteractionSystem(data);
            var argue = data.Interaction("argue");
            bool argued = false;
            for (ulong seed = 1; seed <= 30 && !argued; seed++)
            {
                var w = DinnerWorld(data, seed);
                Hostile(w, 1, 2);
                var r = Open(w, 1, 2);
                RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
                Assert.Greater(sys.TendencyWeight(w, C(w, 1), C(w, 2), argue, null, true), 0f, "앙숙 쌍에게 언쟁이 후보다");
                RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
                argued = TalksAt(w, r).Any(e => e.SubType == "argue");
            }
            Assert.IsTrue(argued, "서른 시드 안에 앙숙 식탁에서 언쟁이 났다");
        }

        [Test]
        public void Dinner_TableTalk_OnlyAtOccasion()
        {
            var data = DinnerData();
            var w = DinnerWorld(data);
            var sys = new InteractionSystem(data);
            var table = data.Interaction("table_talk");
            Assert.AreEqual(0f, sys.TendencyWeight(w, C(w, 3), C(w, 4), table), "사교 행동(L7)의 추첨에서는 후보가 아니다");
            for (int i = 0; i < 20; i++)
            {
                w.Interactions.ResetDay();
                sys.Interact(w, C(w, 3), C(w, 4));
                w.Tick();
            }
            Assert.IsFalse(Facts(w).Any(e => e.SubType == "table_talk"), "L7 경로로는 나지 않는다");

            bool atTable = false;
            for (ulong seed = 1; seed <= 10 && !atTable; seed++)
            {
                var d = DinnerWorld(data, seed);
                var r = Open(d, 1, 2);
                RunUntil(d, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
                atTable = TalksAt(d, r).Any(e => e.SubType == "table_talk");
            }
            Assert.IsTrue(atTable, "차려진 식탁에서는 난다");
        }

        [Test]
        public void Dinner_GuestPair_NoTeachingOrWorkedNear()
        {
            var w = DinnerWorld(DinnerData(), passive: true);
            var r = Open(w, 1, 2);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
            Assert.Greater(r.HeldTick + 70, At(1, 19), "식탁이 정시(19:00)를 지난다: 수동 판정이 돌았다");
            Assert.AreEqual(0, w.Interactions.HoursWorkedNear(new CharacterId(1), new CharacterId(2)), "함께 일한 시간이 아니다");
            Assert.IsFalse(Facts(w).Any(e => e.SubType == "passive_teach"), "가르침이 없다");
            Assert.IsFalse(TalksAt(w, r).Any(e => e.Causes.Any(c => c.Kind == CauseKind.Command)), "배치 명령을 원인으로 쓰지 않는다");
        }

        [Test]
        public void Dinner_TableTalk_SameSeed_SameKinds()
        {
            List<string> Run(ulong seed)
            {
                var w = DinnerWorld(DinnerData(), seed);
                Hostile(w, 2, 3, -20f);
                var r = Open(w, 1, 2, 3, 4);
                RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
                return TalksAt(w, r).Select(e => $"{e.Tick}:{e.SubType}:{string.Join(",", e.Actors.Select(a => a.Value))}:{e.TextKey}").ToList();
            }
            var first = Run(5UL);
            Assert.IsNotEmpty(first);
            CollectionAssert.AreEqual(first, Run(5UL), "같은 시드 → 같은 종류·쌍·성공");
        }

        [Test]
        public void Dinner_Brawl_BothLeaveTable()
        {
            var w = DinnerWorld(DinnerData(BrawlInteractionsJson), decisions: true);
            Hostile(w, 1, 2);
            var r = Open(w, 1, 2, 3);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.IsTrue(Facts(w).Any(e => e.SubType == "brawl"), "언쟁이 주먹다짐으로 번졌다");
            CollectionAssert.AreEquivalent(Ids(1, 2), r.Left, "둘은 자리를 뜬다");
            CollectionAssert.AreEqual(Ids(1, 2, 3), r.Participants, "명단은 그대로");
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Held, r.Status, "자리는 접히지 않는다");
            foreach (var id in Ids(1, 2))
                Assert.AreNotEqual("S18_SceneDine", w.Characters.Get(id).Action?.Def.Id, "자리 행동을 끝냈다(바로 다시 결정)");
            Assert.AreEqual("S18_SceneDine", C(w, 3).Action.Def.Id, "남은 손님은 그대로 먹는다");
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
            Assert.IsTrue(C(w, 1).MoodFactors.Has("event.occasion.dinner"), "받은 바탕 효과는 되돌리지 않는다");
            Assert.IsFalse(C(w, 1).MoodFactors.Has("good_meal"), "끝까지 먹지 않았다");
            Assert.IsTrue(C(w, 3).MoodFactors.Has("good_meal"), "남은 손님은 끝까지 먹었다");
        }

        [Test]
        public void Dinner_GuestDropsBelowMin_CancelsAndRefunds()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2);
            Assert.AreEqual(1, w.Lord.Attention);
            Assert.AreEqual(6, w.Economy.Stockpile.Food);
            RunTo(w, At(1, 18) + 2);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Gathering, r.Status);
            C(w, 2).Injury = InjuryLevel.Severe; // 모이는 동안 올 수 없게 됐다
            w.Tick();
            CollectionAssert.AreEqual(Ids(2), r.Dropped, "명단에서 빠진다");
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Cancelled, r.Status, "최소 인원 2보다 적어 접는다");
            Assert.AreEqual(2, w.Lord.Attention, "짬을 돌려받는다");
            Assert.AreEqual(10, w.Economy.Stockpile.Food, "식량을 돌려받는다");
            Assert.AreEqual(0, w.Map.Seats.BlockedBy(r.Id), "막은 자리를 푼다");
            Assert.IsTrue(C(w, 1).Action == null || C(w, 1).Action.Completed, "남은 손님의 자리 행동을 끝낸다");
            Assert.IsTrue(Facts(w).Any(e => e.SubType == Talehold.Sim.Lord.Occasions.CancelledKind));
        }

        [Test]
        public void Dinner_GuestAwayAtStart_WaitsWithinTimeout()
        {
            // 아직 오지 않은 손님이 잠깐 올 수 없으면(자는 중·성 밖 일에서 돌아오는 중) 빼지 않고 기다린다. 기다림 한도가 지나면 빠진다.
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2, 3);
            RunTo(w, At(1, 18) - 1);
            C(w, 3).Activity = Activity.Sleeping;
            C(w, 2).Activity = Activity.Sleeping;
            RunTo(w, At(1, 18, 30));
            CollectionAssert.AreEqual(Ids(1, 2, 3), r.Participants, "자는 손님을 빼지 않는다");
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Gathering, r.Status);
            C(w, 2).Activity = Activity.Idle; // 깨어났다
            RunUntil(w, () => r.Status != Talehold.Sim.Lord.OccasionStatus.Gathering);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Held, r.Status);
            Assert.AreEqual(At(1, 18) + 90, r.HeldTick, "끝내 오지 않은 손님은 기다림 한도(90분)에서 빼고 차린다");
            CollectionAssert.AreEqual(Ids(1, 2), r.Participants);
            CollectionAssert.AreEqual(Ids(3), r.Dropped);
        }

        [Test]
        public void Dinner_SeatTileStoodOn_GuestPicksClearSeat()
        {
            // 쉬는 사람은 길을 비키지 않는다. 막은 자리 가운데 아무도 서 있지 않은 자리를 먼저 쥐어, 손님이 자리에 닿는다.
            var w = DinnerWorld(DinnerData(), people: 3);
            var r = Open(w, 1, 2);
            RunTo(w, At(1, 18) - 1);
            var first = w.Map.Seats.All.First(s => s.ReservedFor == null);
            var rester = C(w, 3);
            rester.Position = first.Tile;
            rester.Activity = Activity.Resting;
            RunTo(w, At(1, 18) + 1);
            RunUntil(w, () => r.Status != Talehold.Sim.Lord.OccasionStatus.Gathering);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Held, r.Status);
            Assert.Less(r.HeldTick, At(1, 18) + 90, "기다림 한도 전에 모두 닿았다");
            foreach (var id in Ids(1, 2))
                Assert.AreNotEqual(first.Tile, w.Map.Seats.Of(id).Tile, "사람이 선 칸의 자리는 쥐지 않는다");
        }

        [Test]
        public void Dinner_CanteenRebuilt_RepicksTable()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2);
            RunTo(w, At(1, 18) + 1);
            CollectionAssert.AreEqual(new[] { 0 }, r.Furniture);
            // 식당을 고쳐 지어 가구 순서가 바뀐다: 새 탁자가 맨 앞에 들어온다 (15.3 Rebuild).
            var map = w.Map.Def;
            map.Furniture.Insert(0, new FurniturePlacementDef { Type = "table", Pos = new[] { 7, 3 }, Place = "canteen" });
            w.Map.Seats.Rebuild(map, new[] { Table4 });
            w.Tick();
            CollectionAssert.AreEqual(new[] { 0 }, r.Furniture, "같은 규칙(맵 가구 순서로 첫 탁자)으로 다시 고른다");
            Assert.IsTrue(w.Map.Seats.All.Where(s => s.FurnitureIndex == 0).All(s => s.ReservedFor == r.Id), "새 첫 탁자를 막는다");
            Assert.IsTrue(w.Map.Seats.All.Where(s => s.FurnitureIndex == 1).All(s => !s.ReservedFor.HasValue), "옛 탁자는 푼다");
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Held);
            Assert.IsTrue(r.Participants.All(id => w.Map.Seats.Of(id)?.FurnitureIndex == 0), "손님은 새 탁자에 앉는다");
        }

        [Test]
        public void Dinner_CanteenLosesTable_CancelsCitingFacilityFact()
        {
            // 모이는 동안 장소에서 고를 가구가 사라지면 접는다. 계기는 그 시설의 바뀐 사실이다 (24.4 장소가 바뀌면).
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2);
            RunTo(w, At(1, 18) + 1);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Gathering, r.Status);
            var changed = w.Log.Record(w.Clock.Tick, LogType.Outcome, "FacilityMoved", 2, null);
            w.Map.Facilities.Find("canteen").LastChangeFact = changed.Id;
            var map = w.Map.Def;
            map.Furniture.Clear();
            w.Map.Seats.Rebuild(map, new[] { Table4 });
            w.Tick();
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Cancelled, r.Status);
            var cancelled = Facts(w).Last(e => e.SubType == Talehold.Sim.Lord.Occasions.CancelledKind);
            Assert.IsTrue(cancelled.Causes.Any(c => c.Entry == changed.Id && c.Kind == CauseKind.Trigger), "계기 = 시설 사실");
            Assert.IsTrue(cancelled.Causes.Any(c => c.Entry == r.CommandFact && c.Kind == CauseKind.Command), "원인 = 자리를 연 명령");
        }

        [Test]
        public void Dinner_BlockedSeat_CountsTurnedAway()
        {
            var data = DinnerData();
            var w = DinnerWorld(data);
            var canteen = w.Map.Facilities.Find("canteen");
            var decide = new Talehold.Sim.AI.DecisionSystem(data, new InteractionSystem(data));
            decide.Decide(w, C(w, 4), Talehold.Sim.AI.StartReason.Initial);
            Assert.AreEqual(0, canteen.TurnedAwayCount, "막기 전에는 자리가 있다");
            w.Map.Seats.Release(C(w, 4).Id);
            var r = Open(w, 1, 2);
            RunTo(w, At(1, 18) + 1);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionStatus.Gathering, r.Status);
            decide.Decide(w, C(w, 4), Talehold.Sim.AI.StartReason.Reevaluated);
            Assert.AreEqual(1, canteen.TurnedAwayCount, "막힌 자리 때문에 돌려보낸 사람도 turnedAway에 든다 (16.7)");
        }

        [Test]
        public void Dinner_Done_ReleasesSeats()
        {
            var w = DinnerWorld(DinnerData());
            var r = Open(w, 1, 2);
            RunUntil(w, () => r.Status == Talehold.Sim.Lord.OccasionStatus.Done);
            Assert.AreEqual(r.HeldTick + 70, w.Clock.Tick, "차려진 뒤 durationMinutes가 지나 끝난다");
            Assert.AreEqual(0, w.Map.Seats.BlockedBy(r.Id), "막기를 푼다");
            foreach (var id in r.Participants)
            {
                Assert.IsNull(w.Map.Seats.Of(id), "자리를 놓는다");
                var a = w.Characters.Get(id).Action;
                Assert.IsTrue(a == null || a.Completed || a.Def.Id != "S18_SceneDine", "자리 행동을 끝낸다");
            }
            Assert.IsTrue(w.Map.Seats.AnyFree("canteen", "Eating", C(w, 4).Id), "다른 사람이 다시 앉을 수 있다");
        }

        // ---------- 읽기 질의 (화면이 쓴다) ----------

        [Test]
        public void Occasions_UnavailableReason_ReturnsWhyKey()
        {
            var data = DinnerData();
            var w = DinnerWorld(data);
            var def = w.Occasions.Def("dinner");
            Assert.IsNull(Talehold.Sim.Lord.Occasions.UnavailableReason(w, def, C(w, 1)), "올 수 있으면 null");
            C(w, 1).Activity = Activity.Sleeping;
            Assert.AreEqual(Talehold.Sim.Lord.OccasionWhy.Asleep, Talehold.Sim.Lord.Occasions.UnavailableReason(w, def, C(w, 1)));
            C(w, 1).Injury = InjuryLevel.Severe;
            Assert.AreEqual(Talehold.Sim.Lord.OccasionWhy.Injured, Talehold.Sim.Lord.Occasions.UnavailableReason(w, def, C(w, 1)), "판정 순서: 부상이 잠보다 먼저");
            Assert.IsFalse(Talehold.Sim.Lord.Occasions.CanAttend(w, def, C(w, 1)), "CanAttend는 까닭 질의를 부른다");
            Assert.AreEqual(Talehold.Sim.Lord.OccasionWhy.NotActive, Talehold.Sim.Lord.Occasions.UnavailableReason(w, def, null), "없는 주민");

            var r = Open(w, 2, 3);
            RunTo(w, At(1, 18) + 1);
            Assert.AreEqual(Talehold.Sim.Lord.OccasionWhy.OtherOccasion, Talehold.Sim.Lord.Occasions.UnavailableReason(w, def, C(w, 2)), "모이는 중인 다른 자리에 있다");
            Assert.IsNull(Talehold.Sim.Lord.Occasions.UnavailableReason(w, def, C(w, 2), r), "그 자리 자신의 진행은 까닭으로 치지 않는다");
            foreach (var key in Talehold.Sim.Lord.OccasionWhy.All) StringAssert.StartsWith("occasion.why.", key);
        }

        [Test]
        public void Occasions_HostilePair_EitherDirection()
        {
            var w = DinnerWorld(DinnerData());
            var a = new CharacterId(1);
            var b = new CharacterId(2);
            Assert.IsFalse(Talehold.Sim.Lord.Occasions.HostilePair(w, a, b), "둘 다 라벨이 없으면 거짓");
            w.Relations.Get(b, a).Label = "hostile";
            Assert.IsTrue(Talehold.Sim.Lord.Occasions.HostilePair(w, a, b), "한 방향만 앙숙이어도 참");
            Assert.IsTrue(Talehold.Sim.Lord.Occasions.HostilePair(w, b, a), "순서와 상관없다");
            w.Relations.Get(b, a).Label = "friend";
            Assert.IsFalse(Talehold.Sim.Lord.Occasions.HostilePair(w, a, b), "lord.hostileLabels에 없는 라벨은 거짓");
            w.Relations.Get(a, b).Label = "nemesis";
            Assert.IsTrue(Talehold.Sim.Lord.Occasions.HostilePair(w, a, b));
        }
    }
}
