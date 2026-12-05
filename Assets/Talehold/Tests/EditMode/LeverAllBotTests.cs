using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>
    /// 봇 lever_all과 성주의 손잡이 지표 (24.15, 08 8.9, 24장 단계 1c).
    /// 세계는 인라인 정의로 만든다(LordDinnerTests와 같은 방식): 식당 한 곳(네 자리 탁자 하나), 주민 n명, 05:00 시작.
    /// 봇 시험은 기본 봇 대신 아무것도 하지 않는 안쪽 봇을 쓴다(직무·짓기 정의 없이 식탁만 본다).
    /// </summary>
    public class LeverAllBotTests
    {
        // ---------- 인라인 정의 ----------

        const string ChatJson = @"[
            { ""id"": ""chat"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""잡담"", ""importance"": 1, ""durationMinutes"": 10, ""cooldownHours"": 1,
              ""tendency"": { ""base"": 10 }, ""successChance"": 0.85,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 2 } ],
              ""failure"": [ { ""who"": ""selfToTarget"", ""axis"": ""affinity"", ""delta"": -2 } ] },
            { ""occasionOnly"": true,
              ""id"": ""table_talk"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""밥상 이야기"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 12,
              ""tendency"": { ""base"": 12 }, ""successChance"": 0.8,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 6 } ],
              ""failure"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -2 } ] }
        ]";

        /// <summary>사이가 나쁜 쌍만 고를 수 있는 화해: 늘 성공하고 호감이 오른다.</summary>
        const string MakeUpJson = @"[
            { ""id"": ""make_up"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""화해"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 0,
              ""condition"": ""relation(self, target).affinity <= -10"", ""tendency"": { ""base"": 10 }, ""successChance"": 1.0, ""fixedChance"": true,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 5 } ] }
        ]";

        /// <summary>사이가 나쁜 쌍만 고를 수 있는 언쟁: 늘 지고 호감이 내린다. 번지지 않는다.</summary>
        const string ArgueJson = @"[
            { ""id"": ""argue"", ""motion"": ""shout"", ""targetMotion"": ""shout"", ""name"": ""언쟁"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 0,
              ""condition"": ""relation(self, target).affinity <= -10"", ""tendency"": { ""base"": 10 }, ""successChance"": 0.0, ""fixedChance"": true,
              ""restoresSocialOnSuccess"": false,
              ""success"": [ { ""who"": ""both"", ""axis"": ""respect"", ""delta"": 4 } ],
              ""failure"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -6 } ] }
        ]";

        const string BalanceJson = @"{ ""lord"": { ""attentionMax"": 6, ""attentionStart"": 2, ""attentionPerDay"": 2, ""attentionHour"": 6,
            ""attentionAfterWave"": 1, ""refilledImportance"": 1, ""cancelledImportance"": 2, ""heldImportance"": 3, ""hostileLabels"": [""hostile"", ""nemesis""] },
            ""relations"": { ""labels"": [ { ""id"": ""hostile"", ""affinity"": [null, -20], ""importance"": 3 } ] },
            ""headless"": { ""leverAll"": { ""occasions"": [""dinner""] } } }";

        /// <summary>식탁: 2~4명, 18시, 식당 첫 탁자, 기다림 90분, 길이 70분, 대화 20분마다. 갈래 술(손님당 1).</summary>
        const string OccasionJson = @"[
            { ""id"": ""dinner"", ""labelKey"": ""occasion.dinner"", ""participants"": [2, 4], ""attention"": 1, ""dailyPerPerson"": 1,
              ""unavailableCategories"": [""breakdown""],
              ""gather"": { ""when"": ""hour"", ""hour"": 18, ""place"": ""canteen"", ""furniture"": ""table"", ""furnitureCount"": 1, ""perDay"": 1,
                          ""action"": ""S18_SceneDine"", ""timeoutMinutes"": 90, ""durationMinutes"": 70, ""talkEveryMinutes"": 20 },
              ""cost"": { ""foodPerGuest"": 2 },
              ""baseEffects"": [ ""guest.mood += 6 (1d)"" ],
              ""options"": [ { ""id"": ""drink"", ""drinkPerGuest"": 1, ""baseEffects"": [] } ] }
        ]";

        const string ActionsJson = @"[
            { ""id"": ""S18_SceneDine"", ""motion"": ""eat"", ""category"": ""scene"", ""base"": 0, ""labelKey"": ""action.scene.dine"",
              ""exec"": { ""kind"": ""stay"", ""activity"": ""Eating"", ""place"": ""occasion"", ""restore"": { ""hunger"": 40 }, ""mealAs"": ""canteen"" } }
        ]";

        const string EconomyJson = @"{ ""prices"": { ""food"": 3, ""drink"": 5 }, ""targetFoodStockDays"": 0,
            ""mealMethods"": [ { ""method"": ""canteen"", ""item"": ""meal"", ""moodFactor"": ""good_meal"" } ] }";

        const string ScheduleJson = @"{ ""variants"": { ""default"": [ { ""from"": 0, ""to"": 6, ""slot"": ""sleep"" }, { ""from"": 6, ""to"": 17, ""slot"": ""work"" }, { ""from"": 17, ""to"": 24, ""slot"": ""free"" } ] } }";

        static GameData Data(string interactions = ChatJson)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(BalanceJson),
                Interactions = JsonData.Parse<List<InteractionDef>>(interactions),
                Occasions = JsonData.Parse<List<OccasionDef>>(OccasionJson),
                Actions = JsonData.Parse<List<ActionDef>>(ActionsJson),
                Economy = JsonData.Parse<EconomyDef>(EconomyJson),
                Schedule = JsonData.Parse<ScheduleDef>(ScheduleJson),
            };
            data.MoodFactors.Add(new MoodFactorDef { Id = "good_meal", Name = "제대로 된 식사", Value = 3, DurationHours = 4 });
            var strings = new Dictionary<string, string>
            {
                ["occasion.dinner"] = "식탁", ["item.food"] = "식량", ["item.drink"] = "술", ["mood.event.occasion.dinner"] = "성주의 식탁에 불렸다",
                ["log.command.HoldOccasion.dinner"] = "성주가 {0:을/를} 저녁 식탁에 불렀다.", ["log.occasion.dinner.held"] = "{0:이/가} 성주의 식탁에 둘러앉았다.",
                ["log.occasion.Cancelled"] = "{0} 자리를 접었다.", ["log.lord.AttentionRefilled"] = "짬 {0}",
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

        static FurnitureDef Table4 => new FurnitureDef
        {
            Id = "table", Name = "식탁", Activities = { "Eating" },
            Seats =
            {
                new SeatDef { Offset = new[] { -1, 0 }, Facing = "E" }, new SeatDef { Offset = new[] { 1, 0 }, Facing = "W" },
                new SeatDef { Offset = new[] { 0, -1 }, Facing = "S" }, new SeatDef { Offset = new[] { 0, 1 }, Facing = "N" },
            },
        };

        /// <summary>식당 하나(네 자리 탁자 (3,3)), 주민 n명(아래 줄), 1일 05:00 시작. 모두 서로 호감 0.</summary>
        static World LordWorld(GameData data, ulong seed = 1UL, int people = 6)
        {
            const int width = 14, height = 7;
            var grid = new WalkableGrid(width, height, Enumerable.Repeat(true, width * height).ToArray());
            var map = new MapDef { Id = "lever_test", Size = new[] { width, height }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["canteen"] = new List<int[]> { new[] { 6, 3 } };
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" });
            var w = new World(seed, At(1, 5), RunPhase.Life, data.Balance.Log);
            w.AttachMap(map, new[] { Table4 }, new[] { new FacilityDef { Id = "canteen", Start = FacilityStarts.Built } });
            w.AttachEconomy(new Talehold.Sim.Economy.EconomyState(data.Economy, data.Balance.Log));
            Talehold.Sim.Economy.Silver.Mint(w.Economy.Treasury, 100);
            w.Economy.Stockpile.Food = 100;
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
            new LordSystem(data, inter).Register(w);
            w.Pipeline.Register(TickStage.Movement, new Talehold.Sim.Fortress.MovementSystem(data));
            return w;
        }

        /// <summary>아무 명령도 보내지 않는 안쪽 봇.</summary>
        sealed class NoBot : IBot
        {
            public string Name => "none";
            public void BeforeTick(World world) { }
        }

        static LeverAllBot Bot(GameData data) => new LeverAllBot(data, new NoBot());

        /// <summary>봇과 지표를 붙여 tick까지 돈다(러너와 같은 차례: 봇 → 틱 → 지표).</summary>
        static void Run(World w, IBot bot, long until, LeverMetrics lever = null)
        {
            while (w.Clock.Tick < until)
            {
                bot?.BeforeTick(w);
                w.Tick();
                lever?.AfterTick(w);
            }
        }

        static LeverMetrics Attach(GameData data, World w, RunMetrics m)
        {
            var lever = new LeverMetrics(data, w, m);
            w.Events.Subscribe(batch =>
            {
                foreach (var e in batch.OfType<FactRecorded>().Select(f => f.Entry)) lever.OnFact(w, e);
            });
            return lever;
        }

        static CharacterId[] Ids(params int[] ids) => ids.Select(i => new CharacterId(i)).ToArray();

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);

        // ---------- 봇 ----------

        [Test]
        public void LeverAllBot_SpendsAttentionEveryDay()
        {
            var data = Data();
            var w = LordWorld(data);
            var bot = Bot(data);
            Run(w, bot, At(3, 22));

            var held = w.Occasions.All;
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, held.Select(r => r.Day).ToArray(), "날마다 식탁 하나");
            Assert.IsTrue(held.All(r => r.AttentionPaid == 1), "짬은 식탁 값만큼");
            Assert.IsTrue(held.All(r => r.BookedTick % SimClock.MinutesPerDay == 6 * SimClock.MinutesPerHour + 1), "짬이 찬 뒤 06:01에 연다");
            Assert.IsTrue(held.All(r => r.Status == OccasionStatus.Done), "모두 끝까지 갔다: " + string.Join(",", held.Select(r => r.Status + "/" + string.Join("+", r.Dropped.Select(d => d.Value)))));
            Assert.IsTrue(w.Commands.History.All(h => h.Result.Accepted), "보낸 명령은 모두 받았다");
            CollectionAssert.IsEmpty(bot.Skips);
        }

        [Test]
        public void LeverAllBot_RotatesGuestsById()
        {
            var data = Data();
            var w = LordWorld(data);
            Run(w, Bot(data), At(3, 20));
            var guests = w.Occasions.All.Select(r => string.Join(",", r.Participants.Concat(r.Dropped).Select(id => id.Value).OrderBy(v => v))).ToArray(); // 보낸 명단 = 남은 명단 + 빠진 사람
            CollectionAssert.AreEqual(new[] { "1,2,3,4", "1,2,5,6", "3,4,5,6" }, guests, "지난번 마지막 사람 다음부터 최대 인원, 끝에 닿으면 처음으로");
        }

        [Test]
        public void LeverAllBot_UsesNoRng()
        {
            var data = Data();
            var withBot = LordWorld(data, 7UL);
            Run(withBot, Bot(data), At(2, 20));
            var sent = withBot.Commands.History.Select(h => (h.Command.EnqueuedTick, cmd: (HoldOccasionCommand)h.Command)).ToList();
            Assert.AreEqual(2, sent.Count);

            // 같은 시드의 세계에 같은 명령을 같은 틱에 손으로 넣는다.
            var byHand = LordWorld(data, 7UL);
            while (byHand.Clock.Tick < At(2, 20))
            {
                foreach (var s in sent.Where(s => s.EnqueuedTick == byHand.Clock.Tick))
                    byHand.Enqueue(new HoldOccasionCommand(s.cmd.Kind, s.cmd.Participants, option: s.cmd.Option));
                byHand.Tick();
            }
            Assert.AreEqual(StateHasher.HashText(byHand), StateHasher.HashText(withBot), "봇은 명령 말고 아무것도 바꾸지 않는다");
            foreach (RngStream stream in System.Enum.GetValues(typeof(RngStream)))
                Assert.AreEqual(byHand.Rng[stream].NextDouble(), withBot.Rng[stream].NextDouble(), $"{stream} 스트림을 뽑지 않았다");
        }

        [Test]
        public void LeverAllBot_CheckRejected_SkipsThatDay()
        {
            var data = Data();
            var w = LordWorld(data);
            w.Economy.Stockpile.Food = 0; // 창고도 시장도 비었다: err.no_food
            var bot = Bot(data);
            Run(w, bot, At(1, 7, 30));
            w.Economy.Stockpile.Food = 100; // 07:01이 지나 식량이 생겨도 그날은 다시 묻지 않는다
            Run(w, bot, At(1, 20));
            CollectionAssert.IsEmpty(w.Occasions.All, "거절된 날은 보내지 않는다");
            Assert.AreEqual(1, bot.Skips["err.no_food"], "그날 한 번만 물었다");
            Run(w, bot, At(2, 7));
            Assert.AreEqual(1, w.Occasions.All.Count, "다음 날은 다시 묻는다");
            Assert.AreEqual(2, w.Occasions.All[0].Day);
        }

        [Test]
        public void LeverAllBot_TooFewGuests_RetriesNextHour()
        {
            var data = Data();
            var w = LordWorld(data, people: 3);
            foreach (var c in w.Characters.All.Where(c => c.Id.Value >= 2)) c.Activity = Activity.Sleeping; // 06:01에는 한 사람만 깨어 있다
            var bot = Bot(data);
            Run(w, bot, At(1, 6, 30));
            CollectionAssert.IsEmpty(w.Occasions.All);
            Assert.AreEqual(1, bot.Skips[LeverAllBot.BelowMinSkip]);
            foreach (var c in w.Characters.All) c.Activity = Activity.Idle;
            Run(w, bot, At(1, 7, 30));
            Assert.AreEqual(1, w.Occasions.All.Count, "07:01에 다시 보고 연다");
            Assert.AreEqual(At(1, 7, 1), w.Occasions.All[0].BookedTick);
        }

        [Test]
        public void LeverAllBot_DrinkOnlyWhenCheckAccepts()
        {
            var data = Data();
            var w = LordWorld(data);
            var bot = Bot(data);
            Run(w, bot, At(1, 7));
            Assert.IsNull(w.Occasions.All[0].Option, "술이 없으면 갈래 없이");

            var fact = w.Log.Record(w.Clock.Tick, LogType.Economy, "TestStock", 1, null);
            w.Economy.Stockpile.Change(ItemIds.Drink, 10, fact.Id);
            Run(w, bot, At(2, 7));
            Assert.AreEqual(LeverAllBot.DrinkOption, w.Occasions.All[1].Option, "Check가 받으면 술 갈래");
        }

        [Test]
        public void Validator_LeverAllUnknownOccasion_Error()
        {
            List<string> Errors(GameData data)
            {
                var errors = new List<DataError>();
                Validator.Validate(data, errors);
                return errors.Where(e => e.Source == "balance.json" && e.Message.StartsWith("headless.leverAll")).Select(e => e.Message).ToList();
            }

            CollectionAssert.IsEmpty(Errors(Data()), "정의에 있는 종류만 있으면 오류가 없다");
            var bad = Data();
            bad.Balance.Headless.LeverAll.Occasions.Add("feast");
            var errors2 = Errors(bad);
            Assert.IsTrue(errors2.Any(m => m.Contains("자리 종류 'feast'가 없습니다")), string.Join("\n", errors2));
        }

        // ---------- 지표 ----------

        static void Open(World w, params int[] guests) => w.Enqueue(new HoldOccasionCommand("dinner", Ids(guests)));

        static Relation Rel(World w, int a, int b) => w.Relations.Get(new CharacterId(a), new CharacterId(b));

        /// <summary>그날 식탁(손님 1·2)이 그 상태가 될 때까지 돈다.</summary>
        static OccasionRecord DinnerUntil(World w, LeverMetrics lever, OccasionStatus status, int day)
        {
            Run(w, null, At(day, 6, 30), lever);
            Open(w, 1, 2);
            Run(w, null, At(day, 6, 31), lever);
            var r = w.Occasions.All.Last();
            Run(w, null, At(day, 18), lever);
            for (int i = 0; i < 400 && r.Status != status; i++) Run(w, null, w.Clock.Tick + 1, lever);
            Assert.AreEqual(status, r.Status);
            return r;
        }

        [Test]
        public void Metrics_DinnersToFriend_CountsSharedDinners()
        {
            var data = Data();
            var w = LordWorld(data, people: 2);
            var m = new RunMetrics();
            var lever = Attach(data, w, m);
            var first = DinnerUntil(w, lever, OccasionStatus.Done, 1);
            Assert.AreEqual(OccasionStatus.Done, first.Status);
            DinnerUntil(w, lever, OccasionStatus.Done, 2);
            // 둘째 식탁 뒤 한쪽 방향이 친구 문턱을 넘었다(라벨 정의 없이 손으로 둔다. 그 뒤에는 대화가 없어 라벨을 다시 계산하지 않는다).
            Rel(w, 1, 2).Label = "friend";
            lever.Finish(w);
            CollectionAssert.AreEqual(new[] { 2 }, m.DinnersToFriend, "함께 앉은 식탁 둘째에 닿았다");
            Assert.AreEqual(0, m.DinnersToFriendUnreached);
        }

        [Test]
        public void Metrics_DinnersToFriend_SkipsPairsNotStrangers()
        {
            var data = Data();
            var w = LordWorld(data, people: 2);
            Rel(w, 1, 2).Affinity.SetInitial(30f); // 처음 식탁에서 이미 가까운 쌍
            var m = new RunMetrics();
            var lever = Attach(data, w, m);
            DinnerUntil(w, lever, OccasionStatus.Done, 1);
            Rel(w, 1, 2).Label = "friend";
            lever.Finish(w);
            CollectionAssert.IsEmpty(m.DinnersToFriend, "낯선 쌍만 센다");
            Assert.AreEqual(0, m.DinnersToFriendUnreached, "센 쌍이 없으니 닿지 못한 쌍도 없다");

            var w2 = LordWorld(data, people: 2);
            var m2 = new RunMetrics();
            var lever2 = Attach(data, w2, m2);
            DinnerUntil(w2, lever2, OccasionStatus.Done, 1);
            lever2.Finish(w2);
            Assert.AreEqual(1, m2.DinnersToFriendUnreached, "낯선 쌍이 친구가 못 되면 닿지 못한 쌍");
        }

        [Test]
        public void Metrics_TableTalkByKind_CountsOnlyOccasionTalk()
        {
            var data = Data();
            var w = LordWorld(data, people: 4);
            var m = new RunMetrics();
            var lever = Attach(data, w, m);
            var r = DinnerUntil(w, lever, OccasionStatus.Done, 1);
            // 식탁 밖의 대화(L7 경로): 세지 않는다.
            new InteractionSystem(data).Interact(w, w.Characters.Get(new CharacterId(3)), w.Characters.Get(new CharacterId(4)));
            Run(w, null, w.Clock.Tick + 2, lever);

            var talks = Facts(w).Where(e => e.Type == LogType.Interaction).ToList();
            var atTable = talks.Where(e => e.Causes.Any(c => c.Entry == r.HeldFact)).ToList();
            Assert.Greater(atTable.Count, 0, "식탁의 대화가 났다");
            Assert.Greater(talks.Count, atTable.Count, "식탁 밖 대화도 났다");
            Assert.AreEqual(atTable.Count, m.TableTalk.Values.Sum(), "원인에 OccasionHeld가 있는 것만");
            var expected = atTable.GroupBy(e => e.SubType + (e.TextKey.EndsWith(".fail") ? ".fail" : ""))
                .ToDictionary(g => g.Key, g => g.Count());
            CollectionAssert.AreEquivalent(expected, m.TableTalk, "종류별, 성공·실패 따로");
            CollectionAssert.IsEmpty(m.TableTalkHostile, "사이가 나쁜 쌍이 없었다");
        }

        [Test]
        public void Metrics_HostileDinnerSplit_ComparesHeldAndDone()
        {
            RunMetrics Split(string interactions)
            {
                var data = Data(interactions);
                var w = LordWorld(data, people: 2);
                foreach (var (a, b) in new[] { (1, 2), (2, 1) })
                {
                    Rel(w, a, b).Affinity.SetInitial(-50f);
                    Rel(w, a, b).Label = "hostile";
                }
                var m = new RunMetrics();
                var lever = Attach(data, w, m);
                DinnerUntil(w, lever, OccasionStatus.Done, 1);
                lever.Finish(w);
                Assert.Greater(m.TableTalkHostile.Values.Sum(), 0, "사이가 나쁜 쌍의 대화로 센다");
                return m;
            }

            var up = Split(MakeUpJson);
            Assert.AreEqual((1, 0, 0), (up.HostileUp, up.HostileDown, up.HostileSame), "화해만 나면 오른다");
            var down = Split(ArgueJson);
            Assert.AreEqual((0, 1, 0), (down.HostileUp, down.HostileDown, down.HostileSame), "언쟁만 지면 내린다");
        }

        [Test]
        public void Metrics_CanteenGrowDay_FirstLevelUp()
        {
            var data = Data();
            var w = LordWorld(data, people: 2);
            var m = new RunMetrics();
            var lever = Attach(data, w, m);
            Run(w, null, At(2, 3), lever);
            Assert.AreEqual(-1, m.PlaceGrowDay["canteen"], "아직 오르지 않았다");
            w.Map.Facilities.Find("canteen").Level++;
            Run(w, null, At(2, 4), lever);
            Assert.AreEqual(2, m.PlaceGrowDay["canteen"], "처음 오른 날");
            w.Map.Facilities.Find("canteen").Level++;
            Run(w, null, At(3, 4), lever);
            Assert.AreEqual(2, m.PlaceGrowDay["canteen"], "처음 오른 날만 남긴다");
        }

        [Test]
        public void Metrics_Collect_DoesNotChangeStateHash()
        {
            var data = Data();
            var watched = LordWorld(data, 3UL);
            var m = new RunMetrics();
            var lever = Attach(data, watched, m);
            Run(watched, Bot(data), At(2, 21), lever);
            lever.Finish(watched);
            Assert.Greater(m.OccasionsHeld.Values.Sum(), 0, "지표가 실제로 셌다");

            var plain = LordWorld(data, 3UL);
            Run(plain, Bot(data), At(2, 21));
            Assert.AreEqual(StateHasher.HashText(plain), StateHasher.HashText(watched), "지표는 세계를 읽기만 한다");
        }
    }
}
