using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.BattleProto.Trial;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>전투 시작의 운명 판정(카드 뽑기 + 주사위)과 돌발 사건의 슬롯머신 장치.</summary>
    public class TrialOmenTests
    {
        static GameData _data;
        static TrialConfig _cfg;

        [OneTimeSetUp]
        public void Load()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
            string path = Path.Combine(Application.streamingAssetsPath, "Proto", "trial.json");
            _cfg = (File.Exists(path) ? JsonData.LoadFile<TrialConfig>(path) : TrialConfig.CreateDefault()).EnsureDefaults();
        }

        static TrialSim NewBattle(ulong seed = 51UL)
        {
            var s = TrialState.FromWorld(NewRun.Create(_data, seed, "first_winter", RunPhase.Life), _cfg);
            s.AutoAssign();
            return s.CreateBattle();
        }

        [Test]
        public void DrawOffersDistinctCards()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var o = new OmenDraw(_cfg, seed, null, false);
                Assert.AreEqual(_cfg.OmenDrawCount, o.Cards.Count);
                Assert.AreEqual(o.Cards.Count, o.Cards.Select(c => c.Id).Distinct().Count());
            }
        }

        [Test]
        public void DiceStayInRangeAndAlwaysLandInABand()
        {
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var o = new OmenDraw(_cfg, seed, null, seed % 2 == 0);
                o.ChooseCard(1);
                var dice = o.Roll();
                Assert.AreEqual(_cfg.DiceCount + (o.Gambler ? _cfg.GamblerExtraDice : 0), dice.Length);
                Assert.IsTrue(dice.All(d => d >= 1 && d <= _cfg.DiceSides));
                Assert.AreEqual(dice.OrderByDescending(d => d).Take(_cfg.DiceCount).Sum(), o.Total, "도박은 높은 것만 쓴다");
                Assert.IsNotNull(o.Band, $"합 {o.Total}이 어느 구간에도 없다");
                Assert.IsTrue(o.Resolved);
                Assert.IsFalse(o.CanReroll, "행운아가 없으면 다시 굴릴 수 없다");
            }
        }

        [Test]
        public void LuckyRerollsOnlyOnce()
        {
            var o = new OmenDraw(_cfg, 7UL, "행운아", false);
            o.ChooseCard(0);
            o.Roll();
            Assert.IsTrue(o.CanReroll);
            o.Reroll();
            Assert.IsTrue(o.Rerolled);
            Assert.IsFalse(o.CanReroll);
        }

        [Test]
        public void SameSeedSameOmen()
        {
            var a = new OmenDraw(_cfg, 99UL, null, false);
            var b = new OmenDraw(_cfg, 99UL, null, false);
            a.AutoResolve(); b.AutoResolve();
            CollectionAssert.AreEqual(a.Cards.Select(c => c.Id).ToList(), b.Cards.Select(c => c.Id).ToList());
            CollectionAssert.AreEqual(a.Dice, b.Dice);
        }

        [Test]
        public void BattleDrawsAnOmenAndCommitAppliesIt()
        {
            var sim = NewBattle();
            Assert.IsNotNull(sim.Omen);
            Assert.IsFalse(sim.Omen.Resolved, "고르기 전에는 결과가 없다");
            sim.Commit();
            Assert.IsTrue(sim.Omen.Resolved, "고르지 않으면 커밋에서 자동으로 정한다");
            Assert.IsTrue(sim.Judgments.Any(j => j.Kind == "omen"));
        }

        [Test]
        public void EffectsChangeUnits()
        {
            var sim = NewBattle();
            sim.Commit();
            var ally = sim.Units.First(u => u.Side == 0 && u.Alive && !u.Summoned);
            var enemy = sim.Units.First(u => u.Side == 1 && u.Alive && !u.Summoned);
            float hp = enemy.Hp;
            sim.ApplyEffects(new[]
            {
                new TrialOmenEffect { Target = "ally", Kind = "atk", Power = 0.2f, Seconds = 10f },
                new TrialOmenEffect { Target = "ally", Kind = "taken", Power = -0.2f, Seconds = 10f },
                new TrialOmenEffect { Target = "enemy", Kind = "hurt", Power = 0.1f },
            }, "시험");
            Assert.IsTrue(System.Math.Abs(ally.BuffAtk - 0.2f) < 1e-4f);
            Assert.Greater(ally.BuffUntil, sim.Time);
            Assert.IsTrue(System.Math.Abs(ally.TakenMod + 0.2f) < 1e-4f);
            Assert.Less(enemy.Hp, hp);
        }

        [Test]
        public void IncidentsUseBothRouletteAndSlotMachine()
        {
            var devices = Enumerable.Range(1, 40).Select(i =>
            {
                var sim = NewBattle((ulong)i);
                return sim.StartIncident("arrows").Device;
            }).ToList();
            Assert.IsTrue(devices.All(d => d == "slot" || d == "roulette"));
            Assert.IsTrue(devices.Contains("slot") && devices.Contains("roulette"));
        }

        [Test]
        public void SlotIncidentResolvesLikeRoulette()
        {
            var sim = NewBattle(3UL);
            var inc = sim.StartIncident("arrows");
            inc.Device = "slot";
            sim.Spin();
            sim.ApplyIncident();
            Assert.IsNull(sim.PendingIncident);
            Assert.IsTrue(sim.Judgments.Any(j => j.Lines.Any(l => l.label == "슬롯")));
        }
    }
}
