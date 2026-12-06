using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;
using Talehold.Sim.Social;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>
    /// 성주의 부름 (24장 단계 3, 24.6, 24.18). 세계는 LordOccasionStoryletTests와 같은 인라인 정의다:
    /// 성(keep, 서는 지점 하나)과 주민 셋. 부름의 정의는 시험용으로 줄였다(인용 종류 둘씩).
    /// </summary>
    public class LordAudienceTests
    {
        // ---------- 인라인 정의 ----------

        const string BalanceJson = @"{ ""lord"": { ""attentionMax"": 6, ""attentionStart"": 4, ""attentionPerDay"": 2, ""attentionHour"": 6,
            ""attentionAfterWave"": 1, ""refilledImportance"": 1, ""cancelledImportance"": 2, ""heldImportance"": 3, ""concernImportance"": 3,
            ""hostileLabels"": [""hostile"", ""nemesis""] },
            ""listen"": { ""motiveWeight"": 0.2, ""requestWeight"": 8, ""factorWeight"": 3 } }";

        /// <summary>부름: 1명, 지금 모임, 성에 선다, 일·자유 칸. 갈래 넷(듣기·상·후한 상·꾸짖음).</summary>
        const string OccasionJson = @"[
            { ""id"": ""audience"", ""labelKey"": ""occasion.audience"", ""participants"": [1, 1], ""attention"": 1, ""dailyPerPerson"": 1,
              ""unavailableCategories"": [""breakdown""],
              ""gather"": { ""when"": ""now"", ""place"": ""keep"", ""slots"": [""work"", ""free""], ""action"": ""S19_SceneAudience"", ""timeoutMinutes"": 120, ""durationMinutes"": 45 },
              ""optionRequired"": true,
              ""options"": [
                { ""id"": ""listen"", ""repeatWindowDays"": 3,
                  ""baseEffects"": [ ""addMemory(guest, 'LordListened')"", ""guest.mood += 4 (2d)"", ""revealConcerns(guest, 2)"" ],
                  ""repeatEffects"": [ ""guest.mood += 1 (1d)"", ""revealConcerns(guest, 1)"" ] },
                { ""id"": ""reward"", ""silver"": 20, ""citeGroup"": ""reward"", ""citeKinds"": [""help"", ""HeroicMoment""], ""citeWindowDays"": 7, ""repeatWindowDays"": 5,
                  ""baseEffects"": [ ""guest.loyalty += 6"", ""guest.mood += 8 (3d)"", ""addMemory(guest, 'LordRewarded')"" ],
                  ""repeatEffects"": [ ""guest.loyalty += 2"" ] },
                { ""id"": ""reward_generous"", ""silver"": 50, ""citeGroup"": ""reward"", ""citeKinds"": [""help"", ""HeroicMoment""], ""citeWindowDays"": 7, ""repeatWindowDays"": 5,
                  ""baseEffects"": [ ""guest.loyalty += 10"", ""addMemory(guest, 'LordRewarded')"" ], ""repeatEffects"": [ ""guest.loyalty += 4"" ] },
                { ""id"": ""reprimand"", ""citeGroup"": ""reprimand"", ""citeKinds"": [""argue"", ""Shirked""], ""citeWindowDays"": 3, ""repeatWindowDays"": 5,
                  ""baseEffects"": [ ""guest.loyalty -= 3"", ""guest.mood -= 6 (2d)"", ""addMemory(guest, 'LordReprimanded')"",
                                   ""addMemory(victim, 'LordSidedWithMe', guest)"", ""victim.mood += 5 (2d)"" ],
                  ""repeatEffects"": [ ""guest.loyalty -= 5"" ] } ] }
        ]";

        const string ActionsJson = @"[
            { ""id"": ""S19_SceneAudience"", ""motion"": ""talk"", ""category"": ""scene"", ""base"": 0, ""labelKey"": ""action.scene.audience"",
              ""exec"": { ""kind"": ""stay"", ""activity"": ""Socializing"", ""place"": ""occasion"" } }
        ]";

        const string InteractionsJson = @"[
            { ""id"": ""help"", ""name"": ""돕기"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 1, ""selectable"": false,
              ""success"": [ { ""who"": ""targetToSelf"", ""axis"": ""affinity"", ""delta"": 2 } ] },
            { ""id"": ""argue"", ""name"": ""언쟁"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 1, ""selectable"": false,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -2 } ] }
        ]";

        const string EconomyJson = @"{ ""prices"": { ""food"": 3, ""drink"": 4 }, ""targetFoodStockDays"": 0 }";

        const string ScheduleJson = @"{ ""variants"": { ""default"": [ { ""from"": 0, ""to"": 6, ""slot"": ""sleep"" }, { ""from"": 6, ""to"": 17, ""slot"": ""work"" }, { ""from"": 17, ""to"": 24, ""slot"": ""free"" } ] } }";

        const string MemoriesJson = @"[
            { ""id"": ""LordListened"", ""name"": ""들어 줌"", ""emotion"": 15, ""strength"": 30 },
            { ""id"": ""LordRewarded"", ""name"": ""상"", ""emotion"": 25, ""strength"": 50 },
            { ""id"": ""LordReprimanded"", ""name"": ""꾸중"", ""emotion"": -30, ""strength"": 60 },
            { ""id"": ""LordSidedWithMe"", ""name"": ""편"", ""emotion"": 15, ""strength"": 40 }
        ]";

        const string MotivesJson = @"[
            { ""id"": ""grudge"", ""subject"": ""resident"", ""name"": ""앙금"" },
            { ""id"": ""shame"", ""subject"": ""none"", ""name"": ""수치"" }
        ]";

        const string TraitsJson = @"[
            { ""id"": ""workaholic"", ""name"": ""일 중독"" }, { ""id"": ""loyal"", ""name"": ""충직"" }, { ""id"": ""humble"", ""name"": ""겸손"" },
            { ""id"": ""coward"", ""name"": ""겁쟁이"" }, { ""id"": ""cold"", ""name"": ""냉담"" }, { ""id"": ""proud"", ""name"": ""자존심"", ""recognition"": 1 }
        ]";

        static readonly Tile KeepTile = new Tile(8, 3);

        static GameData Data(string storylets = "[]", bool strict = true, List<StoryletDef> real = null, string occasions = OccasionJson)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(BalanceJson),
                Occasions = JsonData.Parse<List<OccasionDef>>(occasions),
                Actions = JsonData.Parse<List<ActionDef>>(ActionsJson),
                Interactions = JsonData.Parse<List<InteractionDef>>(InteractionsJson),
                Economy = JsonData.Parse<EconomyDef>(EconomyJson),
                Schedule = JsonData.Parse<ScheduleDef>(ScheduleJson),
                Memories = JsonData.Parse<List<MemoryDef>>(MemoriesJson),
                Motives = JsonData.Parse<List<MotiveDef>>(MotivesJson),
                Traits = JsonData.Parse<List<TraitDef>>(TraitsJson),
            };
            data.Storylets.AddRange(JsonData.Parse<List<StoryletDef>>(storylets));
            if (real != null) data.Storylets.AddRange(real);
            data.MoodFactors.Add(new MoodFactorDef { Id = "no_friends", Name = "마음 붙일 사람이 없음", Value = -2, Concern = true });
            data.MoodFactors.Add(new MoodFactorDef { Id = "plain_sad", Name = "그냥 울적함", Value = -5 });
            var strings = new Dictionary<string, string>
            {
                ["occasion.audience"] = "부름", ["occasion.audience.listen"] = "듣는다", ["occasion.audience.reward"] = "상",
                ["occasion.audience.reward_generous"] = "후한 상", ["occasion.audience.reprimand"] = "꾸짖음",
                ["log.command.HoldOccasion.audience"] = "성주가 {0:을/를} 불렀다.", ["log.occasion.audience.held"] = "{0:이/가} 성주 앞에 섰다.",
                ["log.occasion.Cancelled"] = "{0} 자리를 접었다.", ["log.occasion.CancelledAttentionOnly"] = "{0} 자리를 접었다.", ["log.occasion.Concern"] = "{0}의 근심: {1}",
                ["mood.why.no_friends"] = "친구가 아직 없다", ["log.test.insult"] = "{0}에게 모욕을 들었다",
                ["mood.event.occasion.audience.reprimand.victim"] = "성주가 내 편을 들어 주었다",
            };
            foreach (var s in data.Storylets) strings["story." + s.Id] = s.Id;
            data.Languages["ko"] = new Talehold.Data.Text.Strings(strings);
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            if (strict)
            {
                // 시설 정의는 세계에만 붙이므로 장소 오류는 보지 않는다. 스토리렛·갈래·되풀이만 본다
                var mine = errors.Where(e => e.Source == "storylets" || (e.Source == "occasions.json" && (e.Message.Contains("갈래") || e.Message.Contains("slots")))).Select(e => e.ToString()).ToList();
                CollectionAssert.IsEmpty(mine, "시험 정의의 스토리렛·자리 검증 오류");
            }
            return data;
        }

        static long At(int day, int hour, int minute = 0) => (day - 1) * (long)SimClock.MinutesPerDay + hour * SimClock.MinutesPerHour + minute;

        /// <summary>성 하나(서는 지점 8,3), 주민 people명, 1일 hour시 시작. 금고 100.</summary>
        static World World(GameData data, ulong seed = 1UL, int people = 3, int hour = 9)
        {
            const int width = 12, height = 7;
            var grid = new WalkableGrid(width, height, Enumerable.Repeat(true, width * height).ToArray());
            var map = new MapDef { Id = "audience_test", Size = new[] { width, height }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["keep"] = new List<int[]> { new[] { KeepTile.X, KeepTile.Y } };
            var w = new World(seed, At(1, hour), Talehold.Sim.Run.RunPhase.Life, data.Balance.Log);
            w.AttachMap(map, new FurnitureDef[0], new[] { new FacilityDef { Id = "keep", Start = FacilityStarts.Built } });
            w.AttachEconomy(new Talehold.Sim.Economy.EconomyState(data.Economy, data.Balance.Log));
            Talehold.Sim.Economy.Silver.Mint(w.Economy.Treasury, 100);
            for (int i = 0; i < people; i++)
            {
                var c = new Character(w.Ids.NextCharacter(), "t" + i, "T" + i, "human", "adult", data.Balance.Log) { Position = new Tile(i * 2, 6) };
                for (int s = 0; s < StatBlock.Count; s++) c.Stats[(StatId)s] = 10;
                for (int n = 0; n < c.Needs.Length; n++) c.Needs[n] = 80f;
                c.LoyaltyTrack.SetInitial(60f);
                w.Characters.Add(c);
            }
            foreach (var a in w.Characters.All)
                foreach (var b in w.Characters.All)
                    if (a.Id != b.Id) w.Relations.Add(new Relation(a.Id, b.Id, 1f, data.Balance.Log, 0)).Affinity.SetInitial(0f);
            var inter = new InteractionSystem(data);
            w.Pipeline.Register(TickStage.ActionProgress, new Talehold.Sim.AI.LifeActionSystem(data, inter));
            new LordSystem(data, inter).Register(w);
            w.Pipeline.Register(TickStage.Movement, new Talehold.Sim.Fortress.MovementSystem(data));
            return w;
        }

        static CharacterId Id(int id) => new CharacterId(id);
        static Character C(World w, int id) => w.Characters.Get(Id(id));
        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);
        static List<LogEntry> Concerns(World w) => Facts(w).Where(e => e.SubType == Occasions.ConcernKind).ToList();
        static List<LogEntry> Stories(World w) => Facts(w).Where(e => e.Type == LogType.Storylet).ToList();
        static EntryId Fact(World w, string kind, params int[] actors) => w.Log.Record(w.Clock.Tick, LogType.Interaction, kind, 3, actors.Select(Id).ToArray()).Id;

        static CommandResult Call(World w, string option, int guest, EntryId cite = default)
        {
            w.Enqueue(new HoldOccasionCommand("audience", new[] { Id(guest) }, option: option, cite: cite));
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        /// <summary>부르고 차려져 9단계를 지날 때까지 돈다. 그 자리 기록.</summary>
        static OccasionRecord Audience(World w, string option, int guest, EntryId cite = default)
        {
            var result = Call(w, option, guest, cite);
            Assert.IsTrue(result.Accepted, result.ErrorKey);
            var r = w.Occasions.All.Last();
            for (int i = 0; i < 300 && !r.BaseApplied; i++) w.Tick();
            Assert.IsTrue(r.BaseApplied, "한도 안에 차려지지 않았다");
            return r;
        }

        static void RunTo(World w, long tick)
        {
            while (w.Clock.Tick < tick) w.Tick();
        }

        static List<StoryletDef> RealStorylets(params string[] ids)
        {
            string path = System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath, "Data", "storylets", "gen_audience.json");
            var all = JsonData.LoadFile<List<StoryletDef>>(path);
            return ids.Select(id => all.Single(s => s.Id == id)).ToList();
        }

        static bool HasMemory(World w, int who, string type, int? subject = null) =>
            C(w, who).Memories.Items.Any(m => m.Type == type && (!subject.HasValue || m.Subject == Id(subject.Value)));

        static int Mood(World w, int who, string factor) => C(w, who).MoodFactors.Items.Where(m => m.DefId == factor).Select(m => m.Value).DefaultIfEmpty(0).Single();

        // ---------- 부르기·판정 (24.4·24.6) ----------

        [Test]
        public void Audience_Accepted_GuestWalksToKeep()
        {
            var w = World(Data());
            var r = Audience(w, "listen", 1);
            Assert.AreEqual(OccasionStatus.Held, r.Status);
            Assert.AreEqual(KeepTile, C(w, 1).Position, "성의 workplaces.keep 지점에 선다");
            Assert.AreEqual(KeepTile, Occasions.StandFor(w, Id(1)), "화면이 읽는 서는 칸");
            var held = w.Log.Get(r.HeldFact);
            Assert.AreEqual(Occasions.HeldKind, held.SubType);
            Assert.IsTrue(held.Causes.Any(c => c.Entry == r.CommandFact && c.Kind == CauseKind.Command));
            RunTo(w, w.Clock.Tick + 50);
            Assert.AreEqual(OccasionStatus.Done, r.Status, "durationMinutes 뒤 끝난다");
        }

        [Test]
        public void Audience_StandTileOccupied_StandsBesideAndHolds()
        {
            // 서는 칸(맵 workplaces.keep)은 그 장소 일꾼의 일터 지점이기도 하다. 일하는 사람은 길을 비키지 않는다 (24.4 서는 칸이 차 있으면).
            var w = World(Data());
            var worker = C(w, 2);
            worker.Position = KeepTile;
            worker.Activity = Activity.Working;
            var r = Audience(w, "listen", 1);
            Assert.AreEqual(OccasionStatus.Held, r.Status, "서는 칸이 차 있어도 접히지 않고 차려진다");
            var at = C(w, 1).Position;
            Assert.AreNotEqual(KeepTile, at);
            Assert.LessOrEqual(System.Math.Max(System.Math.Abs(at.X - KeepTile.X), System.Math.Abs(at.Y - KeepTile.Y)), 1, "서는 칸에 붙은 칸에 선다");
            Assert.AreEqual(KeepTile, worker.Position, "일꾼은 그대로");
        }

        [Test]
        public void Audience_StandTileTakenWhileWalking_HoldsBeside()
        {
            // 손님이 서는 칸으로 걷는 사이 다른 사람이 그 칸에 섰다: 막혀 멈춘 붙은 칸에서 다시 시작하면 닿은 것으로 친다.
            var w = World(Data());
            Assert.IsTrue(Call(w, "listen", 1).Accepted);
            var r = w.Occasions.All.Last();
            var worker = C(w, 2);
            worker.Position = KeepTile;
            worker.Activity = Activity.Working;
            RunTo(w, w.Clock.Tick + 125);
            Assert.IsTrue(r.HeldFact.IsValid, "기다림 한도 안에 차려진다");
            Assert.AreNotEqual(OccasionStatus.Cancelled, r.Status);
        }

        [Test]
        public void Audience_GuestInScene_NotTalkable()
        {
            // 부름의 자리 행동은 Socializing이라 끼어들 수 있는 활동이다. 자리 행동 중인 손님에게는 말을 걸지 않는다 (24.4 자리 행동).
            var data = Data();
            var w = World(data);
            var r = Audience(w, "listen", 1);
            Assert.AreEqual(OccasionStatus.Held, r.Status);
            Assert.AreEqual(Activity.Socializing, C(w, 1).Activity);
            var inter = new InteractionSystem(data);
            Assert.IsFalse(inter.IsTalkable(w, C(w, 1)), "자리 행동 중인 손님");
            C(w, 3).Activity = Activity.Socializing;
            Assert.IsTrue(inter.IsTalkable(w, C(w, 3)), "자리에 없는 사람은 그대로");
        }

        [Test]
        public void Audience_OutsideSlots_RejectsTime()
        {
            var w = World(Data(), hour: 3); // 0~6시는 sleep 칸
            Assert.AreEqual("err.occasion_time", Call(w, "listen", 1).ErrorKey);
            var day = World(Data(), hour: 18); // 자유 칸
            Assert.IsTrue(Call(day, "listen", 1).Accepted);
        }

        [Test]
        public void Audience_WithoutOption_RejectsUnknownOption()
        {
            var w = World(Data());
            Assert.AreEqual("err.unknown_option", Call(w, null, 1).ErrorKey, "optionRequired: 갈래 없이는 열 수 없다");
        }

        [Test]
        public void Audience_Timeout_CancelsAndRefunds()
        {
            var w = World(Data());
            int before = w.Lord.Attention;
            C(w, 1).BusyUntilTick = At(3, 0); // 상호작용에 묶여 자리 행동을 시작하지 못한다
            Assert.IsTrue(Call(w, "listen", 1).Accepted);
            var r = w.Occasions.All.Last();
            Assert.AreEqual(before - 1, w.Lord.Attention);
            RunTo(w, w.Clock.Tick + 125);
            Assert.AreEqual(OccasionStatus.Cancelled, r.Status, "기다림 한도에 아무도 오지 않으면 접는다");
            Assert.AreEqual(before, w.Lord.Attention, "짬을 돌려준다");
            Assert.IsFalse(r.HeldFact.IsValid);
            var cancel = Facts(w).Single(e => e.SubType == Occasions.CancelledKind);
            Assert.AreEqual("log.occasion.CancelledAttentionOnly", cancel.TextKey, "식량을 내지 않은 부름은 짬만 돌려받았다고 쓴다");
        }

        [Test]
        public void Audience_SameSeed_SameResult()
        {
            var a = World(Data());
            var b = World(Data());
            Audience(a, "listen", 2);
            Audience(b, "listen", 2);
            RunTo(a, At(1, 12));
            RunTo(b, At(1, 12));
            Assert.AreEqual(Talehold.Sim.Run.StateHasher.HashText(b), Talehold.Sim.Run.StateHasher.HashText(a));
        }

        // ---------- 듣는다: 근심 고르기 (24.6) ----------

        [Test]
        public void Audience_Listen_RecordsConcernsWithSourceCause()
        {
            var w = World(Data());
            var insult = w.Log.Record(w.Clock.Tick, LogType.Interaction, "insult_test", 3, new[] { Id(2), Id(1) }, textKey: "log.test.insult", textArgs: new[] { "T1" });
            C(w, 1).StressTrack.Change(insult.Id, 20f, w.Clock.Tick);
            var r = Audience(w, "listen", 1);
            var concern = Concerns(w).Single(); // 근심 후보가 하나뿐이다
            CollectionAssert.AreEqual(new[] { Id(1) }, concern.Actors);
            Assert.IsTrue(concern.Causes.Any(c => c.Entry == r.HeldFact && c.Kind == CauseKind.Trigger), "계기 = OccasionHeld");
            Assert.IsTrue(concern.Causes.Any(c => c.Entry == insult.Id && c.Kind == CauseKind.Condition), "출처 사실 = 스트레스를 올린 사실");
            Assert.AreEqual("T1에게 모욕을 들었다", concern.TextArgs[1], "문장은 출처 사실의 문장");
            Assert.IsTrue(HasMemory(w, 1, "LordListened"));
        }

        [Test]
        public void Audience_Listen_ConcernFactor_CausedOnlyByHeldFact()
        {
            var data = Data();
            var w = World(data);
            C(w, 1).MoodFactors.Add(data.MoodFactors.Single(m => m.Id == "no_friends"), w.Clock.Tick);
            var r = Audience(w, "listen", 1);
            var concern = Concerns(w).Single();
            Assert.AreEqual(1, concern.Causes.Count, "출처 사실이 없는 결핍: 원인은 OccasionHeld뿐");
            Assert.AreEqual(r.HeldFact, concern.Causes[0].Entry);
            Assert.AreEqual("no_friends", concern.TextArgs[2], "문구 인자에 요인 ID");
        }

        [Test]
        public void Audience_Listen_ConcernFactor_UsesWhyText()
        {
            var data = Data();
            var w = World(data);
            C(w, 1).MoodFactors.Add(data.MoodFactors.Single(m => m.Id == "no_friends"), w.Clock.Tick);
            Audience(w, "listen", 1);
            Assert.AreEqual("친구가 아직 없다", Concerns(w).Single().TextArgs[1], "문장은 mood.why.{요인 ID}");
        }

        [Test]
        public void Audience_Listen_FactorWithoutConcernFlag_NotCandidate()
        {
            var data = Data();
            var w = World(data);
            C(w, 1).MoodFactors.Add(data.MoodFactors.Single(m => m.Id == "plain_sad"), w.Clock.Tick);
            Audience(w, "listen", 1);
            CollectionAssert.IsEmpty(Concerns(w), "concern 표시가 없는 요인은 근심이 아니다");
        }

        [Test]
        public void Audience_Listen_PicksHighestScoresFirst()
        {
            var data = Data();
            var w = World(data);
            var small = Fact(w, "small", 2, 1);
            var big = Fact(w, "big", 2, 1);
            var mid = Fact(w, "mid", 2, 1);
            C(w, 1).StressTrack.Change(small, 2f, w.Clock.Tick);
            C(w, 1).StressTrack.Change(big, 30f, w.Clock.Tick);
            C(w, 1).StressTrack.Change(mid, 10f, w.Clock.Tick);
            Audience(w, "listen", 1);
            var sources = Concerns(w).Select(e => e.Causes.Single(c => c.Kind == CauseKind.Condition).Entry).ToList();
            CollectionAssert.AreEqual(new[] { big, mid }, sources, "점수 내림차순으로 listen 근심 수(2)만큼");
        }

        [Test]
        public void Audience_Listen_LowLoyaltyEvent_ReplacesBase()
        {
            var w = World(Data(real: RealStorylets("audience_listen_guarded")));
            C(w, 1).LoyaltyTrack.SetInitial(20f);
            C(w, 1).StressTrack.Change(Fact(w, "worry", 1), 20f, w.Clock.Tick);
            Audience(w, "listen", 1);
            Assert.AreEqual("audience_listen_guarded", Stories(w).Single().SubType);
            Assert.IsFalse(HasMemory(w, 1, "LordListened"), "바탕 효과를 건너뛴다");
            CollectionAssert.IsEmpty(Concerns(w), "겉도는 말: 근심이 드러나지 않는다");
        }

        [Test]
        public void Audience_RepeatWithinWindow_UsesRepeatEffects()
        {
            var w = World(Data());
            foreach (var kind in new[] { "a", "b", "c" }) C(w, 1).StressTrack.Change(Fact(w, kind, 2, 1), 20f, w.Clock.Tick);
            Audience(w, "listen", 1);
            Assert.AreEqual(2, Concerns(w).Count, "처음: 바탕 효과의 근심 둘");
            Assert.AreEqual(4, Mood(w, 1, "event.occasion.audience.listen"));
            RunTo(w, At(2, 9));
            Audience(w, "listen", 1);
            Assert.AreEqual(3, Concerns(w).Count, "3일 안에 다시: 되풀이 효과의 근심 하나");
            RunTo(w, At(5, 9));
            Audience(w, "listen", 1);
            Assert.AreEqual(5, Concerns(w).Count, "창(3일)이 지나면 다시 바탕 효과");
        }

        // ---------- 상 (24.6) ----------

        [Test]
        public void Audience_RewardWithoutMerit_RejectsNoCite()
        {
            var w = World(Data());
            Assert.AreEqual("err.no_cite", Call(w, "reward", 1).ErrorKey, "인용 없이");
            var wrongKind = Fact(w, "argue", 1, 2);
            Assert.AreEqual("err.no_cite", Call(w, "reward", 1, wrongKind).ErrorKey, "상 갈래의 인용 종류가 아니다");
            var someoneElse = Fact(w, "help", 2, 1);
            Assert.AreEqual("err.no_cite", Call(w, "reward", 1, someoneElse).ErrorKey, "첫 관련 캐릭터가 손님이 아니다");
            var states = Occasions.OptionStates(w, "audience", Id(1)).ToDictionary(x => x.option, x => x.error);
            Assert.IsNull(states["listen"]);
            Assert.AreEqual("err.no_cite", states["reward"], "잠긴 갈래는 까닭을 보인다");
        }

        [Test]
        public void Audience_RewardCiteOutsideWindow_RejectsNoCite()
        {
            var w = World(Data());
            var help = Fact(w, "help", 1, 2);
            RunTo(w, At(8, 9)); // 1일의 사실은 8일에 7일 창 밖
            Assert.AreEqual("err.no_cite", Call(w, "reward", 1, help).ErrorKey);
            CollectionAssert.IsEmpty(Occasions.CiteCandidates(w, w.Occasions.Def("audience"), w.Occasions.Def("audience").Option("reward"), Id(1)));
        }

        [Test]
        public void Audience_Reward_CitesHelpInteraction()
        {
            var w = World(Data());
            var help = Fact(w, "help", 1, 2);
            var candidates = Occasions.CiteCandidates(w, w.Occasions.Def("audience"), w.Occasions.Def("audience").Option("reward"), Id(1));
            CollectionAssert.AreEqual(new[] { help }, candidates.Select(e => e.Id).ToArray(), "인용 후보");
            var r = Audience(w, "reward", 1, help);
            Assert.IsTrue(w.Log.Get(r.HeldFact).Causes.Any(c => c.Entry == help && c.Kind == CauseKind.Trigger), "인용 사실이 차려짐의 계기");
            Assert.IsTrue(HasMemory(w, 1, "LordRewarded"));
        }

        [Test]
        public void Audience_Reward_MovesSilverTreasuryToWallet()
        {
            var w = World(Data());
            var help = Fact(w, "help", 1, 2);
            var r = Audience(w, "reward", 1, help);
            Assert.AreEqual(80, w.Economy.Treasury.Balance);
            Assert.AreEqual(20, C(w, 1).Wallet.Balance);
            Assert.AreEqual(20, r.RewardPaid);
            Assert.AreEqual(-20f, w.Economy.Treasury.Ledger.Items.Single(i => i.Entry == r.HeldFact).Delta, "금고 장부의 원인 = OccasionHeld");
        }

        [Test]
        public void Audience_RewardSilverFlow_Conserved()
        {
            var w = World(Data());
            int Total() => w.Economy.Treasury.Balance + w.Characters.All.Sum(c => c.Wallet.Balance);
            int before = Total();
            Audience(w, "reward_generous", 1, Fact(w, "help", 1, 2));
            Assert.AreEqual(before, Total(), "은화는 금고에서 지갑으로 옮겨질 뿐이다");
            Assert.AreEqual(50, C(w, 1).Wallet.Balance);
        }

        [Test]
        public void Audience_RewardSilverShort_RejectsNoSilver()
        {
            var w = World(Data());
            Talehold.Sim.Economy.Silver.Burn(w.Economy.Treasury, 81); // 19 남음
            Assert.AreEqual("err.no_silver", Call(w, "reward", 1, Fact(w, "help", 1, 2)).ErrorKey);
        }

        [Test]
        public void Audience_CiteAlreadyUsedInGroup_RejectsNoCite()
        {
            var w = World(Data());
            var help = Fact(w, "help", 1, 2);
            Audience(w, "reward", 1, help);
            RunTo(w, At(2, 9));
            Assert.AreEqual("err.no_cite", Call(w, "reward_generous", 1, help).ErrorKey, "같은 묶음(reward)으로 이미 인용한 사실");
        }

        [Test]
        public void Audience_Reward_RivalEnvies()
        {
            var data = Data(real: RealStorylets("audience_reward_envy"));
            var w = World(data);
            var cause = Fact(w, "grudge_seed", 2, 1);
            var track = new TrackedValue(0f, 100f, 8, data.Balance.Log);
            track.Change(cause, 40f, w.Clock.Tick);
            C(w, 2).Motives.Add(new Motive("grudge", Id(1), track, 1, cause));
            Audience(w, "reward", 1, Fact(w, "help", 1, 3));
            var story = Stories(w).Single();
            Assert.AreEqual("audience_reward_envy", story.SubType);
            CollectionAssert.AreEqual(new[] { Id(1), Id(2) }, story.Actors, "상 받은 사람, 시샘하는 사람(앙금이 있는 비참석자)");
        }

        // ---------- 꾸짖음 (24.6) ----------

        [Test]
        public void Audience_Reprimand_VictimGetsSidedMemory()
        {
            var w = World(Data());
            var argue = Fact(w, "argue", 1, 2);
            Audience(w, "reprimand", 1, argue);
            Assert.IsTrue(HasMemory(w, 1, "LordReprimanded"));
            Assert.IsTrue(HasMemory(w, 2, "LordSidedWithMe", 1), "당한 사람에게 '성주가 내 편', 대상 = 꾸중 들은 사람");
            Assert.AreEqual(5, Mood(w, 2, "event.occasion.audience.reprimand.victim"));
            Assert.IsFalse(HasMemory(w, 3, "LordSidedWithMe"), "관련 없는 사람은 아니다");
            Assert.IsFalse(HasMemory(w, 1, "LordSidedWithMe"), "손님은 victim이 아니다");
        }

        [Test]
        public void Audience_Reprimand_NoVictim_SkipsVictimEffects()
        {
            var w = World(Data());
            Audience(w, "reprimand", 1, Fact(w, "Shirked", 1));
            Assert.IsTrue(HasMemory(w, 1, "LordReprimanded"));
            Assert.IsFalse(w.Characters.All.Any(c => c.Memories.Items.Any(m => m.Type == "LordSidedWithMe")), "대상 없는 잘못은 victim 효과를 건너뛴다");
        }

        [Test]
        public void Audience_Reprimand_DifferentTraits_DifferentEvents()
        {
            var real = RealStorylets("audience_reprimand_mend", "audience_reprimand_shrink");
            var a = World(Data(real: real));
            C(a, 1).Traits.Add("workaholic");
            Audience(a, "reprimand", 1, Fact(a, "argue", 1, 2));
            var b = World(Data(real: RealStorylets("audience_reprimand_mend", "audience_reprimand_shrink")));
            C(b, 1).Traits.Add("coward");
            Audience(b, "reprimand", 1, Fact(b, "argue", 1, 2));
            Assert.AreEqual("audience_reprimand_mend", Stories(a).Single().SubType);
            Assert.AreEqual("audience_reprimand_shrink", Stories(b).Single().SubType, "같은 꾸중이라도 성격이 다르면 다른 사건");
            Assert.IsNotNull(C(a, 1).Motives.Find("shame", null), "고친다: 수치 동기(addMotive)");
            Assert.IsNull(C(b, 1).Motives.Find("shame", null));
        }

        // ---------- 검증기 (24.11) ----------

        [Test]
        public void Validator_CiteKindUnknownSubType_Error()
        {
            var data = Data(strict: false, occasions: OccasionJson.Replace(@"""citeKinds"": [""argue"", ""Shirked""]", @"""citeKinds"": [""argue"", ""NoSuchKind""]"));
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.Source == "occasions.json" && e.Message.Contains("NoSuchKind")), string.Join("\n", errors));
        }

        [Test]
        public void Validator_CiteGroupDifferentKinds_Error()
        {
            var data = Data(strict: false, occasions: OccasionJson.Replace(@"""silver"": 50, ""citeGroup"": ""reward"", ""citeKinds"": [""help"", ""HeroicMoment""]", @"""silver"": 50, ""citeGroup"": ""reward"", ""citeKinds"": [""help""]"));
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.Source == "occasions.json" && e.Message.Contains("인용 묶음")), string.Join("\n", errors));
        }

        [Test]
        public void Validator_RevealConcernsNonInteger_Error()
        {
            var data = Data(strict: false, occasions: OccasionJson.Replace("revealConcerns(guest, 2)", "revealConcerns(guest, 1.5)"));
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.Message.Contains("revealConcerns")), string.Join("\n", errors));
        }

        // ---------- 봇 (24.15) ----------

        [Test]
        public void LeverAllBot_Audience_UsesListen()
        {
            var data = Data();
            data.Balance.Headless.LeverAll.Occasions = new List<string> { "audience" };
            data.Balance.Headless.LeverAll.Options = new Dictionary<string, List<string>> { ["audience"] = new List<string> { "listen" } };
            var w = World(data, hour: 5);
            var bot = new Talehold.Sim.Run.LeverAllBot(data, new Talehold.Sim.Run.IdleBot());
            for (int i = 0; i < 4 * 60; i++) { bot.BeforeTick(w); w.Tick(); }
            var r = w.Occasions.All.First();
            Assert.AreEqual("listen", r.Option, "정한 갈래 listen");
            CollectionAssert.AreEqual(new[] { Id(1) }, r.Participants, "돌림의 첫 사람");
        }

        [Test]
        public void LeverAllBot_OptionOrder_FallsBackWhenFirstRejected()
        {
            // 차례 reward → listen (24.15): 공적이 없으면 reward가 err.no_cite라 listen을 연다
            var data = Data();
            data.Balance.Headless.LeverAll.Occasions = new List<string> { "audience" };
            data.Balance.Headless.LeverAll.Options = new Dictionary<string, List<string>> { ["audience"] = new List<string> { "reward", "listen" } };
            var w = World(data, hour: 5);
            var bot = new Talehold.Sim.Run.LeverAllBot(data, new Talehold.Sim.Run.IdleBot());
            for (int i = 0; i < 4 * 60; i++) { bot.BeforeTick(w); w.Tick(); }
            Assert.AreEqual("listen", w.Occasions.All.First().Option, "공적이 없으면 다음 갈래");

            // 공적(help, 첫 관련 캐릭터 = 손님)이 있으면 reward를 열고 그 사실을 인용한다
            var merit = World(data, hour: 5);
            var help = Fact(merit, "help", 1, 2);
            var bot2 = new Talehold.Sim.Run.LeverAllBot(data, new Talehold.Sim.Run.IdleBot());
            for (int i = 0; i < 4 * 60; i++) { bot2.BeforeTick(merit); merit.Tick(); }
            var r = merit.Occasions.All.First();
            Assert.AreEqual("reward", r.Option, "공적이 있으면 첫 갈래");
            Assert.AreEqual(help, r.Cite);
        }

        [Test]
        public void Validator_LeverAllOptionsEmptyOrUnknown_Error()
        {
            var data = Data(strict: false);
            data.Balance.Headless.LeverAll.Occasions = new List<string> { "audience" };
            data.Balance.Headless.LeverAll.Options = new Dictionary<string, List<string>> { ["audience"] = new List<string> { "reward", "bribe" } };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.Message.Contains("갈래 'bribe'")), string.Join("\n", errors));
            data.Balance.Headless.LeverAll.Options["audience"] = new List<string>();
            errors.Clear();
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.Message.Contains("목록이 비었습니다")), string.Join("\n", errors));
        }

        // ---------- 하루에 부르는 수 (24.6) ----------

        [Test]
        public void Audience_PerDay_SecondWaitsForFirstThenLimitByPlace()
        {
            var w = World(Data(occasions: OccasionJson.Replace(@"""place"": ""keep"",", @"""place"": ""keep"", ""perDay"": 3,")), people: 4);
            var first = Audience(w, "listen", 1);
            Assert.AreEqual(OccasionStatus.Held, first.Status);
            Assert.AreEqual("err.occasion_place", Call(w, "listen", 2).ErrorKey, "앞 부름이 끝나기 전에는 다음 부름을 열지 않는다(한 칸에 둘이 겹치지 않는다)");
            RunTo(w, w.Clock.Tick + 50);
            Assert.AreEqual(OccasionStatus.Done, first.Status);
            Assert.AreEqual("err.occasion_daily_limit", Call(w, "listen", 1).ErrorKey, "같은 사람은 dailyPerPerson 1 그대로");
            var second = Audience(w, "listen", 2);
            RunTo(w, w.Clock.Tick + 50);
            Assert.AreEqual(OccasionStatus.Done, second.Status);
            Audience(w, "listen", 3);
            RunTo(w, w.Clock.Tick + 50);
            Assert.AreEqual("err.occasion_place", Call(w, "listen", 4).ErrorKey, "같은 장소 하루 perDay(3)를 넘으면 장소 거절");
        }
    }
}
