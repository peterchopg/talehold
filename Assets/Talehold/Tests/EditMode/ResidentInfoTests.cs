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
            new[] { info.Header, info.Action, info.Mood, info.Loyalty, info.Stress, info.Wallet, info.Arrears ?? "", info.LifeTitle }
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
            Assert.AreEqual(info.ActionWhy.Count + info.MoodFactors.Count + info.Memories.Count + info.LoyaltyWhy.Count + info.StressWhy.Count + info.Concerns.Count(x => x.why != null),
                overview.Count(l => l.Kind == InfoPanel.LineKind.Reason), "이유 줄은 모두 들여 쓴다");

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
            var c = _world.Characters.All.First(x => x.Traces?.Latest?.RunnerUp != null);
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
