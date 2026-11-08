using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class WaveTests
    {
        static GameData _data;
        static CampaignDef Campaign => _data.Campaign("first_winter");

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        // ---------- 캠페인 데이터 (02 2.12 단계 2) ----------

        [Test]
        public void CampaignLoadsWithNineWavesAndOneFinal()
        {
            Assert.IsNotNull(Campaign);
            Assert.AreEqual(9, Campaign.Waves.Count);
            Assert.AreEqual(1, Campaign.Waves.Count(w => w.Final));
            Assert.AreEqual(new[] { 7, 16, 25, 34, 44, 54, 64, 75, 90 }, Campaign.Waves.Select(w => w.Day).ToArray(), "02 2.6 웨이브 일정");
        }

        [Test]
        public void ValidatorCatchesBadSchedules()
        {
            var bad = new CampaignDef { Id = "bad", Map = "first_winter", Days = 10 };
            WaveVariantDef V(params string[] approaches) => new WaveVariantDef { Units = { ["raider"] = 1 }, Approaches = approaches.ToList() };
            bad.Waves.Add(new WaveDef { Id = "a", Day = 3, Hour = 10, Budget = 5, Variants = { V("north") } });
            bad.Waves.Add(new WaveDef { Id = "b", Day = 3, Hour = 10, Budget = 5, Variants = { V("north") } });
            bad.Waves.Add(new WaveDef { Id = "c", Day = 12, Hour = 25, Budget = 5, Variants = { V("north") } });
            bad.Waves.Add(new WaveDef { Id = "d", Day = 5, Hour = 1, Budget = 2, Fixed = { ["siege"] = 1 }, Variants = { V("north") } });
            bad.Waves.Add(new WaveDef { Id = "e", Day = 6, Hour = 1, Budget = 5, Directions = 2, Variants = { new WaveVariantDef { Units = { ["dragon"] = 1 }, Approaches = { "moat" } } } });
            var data = new GameData { Balance = _data.Balance, Maps = _data.Maps, Enemies = _data.Enemies, Weapons = _data.Weapons, Skills = _data.Skills, Campaigns = { bad } };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors.Where(e => e.ToString().Contains("campaigns/bad")));
            foreach (var expect in new[] { "시각이 같습니다", "day 12", "hour 25", "날짜 순서", "예산", "dragon", "moat", "directions" }) // 최종전 0개는 허용 (데모, 02 2.6). 2개는 DemoCampaignTests
                StringAssert.Contains(expect, all, expect);
        }

        // ---------- 웨이브 구성 (06 6.9) ----------

        [Test]
        public void RollIsDeterministicAndRespectsBudget()
        {
            var a = Waves.Roll(_data, Campaign, new Rng(7)[RngStream.Combat]);
            var b = Waves.Roll(_data, Campaign, new Rng(7)[RngStream.Combat]);
            CollectionAssert.AreEqual(a.SelectMany(w => w.Units.Select(u => u.Enemy + u.Approach)), b.SelectMany(w => w.Units.Select(u => u.Enemy + u.Approach)));
            float cheapest = _data.Enemies.Min(e => e.Cost);
            foreach (var w in a)
            {
                float cost = w.Units.Sum(u => _data.Enemy(u.Enemy).Cost);
                Assert.LessOrEqual(cost, w.Def.Budget, w.Def.Id);
                Assert.Less(w.Def.Budget - cost, cheapest + 1e-4f, $"{w.Def.Id}: 남은 예산으로 더 넣을 수 없을 때까지");
                Assert.AreEqual(w.Def.Directions, w.Approaches.Distinct().Count());
                foreach (var kv in w.Def.Fixed)
                    Assert.AreEqual(kv.Value, w.Units.Count(u => u.Fixed && u.Enemy == kv.Key && u.Approach == w.MainApproach), "고정 유닛은 주 방향");
                Assert.IsTrue(w.Units.All(u => w.Approaches.Contains(u.Approach)));
            }
            var main = a.Where(w => w.Approaches.Count > 1).SelectMany(w => w.Units.Where(u => !u.Fixed).Select(u => u.Approach == w.MainApproach)).ToList();
            Assert.Greater(main.Count(x => x), main.Count / 2, "주 방향 몫 0.6");
        }

        [Test]
        public void CampaignRunSchedulesNextWave()
        {
            var world = NewRun.Create(_data, 3UL, "first_winter", RunPhase.Life, "first_winter");
            Assert.AreEqual(Campaign.Waves.Count, world.Waves.Count);
            world.Tick();
            Assert.AreEqual(Waves.TickOf(7, 10), world.Run.NextWaveTick, "1웨이브: 7일 10:00");
            var plain = NewRun.Create(_data, 3UL, "first_winter", RunPhase.Life);
            plain.Tick();
            Assert.IsNull(plain.Run.NextWaveTick, "캠페인이 없으면 웨이브가 없다");
        }

        static World RunUntil(World world, long tick)
        {
            while (world.Clock.Tick < tick)
            {
                world.Tick();
                if (world.Run.Phase == RunPhase.WaveAlert) world.Enqueue(new ConfirmDeploymentCommand());
            }
            return world;
        }

        [Test]
        public void ScoutLeavesAndReturnsWithReport()
        {
            var world = NewRun.Create(_data, 4UL, "first_winter", RunPhase.Life, "first_winter");
            var scout = world.Characters.All.OrderBy(c => c.Id.Value).First();
            scout.JobId = _data.Jobs.First(j => j.Scouting).Id;
            var s = _data.Balance.Battle.Scouting;
            long depart = Waves.TickOf(7 - s.DepartDays, s.DepartHour);
            long back = Waves.TickOf(7 - s.ReturnDays, s.ReturnHour);
            RunUntil(world, depart);
            Assert.AreEqual(CharacterStatus.Away, scout.Status, "D-5 08:00 정찰 출발");
            RunUntil(world, back);
            Assert.AreEqual(CharacterStatus.Active, scout.Status, "D-3 18:00 귀환");
            Assert.IsTrue(world.Reports.ContainsKey("w1"));
            var r = world.Reports["w1"];
            var best = world.Characters.All.Where(c => c.JobId != null && _data.Job(c.JobId).Scouting)
                .OrderByDescending(c => Waves.Accuracy(c, _data)).ThenBy(c => c.Id.Value).First();
            Assert.AreEqual(best.Id, r.Scout, "정확도가 가장 높은 정찰병이 보고한다");
            Assert.AreEqual(Waves.Accuracy(best, _data), r.Accuracy);
            CollectionAssert.Contains(new[] { "high", "medium", "low" }, r.Certainty);
            Assert.IsTrue(world.Log.Permanent.Concat(world.Log.Volatile).Any(e => e.SubType == "ScoutReport"));
            Assert.IsTrue(_data.Strings.Has("log.scout.report") && _data.Strings.Has("log.scout.depart"));
        }

        [Test]
        public void NoScoutMeansNoReport()
        {
            var world = NewRun.Create(_data, 4UL, "first_winter", RunPhase.Life, "first_winter");
            foreach (var c in world.Characters.All.Where(c => c.JobId != null && _data.Job(c.JobId).Scouting)) c.JobId = "farmer";
            RunUntil(world, Waves.TickOf(4, 19));
            Assert.IsFalse(world.Reports.ContainsKey("w1"));
        }

        /// <summary>정확도를 정해 둔 정찰병으로 n번 보고한다(시드 고정).</summary>
        static List<ScoutReport> Reports(float skill, int agi, int n)
        {
            var world = NewRun.Create(_data, 5UL, "first_winter", RunPhase.Life, "first_winter");
            var c = world.Characters.All.First();
            foreach (var id in _data.Balance.Battle.Scouting.Skills) { var sk = c.Skill(id); if (sk != null) sk.Level = 0; }
            var ranged = c.Skill("ranged");
            if (ranged != null) ranged.Level = (int)skill;
            else c.Skills.Add(new SkillState("ranged", (int)skill));
            c.Stats[StatId.Agi] = agi;
            var wave = world.Waves.First(w => w.Def.Id == "w4");
            var rng = new Rng(99)[RngStream.Combat];
            var approaches = world.Map.Def.Approaches.Keys.OrderBy(k => k).ToList();
            return Enumerable.Range(0, n).Select(_ => Waves.Report(wave, c, _data, approaches, rng)).ToList();
        }

        [Test]
        public void ReportDistributionFollowsAccuracy()
        {
            var world = NewRun.Create(_data, 5UL, "first_winter", RunPhase.Life, "first_winter");
            var wave = world.Waves.First(w => w.Def.Id == "w4");
            const int n = 400;

            var sharp = Reports(10, 10, n);
            Assert.AreEqual(0.95f, sharp[0].Accuracy, 1e-4, "상한 0.95");
            Assert.AreEqual("high", sharp[0].Certainty);
            float right = sharp.Count(r => r.MainApproach == wave.MainApproach) / (float)n;
            Assert.That(right, Is.InRange(0.91f, 0.99f), "정확도 0.95 → 방향 95%");
            float spread = (1f - 0.95f) * 0.5f;
            Assert.IsTrue(sharp.All(r => Mathf.Abs(r.Size - wave.Units.Count) <= Mathf.Ceil(wave.Units.Count * spread) + 0.5f));
            Assert.That(sharp.Count(r => r.Specials["siege"]) / (float)n, Is.InRange(0.91f, 0.99f), "공성병 있음(고정)을 95%로 맞힘");

            var dull = Reports(0, 0, n);
            Assert.AreEqual(0.3f, dull[0].Accuracy, 1e-4, "하한 0.3");
            Assert.AreEqual("low", dull[0].Certainty);
            float rightDull = dull.Count(r => r.MainApproach == wave.MainApproach) / (float)n;
            Assert.That(rightDull, Is.InRange(0.24f, 0.37f), "정확도 0.3 → 방향 30%");
            float wide = dull.Max(r => Mathf.Abs(r.Size - wave.Units.Count)) / (float)wave.Units.Count;
            Assert.Greater(wide, spread, "정확도가 낮으면 규모 오차가 커진다");
            Assert.LessOrEqual(wide, (1f - 0.3f) * 0.5f + 0.5f / wave.Units.Count);

            CollectionAssert.AreEqual(Reports(0, 0, 20).Select(r => r.MainApproach + r.Size), dull.Take(20).Select(r => r.MainApproach + r.Size), "시드가 같으면 같은 보고");
        }

        [Test]
        public void BattleSpawnsWaveInGroupsAndWaitsForThem()
        {
            var world = NewRun.Create(_data, 6UL, "first_winter", RunPhase.Life, "first_winter");
            RunUntil(world, Waves.TickOf(7, 10));
            while (world.Run.Phase != RunPhase.Battle) world.Tick();
            var battle = world.Battle;
            var plan = world.Waves[0];
            Assert.IsTrue(plan.Fought);
            Assert.AreSame(plan, battle.Wave);
            Assert.AreEqual(plan.Units.Count, battle.PendingSpawns + battle.EnemiesSpawned);

            var groupSteps = battle.StepsFor(_data.Balance.Battle.Waves.GroupSeconds);
            var firstSeen = new Dictionary<int, long>();
            for (int i = 0; i < groupSteps * plan.Units.Count + 5 && battle.PendingSpawns > 0; i++)
            {
                world.Tick();
                foreach (var u in battle.Units.Where(u => u.Enemy != null && !firstSeen.ContainsKey(u.Key.Id))) firstSeen[u.Key.Id] = battle.StepCount;
                if (battle.PendingSpawns > 0) Assert.IsFalse(battle.Over, "등장이 남아 있으면 승리하지 않는다");
            }
            Assert.AreEqual(0, battle.PendingSpawns);
            Assert.AreEqual(plan.Units.Count, battle.EnemiesSpawned);
            Assert.IsTrue(firstSeen.Values.All(s => (s - 1) % groupSteps == 0), "묶음은 3초 간격으로 나타난다");
            var perStep = firstSeen.Values.GroupBy(s => s).Select(g => g.Count()).ToList();
            Assert.IsTrue(perStep.All(c => c <= _data.Balance.Battle.Waves.GroupMax * plan.Approaches.Count));
        }

        [Test]
        public void WinningFinalWaveSetsFinalBattleDone()
        {
            var world = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes;
            world.Tick();
            world.Enqueue(new ConfirmDeploymentCommand());
            while (world.Run.Phase != RunPhase.Battle) world.Tick();
            var finalDef = Campaign.Waves.First(w => w.Final);
            var plan = new WavePlan(finalDef, world.Clock.Tick, new List<string> { "north" }, new List<WaveUnit> { new WaveUnit("raider", "north", false) });
            world.Battle.ScheduleWave(plan);
            world.Tick();
            var enemy = world.Battle.Units.First(u => u.Enemy != null);
            enemy.Hp = 0f;
            enemy.Down = true;
            world.Tick();
            Assert.AreEqual(RunPhase.BattleResult, world.Run.Phase);
            Assert.IsTrue(world.Run.FinalBattleDone, "최종전 승리 → 엔딩");
        }

        [Test]
        public void CampaignRunHashIsDeterministic()
        {
            var a = NewRun.Create(_data, 8UL, "first_winter", RunPhase.Life, "first_winter");
            var b = NewRun.Create(_data, 8UL, "first_winter", RunPhase.Life, "first_winter");
            Assert.AreEqual(StateHasher.Hash(a), StateHasher.Hash(b));
            StringAssert.Contains("wave w1", StateHasher.Dump(a));
        }
    }
}
