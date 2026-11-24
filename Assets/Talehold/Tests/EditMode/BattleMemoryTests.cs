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
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>여파 기억: 구원·쓰러짐 목격·버려짐 (06 6.11 구현 규칙 2, 12.9 Heroic).</summary>
    public class BattleMemoryTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static string ActionOf(string exec) => _data.Actions.First(a => a.BattleExec == exec).Id;

        /// <summary>북벽에 4명 배치한 런을 전투까지 진행한다 (AftermathTests와 같은 준비).</summary>
        static (World world, BattleSim battle, BattleUnit[] units) InBattle(ulong seed = 51UL)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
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
        public void RescueIsKillNearStandingAllyWhileRescuingOncePerPair()
        {
            var (_, battle, u) = InBattle();
            var enemy = battle.SpawnEnemy(_data.Enemy("raider"), "north");
            enemy.Position = u[1].Position; // 대상 바로 옆
            u[0].ActionId = ActionOf(BattleExecKinds.Hold);
            u[0].ActionTarget = u[1].Key;
            BattleDamage.Rescued(battle, u[0], enemy);
            Assert.IsEmpty(battle.Rescues, "구원 중이 아니면 아니다");

            u[0].ActionId = ActionOf(BattleExecKinds.Rescue);
            u[0].ActionHeroic = true;
            BattleDamage.Rescued(battle, u[0], enemy);
            BattleDamage.Rescued(battle, u[0], enemy);
            Assert.AreEqual(1, battle.Rescues.Count, "같은 짝은 한 번");
            Assert.AreEqual((u[0].Character.Id, u[1].Character.Id, true), battle.Rescues[0]);

            u[2].ActionId = ActionOf(BattleExecKinds.Rescue);
            u[2].ActionTarget = u[3].Key;
            u[3].Down = true;
            BattleDamage.Rescued(battle, u[2], enemy);
            Assert.AreEqual(1, battle.Rescues.Count, "대상이 쓰러졌으면 구원이 아니다");
        }

        [Test]
        public void RescueLeavesMemoriesRelationFameAndHeroicMoment()
        {
            var (world, battle, u) = InBattle();
            var rescuer = u[0].Character;
            var rescued = u[1].Character;
            float affinity = world.Relations.Get(rescued.Id, rescuer.Id).Affinity.Value;
            float fame = rescuer.Fame;
            float rescuedFame = rescued.Fame;
            battle.Rescues.Add((rescuer.Id, rescued.Id, true));
            EndWithVictory(world, battle);

            var fact = world.Log.Permanent.Single(e => e.SubType == "Rescue");
            Assert.AreEqual(LogType.Battle, fact.Type);
            CollectionAssert.AreEqual(new[] { rescuer.Id, rescued.Id }, fact.Actors);
            Assert.IsTrue((fact.Flags & LogFlags.Heroic) != 0);
            Assert.IsTrue(rescuer.Memories.Items.Any(m => m.Type == "Saved" && m.Subject == rescued.Id && m.CauseEntry == fact.Id));
            var savedBy = rescued.Memories.Items.Single(m => m.Type == "SavedBy");
            Assert.AreEqual(rescuer.Id, savedBy.Subject);
            Assert.IsTrue(savedBy.IsCore, "구원받음 +70 → 핵심 기억");
            Assert.AreEqual(affinity + _data.Balance.Battle.Aftermath.RescueAffinity, world.Relations.Get(rescued.Id, rescuer.Id).Affinity.Value, 1e-3);
            Assert.GreaterOrEqual(rescuer.Fame - fame, 10f, "구원자 명성 +10 (who: first)");
            Assert.AreEqual(3f, rescued.Fame - rescuedFame, 1e-3, "구원받은 사람은 생존 +3만 (구원 명성은 구원자만)");
            Assert.IsNotNull(rescuer.LastMoment, "Heroic 구원 = 영웅의 순간");
            Assert.AreEqual(_data.Heroes.RescueField, rescuer.LastMoment.Field);
            Assert.AreEqual(fact.Id, world.Log.Get(rescuer.LastMoment.Fact).Causes.Single().Entry);
        }

        [Test]
        public void HeroicRescuesLetACowardOvercome()
        {
            var (world, battle, u) = InBattle();
            var hero = u[0].Character;
            hero.Traits.Clear();
            hero.Traits.Add("coward");
            hero.Stats[StatId.Wil] = 12;
            battle.Rescues.Add((hero.Id, u[1].Character.Id, true));
            battle.Rescues.Add((hero.Id, u[2].Character.Id, true));
            EndWithVictory(world, battle);
            new TraitRuleSystem(_data).Run(world);
            Assert.AreEqual("overcomer", hero.CoreTrait, "전투에서 생긴 Heroic 구원 기억으로 극복 (03 3.10)");
        }

        [Test]
        public void FleeingNeighbourIsAbandonAndWitnessesGetDeathMemory()
        {
            var (world, battle, u) = InBattle();
            foreach (var c in world.Characters.All) { var s = c.Skill("healing"); if (s != null) s.Level = 0; }
            u[1].ActionId = ActionOf(BattleExecKinds.Flee);
            u[1].Position = u[0].Position;
            u[0].Hp = 0f;
            u[0].Down = true;
            BattleDamage.ResidentDown(battle, u[0]);
            var record = battle.ResidentDowns.Single();
            CollectionAssert.Contains(record.witnesses, u[1].Character.Id);
            CollectionAssert.AreEqual(new[] { u[1].Character.Id }, record.fleers);

            EndWithVictory(world, battle);
            var victim = u[0].Character;
            var dying = world.Log.Permanent.Single(e => e.SubType == "InjuryDying");
            var abandoned = victim.Memories.Items.Single(m => m.Type == "Abandoned");
            Assert.AreEqual(u[1].Character.Id, abandoned.Subject);
            Assert.AreEqual(dying.Id, abandoned.CauseEntry, "원인 = 빈사 사실");
            CollectionAssert.AreEquivalent(record.witnesses, victim.DownWitnesses);

            world.Enqueue(new AcknowledgeCommand());
            for (int i = 0; i < 7 * 60 + 5 && victim.Status != CharacterStatus.Dead; i++) world.Tick();
            Assert.AreEqual(CharacterStatus.Dead, victim.Status, "치유 기술이 없으면 6시간 뒤 사망");
            var death = world.Log.Permanent.Single(e => e.Type == LogType.Death);
            foreach (var id in record.witnesses)
                Assert.IsTrue(world.Characters.Get(id).Memories.Items.Any(m => m.Type == "WitnessedDeath" && m.Subject == victim.Id && m.CauseEntry == death.Id), "목격자 " + id.Value);
            Assert.IsEmpty(victim.DownWitnesses);
        }

        [Test]
        public void TreatedClearsWitnesses()
        {
            var (world, battle, u) = InBattle();
            u[0].Hp = 0f;
            u[0].Down = true;
            BattleDamage.ResidentDown(battle, u[0]);
            EndWithVictory(world, battle);
            var victim = u[0].Character;
            Assume.That(world.Characters.All.Any(c => c != victim && (c.Skill("healing")?.Level ?? 0) >= 1), "치유 기술 주민이 있는 시드");
            world.Enqueue(new AcknowledgeCommand());
            for (int i = 0; i < 16 * 60 && victim.Injury == InjuryLevel.Dying; i++) world.Tick(); // 치유사가 걸어와 6시간 × 기술 계수 동안 치료 (04 단계 9b)
            Assert.AreEqual(InjuryLevel.Severe, victim.Injury);
            Assert.IsEmpty(victim.DownWitnesses, "치료되면 목격 기록을 지운다");
            Assert.IsFalse(world.Characters.All.Any(c => c.Memories.Has("WitnessedDeath")));
        }
    }
}
