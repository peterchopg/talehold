using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;
using Talehold.Sim.Social;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>
    /// 자리 사건 엔진과 식탁의 술 갈래 (24장 단계 2a, 24.4 자리 사건 엔진의 규칙, 24.11, 24.18).
    /// 세계는 LordDinnerTests와 같은 인라인 정의다: 식당 한 곳(네 자리 탁자 하나), 주민 넷. 자리 사건은 시험마다 인라인 스토리렛.
    /// </summary>
    public class LordOccasionStoryletTests
    {
        // ---------- 인라인 정의 ----------

        const string BalanceJson = @"{ ""lord"": { ""attentionMax"": 6, ""attentionStart"": 4, ""attentionPerDay"": 2, ""attentionHour"": 6,
            ""attentionAfterWave"": 1, ""refilledImportance"": 1, ""cancelledImportance"": 2, ""heldImportance"": 3, ""hostileLabels"": [""hostile"", ""nemesis""] } }";

        /// <summary>식탁: 2~4명, 18시, 대화 없음(자리 사건만 보려고), 바탕 효과 기분 +6, 갈래 drink(손님당 술 1).</summary>
        const string OccasionJson = @"[
            { ""id"": ""dinner"", ""labelKey"": ""occasion.dinner"", ""participants"": [2, 4], ""attention"": 1, ""dailyPerPerson"": 1,
              ""unavailableCategories"": [""breakdown""],
              ""gather"": { ""when"": ""hour"", ""hour"": 18, ""place"": ""canteen"", ""furniture"": ""table"", ""furnitureCount"": 1, ""perDay"": 1,
                          ""action"": ""S18_SceneDine"", ""timeoutMinutes"": 90, ""durationMinutes"": 70, ""talkEveryMinutes"": 0 },
              ""cost"": { ""foodPerGuest"": 2 },
              ""baseEffects"": [ ""guest.mood += 6 (1d)"" ],
              ""options"": [ { ""id"": ""drink"", ""drinkPerGuest"": 1, ""baseEffects"": [] } ] }
        ]";

        const string ActionsJson = @"[
            { ""id"": ""S18_SceneDine"", ""motion"": ""eat"", ""category"": ""scene"", ""base"": 0, ""labelKey"": ""action.scene.dine"",
              ""exec"": { ""kind"": ""stay"", ""activity"": ""Eating"", ""place"": ""occasion"", ""restore"": { ""hunger"": 40 }, ""mealAs"": ""canteen"" } }
        ]";

        const string EconomyJson = @"{ ""prices"": { ""food"": 3, ""drink"": 4 }, ""targetFoodStockDays"": 0,
            ""mealMethods"": [ { ""method"": ""canteen"", ""item"": ""meal"", ""moodFactor"": ""good_meal"" } ] }";

        const string ScheduleJson = @"{ ""variants"": { ""default"": [ { ""from"": 0, ""to"": 6, ""slot"": ""sleep"" }, { ""from"": 6, ""to"": 17, ""slot"": ""work"" }, { ""from"": 17, ""to"": 24, ""slot"": ""free"" } ] } }";

        const string TraitsJson = @"[
            { ""id"": ""proud"", ""name"": ""자존심"", ""recognition"": 1 },
            { ""id"": ""honorable"", ""name"": ""명예 중시"", ""recognition"": 0.5 },
            { ""id"": ""teetotaler"", ""name"": ""금주가"" }
        ]";

        const string MemoriesJson = @"[
            { ""id"": ""Insulted"", ""name"": ""모욕당함"", ""emotion"": -25, ""strength"": 50 },
            { ""id"": ""Overlooked"", ""name"": ""불리지 못함"", ""emotion"": -20, ""strength"": 40 }
        ]";

        const string LifeMemoriesJson = @"[
            { ""id"": ""Comforted"", ""name"": ""위로받음"", ""emotion"": 20, ""strength"": 40 },
            { ""id"": ""LearnedFrom"", ""name"": ""배움"", ""emotion"": 20, ""strength"": 50 },
            { ""id"": ""GiftReceived"", ""name"": ""선물받음"", ""emotion"": 15, ""strength"": 30 },
            { ""id"": ""FoughtTogether"", ""name"": ""함께 싸움"", ""emotion"": 15, ""strength"": 40 }
        ]";

        const string MotivesJson = @"[
            { ""id"": ""grudge"", ""subject"": ""resident"", ""name"": ""앙금"" },
            { ""id"": ""worry"", ""subject"": ""resident"", ""name"": ""걱정"" },
            { ""id"": ""grief"", ""subject"": ""resident"", ""name"": ""슬픔"" }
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

        /// <summary>정의와 스토리렛(배열 JSON). 검증기를 돌려 파싱하고, 스토리렛·갈래의 검증 오류가 없음을 확인한다.</summary>
        static GameData Data(string storylets = "[]", bool strict = true, List<StoryletDef> real = null)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(BalanceJson),
                Occasions = JsonData.Parse<List<OccasionDef>>(OccasionJson),
                Actions = JsonData.Parse<List<ActionDef>>(ActionsJson),
                Economy = JsonData.Parse<EconomyDef>(EconomyJson),
                Schedule = JsonData.Parse<ScheduleDef>(ScheduleJson),
                Traits = JsonData.Parse<List<TraitDef>>(TraitsJson),
                Memories = JsonData.Parse<List<MemoryDef>>(MemoriesJson),
            };
            data.Storylets.AddRange(JsonData.Parse<List<StoryletDef>>(storylets));
            if (real != null) // 실제 자리 사건 정의가 읽는 기억·동기·직무 (단계 2b)
            {
                data.Storylets.AddRange(real);
                data.Memories.AddRange(JsonData.Parse<List<MemoryDef>>(LifeMemoriesJson));
                data.Motives = JsonData.Parse<List<MotiveDef>>(MotivesJson);
                data.Jobs = new List<JobDef> { new JobDef { Id = "smith", Name = "대장장이", Skill = "craft" } };
            }
            data.MoodFactors.Add(new MoodFactorDef { Id = "good_meal", Name = "제대로 된 식사", Value = 3, DurationHours = 4 });
            var strings = new Dictionary<string, string>
            {
                ["occasion.dinner"] = "식탁", ["occasion.dinner.drink"] = "술을 곁들인다", ["item.food"] = "식량", ["item.drink"] = "술",
                ["mood.event.occasion.dinner"] = "성주의 식탁에 불렸다",
                ["log.command.HoldOccasion.dinner"] = "성주가 {0:을/를} 저녁 식탁에 불렀다.", ["log.occasion.dinner.held"] = "{0:이/가} 성주의 식탁에 둘러앉았다.",
                ["log.occasion.Cancelled"] = "{0} 자리를 접었다.", ["log.economy.StockpileBought"] = "{0} {1} 샀다 ({2})",
            };
            foreach (var s in data.Storylets) strings["story." + s.Id] = s.Id;
            data.Languages["ko"] = new Talehold.Data.Text.Strings(strings);
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            if (strict)
            {
                // 시설·가구 정의는 세계에만 붙이므로 자리의 장소 오류는 보지 않는다. 스토리렛과 갈래만 본다
                var mine = errors.Where(e => e.Source == "storylets" || (e.Source == "occasions.json" && e.Message.Contains("갈래"))).Select(e => e.ToString()).ToList();
                CollectionAssert.IsEmpty(mine, "시험 정의의 스토리렛·자리 검증 오류");
            }
            return data;
        }

        static List<string> StoryletErrors(GameData data)
        {
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return errors.Where(e => e.Source == "storylets").Select(e => e.ToString()).ToList();
        }

        static long At(int day, int hour, int minute = 0) => (day - 1) * (long)SimClock.MinutesPerDay + hour * SimClock.MinutesPerHour + minute;

        /// <summary>LordDinnerTests.DinnerWorld와 같은 세계(대화 없이). 주민 people명, 1일 17시 시작.</summary>
        static World World(GameData data, ulong seed = 1UL, int people = 4)
        {
            const int width = 10, height = 7;
            var grid = new WalkableGrid(width, height, Enumerable.Repeat(true, width * height).ToArray());
            var map = new MapDef { Id = "occasion_storylet_test", Size = new[] { width, height }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["canteen"] = new List<int[]> { new[] { 6, 3 } };
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" });
            var w = new World(seed, At(1, 17), Talehold.Sim.Run.RunPhase.Life, data.Balance.Log);
            w.AttachMap(map, new[] { Table4 }, new[] { new FacilityDef { Id = "canteen", Start = FacilityStarts.Built } });
            w.AttachEconomy(new Talehold.Sim.Economy.EconomyState(data.Economy, data.Balance.Log));
            Talehold.Sim.Economy.Silver.Mint(w.Economy.Treasury, 100);
            w.Economy.Stockpile.Food = 40;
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

        static CharacterId[] Ids(params int[] ids) => ids.Select(i => new CharacterId(i)).ToArray();

        static Character C(World w, int id) => w.Characters.Get(new CharacterId(id));

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);

        static List<LogEntry> Stories(World w) => Facts(w).Where(e => e.Type == LogType.Storylet).ToList();

        static CommandResult Hold(World w, string option, params int[] guests)
        {
            w.Enqueue(new HoldOccasionCommand("dinner", Ids(guests), option: option));
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        /// <summary>식탁을 열고 차려져 9단계를 지날 때까지 돈다. 그 자리 기록.</summary>
        static OccasionRecord Dine(World w, string option = null, params int[] guests)
        {
            var result = Hold(w, option, guests);
            Assert.IsTrue(result.Accepted, result.ErrorKey);
            var r = w.Occasions.All.Last();
            for (int i = 0; i < 400 && !r.BaseApplied; i++) w.Tick();
            Assert.IsTrue(r.BaseApplied, "한도 안에 차려지지 않았다");
            return r;
        }

        static void RunTo(World w, long tick)
        {
            while (w.Clock.Tick < tick) w.Tick();
        }

        static void Hostile(World w, int a, int b, float affinity = -50f)
        {
            w.Relations.Get(new CharacterId(a), new CharacterId(b)).Affinity.SetInitial(affinity);
            w.Relations.Get(new CharacterId(b), new CharacterId(a)).Affinity.SetInitial(affinity);
        }

        static bool HasBaseMood(Character c) => c.MoodFactors.Has("event.occasion.dinner");

        static double Eval(World w, GameData data, string expr, Character self = null, IReadOnlyDictionary<string, Character> roles = null, List<SourceRef> sources = null)
        {
            var ctx = new StoryletContext(w, data, roles ?? new Dictionary<string, Character>(), self);
            return DslEvaluator.Number(DslParser.Parse(expr), ctx, sources);
        }

        /// <summary>앙숙 쌍: 앞 배역은 누구나, 뒤 배역은 앞 배역과 호감 −20 이하.</summary>
        const string PairStorylet = @"[
            { ""id"": ""t_pair"", ""category"": ""relationship"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
              ""roles"": [ { ""name"": ""a"" }, { ""name"": ""b"", ""filter"": ""relation(a, self).affinity <= -20"" } ],
              ""weight"": 1, ""cooldownDays"": 1, ""effects"": [ ""a.stress += 5"" ], ""log"": { ""importance"": 3 } }
        ]";

        // ---------- 배역 ----------

        [Test]
        public void OccasionStorylet_BindsOnlyParticipants()
        {
            var w = World(Data(PairStorylet));
            Hostile(w, 1, 4); // 앙숙은 부르지 않은 4번과만
            Dine(w, null, 1, 2, 3);
            CollectionAssert.IsEmpty(Stories(w), "참석하지 않은 사람은 배역이 되지 않는다(from 기본 participants)");

            var w2 = World(Data(PairStorylet));
            Hostile(w2, 1, 4);
            var r = Dine(w2, null, 1, 2, 4);
            var story = Stories(w2).Single();
            CollectionAssert.AreEqual(Ids(1, 4), story.Actors);
            Assert.IsTrue(story.Actors.All(id => r.Participants.Contains(id)));
        }

        [Test]
        public void OccasionStorylet_FromAll_BindsNonParticipant()
        {
            var w = World(Data(@"[
                { ""id"": ""t_outsider"", ""category"": ""personal"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                  ""roles"": [ { ""name"": ""o"", ""from"": ""all"", ""filter"": ""attended(self, 'dinner', 5) == 0"" } ],
                  ""weight"": 1, ""cooldownDays"": 1, ""effects"": [ ""o.stress += 1"" ], ""log"": { ""importance"": 3 } }
            ]"));
            Dine(w, null, 1, 2);
            CollectionAssert.AreEqual(Ids(3), Stories(w).Single().Actors, "부르지 않은 사람 가운데 CharacterId가 가장 작은 사람");
        }

        [Test]
        public void OccasionStorylet_Bind_BacktracksToFindPair()
        {
            var w = World(Data(PairStorylet));
            Hostile(w, 2, 3); // 1번을 앞 배역으로 먼저 놓으면 뒤 배역이 없다
            Dine(w, null, 1, 2, 3);
            CollectionAssert.AreEqual(Ids(2, 3), Stories(w).Single().Actors, "되짚어 맞는 첫 조합을 찾는다");
        }

        [Test]
        public void OccasionStorylet_Bind_UsesNoRng()
        {
            // 배역이 셋인 사건과 하나인 사건: 묶기가 난수를 쓰지 않으면 둘 다 고르기 한 번만 뽑는다.
            string three = @"[ { ""id"": ""t_three"", ""category"": ""relationship"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                ""roles"": [ { ""name"": ""a"" }, { ""name"": ""b"" }, { ""name"": ""c"" } ], ""weight"": 1, ""cooldownDays"": 1,
                ""effects"": [ ""a.stress += 1"" ], ""log"": { ""importance"": 3 } } ]";
            string one = three.Replace(@", { ""name"": ""b"" }, { ""name"": ""c"" }", "");
            var a = World(Data(three), 7UL);
            var b = World(Data(one), 7UL);
            Dine(a, null, 1, 2, 3);
            Dine(b, null, 1, 2, 3);
            Assert.AreEqual(1, Stories(a).Count);
            Assert.AreEqual(1, Stories(b).Count);
            Assert.AreEqual(b.Rng[RngStream.Events].NextDouble(), a.Rng[RngStream.Events].NextDouble(), "같은 수의 난수를 뽑았다");
        }

        [Test]
        public void OccasionStorylet_Cooldown_PerRoleHolds()
        {
            var data = Data(@"[ { ""id"": ""t_first"", ""category"": ""personal"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                ""roles"": [ { ""name"": ""x"", ""priority"": ""self.recognition"" } ], ""weight"": 1,
                ""cooldownDays"": 3, ""cooldownScope"": ""perRole:x"", ""effects"": [ ""x.stress += 1"" ], ""log"": { ""importance"": 3 } } ]");
            var w = World(data);
            C(w, 1).Traits.Add("proud"); // 우선이 높아 먼저 묶인다
            Dine(w, null, 1, 2);
            RunTo(w, At(2, 12));
            Dine(w, null, 1, 2);
            var stories = Stories(w);
            Assert.AreEqual(2, stories.Count);
            CollectionAssert.AreEqual(Ids(1), stories[0].Actors);
            CollectionAssert.AreEqual(Ids(2), stories[1].Actors, "1번은 배역 쿨다운에 걸려 다음 후보가 맡는다");
        }

        // ---------- 고르기와 바탕 효과 ----------

        [Test]
        public void OccasionStorylet_NoMatch_BaseEffectsOnly()
        {
            string never = @"[ { ""id"": ""t_proud"", ""category"": ""personal"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                ""roles"": [ { ""name"": ""x"", ""filter"": ""has(self, 'proud')"" } ], ""weight"": 1, ""cooldownDays"": 1,
                ""effects"": [ ""x.stress += 1"" ], ""log"": { ""importance"": 3 } } ]";
            var a = World(Data(never), 3UL);
            var b = World(Data(), 3UL);
            var ra = Dine(a, null, 1, 2, 3);
            var rb = Dine(b, null, 1, 2, 3);
            CollectionAssert.IsEmpty(Stories(a));
            foreach (var id in ra.Participants) Assert.IsTrue(HasBaseMood(a.Characters.Get(id)), "바탕 효과는 그대로");
            RunTo(a, At(2, 6));
            RunTo(b, At(2, 6));
            Assert.AreEqual(Talehold.Sim.Run.StateHasher.HashText(b), Talehold.Sim.Run.StateHasher.HashText(a), "맞는 자리 사건이 없으면 단계 1b와 같은 상태");
        }

        [Test]
        public void OccasionStorylet_ReplacesBase_SkipsBaseEffects()
        {
            var w = World(Data(@"[ { ""id"": ""t_replace"", ""category"": ""relationship"", ""replacesBase"": true,
                ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                ""roles"": [ { ""name"": ""x"" } ], ""weight"": 1, ""cooldownDays"": 1, ""effects"": [ ""x.mood -= 2 (1d)"" ], ""log"": { ""importance"": 3 } } ]"));
            var r = Dine(w, null, 1, 2);
            Assert.AreEqual(1, Stories(w).Count);
            foreach (var id in r.Participants) Assert.IsFalse(HasBaseMood(w.Characters.Get(id)), "바탕 효과를 건너뛴다");
            Assert.IsTrue(C(w, 1).MoodFactors.Has("event.t_replace"), "자리 사건의 효과는 적용한다");
        }

        [Test]
        public void OccasionStorylet_Cause_PointsToHeldFact()
        {
            var w = World(Data(PairStorylet));
            Hostile(w, 1, 2);
            var r = Dine(w, null, 1, 2);
            var story = Stories(w).Single();
            var link = story.Causes.Single(c => c.Entry == r.HeldFact);
            Assert.AreEqual(CauseKind.Trigger, link.Kind, "계기 = OccasionHeld (24.12)");
            Assert.IsTrue(C(w, 1).StressTrack.Ledger.Items.Any(i => i.Entry == story.Id), "효과의 원인 = 사건 사실");
            Assert.AreEqual("T0", story.TextArgs.Last(), "문구 끝에 OccasionHeld의 첫 참석자 이름(onFact와 같은 꼴)");
        }

        const string TwoChoices = @"[
            { ""id"": ""t_a"", ""category"": ""relationship"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
              ""roles"": [ { ""name"": ""x"" } ], ""weight"": 1, ""effects"": [ ""x.stress += 1"" ], ""cooldownDays"": 1, ""log"": { ""importance"": 3 } },
            { ""id"": ""t_b"", ""category"": ""relationship"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
              ""roles"": [ { ""name"": ""x"" }, { ""name"": ""y"" } ], ""weight"": 1, ""effects"": [ ""y.stress += 1"" ], ""cooldownDays"": 1, ""log"": { ""importance"": 3 } }
        ]";

        [Test]
        public void OccasionStorylet_SameSeed_SameEvent()
        {
            var picked = new HashSet<string>();
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var a = World(Data(TwoChoices), seed);
                var b = World(Data(TwoChoices), seed);
                Dine(a, null, 1, 2, 3);
                Dine(b, null, 1, 2, 3);
                var sa = Stories(a).Single();
                var sb = Stories(b).Single();
                Assert.AreEqual(sb.SubType, sa.SubType, $"시드 {seed}: 같은 사건");
                CollectionAssert.AreEqual(sb.Actors, sa.Actors, $"시드 {seed}: 같은 배역");
                picked.Add(sa.SubType);
            }
            Assert.AreEqual(2, picked.Count, "후보 둘 가운데 weight로 고른다(시드마다 갈린다)");
        }

        [Test]
        public void OccasionStorylet_DifferentTraits_DifferentEvents()
        {
            string json = @"[
                { ""id"": ""t_proud"", ""category"": ""personal"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                  ""roles"": [ { ""name"": ""x"", ""filter"": ""has(self, 'proud')"" } ], ""weight"": 1, ""cooldownDays"": 1, ""effects"": [ ""x.stress += 1"" ], ""log"": { ""importance"": 3 } },
                { ""id"": ""t_dry"", ""category"": ""personal"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                  ""roles"": [ { ""name"": ""x"", ""filter"": ""has(self, 'teetotaler')"" } ], ""weight"": 1, ""cooldownDays"": 1, ""effects"": [ ""x.stress += 1"" ], ""log"": { ""importance"": 3 } }
            ]";
            var a = World(Data(json));
            C(a, 1).Traits.Add("proud");
            Dine(a, null, 1, 2);
            var b = World(Data(json));
            C(b, 1).Traits.Add("teetotaler");
            Dine(b, null, 1, 2);
            Assert.AreEqual("t_proud", Stories(a).Single().SubType);
            Assert.AreEqual("t_dry", Stories(b).Single().SubType, "같은 식탁·같은 시드라도 성격이 다르면 다른 사건");
        }

        [Test]
        public void OccasionStorylet_OptionMismatch_NotCandidate()
        {
            var data = Data(@"[ { ""id"": ""t_drink"", ""category"": ""relationship"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"", ""option"": ""drink"" },
                ""roles"": [ { ""name"": ""x"" } ], ""weight"": 1, ""cooldownDays"": 1, ""effects"": [ ""x.stress += 1"" ], ""log"": { ""importance"": 3 } } ]");
            var w = World(data);
            Dine(w, null, 1, 2);
            CollectionAssert.IsEmpty(Stories(w), "갈래 drink의 사건은 술 없는 식탁에서 후보가 아니다");
            var d = World(data);
            d.Economy.Market.Deposit(d, new CharacterId(4), ItemIds.Drink, 4);
            Dine(d, "drink", 1, 2);
            Assert.AreEqual("t_drink", Stories(d).Single().SubType, "술을 올린 식탁에서는 후보");
        }

        [Test]
        public void OccasionStorylet_LeaveOccasion_GuestLeavesTable()
        {
            var w = World(Data(@"[ { ""id"": ""t_leave"", ""category"": ""relationship"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                ""roles"": [ { ""name"": ""x"" } ], ""weight"": 1, ""cooldownDays"": 1, ""effects"": [ ""leaveOccasion(x)"" ], ""log"": { ""importance"": 3 } } ]"));
            var r = Dine(w, null, 1, 2, 3);
            CollectionAssert.AreEqual(Ids(1), r.Left, "1번이 자리를 떴다");
            CollectionAssert.AreEqual(Ids(1, 2, 3), r.Participants, "명단에는 남는다");
            Assert.IsTrue(C(w, 1).Action.Completed, "자리 행동을 끝냈다");
            Assert.IsNull(w.Map.Seats.Of(new CharacterId(1)), "자리를 놓았다");
            Assert.IsTrue(HasBaseMood(C(w, 1)), "받은 바탕 효과는 되돌리지 않는다");
            for (int i = 0; i < 200 && r.Status == OccasionStatus.Held; i++) w.Tick();
            Assert.AreEqual(OccasionStatus.Done, r.Status, "남은 사람으로 자리는 끝까지 간다");
        }

        [Test]
        public void OccasionStorylet_NotInvited_RecognitionSeeker()
        {
            var data = Data(@"[ { ""id"": ""t_overlooked"", ""category"": ""personal"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                ""roles"": [ { ""name"": ""o"", ""from"": ""all"",
                  ""filter"": ""self.recognition >= 0.5 && attended(self, 'dinner', 5) == 0 && othersAttended(self, 'dinner', 5) >= 3"",
                  ""priority"": ""self.recognition"" } ],
                ""weight"": 2, ""cooldownDays"": 3, ""cooldownScope"": ""perRole:o"",
                ""effects"": [ ""o.mood -= 6 (2d)"", ""o.loyalty -= 2"", ""addMemory(o, 'Overlooked')"" ], ""log"": { ""importance"": 3 } } ]");
            var w = World(data);
            C(w, 4).Traits.Add("proud");
            C(w, 1).Traits.Add("proud"); // 손님이라 불리지 않은 사람이 아니다
            Dine(w, null, 1, 2, 3);
            var story = Stories(w).Single();
            CollectionAssert.AreEqual(Ids(4), story.Actors, "인정을 바라는데 불리지 않은 4번");
            Assert.IsTrue(C(w, 4).Memories.Items.Any(m => m.Type == "Overlooked"));
            Assert.IsTrue(C(w, 4).MoodFactors.Has("event.t_overlooked"));

            var plain = World(data);
            Dine(plain, null, 1, 2, 3);
            CollectionAssert.IsEmpty(Stories(plain), "인정 욕구가 없으면 불리지 않아도 일어나지 않는다");
        }

        // ---------- 어휘 (24.11) ----------

        [Test]
        public void Dsl_Attended_CountsCurrentOccasion()
        {
            var w = World(Data(@"[ { ""id"": ""t_now"", ""category"": ""personal"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                ""roles"": [ { ""name"": ""x"", ""filter"": ""attended(self, 'dinner', 1) == 1"" } ], ""weight"": 1, ""cooldownDays"": 1,
                ""effects"": [ ""x.stress += 1"" ], ""log"": { ""importance"": 3 } } ]"));
            Dine(w, null, 1, 2);
            Assert.AreEqual(1, Stories(w).Count, "지금 처리 중인 자리도 센다(이미 차려졌다)");
        }

        [Test]
        public void Dsl_OthersAttended_CountsRecentOccasions()
        {
            var data = Data();
            var w = World(data);
            var first = Dine(w, null, 1, 2, 3);
            RunTo(w, At(2, 12));
            Dine(w, null, 1, 2);
            Assert.AreEqual(5.0, Eval(w, data, "othersAttended(self, 'dinner', 5)", C(w, 4)), "3 + 2");
            Assert.AreEqual(3.0, Eval(w, data, "othersAttended(self, 'dinner', 5)", C(w, 1)), "자기는 뺀다: 2 + 1");
            Assert.AreEqual(2.0, Eval(w, data, "othersAttended(self, 'dinner', 1)", C(w, 4)), "오늘(1일 범위)만");
            Assert.AreEqual(2.0, Eval(w, data, "attended(self, 'dinner', 5)", C(w, 1)));
            Assert.AreEqual(0.0, Eval(w, data, "attended(self, 'dinner', 5, 'drink')", C(w, 1)), "갈래를 주면 그 갈래만");

            var sources = new List<SourceRef>();
            var ctx = new StoryletContext(w, data, new Dictionary<string, Character>(), C(w, 4));
            DslEvaluator.Test(DslParser.Parse("othersAttended(self, 'dinner', 5) >= 3"), ctx, sources);
            var latest = w.Occasions.All.Last().HeldFact;
            Assert.IsTrue(sources.Any(s => s.Key == latest.Value), "출처 = 가장 최근 센 자리의 OccasionHeld");
            Assert.AreNotEqual(first.HeldFact, latest);
        }

        [Test]
        public void Dsl_Recognition_SumsTraitField()
        {
            var data = Data();
            var w = World(data);
            C(w, 1).Traits.Add("proud");
            C(w, 1).Traits.Add("honorable");
            C(w, 2).Traits.Add("teetotaler");
            Assert.AreEqual(1.5, Eval(w, data, "self.recognition", C(w, 1)), 1e-9);
            Assert.AreEqual(0.0, Eval(w, data, "self.recognition", C(w, 2)), "recognition 없는 특성은 0");
        }

        [Test]
        public void Dsl_DaysSinceBetween_FindsPairFact()
        {
            var data = Data();
            var w = World(data);
            var pair = w.Log.Record(0, LogType.Outcome, "Backstory", 3, Ids(1, 2));
            w.Log.Record(w.Clock.Tick, LogType.Outcome, "Backstory", 3, Ids(1, 3)); // 다른 쌍은 보지 않는다
            double expected = (w.Clock.Tick - 0) / (double)SimClock.MinutesPerDay;
            var roles = new Dictionary<string, Character> { ["a"] = C(w, 1), ["b"] = C(w, 2) };
            var sources = new List<SourceRef>();
            Assert.AreEqual(expected, Eval(w, data, "daysSinceBetween(a, b, 'Backstory')", null, roles, sources), 1e-9);
            Assert.IsTrue(sources.Any(s => s.Type == SourceType.Fact && s.Key == pair.Id.Value), "출처 = 그 쌍의 사실");
        }

        [Test]
        public void Dsl_DaysSinceBetween_NoFact_Returns9999()
        {
            var data = Data();
            var w = World(data);
            w.Log.Record(0, LogType.Outcome, "Backstory", 3, Ids(1, 3));
            var roles = new Dictionary<string, Character> { ["a"] = C(w, 1), ["b"] = C(w, 2) };
            Assert.AreEqual(9999.0, Eval(w, data, "daysSinceBetween(a, b, 'Backstory')", null, roles));
        }

        // ---------- 술 갈래 (24.5) ----------

        [Test]
        public void Dinner_Drink_NoTavern_RejectsNoDrink()
        {
            var w = World(Data());
            var result = Hold(w, "drink", 1, 2);
            Assert.IsFalse(result.Accepted);
            Assert.AreEqual("err.no_drink", result.ErrorKey, "창고에도 시장에도 술이 없다");
            Assert.AreEqual("err.unknown_option", Hold(w, "wine", 1, 2).ErrorKey, "없는 갈래");
        }

        [Test]
        public void Dinner_Drink_Accepted_PaysDrink()
        {
            var w = World(Data());
            w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Drink, 5);
            int silver = w.Economy.Treasury.Balance;
            var result = Hold(w, "drink", 1, 2, 3);
            Assert.IsTrue(result.Accepted, result.ErrorKey);
            var r = w.Occasions.All.Last();
            Assert.AreEqual("drink", r.Option);
            Assert.AreEqual(3, r.DrinkPaid, "손님 셋 × 술 1");
            Assert.AreEqual(2, w.Economy.Market.Stock(ItemIds.Drink), "모자란 술은 시장에서 샀다");
            Assert.AreEqual(0, w.Economy.Stockpile.Count(ItemIds.Drink), "산 술은 창고를 거쳐 냈다");
            Assert.AreEqual(silver - 12, w.Economy.Treasury.Balance, "술 값 4 × 3");
            var bought = Facts(w).Where(e => e.SubType == "StockpileBought").ToList();
            Assert.AreEqual(1, bought.Count, "식량은 창고에 있어 술만 샀다");
            Assert.AreEqual(r.CommandFact, bought[0].Causes.Single().Entry, "원인 = 명령 사실");
            Assert.AreEqual("3", w.Log.Get(r.CommandFact).TextArgs[3], "명령 사실의 문구 인자 {3} = 술");
        }

        [Test]
        public void Dinner_Drink_Cancelled_RefundsDrink()
        {
            var data = Data();
            var w = World(data);
            w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Drink, 5);
            Assert.IsTrue(Hold(w, "drink", 1, 2).Accepted);
            var r = w.Occasions.All.Last();
            Occasions.Cancel(w, data, r, default);
            Assert.AreEqual(OccasionStatus.Cancelled, r.Status);
            Assert.AreEqual(2, w.Economy.Stockpile.Count(ItemIds.Drink), "낸 술은 창고로 돌려준다(시장에서 산 몫 포함)");
        }

        /// <summary>식량 0, 시장에 식량 10·술 10(4번이 맡김). 식량과 술을 모두 시장에서 사는 세계.</summary>
        static World MarketWorld(GameData data, ulong seed = 1UL)
        {
            var w = World(data, seed);
            w.Economy.Stockpile.Food = 0;
            w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Food, 10);
            w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Drink, 10);
            return w;
        }

        /// <summary>금고를 정확히 amount로 맞춘다(시험 준비).</summary>
        static void SetTreasury(World w, long amount)
        {
            int delta = w.Economy.Treasury.Balance - (int)amount;
            if (delta > 0) Talehold.Sim.Economy.Silver.Burn(w.Economy.Treasury, delta);
            else if (delta < 0) Talehold.Sim.Economy.Silver.Mint(w.Economy.Treasury, -delta);
        }

        [Test]
        public void Dinner_Drink_SilverExactlyEnough_Accepts()
        {
            var data = Data();
            var w = MarketWorld(data);
            var q = Occasions.Quote(w, data.Occasion("dinner"), 2, "drink");
            Assert.AreEqual(4, q.Buy);
            Assert.AreEqual(2, q.DrinkBuy);
            SetTreasury(w, q.Silver);
            var result = Hold(w, "drink", 1, 2);
            Assert.IsTrue(result.Accepted, result.ErrorKey + " — 식량과 술 값의 합이 금고와 같으면 받는다");
            Assert.AreEqual(0, w.Economy.Treasury.Balance);
        }

        [Test]
        public void Dinner_Drink_SilverOneShort_RejectsNoSilver()
        {
            var data = Data();
            var w = MarketWorld(data);
            var q = Occasions.Quote(w, data.Occasion("dinner"), 2, "drink");
            SetTreasury(w, q.Silver - 1);
            var result = Hold(w, "drink", 1, 2);
            Assert.IsFalse(result.Accepted);
            Assert.AreEqual("err.no_silver", result.ErrorKey, "식량 값만으로는 모자라지 않아도 합이 모자라면 거절");
            Assert.AreEqual(q.Silver - 1, w.Economy.Treasury.Balance, "거절이면 아무것도 사지 않는다");
        }

        [Test]
        public void Dinner_Drink_PartlyInStockpile_BuysOnlyTheRest()
        {
            var data = Data();
            var w = World(data);
            w.Economy.Stockpile.Receive(ItemIds.Drink, 1);
            w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Drink, 5);
            int silver = w.Economy.Treasury.Balance;
            var q = Occasions.Quote(w, data.Occasion("dinner"), 3, "drink");
            Assert.AreEqual(3, q.Drink);
            Assert.AreEqual(1, q.DrinkFromStock, "창고의 술 1");
            Assert.AreEqual(2, q.DrinkBuy);
            Assert.IsTrue(Hold(w, "drink", 1, 2, 3).Accepted);
            Assert.AreEqual(3, w.Occasions.All.Last().DrinkPaid);
            Assert.AreEqual(3, w.Economy.Market.Stock(ItemIds.Drink), "시장에서는 모자란 2만 샀다");
            Assert.AreEqual(0, w.Economy.Stockpile.Count(ItemIds.Drink));
            Assert.AreEqual(silver - q.Silver, w.Economy.Treasury.Balance);
        }

        [Test]
        public void Dinner_Drink_FoodAndDrinkBought_FactOrderAndSpentSum()
        {
            var data = Data();
            var w = MarketWorld(data);
            int silver = w.Economy.Treasury.Balance;
            Assert.IsTrue(Hold(w, "drink", 1, 2).Accepted);
            var r = w.Occasions.All.Last();
            var command = w.Log.Get(r.CommandFact);
            var bought = Facts(w).Where(e => e.SubType == "StockpileBought").ToList();
            Assert.AreEqual(2, bought.Count);
            Assert.IsTrue(command.Id.Value < bought[0].Id.Value && bought[0].Id.Value < bought[1].Id.Value, "명령 → 식량 → 술 순서");
            Assert.AreEqual("식량", bought[0].TextArgs[1]);
            Assert.AreEqual("술", bought[1].TextArgs[1]);
            int spent = silver - w.Economy.Treasury.Balance;
            Assert.AreEqual(spent, int.Parse(bought[0].TextArgs[2]) + int.Parse(bought[1].TextArgs[2]), "두 구매 사실의 지출 합 = 금고에서 나간 은화");
            Assert.AreEqual(spent.ToString(), command.TextArgs[4], "명령 사실의 {4} = 지출 합");
        }

        [Test]
        public void Occasions_Quote_DrinkOption_Fields()
        {
            var data = Data();
            var w = MarketWorld(data);
            var def = data.Occasion("dinner");
            var plain = Occasions.Quote(w, def, 3);
            Assert.AreEqual(0, plain.Drink, "갈래가 없으면 술 0");
            Assert.AreEqual(0, plain.DrinkBuy);
            var drink = Occasions.Quote(w, def, 3, "drink");
            Assert.AreEqual(3, drink.Drink);
            Assert.AreEqual(0, drink.DrinkFromStock);
            Assert.AreEqual(3, drink.DrinkBuy);
            Assert.AreEqual(plain.Silver + 3L * w.Economy.Price(w, ItemIds.Drink), drink.Silver, "은화 = 식량 값 + 술 값");
        }

        // ---------- 한 틱에 자리 둘 (24.4) ----------

        [Test]
        public void OccasionStorylet_TwoHeldSameTick_ProcessedInOccasionIdOrder()
        {
            // 3일에만 맞는 자리 사건. 1·2일의 두 식탁을 3일에 다시 처리 대기로 돌려 한 틱에 둘을 처리한다.
            const string third = @"[ { ""id"": ""t_day3"", ""category"": ""personal"", ""dayRange"": [3, 3],
                ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" },
                ""roles"": [ { ""name"": ""x"", ""from"": ""all"" } ], ""weight"": 1, ""cooldownDays"": 1, ""cooldownScope"": ""perRole:x"",
                ""effects"": [ ""x.stress += 1"" ], ""log"": { ""importance"": 3 } } ]";
            (List<LogEntry> stories, OccasionRecord first, OccasionRecord second, double next) Run()
            {
                var w = World(Data(third), 5UL);
                var r1 = Dine(w, null, 1, 2);
                RunTo(w, At(2, 12));
                var r2 = Dine(w, null, 3, 4);
                RunTo(w, At(3, 12));
                CollectionAssert.IsEmpty(Stories(w));
                r1.BaseApplied = false;
                r2.BaseApplied = false;
                w.Tick();
                return (Stories(w), r1, r2, w.Rng[RngStream.Events].NextDouble());
            }
            var a = Run();
            Assert.Less(a.first.Id.Value, a.second.Id.Value);
            Assert.AreEqual(2, a.stories.Count);
            Assert.AreEqual(a.first.HeldFact, a.stories[0].Causes.First(c => c.Kind == CauseKind.Trigger).Entry, "OccasionId가 작은 자리부터");
            Assert.AreEqual(a.second.HeldFact, a.stories[1].Causes.First(c => c.Kind == CauseKind.Trigger).Entry);
            CollectionAssert.AreEqual(Ids(1), a.stories[0].Actors);
            CollectionAssert.AreEqual(Ids(2), a.stories[1].Actors, "앞 자리가 1번에게 배역 쿨다운을 남긴다");
            var b = Run();
            CollectionAssert.AreEqual(a.stories.Select(s => s.Id.Value), b.stories.Select(s => s.Id.Value));
            Assert.AreEqual(a.next, b.next, "Events 뽑기 순서가 고정된다");
        }

        [Test]
        public void OccasionStorylet_HeldFactMissing_BaseOnlyNoDraw()
        {
            var data = Data(PairStorylet);
            var w = World(data);
            Hostile(w, 1, 2);
            var r = Dine(w, null, 1, 2);
            RunTo(w, At(3, 12));
            int stories = Stories(w).Count;
            var rng = w.Rng[RngStream.Events].Snapshot;
            r.HeldFact = new EntryId(int.MaxValue);
            new OccasionStorylets(data).Process(w, data.Occasion("dinner"), r);
            Assert.AreEqual(stories, Stories(w).Count, "차려짐 사실이 없으면 자리 사건을 고르지 않는다");
            Assert.AreEqual(rng, w.Rng[RngStream.Events].Snapshot, "무작위도 뽑지 않는다");
            foreach (var id in r.Participants)
                Assert.IsTrue(w.Characters.Get(id).MoodFactors.Items.Any(m => m.DefId == "event.occasion.dinner" && m.Source == r.HeldFact),
                    "바탕 효과는 적용한다(단계 1b와 같다). 원인 = 자리 기록의 차려짐 사실 ID");
        }

        // ---------- 검증기 (24.4) ----------

        [Test]
        public void Validator_OnOccasionUnknownKind_Error()
        {
            var data = Data(@"[ { ""id"": ""t_bad"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""banquet"" }, ""roles"": [ { ""name"": ""x"" } ], ""cooldownDays"": 1 },
                                { ""id"": ""t_bad_option"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"", ""option"": ""wine"" }, ""roles"": [ { ""name"": ""x"" } ], ""cooldownDays"": 1 } ]", strict: false);
            var errors = StoryletErrors(data);
            Assert.IsTrue(errors.Any(e => e.Contains("t_bad:") && e.Contains("banquet")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Contains("t_bad_option") && e.Contains("wine")), string.Join("\n", errors));
        }

        [Test]
        public void Validator_LeaveOccasionOutsideOccasion_Error()
        {
            var data = Data(@"[ { ""id"": ""t_hourly"", ""trigger"": { ""type"": ""hourly"" }, ""roles"": [ { ""name"": ""x"" } ], ""cooldownDays"": 1, ""effects"": [ ""leaveOccasion(x)"" ] },
                                { ""id"": ""t_all"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" }, ""roles"": [ { ""name"": ""x"", ""from"": ""all"" } ], ""cooldownDays"": 1, ""effects"": [ ""leaveOccasion(x)"" ] },
                                { ""id"": ""t_from"", ""trigger"": { ""type"": ""hourly"" }, ""roles"": [ { ""name"": ""x"", ""from"": ""all"" } ], ""cooldownDays"": 1, ""replacesBase"": true } ]", strict: false);
            var errors = StoryletErrors(data);
            Assert.IsTrue(errors.Any(e => e.Contains("t_hourly") && e.Contains("leaveOccasion")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Contains("t_all") && e.Contains("from: participants")), "from all 배역은 자리를 뜰 수 없다");
            Assert.IsTrue(errors.Any(e => e.Contains("t_from") && e.Contains("from은")), "from은 onOccasion에서만");
            Assert.IsTrue(errors.Any(e => e.Contains("t_from") && e.Contains("replacesBase")), "replacesBase는 onOccasion에서만");
        }

        [Test]
        public void Validator_AttendedArgs_UnknownOptionOrNonPositiveDays_Error()
        {
            var data = Data(@"[ { ""id"": ""t_days"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" }, ""roles"": [ { ""name"": ""x"", ""filter"": ""attended(self, 'dinner', 0) == 0"" } ], ""cooldownDays"": 1 },
                                { ""id"": ""t_odays"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" }, ""roles"": [ { ""name"": ""x"", ""filter"": ""othersAttended(self, 'dinner', 0) >= 1"" } ], ""cooldownDays"": 1 },
                                { ""id"": ""t_opt"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" }, ""roles"": [ { ""name"": ""x"", ""filter"": ""attended(self, 'dinner', 5, 'wine') == 0"" } ], ""cooldownDays"": 1 },
                                { ""id"": ""t_fine"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" }, ""roles"": [ { ""name"": ""x"", ""filter"": ""attended(self, 'dinner', 5, 'drink') == 0 && othersAttended(self, 'dinner', 3) >= 0"" } ], ""cooldownDays"": 1 } ]", strict: false);
            var errors = StoryletErrors(data);
            Assert.IsTrue(errors.Any(e => e.Contains("t_days") && e.Contains("일수")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Contains("t_odays") && e.Contains("일수")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Contains("t_opt") && e.Contains("wine")), string.Join("\n", errors));
            Assert.IsFalse(errors.Any(e => e.Contains("t_fine")), string.Join("\n", errors));
        }

        [Test]
        public void Validator_OnOccasionWithScene_Error()
        {
            var data = Data(@"[ { ""id"": ""t_scene"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" }, ""roles"": [ { ""name"": ""x"" } ], ""cooldownDays"": 1,
                ""scene"": [ { ""role"": ""x"", ""action"": ""S18_SceneDine"" } ] } ]", strict: false);
            var errors = StoryletErrors(data);
            Assert.IsTrue(errors.Any(e => e.Contains("t_scene") && e.Contains("scene을 쓰지 않습니다")), string.Join("\n", errors));
        }

        [Test]
        public void Validator_OccasionPathOutsideOccasion_Error()
        {
            var data = Data(@"[ { ""id"": ""t_path"", ""trigger"": { ""type"": ""hourly"" }, ""roles"": [ { ""name"": ""x"" } ], ""cooldownDays"": 1, ""conditions"": [ ""occasion.size >= 2"" ] },
                                { ""id"": ""t_ok"", ""trigger"": { ""type"": ""onOccasion"", ""occasion"": ""dinner"" }, ""roles"": [ { ""name"": ""x"" } ], ""cooldownDays"": 1,
                                  ""conditions"": [ ""occasion.size >= 2 && occasion.drink == false && occasion.kind == 'dinner' && occasion.option == ''"" ] } ]", strict: false);
            var errors = StoryletErrors(data);
            Assert.IsTrue(errors.Any(e => e.Contains("t_path") && e.Contains("occasion.size")), string.Join("\n", errors));
            Assert.IsFalse(errors.Any(e => e.Contains("t_ok")), string.Join("\n", errors));
        }

        // ---------- 식탁 사건 나머지 열 (24.5 표 5~14, 단계 2b) ----------
        // 실제 storylets/gen_dinner.json(묶음 docs/design/events/dinner.json에서 만든 것, 18.6)의 정의를 인라인 세계에서 돌린다. 상태는 문턱에서 넉넉히 떨어뜨려 처음 값을 손봐도 덜 깨지게 한다.

        static List<StoryletDef> RealStorylets(params string[] ids)
        {
            string path = System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath, "Data", "storylets", "gen_dinner.json");
            var all = JsonData.LoadFile<List<StoryletDef>>(path);
            return ids.Select(id => all.Single(s => s.Id == id)).ToList();
        }

        static GameData RealData(params string[] ids) => Data(real: RealStorylets(ids));

        static EntryId Fact(World w, string kind, params int[] actors) => w.Log.Record(w.Clock.Tick, LogType.Outcome, kind, 3, Ids(actors)).Id;

        static void GiveMotive(World w, GameData data, int who, string type, int subject, float intensity)
        {
            var cause = Fact(w, "MotiveFormed", who, subject);
            var track = new TrackedValue(0f, 100f, 8, data.Balance.Log);
            var m = new Motive(type, new CharacterId(subject), track, w.Clock.Day, cause);
            track.Change(cause, intensity, w.Clock.Tick);
            C(w, who).Motives.Add(m);
        }

        static void GiveMemory(World w, GameData data, int who, string type, int? subject = null)
        {
            var def = data.Memories.Single(m => m.Id == type);
            C(w, who).Memories.Add(w, def, subject.HasValue ? new CharacterId(subject.Value) : (CharacterId?)null, Fact(w, "TestMemory", who), data.Balance.Memory);
        }

        static Relation Rel(World w, int a, int b) => w.Relations.Get(new CharacterId(a), new CharacterId(b));

        static bool HasMemory(World w, int who, string type, int subject) =>
            C(w, who).Memories.Items.Any(m => m.Type == type && m.Subject == new CharacterId(subject));

        static void SetJob(World w, int who, int level, InterestLevel interest = InterestLevel.None)
        {
            var c = C(w, who);
            c.JobId = "smith";
            c.Skills.Add(new SkillState("craft", level) { Interest = interest });
        }

        static void StockDrink(World w) => w.Economy.Market.Deposit(w, new CharacterId(4), ItemIds.Drink, 4);

        [Test]
        public void DinnerFirstCall_OverlookedGuest_FiresOnlyWithMemory()
        {
            var data = RealData("dinner_first_call");
            var w = World(data);
            GiveMemory(w, data, 2, "Overlooked");
            Dine(w, null, 1, 2);
            var story = Stories(w).Single();
            Assert.AreEqual("dinner_first_call", story.SubType);
            CollectionAssert.AreEqual(Ids(2), story.Actors, "불리지 못한 기억이 있는 손님");
            Assert.IsTrue(C(w, 2).MoodFactors.Has("event.dinner_first_call"));

            var plain = World(data);
            Dine(plain, null, 1, 2);
            CollectionAssert.IsEmpty(Stories(plain), "불리지 못한 기억이 없으면 나지 않는다");
        }

        [Test]
        public void DinnerShopTalk_SameJobJunior_LearnsInterest_NotIfAlreadyInterested()
        {
            var data = RealData("dinner_shop_talk");
            var w = World(data);
            SetJob(w, 1, 3);
            SetJob(w, 2, 0);
            w.Interactions.AddWorkedNear(new CharacterId(1), new CharacterId(2), 12);
            Dine(w, null, 1, 2);
            var story = Stories(w).Single();
            Assert.AreEqual("dinner_shop_talk", story.SubType);
            CollectionAssert.AreEqual(Ids(1, 2), story.Actors, "선배 → 후배");
            Assert.AreEqual(InterestLevel.Interest, C(w, 2).Skill("craft").Interest, "후배가 직무 기술에 관심을 얻는다");
            Assert.IsTrue(HasMemory(w, 2, "LearnedFrom", 1));

            var keen = World(data);
            SetJob(keen, 1, 3);
            SetJob(keen, 2, 0, InterestLevel.Interest);
            keen.Interactions.AddWorkedNear(new CharacterId(1), new CharacterId(2), 12);
            Dine(keen, null, 1, 2);
            CollectionAssert.IsEmpty(Stories(keen), "이미 관심이 있는 후배에게는 나지 않는다");
        }

        [Test]
        public void DinnerThirdBridge_FriendBetweenAwkwardPair_Mediates_NotWithoutRift()
        {
            var data = RealData("dinner_third_bridge");
            World Setup(bool rift)
            {
                var w = World(data);
                foreach (int other in new[] { 2, 3 })
                {
                    Rel(w, 1, other).Affinity.SetInitial(45f);
                    Rel(w, other, 1).Affinity.SetInitial(45f);
                }
                if (rift) Rel(w, 2, 3).Label = "awkward";
                return w;
            }
            var a = Setup(true);
            Dine(a, null, 1, 2, 3);
            var story = Stories(a).Single();
            Assert.AreEqual("dinner_third_bridge", story.SubType);
            CollectionAssert.AreEqual(Ids(1, 2, 3), story.Actors, "중재자가 첫 배역");
            Assert.AreEqual(6f, Rel(a, 2, 3).Affinity.Value, 0.01f);
            Assert.AreEqual(6f, Rel(a, 3, 2).Affinity.Value, 0.01f);
            Assert.IsTrue(HasMemory(a, 2, "Comforted", 1) && HasMemory(a, 3, "Comforted", 1));

            var b = Setup(false);
            Dine(b, null, 1, 2, 3);
            CollectionAssert.IsEmpty(Stories(b), "둘 사이가 서먹하지 않으면 중재할 일이 없다");
        }

        [Test]
        public void DinnerGriefLadder_EmptyChairThenFriendRemembered()
        {
            var data = RealData("dinner_empty_chair", "dinner_friend_remembered");
            var w = World(data);
            GiveMotive(w, data, 1, "grief", 4, 50f);
            Rel(w, 1, 2).Affinity.SetInitial(25f);
            Dine(w, null, 1, 2);
            RunTo(w, At(2, 12));
            Dine(w, null, 1, 2);
            var stories = Stories(w);
            Assert.AreEqual(2, stories.Count);
            Assert.AreEqual("dinner_empty_chair", stories[0].SubType, "첫 단: 곁에 앉아 준다");
            CollectionAssert.AreEqual(Ids(1, 2), stories[0].Actors);
            Assert.IsTrue(HasMemory(w, 1, "Comforted", 2));
            Assert.AreEqual("dinner_friend_remembered", stories[1].SubType, "둘째 단: 위로해 준 사람과 먼저 간 이를 이야기한다");
            CollectionAssert.AreEqual(Ids(1, 2), stories[1].Actors);
        }

        [Test]
        public void DinnerEmptyChair_ShallowGrief_DoesNotFire()
        {
            var data = RealData("dinner_empty_chair", "dinner_friend_remembered");
            var w = World(data);
            GiveMotive(w, data, 1, "grief", 4, 15f); // 둘째 단의 문턱은 넘지만 첫 단은 아니다
            Rel(w, 1, 2).Affinity.SetInitial(25f);
            Dine(w, null, 1, 2);
            CollectionAssert.IsEmpty(Stories(w), "슬픔이 얕고 위로받은 기억도 없으면 어느 단도 나지 않는다");
        }

        [Test]
        public void DinnerHurtGuest_WorriedFriend_Fires_NotWithLightWorry()
        {
            var data = RealData("dinner_hurt_guest");
            World Setup(float worry)
            {
                var w = World(data);
                C(w, 1).Injury = InjuryLevel.Light;
                GiveMotive(w, data, 2, "worry", 1, worry);
                return w;
            }
            var a = Setup(60f);
            Dine(a, null, 1, 2);
            var story = Stories(a).Single();
            Assert.AreEqual("dinner_hurt_guest", story.SubType);
            CollectionAssert.AreEqual(Ids(1, 2), story.Actors, "다친 사람 → 걱정하는 사람");
            Assert.IsTrue(HasMemory(a, 1, "Comforted", 2));

            var b = Setup(10f);
            Dine(b, null, 1, 2);
            CollectionAssert.IsEmpty(Stories(b), "걱정이 옅으면 나지 않는다");
        }

        [Test]
        public void DinnerUnpaidBowl_RecentArrears_Fires_NotWithoutArrearsFact()
        {
            var data = RealData("dinner_unpaid_bowl");
            World Setup(string startKind)
            {
                var w = World(data);
                var start = Fact(w, startKind, 1);
                w.Economy.Arrears.Add(new Talehold.Sim.Economy.WageArrears(new CharacterId(1), 10, w.Clock.Day, start));
                return w;
            }
            var a = Setup("WageArrearsStarted");
            C(a, 1).LoyaltyTrack.SetInitial(50f);
            float loyalty = C(a, 1).Loyalty;
            Dine(a, null, 1, 2);
            var story = Stories(a).Single();
            Assert.AreEqual("dinner_unpaid_bowl", story.SubType);
            CollectionAssert.AreEqual(Ids(1, 2), story.Actors);
            Assert.Less(C(a, 1).Loyalty, loyalty, "밀린 품삯 앞의 밥상은 충성을 깎는다");
            Assert.IsTrue(HasMemory(a, 1, "Comforted", 2));

            var b = Setup("TestOther");
            Dine(b, null, 1, 2);
            CollectionAssert.IsEmpty(Stories(b), "급여가 밀리기 시작한 사실이 최근에 없으면 나지 않는다");
        }

        [Test]
        public void DinnerWarComrades_AfterDefense_Fires_NotIfTrustAlreadyHigh()
        {
            var data = RealData("dinner_war_comrades");
            World Setup(float trust)
            {
                var w = World(data);
                GiveMemory(w, data, 1, "FoughtTogether", 2);
                GiveMemory(w, data, 2, "FoughtTogether", 1);
                Rel(w, 1, 2).Trust.SetInitial(trust);
                Rel(w, 2, 1).Trust.SetInitial(trust);
                Fact(w, "WaveDefended");
                return w;
            }
            var a = Setup(10f);
            Dine(a, null, 1, 2);
            var story = Stories(a).Single();
            Assert.AreEqual("dinner_war_comrades", story.SubType);
            CollectionAssert.AreEqual(Ids(1, 2), story.Actors);
            Assert.AreEqual(14f, Rel(a, 1, 2).Trust.Value, 0.01f);

            var b = Setup(60f);
            Dine(b, null, 1, 2);
            CollectionAssert.IsEmpty(Stories(b), "이미 깊이 믿는 사이면 나지 않는다");
        }

        [Test]
        public void DinnerKeptCup_TeetotalerWithFriend_GetsWater_OnlyAtDrinkTable()
        {
            var data = RealData("dinner_kept_cup");
            World Setup()
            {
                var w = World(data);
                C(w, 1).Traits.Add("teetotaler");
                Rel(w, 2, 1).Label = "friend";
                StockDrink(w);
                return w;
            }
            var a = Setup();
            Dine(a, "drink", 1, 2);
            var story = Stories(a).Single();
            Assert.AreEqual("dinner_kept_cup", story.SubType);
            CollectionAssert.AreEqual(Ids(1, 2), story.Actors, "금주가 → 그를 친구로 보는 사람");
            Assert.IsTrue(HasMemory(a, 1, "GiftReceived", 2));

            var b = Setup();
            Dine(b, null, 1, 2);
            CollectionAssert.IsEmpty(Stories(b), "술 없는 식탁에서는 나지 않는다");
        }

        [Test]
        public void DinnerAbstainer_NoFriend_Unease_NotForDrinker()
        {
            var data = RealData("dinner_kept_cup", "dinner_abstainer_unease");
            var a = World(data);
            C(a, 1).Traits.Add("teetotaler");
            StockDrink(a);
            Dine(a, "drink", 1, 2);
            var story = Stories(a).Single();
            Assert.AreEqual("dinner_abstainer_unease", story.SubType, "친구가 없으면 물을 따라 줄 사람도 없다");
            CollectionAssert.AreEqual(Ids(1), story.Actors);
            Assert.IsTrue(C(a, 1).MoodFactors.Has("event.dinner_abstainer_unease"));

            var b = World(data);
            Rel(b, 2, 1).Label = "friend";
            StockDrink(b);
            Dine(b, "drink", 1, 2);
            CollectionAssert.IsEmpty(Stories(b), "술을 마시는 사람에게는 금주가 사건이 나지 않는다");
        }
    }
}
