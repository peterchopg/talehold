using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Battle;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>교전 씬 판정 1차: 용기 판정 (06 6.15, 6.14 단계 14).</summary>
    public class BattleStageTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>북벽에 4명 배치한 런을 전투까지 진행한다 (BattleMemoryTests와 같은 준비).</summary>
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

        /// <summary>u[0]이 u[1]의 절친이고 겁먹은 채 옆에 있다. 나머지는 u[1]과 관계 라벨이 없다.</summary>
        static void Arrange(World world, BattleUnit[] u, float fear = 50f)
        {
            foreach (var x in u.Skip(2)) world.Relations.Get(x.Character.Id, u[1].Character.Id).Label = null;
            world.Relations.Get(u[0].Character.Id, u[1].Character.Id).Label = "best_friend";
            u[0].Position = u[1].Position + new Vec2(1f, 0f);
            u[0].Fear = fear;
            u[0].FearStage = BattleFear.StageOf(_data.Balance.Battle.Fear, fear);
        }

        static void KnockDown(BattleSim battle, BattleUnit unit)
        {
            unit.Hp = 0f;
            unit.Down = true;
            battle.DownedThisStep.Clear();
            battle.DownedThisStep.Add(unit.Key);
        }

        [Test]
        public void AfraidBestFriendRollsCourageWhenAllyFalls()
        {
            var (world, battle, u) = InBattle();
            Arrange(world, u);
            KnockDown(battle, u[1]);
            new BattleMoments().Step(battle);

            Assert.AreEqual(1, battle.Moments.Count, "겁먹은 절친 한 명이 판정한다");
            var m = battle.Moments[0];
            Assert.AreEqual(MomentKinds.Courage, m.Kind);
            Assert.AreEqual(u[0].Character.Id, m.Actor);
            Assert.AreEqual(u[1].Character.Id, m.Target);
            Assert.That(m.Roll, Is.InRange(1, m.Dice));
            Assert.AreEqual(m.Roll + m.Modifiers.Sum(x => x.Value), m.Total);
            Assert.IsTrue(m.Modifiers.Any(x => x.Kind == "relation" && x.Id == "best_friend" && x.Value == 4));
            bool expected = m.Roll == m.Dice || (m.Roll != 1 && m.Total >= m.Dc);
            Assert.AreEqual(expected, m.Success);
            Assert.AreEqual(m.FearAfter, u[0].Fear, 1e-4);
            if (m.Success) Assert.Less(u[0].Fear, 50f, "성공하면 공포가 내려간다");
            else Assert.Greater(u[0].Fear, 50f, "실패하면 공포가 오른다");
            Assert.IsTrue(u[0].Interrupt, "행동을 다시 고른다");

            KnockDown(battle, u[2]);
            new BattleMoments().Step(battle);
            Assert.AreEqual(1, battle.Moments.Count, "간격(cooldown) 안에는 다시 판정하지 않는다");
        }

        [Test]
        public void NoCourageCheckWhenCalmOrNotFriends()
        {
            var (world, battle, u) = InBattle();
            Arrange(world, u, fear: 0f);
            KnockDown(battle, u[1]);
            new BattleMoments().Step(battle);
            Assert.IsEmpty(battle.Moments, "침착하면 판정하지 않는다");

            var (world2, battle2, u2) = InBattle();
            Arrange(world2, u2);
            world2.Relations.Get(u2[0].Character.Id, u2[1].Character.Id).Label = null;
            u2[0].Zone = "elsewhere"; // 다른 분대
            KnockDown(battle2, u2[1]);
            new BattleMoments().Step(battle2);
            Assert.IsEmpty(battle2.Moments, "친구도 아니고 같은 분대도 아니면 판정하지 않는다");
        }

        [Test]
        public void SquadmateWithoutLabelAlsoRollsWithoutRelationBonus()
        {
            var (world, battle, u) = InBattle();
            Arrange(world, u);
            world.Relations.Get(u[0].Character.Id, u[1].Character.Id).Label = null;
            Assert.AreEqual(u[0].Zone, u[1].Zone, "같은 분대");
            KnockDown(battle, u[1]);
            new BattleMoments().Step(battle);
            var m = battle.Moments.Single();
            Assert.AreEqual(u[0].Character.Id, m.Actor);
            Assert.IsFalse(m.Modifiers.Any(x => x.Kind == "relation"), "라벨이 없으면 관계 보정치도 없다");
        }

        [Test]
        public void ModifiersComeFromTraitsWillFearAndMemories()
        {
            var (world, battle, u) = InBattle();
            Arrange(world, u, fear: 45f);
            var ch = u[0].Character;
            ch.Traits.Clear();
            ch.Traits.Add("coward");
            u[0].Profile.Stats["wil"] = 14;
            var savedBy = _data.Memory("SavedBy");
            ch.Memories.Add(world, savedBy, u[1].Character.Id, new EntryId(1), _data.Balance.Memory);

            var mods = BattleMoments.CourageModifiers(battle, u[0], u[1], "best_friend");
            int Value(string kind, string id = null) => mods.Where(x => x.Kind == kind && (id == null || x.Id == id)).Sum(x => x.Value);
            Assert.AreEqual(4, Value("relation", "best_friend"));
            Assert.AreEqual(-3, Value("trait", "coward"), "겁쟁이: (1 − 1.5) × 6");
            Assert.AreEqual(2, Value("will"), "의지 14: (14 − 10) / 2");
            Assert.AreEqual(-(int)System.Math.Floor(45f / _data.Balance.Battle.Stage.Courage.FearDivisor), Value("fear"), "공포 45: −floor(45 / fearDivisor)");
            Assert.AreEqual(3, Value("memory", "SavedBy"));

            ch.Traits.Clear();
            ch.Traits.Add("brave");
            mods = BattleMoments.CourageModifiers(battle, u[0], u[1], "best_friend");
            Assert.AreEqual(2, mods.Where(x => x.Kind == "trait").Sum(x => x.Value), "용맹: (1 − 0.6) × 6 → 2");
        }

        [Test]
        public void SameSeedRollsTheSame()
        {
            int RollOf()
            {
                var (world, battle, u) = InBattle(77UL);
                Arrange(world, u);
                KnockDown(battle, u[1]);
                new BattleMoments().Step(battle);
                return battle.Moments.Single().Roll;
            }
            Assert.AreEqual(RollOf(), RollOf());
        }

        [Test]
        public void DisabledStageMakesNoMoments()
        {
            var stage = _data.Balance.Battle.Stage;
            try
            {
                stage.Enabled = false;
                var (world, battle, u) = InBattle();
                Arrange(world, u);
                KnockDown(battle, u[1]);
                new BattleMoments().Step(battle);
                Assert.IsEmpty(battle.Moments);
            }
            finally { stage.Enabled = true; }
        }

        [Test]
        public void AftermathRecordsCourageFact()
        {
            var (world, battle, u) = InBattle();
            Arrange(world, u);
            KnockDown(battle, u[1]);
            new BattleMoments().Step(battle);
            var m = battle.Moments.Single();

            var e = battle.AddEnemy(Tile.From(world.Map.Def.Approaches["north"][1]), new CombatProfile { MaxHp = 1f, BaseSpeed = 0.01f, Weapon = _data.Weapons.Weapon("sword") });
            e.Hp = 0f;
            e.Down = true;
            while (!battle.Over) world.Tick();

            var fact = world.Log.Permanent.Single(x => x.SubType == (m.Success ? "CourageRose" : "CourageFailed"));
            CollectionAssert.AreEqual(new[] { m.Actor, m.Target }, fact.Actors);
        }

        [Test]
        public void PreviewUsesSameModifierRulesAndLeavesSimAlone()
        {
            var world = NewRun.Create(_data, 51UL, "first_winter", RunPhase.Life);
            string before = StateHasher.HashText(world);
            var (actor, target) = BattleStageModel.PreviewCast(world, _data);
            Assert.IsNotNull(actor);
            Assert.AreNotEqual(actor, target);
            var model = BattleStageModel.Preview(world, _data, actor, target, 45f, 14);
            Assert.IsTrue(model.IsPreview);
            Assert.AreEqual(14, model.Roll);
            Assert.AreEqual(model.Roll + model.Modifiers.Sum(x => x.Value), model.Total);
            StringAssert.StartsWith("미리보기", model.Title);
            Assert.AreEqual(before, StateHasher.HashText(world), "미리보기는 Sim 상태를 바꾸지 않는다");
        }

        [Test]
        public void StageModelShowsEveryModifierWithItsSource()
        {
            var (world, battle, u) = InBattle();
            Arrange(world, u);
            u[0].Character.Traits.Clear();
            u[0].Character.Traits.Add("coward");
            KnockDown(battle, u[1]);
            new BattleMoments().Step(battle);
            var m = battle.Moments.Single();

            var model = BattleStageModel.Build(world, _data, m);
            Assert.AreEqual(m.Modifiers.Count, model.Modifiers.Count);
            Assert.AreEqual(m.Roll, model.Roll);
            Assert.AreEqual(m.Total, model.Total);
            Assert.IsTrue(model.Modifiers.Any(x => x.Label.Contains("단짝") && x.ValueText == "+4"));
            Assert.IsTrue(model.Modifiers.Any(x => x.Label.Contains("겁쟁이") && x.ValueText == "−3"));
            StringAssert.Contains(u[0].Character.Name, model.Intro);
            StringAssert.Contains(u[1].Character.Name, model.Intro);
            Assert.IsFalse(model.Title.StartsWith("stage."), "문자열 키가 있어야 한다");
            Assert.IsFalse(model.Line.StartsWith("stage."));
        }
    }
}
