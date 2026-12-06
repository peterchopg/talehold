using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Events;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>저장·불러오기 (02 2.9, 08 8.8 구현 규칙, 2.12 단계 6).</summary>
    public class SaveLoadTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewDemo() => NewRun.Create(_data, 18UL, "first_winter", RunPhase.Life, "demo", new RunOptions { Tutorial = true });

        /// <summary>기본 봇 + 경보 확정 + 보고서 확인 + 긴급 결정 기본 선택. stop이 참이면 멈춘다.</summary>
        static void Drive(World w, Func<World, bool> stop)
        {
            var bot = new BasicBot(_data);
            for (long guard = 0; guard < 2_000_000 && !stop(w); guard++)
            {
                if (w.Run.Phase == RunPhase.WaveAlert) w.Enqueue(new ConfirmDeploymentCommand());
                if (w.Run.Phase == RunPhase.BattleResult) w.Enqueue(new AcknowledgeCommand());
                foreach (var d in w.Decisions.Items.Where(d => d.Urgent).ToList())
                    w.Enqueue(new ChooseDecisionCommand(d.Id, d.Storylet.Decision.DefaultChoice));
                bot.BeforeTick(w);
                w.Tick();
            }
        }

        static World RoundTrip(World w)
        {
            var json = SaveSerializer.ToJson(SaveBuilder.Build(w, _data, 12.5));
            return SaveBuilder.Load(_data, SaveSerializer.FromJson(json));
        }

        [Test]
        public void SaveLoadContinueMatchesUninterruptedRun()
        {
            var a = NewDemo();
            Drive(a, w => w.Clock.Day >= 4);
            var b = RoundTrip(a);
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b), "불러온 직후 같은 상태");
            Assert.AreEqual(a.Ticks, b.Ticks);
            Assert.AreEqual(a.Inputs.Items.Count, b.Inputs.Items.Count, "입력 기록도 다시 쌓인다");

            Drive(a, w => w.Clock.Day >= 9); // 7일 웨이브를 지나 (경보·전투·봇 분대 이동·보고서)
            Drive(b, w => w.Clock.Day >= 9);
            Assert.IsTrue(a.Log.Permanent.Any(e => e.SubType == "WaveDefended" || e.SubType == "WaveFallen"), "전투를 지났다");
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b), "저장 → 불러오기 후 이어 실행이 같은 해시 (8.12)");
        }

        [Test]
        public void SaveInsideBattleWithBattleCommands()
        {
            var a = NewDemo();
            Drive(a, w => w.Run.Phase == RunPhase.Battle && w.Battle != null && w.Battle.StepCount > 400);
            Assert.AreEqual(RunPhase.Battle, a.Run.Phase);
            a.Battle.Enqueue(new SetEngagementCommand(a.Battle.Squads.First().Zone, "hold")); // 아직 처리되지 않은 전투 입력
            var b = RoundTrip(a);
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b));
            Drive(a, w => w.Run.Phase != RunPhase.Battle);
            Drive(b, w => w.Run.Phase != RunPhase.Battle);
            Assert.AreEqual(a.Ticks, b.Ticks);
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b), "전투 중 저장도 이어서 같다");
        }

        [Test]
        public void RefusesOtherVersionDataOrChangedRules()
        {
            var w = NewDemo();
            Drive(w, x => x.Clock.Day >= 2);
            var save = SaveBuilder.Build(w, _data);

            save.Version++;
            Assert.AreEqual("err.save_version", Assert.Throws<SaveLoadException>(() => SaveBuilder.Load(_data, save)).ErrorKey);
            save.Version--;
            string hash = save.DataHash;
            save.DataHash = "0000000000000000";
            Assert.AreEqual("err.save_data", Assert.Throws<SaveLoadException>(() => SaveBuilder.Load(_data, save)).ErrorKey);
            save.DataHash = hash;
            save.StateHash = "0000000000000000";
            Assert.AreEqual("err.save_mismatch", Assert.Throws<SaveLoadException>(() => SaveBuilder.Load(_data, save)).ErrorKey, "다시 돌린 상태가 다르면");
            foreach (var key in new[] { "err.save_version", "err.save_data", "err.save_mismatch", "err.save_corrupt", "save.resumed" })
                Assert.IsTrue(_data.Strings.Has(key), key);
            Assert.Throws<InvalidDataException>(() => SaveSerializer.FromJson("{ not json"));
        }

        [Test]
        public void DataHashCoversFileContents()
        {
            var again = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            Assert.AreEqual(_data.ContentHash, again.ContentHash, "같은 파일 → 같은 해시");
            Assert.AreNotEqual(GameData.FnvOffset, _data.ContentHash);
        }

        [Test]
        public void EveryCommandTypeRoundTrips()
        {
            var plan = new DeploymentPlan().Add(new CharacterId(3), "north_wall", 1).Add(new CharacterId(4), "keep_front");
            plan.Leaders["north_wall"] = new CharacterId(3);
            plan.Engagements["north_wall"] = "aggressive";
            var commands = new Command[]
            {
                new AcknowledgeCommand(), new ConfirmDeploymentCommand(), new AssignJobCommand(new CharacterId(2), "farmer"),
                new SetFarmPreferenceCommand("barley"), new SetFarmPreferenceCommand(""),
                new ChooseDecisionCommand(7, "grant"), new DebugMoveCommand(new CharacterId(1), new Tile(5, 9)), new SaveDeploymentCommand(plan),
                new Talehold.Sim.Fortress.OrderBuildCommand("workshop"), new Talehold.Sim.Fortress.OrderUpgradeCommand("smithy"),
                new Talehold.Sim.Fortress.OrderBuildCommand("workshop", new Tile(20, 30)),
                new Talehold.Sim.Fortress.OrderMoveFacilityCommand("canteen", new Tile(20, 30)),
                new Talehold.Sim.Fortress.ClearSceneryCommand(new Tile(20, 30)),
                new Talehold.Sim.Economy.SetPolicyCommand("ration", "all"),
                new Talehold.Sim.Economy.OrderStockpileCommand("material", 12),
                new OrderStockpileCommand("meal", 1, new CharacterId(3)),
                new PostTimberContractCommand("west", 2, 7, MapScenery.RockKind),
                new OrderTimberSearchCommand(), new OrderHerbSearchCommand(), new ImproveHaulToolsCommand(),
                new OrderOutdoorGatherCommand(new Tile(30, 63)),
                new SetGatherAreaCommand("west"), new PostTimberContractCommand("west", 7, 5), new CancelTimberContractCommand(),
                new OrderTerrainWorkCommand(TerrainJob.BuildDock),
                new Talehold.Sim.Lord.HoldOccasionCommand("dinner", new[] { new CharacterId(4), new CharacterId(2) }),
                new Talehold.Sim.Lord.HoldOccasionCommand("audience", new[] { new CharacterId(3) }, "canteen", "drink", new EntryId(17), "raise", new CharacterId(5)),
            };
            var battle = new BattleCommand[]
            {
                new SetEngagementCommand("gate", "hold"), new TargetEnemyCommand("gate", UnitKey.Enemy(12)), new MoveSquadCommand("gate", "keep_front"),
                new EmergencyOrderCommand(new CharacterId(2), "rescue", new CharacterId(5)), new EmergencyOrderCommand(new CharacterId(2), "retreat"),
            };

            var simTypes = typeof(World).Assembly.GetTypes().Where(t => !t.IsAbstract && (typeof(Command).IsAssignableFrom(t) || typeof(BattleCommand).IsAssignableFrom(t))).ToList();
            var covered = commands.Select(c => c.GetType()).Concat(battle.Select(c => c.GetType())).ToList();
            CollectionAssert.IsSubsetOf(simTypes, covered, "Sim의 모든 Command 종류를 저장할 수 있다 (새 Command는 SaveBuilder에 추가)");

            foreach (var c in commands)
            {
                var input = SaveBuilder.ToInput(c, 42);
                Assert.IsFalse(input.Kind.StartsWith(SaveBuilder.Unsupported), c.GetType().Name);
                var back = SaveBuilder.ToCommand(input);
                Assert.AreEqual(c.GetType(), back.GetType());
                CollectionAssert.AreEqual(input.Args, SaveBuilder.ToInput(back, 42).Args, c.GetType().Name);
            }
            foreach (var c in battle)
            {
                var input = SaveBuilder.ToInput(c, 42);
                Assert.IsTrue(SaveBuilder.IsBattle(input));
                var back = SaveBuilder.ToBattleCommand(input);
                Assert.AreEqual(c.GetType(), back.GetType());
                CollectionAssert.AreEqual(input.Args, SaveBuilder.ToInput(back, 42).Args, c.GetType().Name);
            }
            var restored = (SaveDeploymentCommand)SaveBuilder.ToCommand(SaveBuilder.ToInput(new SaveDeploymentCommand(plan), 0));
            Assert.AreEqual(2, restored.Plan.Entries.Count);
            Assert.AreEqual(-1, restored.Plan.Entries[1].Slot);
            Assert.AreEqual("aggressive", restored.Plan.Engagements["north_wall"]);
        }

        sealed class TestOnlyCommand : Command { }

        [Test]
        public void InputsAreSnapshottedAndUnknownCommandsBlockSaving()
        {
            var w = NewDemo();
            var plan = new DeploymentPlan().Add(new CharacterId(1), "gate", 0);
            w.Enqueue(new SaveDeploymentCommand(plan));
            plan.Add(new CharacterId(2), "gate", 1); // 넣은 뒤 바꿔도
            Assert.AreEqual(1, w.Inputs.Items.Last().Args.Count, "기록은 넣는 순간의 모습");
            Assert.AreEqual(0, w.Inputs.Items.Last().At, "아직 틱 전");

            w.Enqueue(new TestOnlyCommand());
            Assert.Throws<NotSupportedException>(() => SaveBuilder.Build(w, _data));
        }
    }
}
