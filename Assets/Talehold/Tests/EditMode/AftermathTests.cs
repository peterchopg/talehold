using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class AftermathTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>북벽에 4명 배치한 런을 전투까지 진행한다.</summary>
        static (World world, BattleSim battle, BattleUnit[] units) InBattle(ulong seed = 51UL)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            world.Economy.Stockpile.Food = 40; // 약탈할 창고 재고
            world.Economy.Stockpile.Material = 30;
            var plan = new DeploymentPlan();
            var four = world.Characters.All.OrderBy(c => c.Id.Value).Take(4).ToList();
            for (int i = 0; i < 4; i++) plan.Add(four[i].Id, "north_wall", i);
            world.Enqueue(new SaveDeploymentCommand(plan));
            world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes + 1;
            while (world.Run.Phase != RunPhase.WaveAlert) world.Tick();
            world.Enqueue(new ConfirmDeploymentCommand());
            while (world.Run.Phase != RunPhase.Battle) world.Tick();
            var units = four.Select(c => world.Battle.Unit(UnitKey.Resident(c.Id))).ToArray();
            return (world, world.Battle, units);
        }

        static void EndWithVictory(World world, BattleSim battle)
        {
            var e = battle.AddEnemy(Tile.From(world.Map.Def.Approaches["north"][1]), new CombatProfile { MaxHp = 1f, BaseSpeed = 0.01f, Weapon = _data.Weapons.Weapon("sword") });
            e.Hp = 0f;
            e.Down = true;
            world.Tick();
            Assert.IsTrue(battle.Over);
        }

        [Test]
        public void FactsFollowAftermathOrder()
        {
            var (world, battle, u) = InBattle();
            u[0].Hp = 0f; u[0].Down = true;                             // 빈사
            u[1].Hp = u[1].Profile.MaxHp * 0.2f;                       // 중상
            u[2].DamageTaken = u[2].Profile.MaxHp * 0.35f;             // 경상
            u[3].MaxFear = 50f;
            battle.Loot.Raid(_data.Balance.Battle.Loot.Facilities.First(f => f.Id == "market"));
            battle.DamageKeep(battle.KeepHp * 0.6f);                   // 성채 40%
            long firstId = world.Ids.Entries.Last;
            int treasury = world.Economy.Treasury.Balance;
            float stress = u[3].Character.Stress;

            EndWithVictory(world, battle);
            Assert.AreEqual(RunPhase.BattleResult, world.Run.Phase);

            var facts = world.Log.Permanent.Concat(world.Log.Volatile).Where(e => e.Id.Value > firstId).OrderBy(e => e.Id.Value)
                .Select(e => e.SubType).Where(s => s != "BattleResult").ToList();
            CollectionAssert.AreEqual(new[] { "InjuryDying", "InjurySevere", "InjuryLight", "FoughtTogether", "WaveDefended", "Looted", "TreasuryLooted" },
                facts.Take(7).ToArray(), "06 6.11 순서 (6.14 단계 10)");

            Assert.AreEqual(InjuryLevel.Dying, u[0].Character.Injury);
            Assert.AreEqual(InjuryLevel.Severe, u[1].Character.Injury);
            Assert.AreEqual(InjuryLevel.Light, u[2].Character.Injury);
            Assert.AreEqual(InjuryLevel.None, u[3].Character.Injury);
            Assert.AreEqual(treasury - (int)System.Math.Floor(treasury * 0.2f), world.Economy.Treasury.Balance, "성채 50% 미만 → 금고 20%");
            Assert.AreEqual(stress + 50f * 0.2f, u[3].Character.Stress, 1e-3, "최고 공포 × 0.2");
            foreach (var key in new[] { "log.battle.WaveDefended", "log.battle.Looted", "log.battle.TreasuryLooted", "log.injury.InjuryDying" })
                Assert.IsTrue(_data.Strings.Has(key), key);
        }

        [Test]
        public void TreasuryLootKeepsSilverConservation()
        {
            var (world, battle, _) = InBattle();
            var eco = world.Economy;
            Assert.IsTrue(eco.Conserved(world), "시작 자금·지갑은 들어온 은화로 센다");
            long minted = eco.Minted;
            battle.DamageKeep(battle.KeepHp * 0.6f); // 성채 40% → 금고 20% 약탈
            int treasury = eco.Treasury.Balance;
            EndWithVictory(world, battle);
            Assert.Less(eco.Treasury.Balance, treasury);
            Assert.AreEqual(treasury - eco.Treasury.Balance, eco.Burned, "약탈은 나간 은화");
            Assert.AreEqual(minted, eco.Minted);
            Assert.IsTrue(eco.Conserved(world), "약탈한 날도 보존 위반이 아니다 (13.13)");
        }

        [Test]
        public void StandingSquadmatesGainTrust()
        {
            var (world, battle, u) = InBattle();
            u[0].Hp = 0f; u[0].Down = true;
            var a = u[1].Character; var b = u[2].Character; var down = u[0].Character;
            float before = world.Relations.Get(a.Id, b.Id).Trust.Value;
            float downBefore = world.Relations.Get(a.Id, down.Id).Trust.Value;
            EndWithVictory(world, battle);
            Assert.Greater(world.Relations.Get(a.Id, b.Id).Trust.Value, before, "함께 싸운 분대원 신뢰 +5");
            Assert.AreEqual(downBefore, world.Relations.Get(a.Id, down.Id).Trust.Value, "쓰러진 사람은 빠진다");
            var fact = world.Log.Permanent.Concat(world.Log.Volatile).Last(e => e.SubType == "FoughtTogether");
            Assert.IsTrue(world.Relations.Get(a.Id, b.Id).Trust.Ledger.Items.Any(x => x.Entry == fact.Id), "장부의 원인");
        }

        static void LiveHours(World world, int hours)
        {
            if (world.Run.Phase == RunPhase.BattleResult) { world.Enqueue(new AcknowledgeCommand()); world.Tick(); }
            for (int i = 0; i < hours * 60; i++) world.Tick();
        }

        [Test]
        public void DyingWithoutHealerDiesAfterSixHours()
        {
            var (world, battle, u) = InBattle();
            foreach (var c in world.Characters.All) { var s = c.Skill("healing"); if (s != null) s.Level = 0; }
            u[0].Hp = 0f; u[0].Down = true;
            EndWithVictory(world, battle);
            LiveHours(world, 5);
            Assert.AreEqual(CharacterStatus.Active, u[0].Character.Status, "시한 안에는 살아 있다");
            LiveHours(world, 2);
            Assert.AreEqual(CharacterStatus.Dead, u[0].Character.Status, "치유사가 없으면 6시간 뒤 사망");
            Assert.IsTrue(world.Log.Permanent.Any(e => e.SubType == "Death" && e.Actors.Contains(u[0].Character.Id)));
        }

        [Test]
        public void DyingWithHealerIsTreatedThenRecovers()
        {
            var (world, battle, u) = InBattle();
            var healer = world.Characters.All.First(c => !u.Any(x => x.Character == c));
            var skill = healer.Skill("healing");
            if (skill == null) healer.Skills.Add(new SkillState("healing", 3)); else skill.Level = 3;
            u[0].Hp = 0f; u[0].Down = true;
            u[2].DamageTaken = u[2].Profile.MaxHp * 0.35f;
            EndWithVictory(world, battle);
            LiveHours(world, 12); // 치유사가 걸어와 치료를 시작해야 산다 (04 단계 9b)
            Assert.AreEqual(InjuryLevel.Severe, u[0].Character.Injury, "치유사가 있으면 고비를 넘겨 중상");
            Assert.AreEqual(CharacterStatus.Active, u[0].Character.Status);
            LiveHours(world, 2 * 24);
            Assert.AreEqual(InjuryLevel.None, u[2].Character.Injury, "경상은 2일 뒤 회복");
            Assert.IsTrue(world.Log.Permanent.Concat(world.Log.Volatile).Any(e => e.SubType == "Recovered" && e.Actors.Contains(u[2].Character.Id)));
        }

        [Test]
        public void ScoutRisksUseData()
        {
            var a = _data.Balance.Battle.Aftermath;
            float missing = a.ScoutMissing, injury = a.ScoutInjury;
            try
            {
                foreach (var (m, i) in new[] { (1f, 0f), (0f, 1f) })
                {
                    a.ScoutMissing = m * 2f; // 정확도 0.8 이상이면 절반이라 2배로 둔다
                    a.ScoutInjury = i * 2f;
                    var world = NewRun.Create(_data, 52UL, "first_winter", RunPhase.Life, "first_winter");
                    var s = _data.Balance.Battle.Scouting;
                    long back = Waves.TickOf(7 - s.ReturnDays, s.ReturnHour);
                    var scouts = world.Characters.All.Where(c => c.JobId != null && _data.Job(c.JobId).Scouting).ToList();
                    if (scouts.Count == 0)
                    {
                        world.Characters.All.First().JobId = _data.Jobs.First(j => j.Scouting).Id;
                        scouts = world.Characters.All.Where(c => c.JobId != null && _data.Job(c.JobId).Scouting).ToList();
                    }
                    while (world.Clock.Tick < back) world.Tick();
                    if (m > 0f)
                    {
                        Assert.IsTrue(scouts.All(c => c.Status == CharacterStatus.Dead), "실종 → 사망");
                        Assert.IsFalse(world.Reports.ContainsKey("w1"), "모두 실종이면 보고 없음");
                        Assert.IsTrue(world.Log.Permanent.Any(e => e.SubType == "ScoutMissing"));
                    }
                    else
                    {
                        Assert.IsTrue(scouts.All(c => c.Status == CharacterStatus.Active && c.Injury == InjuryLevel.Light), "경상");
                        Assert.IsTrue(world.Reports.ContainsKey("w1"));
                    }
                }
            }
            finally
            {
                a.ScoutMissing = missing;
                a.ScoutInjury = injury;
            }
        }
    }
}
