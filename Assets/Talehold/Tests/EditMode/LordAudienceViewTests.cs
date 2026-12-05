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
using Talehold.View.Lord;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>
    /// 부름의 화면 (07 7.17 부름 판, 24.18 단계 3 화면): 주민 카드의 [부르기], 부름 판, 띠의 부름 줄. 세계는 LordAudienceTests와 같은 인라인 정의다
    /// (성 keep의 서는 지점 하나, 주민 셋, 금고 100). 띠가 보이게 식탁 정의도 둔다(장소가 없어 열리지는 않는다).
    /// </summary>
    public class LordAudienceViewTests
    {
        const string BalanceJson = @"{ ""lord"": { ""attentionMax"": 6, ""attentionStart"": 4, ""attentionPerDay"": 2, ""attentionHour"": 6,
            ""attentionAfterWave"": 1, ""refilledImportance"": 1, ""cancelledImportance"": 2, ""heldImportance"": 3, ""concernImportance"": 3,
            ""hostileLabels"": [""hostile""] },
            ""listen"": { ""motiveWeight"": 0.2, ""requestWeight"": 8, ""factorWeight"": 3 },
            ""hud"": { ""lord"": { ""pickerColumns"": 8, ""occasion"": ""dinner"", ""summon"": ""audience"", ""citeRows"": 2, ""doneClearHour"": 6 } } }";

        const string OccasionJson = @"[
            { ""id"": ""dinner"", ""labelKey"": ""occasion.dinner"", ""participants"": [2, 4], ""attention"": 1, ""dailyPerPerson"": 1,
              ""gather"": { ""when"": ""hour"", ""hour"": 18, ""place"": ""canteen"", ""furniture"": ""table"", ""furnitureCount"": 1, ""perDay"": 1 },
              ""cost"": { ""foodPerGuest"": 2 } },
            { ""id"": ""audience"", ""labelKey"": ""occasion.audience"", ""participants"": [1, 1], ""attention"": 1, ""dailyPerPerson"": 1,
              ""unavailableCategories"": [""breakdown""],
              ""gather"": { ""when"": ""now"", ""place"": ""keep"", ""slots"": [""work"", ""free""], ""action"": ""S19_SceneAudience"", ""timeoutMinutes"": 120, ""durationMinutes"": 45 },
              ""optionRequired"": true,
              ""options"": [
                { ""id"": ""listen"", ""repeatWindowDays"": 3, ""baseEffects"": [ ""guest.mood += 4 (2d)"" ], ""repeatEffects"": [ ""guest.mood += 1 (1d)"" ] },
                { ""id"": ""reward"", ""silver"": 20, ""citeGroup"": ""reward"", ""citeKinds"": [""help""], ""citeWindowDays"": 7, ""repeatWindowDays"": 5,
                  ""baseEffects"": [ ""guest.loyalty += 6"" ] },
                { ""id"": ""reprimand"", ""citeKinds"": [""argue""], ""citeWindowDays"": 3, ""baseEffects"": [ ""guest.loyalty -= 3"" ] } ] }
        ]";

        const string ActionsJson = @"[
            { ""id"": ""S19_SceneAudience"", ""motion"": ""talk"", ""category"": ""scene"", ""base"": 0, ""labelKey"": ""action.scene.audience"",
              ""exec"": { ""kind"": ""stay"", ""activity"": ""Socializing"", ""place"": ""occasion"" } }
        ]";

        // 갈래의 citeKinds가 알려진 사실 종류여야 검증을 지난다(LordAudienceTests와 같은 정의)
        const string InteractionsJson = @"[
            { ""id"": ""help"", ""name"": ""돕기"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 1, ""selectable"": false,
              ""success"": [ { ""who"": ""targetToSelf"", ""axis"": ""affinity"", ""delta"": 2 } ] },
            { ""id"": ""argue"", ""name"": ""언쟁"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 1, ""selectable"": false,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -2 } ] }
        ]";

        const string EconomyJson = @"{ ""prices"": { ""food"": 3 }, ""targetFoodStockDays"": 0 }";

        const string ScheduleJson = @"{ ""variants"": { ""default"": [ { ""from"": 0, ""to"": 6, ""slot"": ""sleep"" }, { ""from"": 6, ""to"": 17, ""slot"": ""work"" }, { ""from"": 17, ""to"": 24, ""slot"": ""free"" } ] } }";

        static readonly string[] Names = { "가론", "미라", "브론" };

        /// <summary>화면 문구: strings/ko/lord_view.json·lord.json에서 시험에 닿는 것만 옮겼다.</summary>
        static Dictionary<string, string> StringsTable() => new Dictionary<string, string>
        {
            ["occasion.dinner"] = "식탁", ["occasion.audience"] = "부름",
            ["occasion.audience.listen"] = "이야기를 듣는다", ["occasion.audience.reward"] = "상을 준다", ["occasion.audience.reprimand"] = "꾸짖는다",
            ["log.command.HoldOccasion.audience"] = "성주가 {0:을/를} 성으로 불렀다.", ["log.occasion.audience.held"] = "{0:이/가} 성주 앞에 섰다.",
            ["log.occasion.Cancelled"] = "{0} 자리를 접었다.", ["log.test.help"] = "{0:이/가} {1:을/를} 도왔다.",
            ["hud.lord.status.Pending"] = "보내는 중", ["hud.lord.status.Booked"] = "잡힘", ["hud.lord.status.Gathering"] = "모이는 중",
            ["hud.lord.status.Held"] = "식사 중", ["hud.lord.status.Done"] = "끝남",
            ["hud.lord.status.audience.Booked"] = "부르는 중", ["hud.lord.status.audience.Gathering"] = "성으로 오는 중",
            ["hud.lord.status.audience.Held"] = "성주 앞에 섰다", ["hud.lord.status.audience.Done"] = "끝남",
            ["hud.lord.entry"] = "{0} · {1}", ["hud.lord.entry.tip"] = "{0}\n{1} · {2}",
            ["hud.lord.entry.now"] = "{0} · {1}", ["hud.lord.entry.now.tip"] = "{0} · {1}\n{2}",
            ["hud.lord.when.today"] = "오늘 {0}시", ["hud.lord.when.tomorrow"] = "내일 {0}시", ["hud.lord.when.day"] = "{0}일 {1}시",
            ["hud.lord.summon.next"] = "짬 {0} · 무엇으로 부를지 판에서 고른다",
            ["lord.aud.title"] = "{0:을/를} 성으로 부른다", ["lord.aud.guide"] = "무엇으로 부를지 고른다",
            ["lord.aud.guide.cite"] = "근거로 들 일을 고른다", ["lord.aud.rejected"] = "부르지 못했다: {0}", ["lord.aud.gone"] = "{0:은/는} 지금 부를 수 없다: {1}",
            ["lord.aud.option.hint"] = "짬 {0}", ["lord.aud.option.hint.silver"] = "짬 {0} · 은화 {1}",
            ["lord.aud.who"] = "{0} · {1}", ["lord.aud.basis"] = "{0} ({1})", ["lord.aud.basis.none"] = "근거로 드는 일 없이 부른다",
            ["lord.aud.basis.missing"] = "근거로 들 일이 없다",
            ["lord.aud.cost"] = "짬 {0}", ["lord.aud.cost.silver"] = "짬 {0} · 은화 {1} (금고에서 {2}에게)",
            ["lord.aud.when.now"] = "곧 하던 일을 놓고 성으로 걸어온다 (기다림 {0}분)",
            ["lord.aud.expect.repeat"] = "얼마 전({0}일 안)에도 같은 일로 불렀다. 덜 먹힌다",
            ["lord.aud.expect.open"] = "어떻게 받아들일지는 {0:이/가} 정한다",
            ["lord.aud.err.no_cite"] = "최근 {0}일 안에 근거로 들 일이 없다",
            ["lord.aud.err.no_cite.reward"] = "최근 {0}일 안에 내세울 공적이 없다",
            ["lord.aud.err.occasion_time"] = "지금은 부를 때가 아니다",
            ["lord.aud.err.occasion_daily_limit"] = "오늘은 이미 불렀다",
            ["lord.pick.err.no_attention"] = "짬이 모자라다",
            ["occasion.why.asleep"] = "자고 있다", ["occasion.why.daily_limit"] = "오늘은 이미 불렸다", ["lord.pick.occasion.why.daily_limit"] = "오늘 이미 불렸다",
            ["info.time"] = "{0}일 {1}", ["lord.pick.unknown"] = "-",
        };

        static GameData Data(int attentionStart = 4)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>(BalanceJson.Replace("\"attentionStart\": 4", "\"attentionStart\": " + attentionStart)),
                Occasions = JsonData.Parse<List<OccasionDef>>(OccasionJson),
                Actions = JsonData.Parse<List<ActionDef>>(ActionsJson),
                Interactions = JsonData.Parse<List<InteractionDef>>(InteractionsJson),
                Economy = JsonData.Parse<EconomyDef>(EconomyJson),
                Schedule = JsonData.Parse<ScheduleDef>(ScheduleJson),
                Jobs = new List<JobDef> { new JobDef { Id = "farmer", Name = "농부", Kind = "employed", Workplace = "farm" } },
            };
            data.Languages["ko"] = new Talehold.Data.Text.Strings(StringsTable());
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            var mine = errors.Where(e => e.Source == "occasions.json" && (e.Message.Contains("갈래") || e.Message.Contains("slots"))).Select(e => e.ToString()).ToList();
            CollectionAssert.IsEmpty(mine, "시험 정의의 자리 검증 오류");
            return data;
        }

        static long At(int day, int hour, int minute = 0) => (day - 1) * (long)SimClock.MinutesPerDay + hour * SimClock.MinutesPerHour + minute;

        static readonly Tile KeepTile = new Tile(8, 3);

        static World World(GameData data, int hour = 9)
        {
            const int width = 12, height = 7;
            var grid = new WalkableGrid(width, height, Enumerable.Repeat(true, width * height).ToArray());
            var map = new MapDef { Id = "audience_view_test", Size = new[] { width, height }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["keep"] = new List<int[]> { new[] { KeepTile.X, KeepTile.Y } };
            var w = new World(1UL, At(1, hour), RunPhase.Life, data.Balance.Log);
            w.AttachMap(map, new FurnitureDef[0], new[] { new FacilityDef { Id = "keep", Start = FacilityStarts.Built } });
            w.AttachEconomy(new Talehold.Sim.Economy.EconomyState(data.Economy, data.Balance.Log));
            Talehold.Sim.Economy.Silver.Mint(w.Economy.Treasury, 100);
            for (int i = 0; i < Names.Length; i++)
            {
                var c = new Character(w.Ids.NextCharacter(), "t" + i, Names[i], "human", "adult", data.Balance.Log) { Position = new Tile(i * 2, 6), JobId = "farmer" };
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

        static CharacterId Id(int i) => new CharacterId(i);

        static EntryId Help(World w, int actor, int target, long tick) =>
            w.Log.Record(tick, LogType.Interaction, "help", 3, new[] { Id(actor), Id(target) }, textKey: "log.test.help",
                textArgs: new[] { Names[actor - 1], Names[target - 1] }).Id;

        static AudiencePanelModel Panel(World w, GameData data, int who)
        {
            var m = new AudiencePanelModel();
            m.Open(w, data, Id(who));
            return m;
        }

        static void RunTo(World w, long tick)
        {
            while (w.Clock.Tick < tick) w.Tick();
        }

        // ---------- 주민 카드의 [부르기] ----------

        [Test]
        public void ResidentCardModel_Summon_EnqueuesHoldOccasionOnly()
        {
            var data = Data();
            var w = World(data);
            var button = AudiencePanelModel.Button(w, data, Id(1));
            Assert.IsTrue(button.Visible);
            Assert.IsTrue(button.Enabled, button.ReasonKey);
            Assert.AreEqual("짬 1 · 무엇으로 부를지 판에서 고른다", button.Line, "눌리면 단추 아래에 안내");

            var m = Panel(w, data, 1);
            Assert.AreEqual("listen", m.Option, "첫 열린 갈래를 고른 채로 연다");
            Assert.IsTrue(m.CanSubmit, m.SubmitReasonKey);
            int history = w.Commands.History.Count;
            string before = StateHasher.Dump(w);
            var cmd = m.Submit(w);
            Assert.IsNotNull(cmd);
            Assert.AreEqual(before, StateHasher.Dump(w), "넣기만 하고 세계를 바꾸지 않는다");
            Assert.AreEqual(1, w.Commands.PendingCount);
            Assert.AreEqual("audience", cmd.Kind);
            Assert.AreEqual("listen", cmd.Option);
            CollectionAssert.AreEqual(new[] { Id(1) }, cmd.Participants);
            Assert.IsFalse(cmd.Cite.IsValid, "듣기는 인용이 없다");
            Assert.IsNull(m.Submit(w), "결과를 읽기 전에는 다시 보내지 않는다");
            Assert.AreEqual(DinnerSent.Waiting, m.Poll(w, out _));

            w.Tick();
            Assert.AreEqual(history + 1, w.Commands.History.Count, "명령 하나만 처리됐다");
            Assert.AreSame(cmd, w.Commands.History.Last().Command);
            Assert.AreEqual(DinnerSent.Accepted, m.Poll(w, out var none));
            Assert.IsNull(none);
            Assert.AreEqual("audience", w.Occasions.All.Single().Kind, "자리 기록은 Sim이 명령으로 만든다");
        }

        [Test]
        public void SummonButton_Blocked_ShowsPersonOrCommonReason()
        {
            var data = Data();
            var w = World(data);
            w.Characters.Get(Id(2)).Activity = Activity.Sleeping;
            var asleep = AudiencePanelModel.Button(w, data, Id(2));
            Assert.IsFalse(asleep.Enabled);
            Assert.AreEqual(OccasionWhy.Asleep, asleep.ReasonKey, "사람 까닭이 먼저");
            Assert.AreEqual("자고 있다", asleep.Line);

            var night = World(data, hour: 3); // 0~6시는 sleep 칸, 깨어 있다
            var time = AudiencePanelModel.Button(night, data, Id(1));
            Assert.IsFalse(time.Enabled);
            Assert.AreEqual("err.occasion_time", time.ReasonKey, "모든 갈래가 같이 막히는 까닭(인용 없는 갈래의 키)");
            Assert.AreEqual("지금은 부를 때가 아니다", time.Line);

            var poor = World(Data(attentionStart: 0));
            var attention = AudiencePanelModel.Button(poor, Data(attentionStart: 0), Id(1));
            Assert.AreEqual("err.no_attention", attention.ReasonKey);
            Assert.AreEqual("짬이 모자라다", attention.Line, "판 문구가 없으면 고르기판 문구(lord.pick.*)");

            var m = Panel(w, data, 1);
            Assert.IsNotNull(m.Submit(w));
            w.Tick();
            RunTo(w, At(1, 12));
            var daily = AudiencePanelModel.Button(w, data, Id(1));
            Assert.AreEqual(OccasionWhy.DailyLimit, daily.ReasonKey, "오늘 이미 불렀다");
            Assert.AreEqual("오늘 이미 불렸다", daily.Line);
        }

        // ---------- 부름 판 ----------

        [Test]
        public void AudiencePanelModel_OptionReasons_MatchSimQuery()
        {
            var data = Data();
            var w = World(data);
            var m = Panel(w, data, 1);
            var states = Occasions.OptionStates(w, "audience", Id(1));
            CollectionAssert.AreEqual(states.Select(s => s.option).ToArray(), m.Options.Select(o => o.Id).ToArray(), "정의 차례");
            CollectionAssert.AreEqual(states.Select(s => s.error).ToArray(), m.Options.Select(o => o.ReasonKey).ToArray(), "잠김 까닭은 Sim 질의 그대로");
            var reward = m.Options.Single(o => o.Id == "reward");
            Assert.IsFalse(reward.Open);
            Assert.AreEqual("최근 7일 안에 내세울 공적이 없다", reward.Sub, "갈래별 화면 문구(lord.aud.{키}.{갈래})와 인용 기간");
            Assert.AreEqual("최근 3일 안에 근거로 들 일이 없다", m.Options.Single(o => o.Id == "reprimand").Sub, "갈래별 문구가 없으면 lord.aud.{키}");
            Assert.AreEqual("짬 1", m.Options.Single(o => o.Id == "listen").Sub, "열린 갈래는 드는 것");
            Assert.AreEqual("이야기를 듣는다", m.Options[0].Label);
            Assert.IsFalse(m.Select(w, data, "reward"), "잠긴 갈래는 고를 수 없다");
            Assert.AreEqual("listen", m.Option);
            Assert.AreEqual("가론을 성으로 부른다", m.Title);
        }

        [Test]
        public void AudiencePanelModel_CiteCandidates_RecentFirstDefaultLatest()
        {
            var data = Data();
            var w = World(data);
            var oldest = Help(w, 1, 2, At(1, 6));
            var middle = Help(w, 1, 3, At(1, 7));
            var latest = Help(w, 1, 2, At(1, 8));
            var m = Panel(w, data, 1);
            Assert.IsTrue(m.Options.Single(o => o.Id == "reward").Open);
            Assert.AreEqual("짬 1 · 은화 20", m.Options.Single(o => o.Id == "reward").Sub);
            Assert.IsTrue(m.Select(w, data, "reward"));
            Assert.IsTrue(m.NeedsCite);
            var def = w.Occasions.Def("audience");
            var sim = Occasions.CiteCandidates(w, def, def.Option("reward"), Id(1)).Select(e => e.Id).ToArray();
            CollectionAssert.AreEqual(new[] { latest, middle, oldest }, sim, "Sim 차례: 최근 먼저");
            CollectionAssert.AreEqual(new[] { latest, middle }, m.Cites.Select(c => c.Id).ToArray(), "hud.lord.citeRows(2)줄까지 Sim 차례 그대로");
            Assert.AreEqual(1, m.MoreCites);
            Assert.AreEqual(latest, m.Cite, "기본은 가장 최근");
            Assert.IsTrue(m.Cites[0].Selected);
            Assert.AreEqual("가론이 미라를 도왔다.", m.Cites[0].Text, "사실의 문장 그대로");
            Assert.AreEqual("1일 08:00", m.Cites[0].When);
            Assert.AreEqual("가론이 미라를 도왔다. (1일 08:00)", m.Basis);

            Assert.IsTrue(m.PickCite(w, data, middle));
            Assert.AreEqual(middle, m.ToCommand().Cite);
            Assert.IsFalse(m.PickCite(w, data, oldest), "보이지 않는 후보는 누를 수 없다");
            Assert.AreEqual("짬 1 · 은화 20 (금고에서 가론에게)", m.Cost);
            Assert.AreEqual(Occasions.Quote(w, def, 1, "reward").Reward, m.Quote.Reward, "셈은 Sim 그대로");
            Assert.AreEqual(Occasions.Check(w, m.ToCommand()), m.SubmitReasonKey);
            Assert.IsTrue(m.CanSubmit);
        }

        [Test]
        public void AudiencePanelModel_FactsAndExpectations_Separated()
        {
            var data = Data();
            var w = World(data);
            var m = Panel(w, data, 1);
            Assert.AreEqual("가론 · 농부", m.WhoText);
            Assert.AreEqual("근거로 드는 일 없이 부른다", m.Basis);
            Assert.AreEqual("짬 1", m.Cost);
            Assert.IsFalse(m.CostShort);
            Assert.AreEqual("곧 하던 일을 놓고 성으로 걸어온다 (기다림 120분)", m.When);
            CollectionAssert.AreEqual(new[] { "어떻게 받아들일지는 가론이 정한다" }, m.Expectations, "예상이 없으면 열린 말");
            Assert.AreEqual("무엇으로 부를지 고른다", m.Guide);

            // 들은 뒤 이틀째 다시 부르면 되풀이(repeatWindowDays 3): 예상 칸에만 보인다
            Assert.IsNotNull(m.Submit(w));
            w.Tick();
            var r = w.Occasions.All.Last();
            for (int i = 0; i < 300 && !r.BaseApplied; i++) w.Tick();
            Assert.IsTrue(r.BaseApplied);
            RunTo(w, At(2, 9));
            var def = w.Occasions.Def("audience");
            Assert.IsTrue(Occasions.WouldRepeat(w, def, def.Option("listen"), Id(1)), "Sim 질의: 창 안이다");
            Assert.IsFalse(Occasions.WouldRepeat(w, def, def.Option("listen"), Id(2)), "부르지 않은 사람은 되풀이가 아니다");
            var again = Panel(w, data, 1);
            CollectionAssert.AreEqual(new[] { "얼마 전(3일 안)에도 같은 일로 불렀다. 덜 먹힌다" }, again.Expectations);
            Assert.AreEqual("근거로 드는 일 없이 부른다", again.Basis, "사실 칸은 그대로");
            RunTo(w, At(5, 9));
            Assert.IsFalse(Occasions.WouldRepeat(w, def, def.Option("listen"), Id(1)), "창이 지나면 되풀이가 아니다");
        }

        [Test]
        public void AudiencePanelModel_Rejected_ReopensWithReason()
        {
            var data = Data();
            var w = World(data);
            var m = Panel(w, data, 1);
            var cmd = m.Submit(w);
            Assert.IsNotNull(cmd);
            w.Characters.Get(Id(1)).Activity = Activity.Sleeping;
            w.Tick();
            Assert.AreEqual(DinnerSent.Rejected, m.Poll(w, out var key));
            Assert.AreEqual("err.occasion_unavailable", key);
            m.Open(w, data, Id(1), cmd.Option, cmd.Cite, key);
            Assert.IsTrue(m.GuideBad);
            Assert.AreEqual("부르지 못했다: 자고 있다", m.Guide, "거절 키 대신 그 사람의 까닭");
            Assert.IsFalse(m.CanSubmit);
            Assert.AreEqual(OccasionWhy.Asleep, m.SubmitReasonKey);
            Assert.IsEmpty(w.Occasions.All);
        }

        // ---------- 띠 ----------

        [Test]
        public void LordStripModel_Audience_ShowsOptionAndStatus()
        {
            var data = Data();
            var w = World(data);
            var strip = new LordStripModel();
            var m = Panel(w, data, 2);
            var cmd = m.Submit(w);
            Assert.IsTrue(strip.Update(w, data, cmd));
            var pending = strip.Entries.Single();
            Assert.IsTrue(pending.Pending);
            Assert.AreEqual("이야기를 듣는다 · 보내는 중", pending.Text, "부르면 바로 오는 자리는 시각 대신 갈래");
            Assert.AreNotEqual("hud.lord.status.Pending", strip.TableReasonKey, "부름을 보내는 중에도 [식탁]은 기다리지 않는다");

            w.Tick();
            strip.Update(w, data);
            var e = strip.Entries.Single();
            var r = w.Occasions.All.Single();
            Assert.IsFalse(e.Pending);
            CollectionAssert.AreEqual(new[] { Id(2) }, e.Guests);
            Assert.AreEqual(Id(2), e.Focus, "누르면 그 주민으로 간다");
            Assert.AreEqual("keep", e.Place);
            string word = StringsTable()["hud.lord.status.audience." + r.Status];
            Assert.AreEqual("이야기를 듣는다 · " + word, e.Text, "상태 낱말은 종류별 문구");
            Assert.AreEqual("미라 · 이야기를 듣는다\n" + word, e.Tip);

            for (int i = 0; i < 300 && r.Status != OccasionStatus.Held; i++) w.Tick();
            Assert.AreEqual(OccasionStatus.Held, r.Status);
            strip.Update(w, data);
            Assert.AreEqual("이야기를 듣는다 · 성주 앞에 섰다", strip.Entries.Single().Text);
        }

        [Test]
        public void HudLordValidator_UnknownSummon_Error()
        {
            List<string> Errors(GameData data)
            {
                var errors = new List<DataError>();
                Validator.Validate(data, errors);
                return errors.Where(e => e.Source == "balance.json" && e.Message.StartsWith("hud.lord")).Select(e => e.Message).ToList();
            }

            CollectionAssert.IsEmpty(Errors(Data()), "시험 정의 자체는 맞다");
            var bad = Data();
            bad.Balance.Hud.Lord.Summon = "court";
            bad.Balance.Hud.Lord.CiteRows = 0;
            var errors2 = Errors(bad);
            Assert.IsTrue(errors2.Any(m => m.Contains("자리 종류 'court'가 없습니다")), string.Join("\n", errors2));
            Assert.IsTrue(errors2.Any(m => m.Contains("citeRows")), string.Join("\n", errors2));
            var none = Data();
            none.Balance.Hud.Lord.Summon = null;
            CollectionAssert.IsEmpty(Errors(none), "비우면 [부르기]를 두지 않는다(오류가 아니다)");
            var w = World(none);
            Assert.IsFalse(AudiencePanelModel.Button(w, none, Id(1)).Visible);
        }
    }
}
