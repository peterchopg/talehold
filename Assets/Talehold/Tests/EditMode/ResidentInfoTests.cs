using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Info;
using UnityEngine;

namespace Talehold.Tests
{
    public class ResidentInfoTests
    {
        static GameData _data;
        static World _world;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
            _world = NewRun.Create(_data, 2UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 10 * SimClock.MinutesPerDay; i++) _world.Tick();
        }

        static IEnumerable<string> AllText(ResidentInfo info) =>
            new[] { info.Header, info.Action, info.Mood, info.Loyalty, info.Stress, info.Wallet, info.Arrears ?? "", info.LifeTitle, info.Why?.Text ?? "" }
                .Concat(info.ActionWhy).Concat(info.MoodFactors).Concat(info.LoyaltyWhy).Concat(info.StressWhy)
                .Concat(info.Needs.Select(n => n.label))
                .Concat(info.Relations.SelectMany(r => new[] { r.Text, r.Axes, r.Recent ?? "" }))
                .Concat(info.Life.SelectMany(l => new[] { l.Text }.Concat(l.Causes.Select(c => c.Text))));

        [Test]
        public void PanelLinesCoverEveryTabAndExpandLife()
        {
            var c = _world.Characters.All.OrderBy(x => x.Id.Value).First();
            var info = ResidentInfo.Build(_world, _data, c.Id, allLife: true);
            var none = new HashSet<int>();

            var overview = InfoPanel.Lines(info, InfoPanel.Tab.Overview, true, none, _data.Strings);
            Assert.AreEqual(InfoPanel.LineKind.Section, overview[0].Kind);
            Assert.AreEqual(info.Action, overview[0].Text, "개요는 지금 행동 제목으로 시작");
            var bars = overview.Where(l => l.Kind == InfoPanel.LineKind.Bar).ToList();
            Assert.AreEqual(info.Needs.Count + 2 + info.Concerns.Count, bars.Count, "욕구 + 충성 + 스트레스 + 마음에 걸리는 것 막대");
            Assert.IsTrue(bars.Single(b => b.Text == info.Stress).Bad, "스트레스 막대는 빨간색");
            Assert.IsFalse(bars.Single(b => b.Text == info.Loyalty).Bad);
            // 행동 이유의 요인 줄은 [자세히]를 펼쳐야 보인다 (전투 결정은 늘 펼친다, 12.10)
            int actionLines = info.Why.Kind == WhyKind.Battle ? info.ActionWhy.Count : 0;
            Assert.AreEqual(actionLines + info.MoodFactors.Count + info.Memories.Count + info.LoyaltyWhy.Count + info.StressWhy.Count + info.Concerns.Count(x => x.why != null),
                overview.Count(l => l.Kind == InfoPanel.LineKind.Reason), "이유 줄은 모두 들여 쓴다");
            var openWhy = InfoPanel.Lines(info, InfoPanel.Tab.Overview, true, none, _data.Strings, whyOpen: true);
            int openLines = info.Why.Kind == WhyKind.Battle || info.Why.Kind == WhyKind.Main || info.Why.Kind == WhyKind.Shirk ? info.ActionWhy.Count : 0;
            Assert.AreEqual(overview.Count(l => l.Kind == InfoPanel.LineKind.Reason) - actionLines + openLines,
                openWhy.Count(l => l.Kind == InfoPanel.LineKind.Reason), "[자세히]를 펼치면 요인 줄이 붙는다");

            var relations = InfoPanel.Lines(info, InfoPanel.Tab.Relations, true, none, _data.Strings);
            Assert.AreEqual(info.Relations.Count, relations.Count(l => l.Kind == InfoPanel.LineKind.Section));

            var life = InfoPanel.Lines(info, InfoPanel.Tab.Life, true, none, _data.Strings);
            Assert.AreEqual(InfoPanel.LineKind.AllToggle, life[0].Kind);
            StringAssert.StartsWith("☑", life[0].Text);
            StringAssert.StartsWith("☐", InfoPanel.Lines(info, InfoPanel.Tab.Life, false, none, _data.Strings)[0].Text);
            var rows = life.Where(l => l.Kind == InfoPanel.LineKind.LifeRow).ToList();
            Assert.AreEqual(info.Life.Count, rows.Count);
            Assert.AreEqual(0, life.Count(l => l.Kind == InfoPanel.LineKind.Cause), "접힌 줄은 원인을 숨긴다");
            Assert.IsTrue(rows.All(r => r.Text.StartsWith("▶ ")));
            Assert.AreEqual(info.Life.Count(l => l.Star), rows.Count(r => r.Star));

            Assume.That(info.Life.Count > 0, "인생 기록이 있어야 펼치기를 본다");
            var first = info.Life[0];
            var opened = InfoPanel.Lines(info, InfoPanel.Tab.Life, true, new HashSet<int> { first.Entry.Value }, _data.Strings);
            var openRow = opened.First(l => l.Kind == InfoPanel.LineKind.LifeRow);
            Assert.IsTrue(openRow.Open);
            StringAssert.StartsWith("▼ ", openRow.Text);
            Assert.AreEqual(System.Math.Max(1, first.Causes.Count) + first.Effects.Count, opened.Count(l => l.Kind == InfoPanel.LineKind.Cause),
                "펼치면 원인(없으면 뿌리 한 줄) + 남긴 것 (07 7.8)");

            Assert.AreEqual(InfoPanel.Signature(InfoPanel.Tab.Life, life), InfoPanel.Signature(InfoPanel.Tab.Life, InfoPanel.Lines(info, InfoPanel.Tab.Life, true, none, _data.Strings)));
            Assert.AreNotEqual(InfoPanel.Signature(InfoPanel.Tab.Life, life), InfoPanel.Signature(InfoPanel.Tab.Life, opened), "펼치면 다시 짓는다");
            Assert.AreEqual(0, InfoPanel.Lines(null, InfoPanel.Tab.Overview, false, none, _data.Strings).Count);
        }

        [Test]
        public void MissingCharacterIsNull()
        {
            Assert.IsNull(ResidentInfo.Build(_world, _data, new CharacterId(9999)));
        }

        [Test]
        public void EveryTextResolvesForEveryResident()
        {
            foreach (var c in _world.Characters.All)
            {
                var info = ResidentInfo.Build(_world, _data, c.Id, allLife: true);
                foreach (var text in AllText(info))
                    StringAssert.DoesNotContain("‹", text, $"{c.Name}: 문구 키가 없다");
            }
        }

        [Test]
        public void ResidentInfo_EveryResident_WhySentenceHasNoRawKey()
        {
            // 며칠 돌리며 모든 주민의 이유 문장에 빠진 키(‹›)가 없는지 본다 (12.13 단계 9). 밭 일·나르기가 섞이게 농부 둘, 태업이 나오게 반골 하나.
            // TALEHOLD_WHY_DUMP에 경로가 있으면 행동마다 고르게 표본을 쓴다(문구 검토용). 없으면 쓰지 않는다.
            string dump = System.Environment.GetEnvironmentVariable("TALEHOLD_WHY_DUMP");
            var sb = string.IsNullOrEmpty(dump) ? null : new System.Text.StringBuilder();
            var perAction = new Dictionary<string, int>();
            var seen = new HashSet<string>();
            var kinds = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
            var unknownWhy = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
            var situations = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
            int sentences = 0;
            void Count(SortedDictionary<string, int> table, string key) { table.TryGetValue(key, out int n); table[key] = n + 1; }
            // 중립 문장이 나온 갈래 (WhySentence.Matches의 차례대로)
            string UnknownCause(World world, Talehold.Sim.Characters.Character c)
            {
                var ctx = WhySentence.ContextOf(world, _data, c);
                var t = ctx.Trace;
                if (t == null) return "기록 없음";
                if (c.BusyUntilTick == long.MaxValue || Talehold.Sim.AI.DecisionSystem.OutsideDecision(world, c)) return "결정 밖의 일";
                if (ctx.Bound) return "대화에 묶임";
                if (t.Chosen.ActionId != ctx.ActionId)
                {
                    var cat = _data.Actions.Find(a => a.Id == ctx.ActionId)?.Category;
                    return "기록의 행동이 다름(지금 행동 범주 " + cat + ")";
                }
                if (!System.Nullable.Equals(t.Chosen.Target, ctx.ActionTarget)) return "기록의 대상이 다름";
                if (t.Tick < ctx.ActionStartTick) return "기록이 행동 시작보다 오래됨";
                return "알 수 없음";
            }
            void Look(World world, Talehold.Sim.Characters.Character c, string tag)
            {
                var info = ResidentInfo.Build(world, _data, c.Id);
                var why = info.Why;
                Count(kinds, why.Kind.ToString());
                if (why.Kind == WhyKind.Situation) Count(situations, why.Situation);
                string cause = why.Kind == WhyKind.Unknown ? UnknownCause(world, c) : null;
                if (cause != null) Count(unknownWhy, cause);
                if (why.Text == null) return;
                sentences++;
                StringAssert.DoesNotContain("‹", why.Text, $"{c.Name} {c.Action?.Def.Id}: 이유 문장의 문구 키가 없다");
                if (sb == null) return;
                string act = c.Action?.Def.Id ?? "-";
                string group = why.Kind == WhyKind.Main ? act : why.Kind + ":" + act;
                if (!seen.Add(group + "|" + why.Text)) return;
                perAction.TryGetValue(group, out int k);
                if (k >= 10) return;
                perAction[group] = k + 1;
                var t = c.Traces?.Latest;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                string F(IEnumerable<Talehold.Sim.AI.ScoreFactor> list) => list == null ? "-" : string.Join(" ", list.Select(f => f.LabelKey + ":" + f.Delta.ToString("0.0", inv)));
                sb.Append(tag).Append('\t').Append(world.Clock.Day).Append('d').Append(world.Clock.Hour.ToString("00")).Append(':').Append((world.Clock.MinuteOfDay % 60).ToString("00"))
                  .Append('\t').Append(c.Name).Append('\t').Append(act).Append('\t').Append(why.Kind).Append('\t').Append(c.Action != null && !c.Action.Performing ? "가는 중" : "하는 중")
                  .Append('\t').Append(why.Text)
                  .Append("\t쓴 요인=").Append(F(why.Used))
                  .Append("\t모든 요인=").Append(F(t?.Chosen.Factors))
                  .Append("\t2위=").Append(t?.RunnerUp == null ? "-" : t.RunnerUp.ActionId + " 차 " + (t.Chosen.Score - t.RunnerUp.Score).ToString("0.0", inv))
                  .Append("\t직무 후보=").Append(t?.BestCompliant == null ? "-" : t.BestCompliant.ActionId + " [" + F(t.BestCompliant.Factors) + "]")
                  .Append(cause == null ? "" : "\t중립 갈래=" + cause + " (기록 행동 " + (t?.Chosen.ActionId ?? "-") + ")")
                  .Append(why.Situation == null ? "" : "\t상황 갈래=" + why.Situation)
                  .Append('\n');
            }

            foreach (ulong seed in new[] { 3UL, 4UL })
            {
                var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
                foreach (var fc in world.Characters.All.OrderByDescending(x => x.Skill("farming")?.Level ?? 0).ThenBy(x => x.Id.Value).Take(2))
                    world.Enqueue(new Talehold.Sim.Economy.AssignJobCommand(fc.Id, "farmer"));
                for (int i = 0; i < 6 * SimClock.MinutesPerDay; i++)
                {
                    world.Tick();
                    if (i % 47 != 0) continue;
                    foreach (var c in world.Characters.Present().OrderBy(x => x.Id.Value).ToList()) Look(world, c, "seed" + seed);
                }
            }

            // 태업 (04 4.9): 기술 8 농부인 반골을 요리사로 옮기고 점심 근무 시간에 고르게 한다
            var w = NewRun.Create(_data, 11UL, "first_winter", RunPhase.Life);
            var rebel = w.Characters.All[0];
            foreach (var other in w.Characters.All.Skip(1)) other.Status = Talehold.Sim.Characters.CharacterStatus.Away;
            rebel.JobId = "farmer";
            rebel.Traits.Clear();
            rebel.Traits.Add("rebel");
            foreach (var skill in rebel.Skills) { skill.Level = 0; skill.Interest = Talehold.Sim.Characters.InterestLevel.None; }
            var farming = rebel.Skill("farming");
            if (farming == null) rebel.Skills.Add(farming = new Talehold.Sim.Characters.SkillState("farming", 8));
            farming.Level = 8;
            while (w.Clock.Day < 5 || w.Clock.Hour != 9) w.Clock.Advance();
            var order = w.Log.Record(w.Clock.Tick, Talehold.Sim.Log.LogType.Command, "AssignJob", 2, new[] { rebel.Id });
            rebel.LoyaltyTrack.Change(order.Id, 20f - rebel.Loyalty, w.Clock.Tick);
            Talehold.Sim.Economy.JobAssignment.Change(w, _data, rebel, "cook", order.Id);
            rebel.InputCredit = 100f;
            while (w.Clock.Hour != 12) w.Clock.Advance();
            var decide = new Talehold.Sim.AI.DecisionSystem(_data);
            bool shirked = false;
            for (int i = 0; i < 12 && !shirked; i++)
            {
                rebel.Action = null;
                var trace = decide.Decide(w, rebel, Talehold.Sim.AI.StartReason.Initial);
                shirked = (trace.Flags & Talehold.Sim.AI.DecisionFlags.Refusal) != 0;
                Look(w, rebel, "shirk");
            }
            Assert.IsTrue(shirked, "반골이 태업했다");
            Assert.AreEqual(WhyKind.Shirk, ResidentInfo.Build(w, _data, rebel.Id).Why.Kind, "태업 틀");
            Assert.Greater(sentences, 100, "본 문장 수");

            if (sb == null) return;
            string Table(SortedDictionary<string, int> table) => string.Join(" · ", table.Select(kv => kv.Key + " " + kv.Value));
            int seenAll = kinds.Values.Sum();
            kinds.TryGetValue(nameof(WhyKind.Unknown), out int unknownCount);
            kinds.TryGetValue(nameof(WhyKind.Situation), out int situationCount);
            string Pct(int n) => seenAll > 0 ? (100.0 * n / seenAll).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "0";
            // 표본에 나오지 않은 생활·붕괴 행동: 문구 키만으로 이은 합성 문장을 끝에 붙인다 (문구 검토용)
            var shown = new HashSet<string>(perAction.Keys.Select(k => k.Contains(":") ? k.Substring(k.IndexOf(':') + 1) : k));
            var missing = _data.Actions.Where(a => (a.Category == Talehold.Data.ActionCategories.Life || a.Category == Talehold.Data.ActionCategories.Breakdown)
                                                   && a.Exec != null && !shown.Contains(a.Id)).OrderBy(a => a.Id, System.StringComparer.Ordinal).ToList();
            var s = _data.Strings;
            var synth = new System.Text.StringBuilder();
            foreach (var a in missing)
            {
                string place = a.Exec.Place != null && s.Has("why.place." + a.Exec.Place) ? s.Get("why.place." + a.Exec.Place)
                    : a.Exec.Place != null && s.Has("place." + a.Exec.Place) ? s.Get("place." + a.Exec.Place) : s.Get("why.place.none");
                // 첫째 고려 요소의 이유 연결형(행동 덮어쓰기 먼저)으로 본문 한 줄을 잇는다
                string pro = null, label = null;
                foreach (var con in a.Considerations ?? new List<Talehold.Data.ConsiderationDef>())
                {
                    string at = "why.input." + con.Input + "@" + a.Id + ".pro", plain = "why.input." + con.Input + ".pro";
                    string key = s.Has(at) ? at : s.Has(plain) ? plain : null;
                    if (key == null) continue;
                    pro = s.Get(key, "브론", place);
                    label = "input." + con.Input;
                    break;
                }
                foreach (var form in new[] { "go", "do" })
                {
                    string act = s.Get("why.act." + a.Id + "." + form, "브론", place);
                    string text = pro == null ? s.Get("why.frame.bare", act) : s.Get("why.frame.main", pro, act);
                    synth.Append("합성\t-\t-\t").Append(a.Id).Append("\t합성\t").Append(form == "go" ? "가는 중" : "하는 중").Append('\t').Append(text)
                         .Append("\t쓴 요인=").Append(label ?? "").Append("\t대상={0}=브론, 장소={1}=").Append(place).Append('\n');
                }
            }
            var head = "# 이유 문장 표본 (12.10). 열: 표본\t날·시각\t주민\t지금 행동\t문장 종류\t가는 중/하는 중\t문장\t쓴 요인\t모든 요인\t2위 행동과 차\t직무 후보(태업)\t중립 갈래\t상황 갈래\n"
                       + "# 같은 행동·같은 문장은 한 번, 행동(종류)마다 10줄까지. 본 문장 " + sentences + "개.\n"
                       + "# 문장 종류별 수(본 주민·시각 전부 " + seenAll + "번): " + Table(kinds) + "\n"
                       + "# 중립 문장(Unknown) " + unknownCount + "번 = " + Pct(unknownCount) + "%. 갈래: " + Table(unknownWhy) + "\n"
                       + "# 상황 문장(Situation) " + situationCount + "번 = " + Pct(situationCount) + "%. 갈래: " + Table(situations) + "\n"
                       + "# 표본에 나오지 않은 행동(" + missing.Count + "개, 끝에 합성 문장): " + string.Join(" ", missing.Select(a => a.Id)) + "\n";
            File.WriteAllText(dump, head + sb + synth, new System.Text.UTF8Encoding(false));
        }

        [Test]
        public void InfoPanel_Overview_ShowsSentenceThenCollapsedDetail()
        {
            // 07 7.8: 행동 [왜?]는 이유 문장 한 줄 + 접힌 [자세히]. 펼치면 요인 줄, 문장 줄의 툴팁도 요인 줄 (07 7.4)
            var c = _world.Characters.All.OrderBy(x => x.Id.Value).FirstOrDefault(x =>
            {
                var i = ResidentInfo.Build(_world, _data, x.Id);
                return (i.Why.Kind == WhyKind.Main || i.Why.Kind == WhyKind.Shirk) && i.ActionWhy.Count > 0;
            });
            Assume.That(c, Is.Not.Null, "지금 행동의 기록이 있는 주민이 없다");
            var info = ResidentInfo.Build(_world, _data, c.Id);
            var none = new HashSet<int>();
            var closed = InfoPanel.Lines(info, InfoPanel.Tab.Overview, false, none, _data.Strings);
            int at = closed.FindIndex(l => l.Kind == InfoPanel.LineKind.Why);
            Assert.AreEqual(1, at, "문장 줄은 지금 줄 바로 아래 (07 7.8 2차)");
            Assert.AreEqual(InfoPanel.LineKind.Section, closed[at - 1].Kind);
            Assert.AreEqual(info.Action, closed[at - 1].Text, "지금 줄 바로 아래 문장");
            Assert.AreEqual(info.Why.Text, closed[at].Text);
            StringAssert.DoesNotContain("‹", closed[at].Text);
            Assert.AreEqual(string.Join("\n", info.ActionWhy), closed[at].Detail, "문장 줄 툴팁 = 요인 줄");
            Assert.AreEqual(InfoPanel.LineKind.WhyToggle, closed[at + 1].Kind, "문장 아래 [자세히]");
            Assert.IsFalse(closed[at + 1].Open, "기본으로 접혀 있다");
            Assert.AreEqual(_data.Strings.Get("why.detail.closed"), closed[at + 1].Text);
            StringAssert.DoesNotContain("‹", closed[at + 1].Text, "[자세히] 글머리 키");
            Assert.IsFalse(closed.Any(l => l.Kind == InfoPanel.LineKind.Reason && info.ActionWhy.Contains(l.Text)), "접혀 있으면 요인 줄이 없다");

            var open = InfoPanel.Lines(info, InfoPanel.Tab.Overview, false, none, _data.Strings, whyOpen: true);
            Assert.IsTrue(open[at + 1].Open);
            Assert.AreEqual(_data.Strings.Get("why.detail.open"), open[at + 1].Text);
            StringAssert.DoesNotContain("‹", open[at + 1].Text, "[자세히] 글머리 키");
            var detail = open.Skip(at + 2).Take(info.ActionWhy.Count).ToList();
            Assert.IsTrue(detail.All(l => l.Kind == InfoPanel.LineKind.Reason), "펼치면 요인 줄이 들여 쓴 이유 줄로");
            CollectionAssert.AreEqual(info.ActionWhy, detail.Select(l => l.Text).ToList());
            Assert.AreNotEqual(InfoPanel.Signature(InfoPanel.Tab.Overview, closed), InfoPanel.Signature(InfoPanel.Tab.Overview, open), "펼치면 다시 짓는다");

            // 기록이 지금 행동의 것이 아니면 상황·중립 문장만, [자세히]도 요인 줄도 없다 (12.10 기록 확인)
            foreach (var u in _world.Characters.All.Select(x => ResidentInfo.Build(_world, _data, x.Id)).Where(i => i.Why.Kind == WhyKind.Unknown || i.Why.Kind == WhyKind.Situation))
            {
                var lines = InfoPanel.Lines(u, InfoPanel.Tab.Overview, false, none, _data.Strings, whyOpen: true);
                Assert.AreEqual(u.Why.Text, lines.Single(l => l.Kind == InfoPanel.LineKind.Why).Text);
                if (u.Why.Kind == WhyKind.Unknown) Assert.AreEqual(_data.Strings.Get("why.frame.unknown"), u.Why.Text);
                Assert.IsFalse(lines.Any(l => l.Kind == InfoPanel.LineKind.WhyToggle));
                Assert.AreEqual(0, u.ActionWhy.Count);
            }
        }

        [Test]
        public void ResidentInfo_WhyLine_FollowsNowLine()
        {
            // 07 7.8 2차: 지금 → 이유 문장 → [자세히](펼치면 요인 줄) → 부상 경고 → 지갑. 아래쪽 "현재 행동의 이유" 구획은 없다
            var world = NewRun.Create(_data, 2UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 2 * SimClock.MinutesPerDay; i++) world.Tick();
            var c = world.Characters.All.OrderBy(x => x.Id.Value).FirstOrDefault(x => WhySentence.HasDetail(ResidentInfo.Build(world, _data, x.Id).Why) && ResidentInfo.Build(world, _data, x.Id).Why.Kind != WhyKind.Battle);
            Assume.That(c, Is.Not.Null, "지금 행동의 기록이 있는 주민이 없다");
            Talehold.Sim.Combat.Aftermath.Injure(world, _data, c, Talehold.Sim.Characters.InjuryLevel.Light);
            var info = ResidentInfo.Build(world, _data, c.Id);
            Assume.That(WhySentence.HasDetail(info.Why), "다친 뒤에도 같은 기록");
            var none = new HashSet<int>();
            foreach (bool open in new[] { false, true })
            {
                var lines = InfoPanel.Lines(info, InfoPanel.Tab.Overview, false, none, _data.Strings, open);
                var kinds = lines.Take(3).Select(l => l.Kind).ToList();
                CollectionAssert.AreEqual(new[] { InfoPanel.LineKind.Section, InfoPanel.LineKind.Why, InfoPanel.LineKind.WhyToggle }, kinds);
                Assert.AreEqual(info.Action, lines[0].Text);
                int detail = open ? info.ActionWhy.Count : 0;
                Assert.IsTrue(lines.Skip(3).Take(detail).All(l => l.Kind == InfoPanel.LineKind.Reason), "펼친 요인 줄은 그 자리에");
                Assert.AreEqual(InfoPanel.LineKind.Warning, lines[3 + detail].Kind, "그다음 부상 경고");
                Assert.AreEqual(info.Injury, lines[3 + detail].Text);
                Assert.AreEqual(InfoPanel.LineKind.Wallet, lines[4 + detail].Kind, "그다음 지갑");
                Assert.IsFalse(lines.Any(l => l.Text == _data.Strings.Get("info.detail.action_why")), "아래쪽 구획 제목은 없다");
            }
        }

        [Test]
        public void InfoPanel_WhyLine_OrderWithInlineInfo()
        {
            // 07 7.8 2차 차례를 실제 데이터 없이 본다: 지금 → 이유 문장 → [자세히](펼치면 요인 줄) → 부상 경고 → 지갑
            var info = new ResidentInfo();
            void Set(string name, object value) => typeof(ResidentInfo).GetProperty(name).SetValue(info, value);
            Set(nameof(ResidentInfo.Action), "지금: 식사");
            Set(nameof(ResidentInfo.Why), new WhyResult { Kind = WhyKind.Main, Main = "배가 고파서 밥을 먹는다.", Text = "배가 고파서 밥을 먹는다." });
            Set(nameof(ResidentInfo.ActionWhyTip), "배고픔 +12\n피로 −6");
            Set(nameof(ResidentInfo.Injury), "가벼운 부상");
            Set(nameof(ResidentInfo.Wallet), "지갑");
            info.ActionWhy.Add("배고픔 +12");
            info.ActionWhy.Add("피로 −6");
            var s = new Talehold.Data.Text.Strings(new Dictionary<string, string>
            {
                ["why.detail.closed"] = "▶ 자세히", ["why.detail.open"] = "▼ 자세히", ["info.detail.action_why"] = "현재 행동의 이유",
            });
            var none = new HashSet<int>();
            foreach (bool open in new[] { false, true })
            {
                var lines = InfoPanel.Lines(info, InfoPanel.Tab.Overview, false, none, s, open);
                var expect = new List<InfoPanel.LineKind> { InfoPanel.LineKind.Section, InfoPanel.LineKind.Why, InfoPanel.LineKind.WhyToggle };
                if (open) expect.AddRange(Enumerable.Repeat(InfoPanel.LineKind.Reason, info.ActionWhy.Count));
                expect.Add(InfoPanel.LineKind.Warning);
                expect.Add(InfoPanel.LineKind.Wallet);
                CollectionAssert.AreEqual(expect, lines.Take(expect.Count).Select(l => l.Kind).ToList(), open ? "펼침" : "접힘");
                Assert.AreEqual("지금: 식사", lines[0].Text);
                Assert.AreEqual(info.Why.Text, lines[1].Text);
                Assert.AreEqual(info.ActionWhyTip, lines[1].Detail, "문장 줄 툴팁 = 요인 줄");
                Assert.AreEqual(open ? "▼ 자세히" : "▶ 자세히", lines[2].Text);
                Assert.IsFalse(lines.Any(l => l.Text == "현재 행동의 이유"), "아래쪽 구획 제목은 없다");
            }
        }

        [Test]
        public void ResidentInfo_BattleDecision_FactorsUnderNowLine()
        {
            // 11 Q92: 전투 결정은 문장 없이, 지금 줄 아래에 작은 제목(누를 수 없음)과 요인 줄을 펼쳐 둔다
            var world = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            var c = world.Characters.All.OrderBy(x => x.Id.Value).First();
            var battle = _data.Actions.First(a => a.Category == Talehold.Data.ActionCategories.Battle);
            var factors = new[]
            {
                new Talehold.Sim.AI.ScoreFactor(Talehold.Sim.AI.FactorKind.Consideration, "input.self.need.hunger", 12f, "hunger"),
                new Talehold.Sim.AI.ScoreFactor(Talehold.Sim.AI.FactorKind.Consideration, "input.self.fatigue", -6f, "fatigue"),
            };
            if (c.Traces == null) c.Traces = new Talehold.Sim.AI.DecisionTraceBuffer(4);
            c.Traces.Add(new Talehold.Sim.AI.DecisionTrace(world.Clock.Tick, c.Id, new Talehold.Sim.AI.ActionScore(battle.Id, null, 40f, factors), null));
            var info = ResidentInfo.Build(world, _data, c.Id);
            Assert.AreEqual(WhyKind.Battle, info.Why.Kind);
            Assert.Greater(info.ActionWhy.Count, 0);
            var lines = InfoPanel.Lines(info, InfoPanel.Tab.Overview, false, new HashSet<int>(), _data.Strings);
            Assert.AreEqual(InfoPanel.LineKind.Section, lines[0].Kind);
            Assert.AreEqual(info.Action, lines[0].Text);
            Assert.AreEqual(InfoPanel.LineKind.WhyTitle, lines[1].Kind, "작은 제목");
            Assert.AreEqual(_data.Strings.Get("info.detail.action_why"), lines[1].Text);
            CollectionAssert.AreEqual(info.ActionWhy, lines.Skip(2).Take(info.ActionWhy.Count).Select(l => l.Text).ToList(), "요인 줄은 접지 않고 바로 아래");
            Assert.IsTrue(lines.Skip(2).Take(info.ActionWhy.Count).All(l => l.Kind == InfoPanel.LineKind.Reason));
            Assert.IsFalse(lines.Any(l => l.Kind == InfoPanel.LineKind.Why || l.Kind == InfoPanel.LineKind.WhyToggle), "문장도 [자세히]도 없다");
        }

        [Test]
        public void HeaderUsesDefinitionNames()
        {
            var c = _world.Characters.All.First(x => x.JobId != null);
            var info = ResidentInfo.Build(_world, _data, c.Id);
            StringAssert.StartsWith(c.Name + " · " + _data.Races.Find(r => r.Id == c.RaceId).Name, info.Header);
            StringAssert.EndsWith(_data.Job(c.JobId).Name, info.Header);
            Assert.AreEqual(4, info.Needs.Count);
        }

        [Test]
        public void OverviewShowsPublicWalletStatusStatsAndTrainingSkills()
        {
            var c = _world.Characters.All.First();
            var info = ResidentInfo.Build(_world, _data, c.Id);
            var lines = InfoPanel.Lines(info, InfoPanel.Tab.Overview, false, new HashSet<int>(), _data.Strings);
            Assert.AreEqual(8, lines.Count(l => l.Card == InfoPanel.CardKind.Status));
            Assert.AreEqual(_data.Strings.Get("info.detail.silver", c.Wallet.Balance.ToString()), lines.Single(l => l.Kind == InfoPanel.LineKind.Wallet).Number);
            Assert.AreEqual(FixedIds.Stats.Count, lines.Count(l => l.Kind == InfoPanel.LineKind.Stat));
            for (int i = 0; i < info.Stats.Count; i++)
            {
                Assert.AreEqual(c.Stats[(Talehold.Sim.Characters.StatId)i], info.Stats[i].value);
                Assert.AreEqual(_data.Balance.Generation.StatMax, info.Stats[i].max);
            }
            CollectionAssert.AreEqual(_data.Skills.Select(x => x.Name), lines.Where(l => l.Kind == InfoPanel.LineKind.Skill).Select(l => l.Text));
            foreach (var line in lines)
                StringAssert.DoesNotContain("‹", line.ToString());
        }

        [Test]
        public void ActionWhyListsTopFactorsRunnerUpAndSuppression()
        {
            // 기록이 지금 행동의 것일 때만 요인 줄이 있다 (12.10 기록 확인)
            var c = _world.Characters.All.First(x => x.Traces?.Latest?.RunnerUp != null
                && ResidentInfo.Build(_world, _data, x.Id).Why.Kind is WhyKind.Main or WhyKind.Shirk or WhyKind.Battle);
            var t = c.Traces.Latest;
            var info = ResidentInfo.Build(_world, _data, c.Id);
            int factors = System.Math.Min(_data.Balance.Info.WhyFactors, t.Chosen.Factors.Count);
            Assert.GreaterOrEqual(info.ActionWhy.Count, factors + 1);
            Assert.IsTrue(info.ActionWhy.Any(l => l.StartsWith("2위 ")), "2위 행동과의 차이");
            bool anyNegative = t.Chosen.Factors.Any(f => f.Delta < 0f);
            Assert.AreEqual(anyNegative, info.ActionWhy.Any(l => l.StartsWith("(억제)")), "음수 요인이 있으면 억제 줄");
        }

        [Test]
        public void LifeRecordFiltersByImportanceAndKeepsOrder()
        {
            var c = _world.Characters.All.OrderByDescending(x => _world.Log.Permanent.Count(e => e.Actors.Contains(x.Id))).First();
            var basic = ResidentInfo.Build(_world, _data, c.Id);
            var all = ResidentInfo.Build(_world, _data, c.Id, allLife: true);
            Assert.Greater(all.Life.Count, 0);
            Assert.IsTrue(basic.Life.All(l => l.Importance >= _data.Balance.Info.LifeImportance));
            Assert.AreEqual(_world.Log.Permanent.Count(e => e.Actors.Contains(c.Id)), all.Life.Sum(l => l.Repeats), "전체 보기는 모든 영구 사실 (같은 문장은 한 줄로 접힌다, 17.14)");
            CollectionAssert.IsOrdered(all.Life.Select(l => l.Day).ToList());
            foreach (var line in all.Life)
            {
                var e = _world.Log.Get(line.Entry);
                Assert.AreEqual((e.Flags & ResidentInfo.Unexpected) != 0, line.Star);
                Assert.AreEqual(e.Causes.Count, line.Causes.Count);
            }
        }

        [Test]
        public void RelationsAreOutgoingInIdOrderWithRecentEvent()
        {
            var c = _world.Characters.All.First();
            var info = ResidentInfo.Build(_world, _data, c.Id);
            var expected = _world.Relations.All.Where(r => r.From == c.Id).Select(r => r.To.Value).OrderBy(v => v).ToList();
            CollectionAssert.AreEqual(expected, info.Relations.Select(r => r.Other.Value).ToList());
            foreach (var r in info.Relations)
                Assert.AreEqual(ResidentInfo.LatestTogether(_world, c.Id, r.Other) != null, r.Recent != null);
        }

        [Test]
        public void StressWhyShowsLedgerContributors()
        {
            var c = _world.Characters.All.FirstOrDefault(x => x.StressTrack.Ledger.Items.Any(i => i.Delta > 0f));
            Assume.That(c, Is.Not.Null, "10일 안에 스트레스 장부가 생긴 주민이 없다");
            var info = ResidentInfo.Build(_world, _data, c.Id);
            Assert.IsTrue(info.StressWhy.Any(l => l.StartsWith("▲")));
            Assert.LessOrEqual(info.StressWhy.Count(l => l.StartsWith("▲")), _data.Balance.Info.WhyContributors);
        }

        [Test]
        public void InjuryStatusShowsDeadlineDownAndTreatmentTarget()
        {
            var world = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            var people = world.Characters.All.ToList();
            var patient = people[0];
            Talehold.Sim.Combat.Aftermath.Injure(world, _data, patient, Talehold.Sim.Characters.InjuryLevel.Dying);
            var info = ResidentInfo.Build(world, _data, patient.Id);
            Assert.AreEqual(_data.Strings.Get("info.action", _data.Strings.Get("hud.card.down")), info.Action, "빈사의 지금은 쓰러짐 (07 부상 표시)");
            Assert.AreEqual(_data.Strings.Get("injury.dying", "6"), info.Injury, "치료 시한");
            var card = Talehold.View.Ui.ResidentCard.Build(world, _data, patient.Id);
            Assert.AreEqual(info.Injury, card.Injury, "카드 고민 줄에 같은 상태");

            var healer = people[1];
            var treat = _data.Actions.Single(a => a.Id == "L10_Treat");
            Talehold.Sim.AI.LifeActionSystem.Start(world, healer, treat, _data, patient.Id);
            StringAssert.Contains(patient.Name, ResidentInfo.Build(world, _data, healer.Id).Action, "대상 이름을 붙인다");
            Assert.AreEqual(_data.Strings.Get("injury.dying.treating", healer.Name), ResidentInfo.Build(world, _data, patient.Id).Injury);

            var other = people[2];
            Assert.IsNull(ResidentInfo.Build(world, _data, other.Id).Injury, "다치지 않았으면 없다");
            Talehold.Sim.Combat.Aftermath.Injure(world, _data, other, Talehold.Sim.Characters.InjuryLevel.Severe);
            Assert.AreEqual(_data.Strings.Get("injury.severe.untreated", "24"), ResidentInfo.Build(world, _data, other.Id).Injury);
        }

        [Test]
        public void ValidatorRequiresInfoKeys()
        {
            var keys = Validator.RequiredStringKeys(_data).ToList();
            CollectionAssert.Contains(keys, "action.work");
            CollectionAssert.Contains(keys, "input.self.stress");
            CollectionAssert.Contains(keys, "relation.label.friend");
            CollectionAssert.Contains(keys, "cause.Motive");
            CollectionAssert.Contains(keys, "need.social");
        }

        [Test]
        public void Overview_ShowsConcerns_WithTheirCause()
        {
            // 마음에 걸리는 것 (07 7.8, 04 4.15): 모욕당한 앙금이 강도 막대와 원인 사실로 보인다
            var world = NewRun.Create(_data, 11UL, "first_winter", RunPhase.Life);
            var a = world.Characters.All[0];
            var b = world.Characters.All[1];
            var interactions = new Talehold.Sim.Social.InteractionSystem(_data);
            interactions.ApplyOutcome(world, a, b, _data.Interaction("insult"), true);
            var info = ResidentInfo.Build(world, _data, b.Id);
            Assert.AreEqual(1, info.Concerns.Count(x => x.label.Contains(a.Name)), "앙금 · 가해자 이름");
            var grudge = info.Concerns.First(x => x.label.Contains(a.Name));
            Assert.AreEqual(30f, grudge.value, 0.01f);
            Assert.IsNotNull(grudge.why, "왜: 그 동기를 만든 사실");
            var lines = InfoPanel.Lines(info, InfoPanel.Tab.Overview, false, new System.Collections.Generic.HashSet<int>(), _data.Strings);
            Assert.IsTrue(lines.Any(l => l.Kind == InfoPanel.LineKind.Section && l.Text == _data.Strings.Get("info.concerns")), "개요에 '마음에 걸리는 것' 칸");
        }
    }
}
