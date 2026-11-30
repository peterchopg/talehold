using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>이야기 확장 2차 (17.11, 2026-11-30): 뒷말·편 들기·작업 사고·몰래 먹기·첫서리, injure 효과, 돈의 어휘.</summary>
    public class StoriesTwoTests
    {
        static GameData _data;
        static readonly string[] Ids = { "gossip", "gossip_defended", "work_accident", "sneak_food", "first_frost" };

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void AllLoadWithText()
        {
            foreach (var id in Ids)
            {
                var s = _data.Storylets.FirstOrDefault(x => x.Id == id);
                Assert.IsNotNull(s, id);
                Assert.IsTrue(_data.Strings.Has(s.TextKey), id + " 문장");
            }
        }

        [Test]
        public void Injure_LeavesAnInjuryCausedByTheStory_NeverDowngrades()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var c = w.Characters.All.First();
            var fact = w.Log.Record(w.Clock.Tick, LogType.Storylet, "work_accident", 3, new[] { c.Id });
            var scope = new EffectScope(w, _data, new Dictionary<string, Character> { ["worker"] = c }, fact.Id, "work_accident");
            DslEffects.Apply(DslParser.ParseEffect("injure(worker, 'Light')"), scope);
            Assert.AreEqual(InjuryLevel.Light, c.Injury);
            Assert.IsTrue(w.Log.Get(c.InjuryFact).Causes.Any(x => x.Entry == fact.Id), "부상의 원인 = 사고 사실");

            c.Injury = InjuryLevel.Severe;
            DslEffects.Apply(DslParser.ParseEffect("injure(worker, 'Light')"), scope);
            Assert.AreEqual(InjuryLevel.Severe, c.Injury, "더 무거운 부상은 그대로");
        }

        [Test]
        public void WalletAndArrears()
        {
            var w = NewRun.Create(_data, 42UL, "first_winter", RunPhase.Life);
            var c = w.Characters.All.First();
            var ctx = new StoryletContext(w, _data, new Dictionary<string, Character> { ["thief"] = c });
            Assert.AreEqual(c.Wallet.Balance, DslEvaluator.Number(DslParser.Parse("thief.wallet"), ctx), 1e-6);
            Assert.AreEqual(0.0, DslEvaluator.Number(DslParser.Parse("thief.arrears"), ctx), 1e-6);
            var start = w.Log.Record(w.Clock.Tick, LogType.Threshold, "WageArrearsStarted", 3, new[] { c.Id }).Id;
            w.Economy.Arrears.Add(new Talehold.Sim.Economy.WageArrears(c.Id, 12, w.Clock.Day, start));
            Assert.AreEqual(12.0, DslEvaluator.Number(DslParser.Parse("thief.arrears"), ctx), 1e-6);
        }
    }
}
