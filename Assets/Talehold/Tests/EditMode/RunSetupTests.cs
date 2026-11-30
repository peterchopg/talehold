using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using Talehold.View.Front;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>영주 이름과 런 준비 (22.5, 22.6, 22.12 단계 4).</summary>
    public class RunSetupTests
    {
        static GameData _data;
        const ulong Seed = 4242;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static RunSetupModel Model(ulong seed = Seed, params int[] rerolls)
        {
            var m = new RunSetupModel(_data, "first_winter", seed, false);
            foreach (int card in rerolls) Assert.IsTrue(m.Reroll(card));
            return m;
        }

        static string Card(Character c) =>
            $"{c.Id.Value}:{c.ArchetypeId}:{c.Name}:{c.AgeId}:{c.Potential}:{string.Join(",", c.Traits)}";

        static string[] Cards(World w) => w.Characters.All.OrderBy(c => c.Id.Value).Select(Card).ToArray();

        [Test]
        public void SameSeedSameRerolls_SameEight()
        {
            var a = Cards(Model(Seed, 3, 5).Build(RunPhase.Prologue));
            var b = Cards(Model(Seed, 3, 5).Build(RunPhase.Prologue));
            Assert.AreEqual(8, a.Length);
            CollectionAssert.AreEqual(a, b);
            CollectionAssert.AreNotEqual(a, Cards(Model(Seed + 1, 3, 5).Build(RunPhase.Prologue)), "다른 시드면 다른 사람들");
        }

        [Test]
        public void Reroll_ChangesOnlyThatCard()
        {
            var before = Cards(Model().Build(RunPhase.Prologue));
            var after = Cards(Model(Seed, 3).Build(RunPhase.Prologue));
            for (int k = 0; k < before.Length; k++)
                if (k == 3) Assert.AreNotEqual(before[k], after[k], "다시 뽑은 카드는 바뀐다");
                else Assert.AreEqual(before[k], after[k], $"카드 {k}번은 그대로여야 한다");
        }

        [Test]
        public void StartRunWorld_HashesLikeNewRun()
        {
            var m = Model();
            var direct = NewRun.Create(_data, Seed, m.Map, RunPhase.Prologue, "first_winter", new RunOptions { Tutorial = false });
            Assert.AreEqual(StateHasher.Hash(direct), StateHasher.Hash(m.Build(RunPhase.Prologue)), "[부임한다] = NewRun.Create");

            var r = Model(Seed, 2);
            Assert.AreEqual(StateHasher.Hash(r.Build(RunPhase.Prologue)), StateHasher.Hash(r.Build(RunPhase.Prologue)), "미리보기와 [부임한다]는 같은 세계");
        }

        [Test]
        public void Rerolls_LimitedByBalance()
        {
            var m = Model();
            int limit = _data.Balance.Generation.StartingRerolls;
            for (int i = 0; i < limit; i++) Assert.IsTrue(m.Reroll(i));
            Assert.AreEqual(0, m.RerollsLeft);
            Assert.IsFalse(m.Reroll(0));
            Assert.Throws<ArgumentException>(() => NewRun.Create(_data, Seed, m.Map, RunPhase.Prologue, "first_winter",
                new RunOptions { Rerolls = Enumerable.Repeat(0, limit + 1).ToList() }));
        }

        [Test]
        public void Changing_SeedOrCampaign_ResetsRerolls()
        {
            var m = Model(Seed, 1);
            m.SetSeed(Seed + 7);
            Assert.AreEqual(0, m.Rerolls.Count);
            m.Reroll(1);
            m.SetCampaign("demo");
            Assert.AreEqual(0, m.Rerolls.Count);
            Assert.IsTrue(m.SeedLocked, "데모는 고정 시드");
            Assert.AreEqual(_data.Campaign("demo").Seed.Value, m.RunSeed);
        }

        [Test]
        public void Save_KeepsLordNameAndRerolls()
        {
            var m = Model(Seed, 4);
            m.SetLordName("가론");
            var world = m.Build(RunPhase.Prologue);
            var save = SaveBuilder.Build(world, _data, 0);
            Assert.AreEqual("가론", save.LordName);
            CollectionAssert.AreEqual(new[] { 4 }, save.Rerolls);

            var loaded = SaveBuilder.Load(_data, SaveSerializer.FromJson(SaveSerializer.ToJson(save)));
            Assert.AreEqual(StateHasher.Hash(world), StateHasher.Hash(loaded));
            Assert.AreEqual("가론", loaded.Setup.LordName);
        }

        [Test]
        public void LordName_CleanedAndPreviewed()
        {
            Assert.AreEqual("가론", RunSetupModel.CleanName(_data, "  가\n론 "));
            Assert.AreEqual("덴마", RunSetupModel.CleanName(_data, "   "));
            Assert.AreEqual(_data.Balance.Front.LordNameMax, RunSetupModel.CleanName(_data, new string('가', 30)).Length);
            Assert.AreEqual("덴마 스트롱홀드의 첫 겨울", RunSetupModel.TitlePreview(_data, ""));
            Assert.AreEqual("덴마 스트롱홀드", RunSetupModel.FortressName(_data, "덴마"));
            Assert.AreEqual("스트롱홀드", RunSetupModel.FortressName(_data, null));
        }

        [Test]
        public void StartingPairs_ShowBackstoryWithHint()
        {
            var world = Model().Build(RunPhase.Prologue);
            var pairs = RunSetupModel.StartingPairs(world);
            Assert.AreEqual(_data.Balance.Relations.StartingTemplatePairs, pairs.Count);
            foreach (var p in pairs)
                Assert.IsNotNull(RunSetupModel.Hint(_data, world, p), p.TextKey + "에 부관 귀띔이 있어야 한다");
        }
    }
}
