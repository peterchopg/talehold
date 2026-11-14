using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>발표용 데모 시나리오 (02 2.6 구현 규칙, 2.11).</summary>
    public class DemoCampaignTests
    {
        static GameData _data;
        static string DataDir => Path.Combine(Application.streamingAssetsPath, "Data");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(DataDir);
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static CampaignDef Demo => _data.Campaign("demo");

        /// <summary>
        /// 화면 없이 런을 진행한다: 기본 봇, 경보 → 기본 배치 확정, 보고서 확인, 긴급 결정은 기본 선택.
        /// stop이 참이 되거나 Fallen·Chronicle·Over가 되면 멈춘다.
        /// </summary>
        static void Drive(World w, System.Func<World, bool> stop)
        {
            var bot = new BasicBot(_data);
            long guard = (long)(Demo.Days + 3) * SimClock.MinutesPerDay * 30;
            while (!stop(w) && w.Run.Phase != RunPhase.Chronicle && w.Run.Phase != RunPhase.Over && w.Run.Phase != RunPhase.Fallen && guard-- > 0)
            {
                if (w.Run.Phase == RunPhase.WaveAlert) w.Enqueue(new ConfirmDeploymentCommand());
                if (w.Run.Phase == RunPhase.BattleResult) w.Enqueue(new AcknowledgeCommand());
                foreach (var d in w.Decisions.Items.Where(d => d.Urgent).ToList())
                    w.Enqueue(new ChooseDecisionCommand(d.Id, d.Storylet.Decision.DefaultChoice));
                bot.BeforeTick(w);
                w.Tick();
            }
            Assert.Greater(guard, 0, $"진행이 멈췄다: {w.Run.Phase} {w.Clock.Day}일 {w.Clock.MinuteOfDay}분 결정 {string.Join(",", w.Decisions.Items.Select(d => d.Storylet.Id + (d.Urgent ? "!" : "")))} 일시정지 {w.RequestsPause}");
        }

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile);

        [Test]
        public void DemoFileHasTwentyDaysTwoWavesFixedSeedNoFinal()
        {
            Assert.IsNotNull(Demo);
            Assert.AreEqual(20, Demo.Days);
            CollectionAssert.AreEqual(new[] { 7, 16 }, Demo.Waves.Select(w => w.Day).ToArray());
            Assert.IsFalse(Demo.HasFinal);
            Assert.IsTrue(Demo.Seed.HasValue, "시드 고정 (2.11)");
            Assert.IsTrue(_data.Campaign("first_winter").HasFinal);
        }

        [Test]
        public void ValidatorAllowsNoFinalButNotTwo()
        {
            var data = DataLoader.LoadAll(DataDir).Data;
            var c = data.Campaign("demo");
            c.Waves[0].Final = true;
            c.Waves[1].Final = true;
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.ToString().Contains("최종전")), string.Join("\n", errors.Select(e => e.ToString())));
        }

        [Test]
        public void DemoRunsBothWavesAndEndsInChronicleAtDayTwentyMidnight()
        {
            var w = NewRun.Create(_data, Demo.Seed.Value, Demo.Map, RunPhase.Life, Demo.Id);
            long end = (long)Demo.Days * SimClock.MinutesPerDay; // 20일 24:00
            Drive(w, x => x.Clock.Tick >= end - 1);
            Assert.AreEqual(RunPhase.Life, w.Run.Phase, "20일 23:59에는 아직 생활");
            Assert.AreEqual(2, Facts(w).Count(e => e.SubType == "WaveDefended" || e.SubType == "WaveFallen"), "웨이브 1·2");

            Drive(w, x => false);
            Assert.AreEqual(RunPhase.Chronicle, w.Run.Phase);
            Assert.AreEqual(end, w.Clock.Tick, "정확히 20일 24:00");
            Assert.IsTrue(w.RequestsPause, "연대기는 자동 일시정지");
            Assert.IsTrue(Facts(w).Any(e => e.Type == LogType.Phase && e.SubType == "Chronicle"));
        }

        /// <summary>데모 시드 고르기 (02 2.11). 평소에는 돌리지 않는다: -testFilter DemoSeedSurvey.</summary>
        [Test, Explicit]
        public void DemoSeedSurvey()
        {
            var sb = new StringBuilder("seed defended deaths imp3 storylets decisions moments traits rescues abandonedOrWitnessed\n");
            for (ulong seed = 1; seed <= 30; seed++)
            {
                var w = NewRun.Create(_data, seed, Demo.Map, RunPhase.Life, Demo.Id);
                Drive(w, x => false);
                var f = Facts(w).ToList();
                sb.Append(seed).Append(' ').Append(w.Run.Phase).Append(' ')
                  .Append(f.Count(e => e.SubType == "WaveDefended")).Append(' ')
                  .Append(f.Count(e => e.Type == LogType.Death)).Append(' ')
                  .Append(f.Count(e => e.Importance >= 3)).Append(' ')
                  .Append(f.Count(e => e.Type == LogType.Storylet && e.Importance >= 3)).Append(' ')
                  .Append(f.Count(e => e.Type == LogType.Storylet && _data.Storylets.Find(s => s.Id == e.SubType)?.Decision != null)).Append(' ')
                  .Append(f.Count(e => e.SubType == "HeroicMoment")).Append(' ')
                  .Append(f.Count(e => e.SubType == "TraitChanged")).Append(' ')
                  .Append(f.Count(e => e.SubType == "Rescue")).Append(' ')
                  .Append(w.Characters.All.Sum(c => c.Memories.Items.Count(m => m.Type == "Abandoned" || m.Type == "WitnessedDeath"))).Append('\n');
            }
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "DemoSeedSurvey.txt"), sb.ToString());
            TestContext.WriteLine(sb.ToString());
        }

        /// <summary>전투 종료 진단 (전투 밸런스). 평소에는 돌리지 않는다: -testFilter BattleEndSurvey.</summary>
        [Test, Explicit]
        public void BattleEndSurvey()
        {
            var sb = new StringBuilder("seed wave outcome keepFallen keepHp gateHp time deployed residentsDown capable spawned enemiesDown escaped morale kills\n");
            for (ulong seed = 1; seed <= 30; seed++)
            {
                var w = NewRun.Create(_data, seed, Demo.Map, RunPhase.Life, Demo.Id);
                int wave = 0;
                Talehold.Sim.Combat.BattleSim last = null;
                Drive(w, x =>
                {
                    if (x.Battle != null && x.Battle.Over && x.Battle != last)
                    {
                        last = x.Battle;
                        wave++;
                        var b = x.Battle;
                        var res = b.Units.Where(u => u.Key.Side == Talehold.Sim.Combat.BattleSide.Resident).ToList();
                        var en = b.Units.Where(u => u.Enemy != null).ToList();
                        sb.Append(seed).Append(' ').Append(wave).Append(' ').Append(b.Outcome).Append(' ').Append(b.KeepFallen).Append(' ')
                          .Append(b.KeepHp.ToString("0")).Append(' ').Append(b.GateHp.ToString("0")).Append(' ').Append(b.Time.ToString("0")).Append(' ')
                          .Append(res.Count).Append(' ').Append(res.Count(u => u.Down)).Append(' ').Append(Talehold.Sim.Combat.BattleEnd.CombatCapable(b)).Append(' ')
                          .Append(b.EnemiesSpawned).Append(' ').Append(en.Count(u => u.Down && !u.Escaped)).Append(' ').Append(en.Count(u => u.Escaped)).Append(' ')
                          .Append(b.Morale.ToString("0")).Append(' ').Append(string.Join(",", res.Select(u => u.Kills))).Append('\n');
                    }
                    return false;
                });
            }
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "BattleEndSurvey.txt"), sb.ToString());
        }

        /// <summary>첫 겨울 90일 함락 시점 (06 6.13: 첫 런 기준 웨이브 5~7 근처). 평소에는 돌리지 않는다: -testFilter FirstWinterSurvey.</summary>
        [Test, Explicit]
        public void FirstWinterSurvey()
        {
            var fw = _data.Campaign("first_winter");
            var sb = new StringBuilder("seed end lastWave day residents deaths\n");
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var w = NewRun.Create(_data, seed, fw.Map, RunPhase.Life, fw.Id);
                var bot = new BasicBot(_data);
                long guard = (long)(fw.Days + 2) * SimClock.MinutesPerDay * 40;
                while (w.Run.Phase != RunPhase.Fallen && w.Run.Phase != RunPhase.Ending && w.Run.Phase != RunPhase.Chronicle && guard-- > 0)
                {
                    if (w.Run.Phase == RunPhase.WaveAlert) w.Enqueue(new ConfirmDeploymentCommand());
                    if (w.Run.Phase == RunPhase.BattleResult) w.Enqueue(new AcknowledgeCommand());
                    foreach (var d in w.Decisions.Items.Where(d => d.Urgent).ToList())
                        w.Enqueue(new ChooseDecisionCommand(d.Id, d.Storylet.Decision.DefaultChoice));
                    bot.BeforeTick(w);
                    w.Tick();
                }
                var f = Facts(w).ToList();
                if (w.Run.Phase == RunPhase.Battle && w.Battle != null) // 끝나지 않은 전투 진단
                    foreach (var u in w.Battle.Units.Where(u => !u.Down && !u.Escaped))
                        sb.Append("  stuck ").Append(u.Key.Side).Append(' ').Append(u.Enemy?.Def.Id ?? u.Character?.Name).Append(' ').Append(u.Enemy?.State.ToString() ?? u.ActionId)
                          .Append(' ').Append(u.Tile.X).Append(',').Append(u.Tile.Y).Append(" zone ").Append(u.Enemy?.Zone ?? u.Zone)
                          .Append(" morale ").Append(w.Battle.Morale.ToString("0")).Append(" t ").Append(w.Battle.Time.ToString("0")).Append('\n');
                sb.Append(seed).Append(' ').Append(w.Run.Phase).Append(' ')
                  .Append(f.Count(e => e.SubType == "WaveDefended" || e.SubType == "WaveFallen")).Append(' ').Append(w.Clock.Day).Append(' ')
                  .Append(w.Characters.All.Count(c => c.Status == Talehold.Sim.Characters.CharacterStatus.Active)).Append(' ')
                  .Append(f.Count(e => e.Type == LogType.Death)).Append('\n');
            }
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "FirstWinterSurvey.txt"), sb.ToString());
        }

        /// <summary>배고픔 진단 (W6). 평소에는 돌리지 않는다: -testFilter HungerSurvey.</summary>
        [Test, Explicit]
        public void HungerSurvey()
        {
            var sb = new StringBuilder("campaign seed endDay starveNoFood starveNoMoney canteen raw critHungerPerResDay farmersAvg marketFoodAvg stockpileFoodAvg brokeAvg injuredAvg\n");
            foreach (var campaign in new[] { (string)null, "first_winter" })
                for (ulong seed = 1; seed <= 10; seed++)
                {
                    var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life, campaign);
                    var bot = new BasicBot(_data);
                    long end = w.Clock.Tick + 40L * SimClock.MinutesPerDay, last = -1;
                    double farmers = 0, market = 0, stock = 0, broke = 0, injured = 0, samples = 0, crit = 0, resMin = 0;
                    while (w.Clock.Tick < end && w.Run.Phase != RunPhase.Chronicle && w.Run.Phase != RunPhase.Over)
                    {
                        if (w.Run.Phase == RunPhase.WaveAlert) w.Enqueue(new ConfirmDeploymentCommand());
                        if (w.Run.Phase == RunPhase.BattleResult) w.Enqueue(new AcknowledgeCommand());
                        bot.BeforeTick(w);
                        w.Tick();
                        if (w.Clock.Tick == last) continue;
                        last = w.Clock.Tick;
                        foreach (var c in w.Characters.Present().Where(c => c.Status == Talehold.Sim.Characters.CharacterStatus.Active))
                        {
                            resMin++;
                            if (c.Needs[0] < _data.Balance.State.CriticalNeedBelow) crit++;
                        }
                        if (w.Clock.Minute != 0) continue;
                        var eco = w.Economy;
                        samples++;
                        farmers += w.Characters.Present().Count(c => c.JobId == "farmer");
                        market += eco.Market.Stock("food");
                        stock += eco.Stockpile.Food;
                        broke += w.Characters.Present().Count(c => c.Wallet.Balance < eco.Price(w, "food"));
                        injured += w.Characters.Present().Count(c => c.Injury != Talehold.Sim.Characters.InjuryLevel.None);
                    }
                    var e2 = w.Economy;
                    int Meals(string k) => e2.MealsByMethod.TryGetValue(k, out var n) ? n : 0;
                    sb.Append(campaign ?? "none").Append(' ').Append(seed).Append(' ').Append(w.Clock.Day).Append(' ')
                      .Append(e2.StarvedNoFood).Append(' ').Append(e2.StarvedNoMoney).Append(' ').Append(Meals("canteen")).Append(' ').Append(Meals("raw")).Append(' ')
                      .Append((crit / Math.Max(1, resMin) * SimClock.MinutesPerDay).ToString("0")).Append(' ')
                      .Append((farmers / samples).ToString("0.0")).Append(' ').Append((market / samples).ToString("0.0")).Append(' ')
                      .Append((stock / samples).ToString("0.0")).Append(' ').Append((broke / samples).ToString("0.0")).Append(' ').Append((injured / samples).ToString("0.0")).Append('\n');
                }
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "HungerSurvey.txt"), sb.ToString());
        }
    }
}
