using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.BattleProto.Trial;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>방법 B "4방향 웨이브 방어" 샌드박스: 방면 구성, 결정론, 재앙, 정산(웨이브 진행·재도전).</summary>
    public class SiegeSimTests
    {
        static GameData _data;
        static TrialConfig _cfg;
        static SiegeConfig _scfg;

        [OneTimeSetUp]
        public void Load()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
            string trial = Path.Combine(Application.streamingAssetsPath, "Proto", "trial.json");
            _cfg = File.Exists(trial) ? JsonData.LoadFile<TrialConfig>(trial) : TrialConfig.CreateDefault();
            string siege = Path.Combine(Application.streamingAssetsPath, "Proto", "siege.json");
            _scfg = File.Exists(siege) ? JsonData.LoadFile<SiegeConfig>(siege) : new SiegeConfig();
        }

        static TrialState NewState(ulong seed = 51UL)
        {
            var s = TrialState.FromWorld(NewRun.Create(_data, seed, "first_winter", RunPhase.Life), _cfg);
            s.SCfg = _scfg;
            s.AutoAssignSiege();
            return s;
        }

        static SiegeSim Run(SiegeSim sim)
        {
            int guard = 0;
            while (!sim.Over && guard++ < 100000) sim.Step();
            Assert.IsTrue(sim.Over, "웨이브가 끝나지 않음");
            return sim;
        }

        [Test]
        public void FourSectorsWithOneGateAndEveryoneAssigned()
        {
            var s = NewState();
            var sim = s.CreateSiege(_data.Map("first_winter"));
            Assert.AreEqual(4, sim.Sectors.Count);
            Assert.AreEqual(1, sim.Sectors.Count(x => x.IsGate));
            Assert.IsTrue(s.Members.All(m => m.Sector >= 0 && m.Sector < 4));
            for (int i = 0; i < 4; i++) Assert.IsTrue(s.Members.Any(m => m.Sector == i), $"방면 {i}에 아무도 없음");
            Assert.Greater(sim.TotalPlanned, 0);
        }

        [Test]
        public void SameSeedSameWave()
        {
            var a = Run(NewState().CreateSiege(_data.Map("first_winter")));
            var b = Run(NewState().CreateSiege(_data.Map("first_winter")));
            Assert.AreEqual(a.Time, b.Time);
            Assert.AreEqual(a.Kills, b.Kills);
            Assert.AreEqual(a.KeepHp, b.KeepHp);
            CollectionAssert.AreEqual(a.Log, b.Log);
        }

        [Test]
        public void SettlingAdvancesOrRetriesTheWave()
        {
            var s = NewState();
            int gold = s.Gold, wave = s.Wave;
            var sim = Run(s.CreateSiege(_data.Map("first_winter")));
            var report = s.SettleSiege(sim);
            Assert.Greater(s.Gold, gold);
            if (report.Win) Assert.AreEqual(wave + 1, s.Wave);
            else Assert.AreEqual(wave, s.Wave);
            Assert.IsTrue(s.TrapsOwned.All(t => !t), "함정은 한 웨이브에 소모된다");
        }

        [Test]
        public void SinkholeDamagesAWallAndSurpriseAttackAddsEnemies()
        {
            var sim = NewState().CreateSiege(_data.Map("first_winter"));
            for (int i = 0; i < 20; i++) sim.Step();
            float walls = sim.Sectors.Sum(x => x.WallHp);
            int planned = sim.TotalPlanned;
            sim.RollEvent("sinkhole");
            Assert.Less(sim.Sectors.Sum(x => x.WallHp), walls);
            sim.RollEvent("siege");
            Assert.Greater(sim.TotalPlanned, planned);
            Assert.GreaterOrEqual(sim.EventsFired, 2);
        }

        [Test]
        public void BuyingDefensesCostsGoldOnce()
        {
            var s = NewState();
            s.Gold = 1000;
            Assert.IsTrue(s.Buy(s.Towers, 0, _scfg.TowerCost));
            Assert.AreEqual(1000 - _scfg.TowerCost, s.Gold);
            Assert.IsFalse(s.Buy(s.Towers, 0, _scfg.TowerCost));
            int level = s.WallLevel;
            Assert.IsTrue(s.UpgradeWall());
            Assert.AreEqual(level + 1, s.WallLevel);
        }
    }
}
