using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Battle;
using Talehold.View.Hud;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>화이트박스로 한 바퀴 플레이: 생활 → 경보 → 기본 배치 확정 → 전투 → 결과 확인 → 생활.</summary>
    public class PlayableLoopTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void TopBarShowsNextWave()
        {
            var world = NewRun.Create(_data, 12345UL, "first_winter", RunPhase.Life, "first_winter");
            world.Tick();
            var bar = TopBar.Build(world, _data, false, 0);
            Assert.AreEqual("다음 웨이브 D-6 10:00", bar.Wave.Text, "1일 → 7일 10:00");
            StringAssert.Contains("정찰 보고 없음", bar.Wave.Tooltip);
        }

        [TestCase(12345UL)]
        [TestCase(2UL)]
        public void OneFullWaveLoop(ulong seed)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life, "first_winter");
            Assert.AreEqual(PhasePanel.ViewKind.None, PhasePanel.Model(world, _data).Kind, "생활 중에는 단계 창이 없다");
            while (world.Run.Phase == RunPhase.Life) world.Tick();
            Assert.AreEqual(RunPhase.WaveAlert, world.Run.Phase);
            StringAssert.DoesNotContain("‹", PhasePanel.AlertText(world, _data));
            var alert = PhasePanel.Model(world, _data);
            Assert.AreEqual(PhasePanel.ViewKind.Window, alert.Kind);
            Assert.AreEqual(PhasePanel.PhaseAction.Confirm, alert.Action);
            Assert.IsTrue(alert.Danger, "경보는 붉은 아이콘");
            Assert.AreEqual(_data.Strings.Get("hud.alert.confirm"), alert.Button);
            Assert.AreEqual(PhasePanel.AlertText(world, _data), alert.Title + "\n" + alert.Body, "경보 제목 + 정찰 요약");

            world.Enqueue(new ConfirmDeploymentCommand());
            while (world.Run.Phase != RunPhase.Battle) world.Tick();
            var battle = world.Battle;
            int steps = 0;
            while (world.Run.Phase == RunPhase.Battle && steps < 40000)
            {
                world.Tick();
                steps++;
                if (steps % 200 == 0)
                {
                    StringAssert.DoesNotContain("‹", PhasePanel.BattleText(world, _data));
                    if (world.Run.Phase == RunPhase.Battle)
                    {
                        var band = PhasePanel.Model(world, _data);
                        Assert.AreEqual(PhasePanel.ViewKind.Band, band.Kind, "전투 중에는 상황 줄");
                        Assert.AreEqual(PhasePanel.BattleText(world, _data), band.Body);
                    }
                }
            }
            Assert.AreNotEqual(RunPhase.Battle, world.Run.Phase, "전투가 끝난다 (적 사기 300초 이후 감소)");
            string result = PhasePanel.ResultText(world, _data);
            Debug.Log($"[playable] 시드 {seed}: {world.Run.Phase} · {battle.Time:0}초 · 적 {battle.EnemiesSpawned}명 · {result} · 성채 {battle.KeepHp:0} · 약탈 {string.Join(",", battle.LootLost.Select(kv => kv.Key + "=" + kv.Value))}");
            StringAssert.DoesNotContain("‹", result);

            var end = PhasePanel.Model(world, _data);
            Assert.AreEqual(PhasePanel.ViewKind.Window, end.Kind);
            StringAssert.Contains(result, end.Body, "결과 사실 문구");
            Assert.AreEqual(world.Run.Phase == RunPhase.BattleResult ? PhasePanel.PhaseAction.Acknowledge : PhasePanel.PhaseAction.AcknowledgeEnd, end.Action);
            Assert.AreEqual(end.Signature, PhasePanel.Model(world, _data).Signature, "같은 상태면 다시 짓지 않는다");

            if (world.Run.Phase == RunPhase.BattleResult)
            {
                world.Enqueue(new AcknowledgeCommand());
                world.Tick();
                Assert.AreEqual(RunPhase.Life, world.Run.Phase);
                world.Tick();
                Assert.AreEqual(Waves.TickOf(16, 10), world.Run.NextWaveTick, "다음은 2웨이브");
                Assert.IsTrue(world.Characters.All.Where(c => battle.Unit(UnitKey.Resident(c.Id)) != null)
                    .All(c => world.Map.Grid.IsWalkable(c.Position)), "전투 자리에서 생활을 잇는다");
            }
        }
    }
}
