using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using Talehold.View.Info;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>"왜?"가 이유를 보여 준다 (07 7.8 뿌리 사실·남긴 것, 2026-11-26 플레이 시험).</summary>
    public class WhyRootTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => ClassicRun.Create(_data, 7UL, "first_winter", RunPhase.Life);

        [Test]
        public void BackstoryIsShownAsARootWithTheRelationItLeft()
        {
            var w = NewWorld();
            var fact = w.Log.Permanent.First(e => e.SubType == "Backstory");
            var who = fact.Actors[0];
            var info = ResidentInfo.Build(w, _data, who, allLife: true);
            var line = info.Life.First(l => l.Entry == fact.Id);
            Assert.IsEmpty(line.Causes, "시작 사연은 원인이 없는 뿌리 사실");
            Assert.AreEqual(_data.Strings.Get("info.root.Backstory"), line.Root);
            Assert.IsNotEmpty(line.Effects, "시작 사연은 두 사람 관계에 값을 남긴다");
            var names = fact.Actors.Select(a => w.Characters.Get(a).Name).ToList();
            Assert.IsTrue(line.Effects.Any(t => names.All(n => t.Contains(n))), "남긴 것에 두 사람 관계 줄: " + string.Join(" / ", line.Effects));

            var lines = InfoPanel.Lines(info, InfoPanel.Tab.Life, true, new HashSet<int> { (int)fact.Id.Value }, _data.Strings);
            var causes = lines.Where(l => l.Kind == InfoPanel.LineKind.Cause).Select(l => l.Text).ToList();
            Assert.Contains(line.Root, causes, "펼치면 뿌리 종류가 보인다");
            Assert.IsFalse(causes.Contains(_data.Strings.Get("info.cause.none")), "\"기록된 원인 없음\"만 보이지 않는다");
        }

        [Test]
        public void CommandRootListsTheFactsItLedTo()
        {
            var w = NewWorld();
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            w.Enqueue(new AssignJobCommand(c.Id, "farmer"));
            for (int i = 0; i < 3 * 60; i++) w.Tick();
            var all = w.Log.Permanent.Concat(w.Log.Volatile).ToList();
            var order = all.First(e => e.Type == Talehold.Sim.Log.LogType.Command && e.SubType == "AssignJob");
            Assert.AreEqual(_data.Strings.Get("info.root.Command"), ResidentInfo.RootText(_data.Strings, order), "명령은 성주의 결정");

            var effects = ResidentInfo.Effects(w, _data, order);
            var children = all.Where(e => e.Causes.Any(x => x.Entry == order.Id)).ToList();
            if (children.Count > 0)
                Assert.IsTrue(effects.Any(t => t.Contains(_data.Strings.Get(children[0].TextKey, children[0].TextArgs))), "이어진 사실이 남긴 것에 보인다");
            Assert.LessOrEqual(effects.Count, _data.Balance.Info.WhyEffects, "남긴 것은 whyEffects개까지");
        }

        [Test]
        public void ConditionMoodFactorShowsItsReason()
        {
            var w = NewWorld();
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            var def = _data.MoodFactors.Find(d => d.Id == "rough_meal");
            c.MoodFactors.Add(def, w.Clock.Tick);
            var info = ResidentInfo.Build(w, _data, c.Id);
            var line = info.MoodFactors.First(t => t.StartsWith(def.Name));
            StringAssert.Contains(_data.Strings.Get("mood.why.rough_meal"), line, "출처 사실이 없는 조건 요인도 이유를 쓴다");
        }

        [Test]
        public void EveryConditionMoodFactorHasAReason()
        {
            // 욕구·관계 수·식사 방식처럼 사실 없이 붙는 요인은 mood.why 문구가 있다 (07 7.8)
            foreach (var d in _data.MoodFactors.Where(d => d.Need != null || d.RelationLabels != null && d.RelationLabels.Count > 0))
                Assert.IsTrue(_data.Strings.Has("mood.why." + d.Id), "mood.why." + d.Id);
        }

        [Test]
        public void UnknownRootFallsBackToNoCause()
        {
            var w = NewWorld();
            var e = w.Log.Record(w.Clock.Tick, Talehold.Sim.Log.LogType.Outcome, "NoSuchKind", 3, null, textKey: "info.cause.none");
            Assert.IsNull(ResidentInfo.RootText(_data.Strings, e), "뿌리 문구가 없으면 null → 화면은 info.cause.none");
        }
    }
}
