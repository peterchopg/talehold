using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class LifeDecisionTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>
        /// 새 런(맵·상태·이동·결정)에서 주민 1명만 남긴 세계. 평범한 일꾼(성채): 능력치 10, 특성 없음.
        /// 농부는 밭 작업 행동(L1_Farm*, 13.5.1)을 하므로 직무 리듬 시험은 일꾼으로 본다.
        /// </summary>
        static (World world, Character c, List<ActionStarted> started) OneFarmer(int startHour = 6, ulong seed = 11)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var c = world.Characters.All[0];
            foreach (var other in world.Characters.All.Skip(1)) other.Status = CharacterStatus.Away; // 맵 밖으로 치운다
            c.JobId = "laborer";
            c.Traits.Clear();
            c.TrainingSkill = null;
            for (int i = 0; i < StatBlock.Count; i++) c.Stats[(StatId)i] = 10;
            foreach (var s in c.Skills) s.Interest = InterestLevel.None;
            // 리듬 테스트는 경제와 무관하게: 식사 재고와 돈을 넉넉히 둔다(맵 밖 주민이 맡긴 것).
            var supplier = world.Characters.All[1];
            world.Economy.Canteen.Deposit(world, supplier.Id, Talehold.Data.ItemIds.Meal, 100);
            Talehold.Sim.Economy.Silver.Mint(c.Wallet, 1000);

            // 시작 시각까지 시계만 돌린다(시스템이 돌기 전 상태로 맞춘다).
            while (world.Clock.Hour != startHour) world.Clock.Advance();

            var started = new List<ActionStarted>();
            world.Events.Subscribe(batch => started.AddRange(batch.OfType<ActionStarted>().Where(e => e.Character == c.Id)));
            return (world, c, started);
        }

        static void RunMinutes(World world, int minutes)
        {
            for (int i = 0; i < minutes; i++) world.Tick();
        }

        // ---------- gate 맥락 ----------

        [Test]
        public void LifeGates_ReflectCharacterAndMap()
        {
            var (world, c, _) = OneFarmer();
            var ctx = new LifeGateContext(world, c, _data);
            bool T(string s) => DslEvaluator.Test(Talehold.Data.Dsl.DslParser.Parse(s), ctx);

            Assert.IsTrue(T("self.job != 'none' && workplaceOpen(self.job)"), "농부는 농장이 있어 근무 가능");
            Assert.IsTrue(T("facilityOpen('canteen')"));
            Assert.IsFalse(T("facilityOpen('harbor')"));
            Assert.IsTrue(T("phase == 'Life'"));
            Assert.IsFalse(T("self.stress >= 70"));
            c.JobId = "none";
            Assert.IsFalse(T("self.job != 'none'"));
        }

        [Test]
        public void Candidates_ExcludeTargetedAndUnexecutedActions()
        {
            var ids = new DecisionSystem(_data).Candidates.Select(a => a.Id).ToList();
            CollectionAssert.AreEquivalent(
                new[] { "L1_Work", "L1_FarmTill", "L1_FarmPlant", "L1_FarmWater", "L1_FarmHarvest", "L2_Train", "L3_Eat", "L4_Sleep", "L5_Rest", "L6_Drink", "L7_Socialize", "L8_Help", "L9_GetTreatment", "L10_Treat", "L11_Wander", "L12_Pray", "L13_Visit", "L14_Practice", "L15_Mourn", "L16_Haul", "L17_Vend", "L18_Shop", "X1_Binge", "X2_Withdraw", "X3_Outburst", "X4_Desert", "X5_Vent" }, ids,
                "사교·돕기·폭발·치료하기는 대상 선택기가 있어 후보(04 4.6 단계 9a·9b). 탈영도 실행이 생겨 후보다(9c 1단계, 2026-11-30)");
        }

        // ---------- 결정과 실행 ----------

        [Test]
        public void Decide_WorkInWorkHoursSleepAtNight()
        {
            var (world, c, _) = OneFarmer(9);
            c.Needs[0] = 80f; // 식사 충분
            RunMinutes(world, 1);
            Assert.AreEqual("L1_Work", c.Action.Def.Id, Dump(c));

            var (night, n, _) = OneFarmer(23);
            n.Needs[1] = 35f; // 졸림
            n.Needs[0] = 80f;
            RunMinutes(night, 1);
            Assert.AreEqual("L4_Sleep", n.Action.Def.Id, Dump(n));
        }

        [Test]
        public void Eat_GoesToCanteenAndRestoresHunger()
        {
            var (world, c, _) = OneFarmer(12);
            c.Needs[0] = 30f;
            RunMinutes(world, 1);
            Assert.AreEqual("L3_Eat", c.Action.Def.Id, Dump(c));

            float before = c.Needs[0];
            int guard = 0;
            while (c.Action.Def.Id == "L3_Eat" && !c.Action.Completed && guard++ < 300) world.Tick();
            Assert.IsTrue(world.Map.Seats.All.Any(s => s.Serves("canteen", "Eating") && s.Tile == c.Position), "식당 자리에서 먹는다 (15.3)");
            Assert.Greater(c.Needs[0], before + 30f, "식사 완료 +40 (그동안 조금 줄어든다)");
        }

        [Test]
        public void Interrupt_CriticalNeedOverridesMinCommit()
        {
            var (world, c, started) = OneFarmer(9);
            c.Needs[0] = 80f;
            RunMinutes(world, 1);
            Assert.AreEqual("L1_Work", c.Action.Def.Id);
            int tracesBefore = c.Traces.Count;
            c.Needs[0] = 9f; // 근무 최소 지속(60분) 안에서 위급으로 떨어짐
            RunMinutes(world, 1);
            Assert.AreEqual(tracesBefore + 1, c.Traces.Count, "인터럽트로 최소 지속과 관계없이 다시 고른다");
            Assert.AreEqual(world.Clock.Tick, c.Traces.Latest.Tick);
            RunMinutes(world, 5);
            Assert.AreEqual(tracesBefore + 1, c.Traces.Count, "위급이 계속된다고 매 틱 다시 고르지 않는다");
        }

        [Test]
        public void Reevaluation_WaitsUntilArrival()
        {
            var (world, c, started) = OneFarmer(12);
            c.Position = Tile.From(world.Map.Def.Workplaces["farm"][0]); // 식당까지 먼 곳
            c.Needs[0] = 35f;
            RunMinutes(world, 1);
            Assert.AreEqual("L3_Eat", c.Action.Def.Id, Dump(c));
            Assert.AreEqual(long.MaxValue, c.Action.NextReevalTick, "이동 중에는 재평가 시각이 없다");
            int guard = 0;
            while (!c.Action.Completed && c.Action.Def.Id == "L3_Eat" && guard++ < 400) world.Tick();
            Assert.AreEqual(1, started.Count(e => e.ActionId == "L3_Eat"), "가는 도중 다른 행동으로 바뀌지 않고 식사를 끝낸다");
        }

        [Test]
        public void Traces_RecordEveryDecision()
        {
            var (world, c, _) = OneFarmer(9);
            RunMinutes(world, 240); // 농장까지 걷고(이동 중에는 재평가 없음), 최소 지속 60분 뒤 재평가
            Assert.Greater(c.Traces.Count, 1);
            var t = c.Traces.Latest;
            Assert.AreEqual(c.Id, t.Character);
            Assert.IsNotNull(t.RunnerUp);
            Assert.IsTrue(t.Chosen.Factors.Any(f => f.Kind == FactorKind.Consideration));
        }

        // ---------- 4.15 단계 2 완료 기준 ----------

        [Test]
        public void Day_OrdinaryResidentFollowsDailyRhythm()
        {
            var (world, c, started) = OneFarmer(6);
            c.Needs[0] = 55f; // 아침 무렵의 배고픔
            var byHour = new string[24];
            var log = new StringBuilder();
            long prevStart = world.Clock.Tick;

            for (int m = 0; m < 24 * 60; m++)
            {
                world.Tick();
                int hour = world.Clock.Hour;
                if (world.Clock.Minute == 30) byHour[hour] = c.Action?.Def.Id;
            }
            foreach (var e in started) log.AppendLine($"{FormatTick(e.Tick)} {e.PreviousActionId} → {e.ActionId} ({e.Reason})");
            TestContext.WriteLine(log.ToString());
            TestContext.WriteLine(string.Join("\n", Enumerable.Range(0, 24).Select(h => $"{h:00}:30 {byHour[h]}")));

            // 근무 시간대 대부분 근무, 식사 시간대에 식사, 밤에는 수면.
            int workHours = new[] { 9, 10, 11, 14, 15, 16 }.Count(h => byHour[h] == "L1_Work");
            Assert.GreaterOrEqual(workHours, 5, "근무 시간대에 일한다\n" + log);
            Assert.GreaterOrEqual(started.Count(e => e.ActionId == "L3_Eat"), 2, "하루 2끼 이상\n" + log);
            Assert.IsTrue(started.Where(e => e.ActionId == "L3_Eat").All(e => InMealWindow(e.Tick)), "식사는 식사 시간대 근처에서\n" + log);
            int sleepHours = new[] { 0, 1, 2, 3, 4 }.Count(h => byHour[h] == "L4_Sleep");
            Assert.AreEqual(5, sleepHours, "밤에는 잔다\n" + log);
            Assert.IsTrue(new[] { 19, 20, 21 }.Any(h => byHour[h] != "L1_Work" && byHour[h] != "L4_Sleep"), "저녁에는 자유 행동\n" + log);

            // 30분 안에 재평가로 행동을 바꾸지 않는다(완료·인터럽트는 예외).
            for (int i = 1; i < started.Count; i++)
                if (started[i].Reason == StartReason.Reevaluated)
                    Assert.GreaterOrEqual(started[i].Tick - started[i - 1].Tick, _data.Balance.Ai.ReevaluateMinutes, log.ToString());
        }

        [Test]
        public void Roster_SleepsAtNightNotInTheDay([Values(1UL, 2UL, 3UL, 4UL, 5UL)] ulong seed)
        {
            // 실제 시작 주민 8명(특성·직무가 제각각)으로 하루를 돌린다.
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            string Who(Func<Character, bool> f) =>
                string.Join(", ", world.Characters.All.Where(f).Select(c => $"{c.Name}({string.Join("/", c.Traits)}) {c.Action?.Def.Id}"));

            RunMinutes(world, 4 * 60); // 10:00
            // 06시 런 시작 때 수면 칸인 사람(올빼미 00~08, 선술집 주인 23~07, 02 2.4)은 그때 잠들어 최소 지속(240분)만큼 잔다. 첫날 오전만 뺀다.
            var schedule = new Talehold.Sim.Characters.Schedule(_data.Schedule);
            Assert.IsEmpty(Who(c => c.Action?.Def.Id == "L4_Sleep" && schedule.SlotAt(c, 6 * 60) != SlotIds.Sleep), "오전에 자는 사람이 없다");
            RunMinutes(world, 5 * 60); // 15:00
            Assert.IsEmpty(Who(c => c.Action?.Def.Id == "L4_Sleep"), "오후에 자는 사람이 없다");
            RunMinutes(world, 12 * 60); // 다음 날 03:00
            int sleeping = world.Characters.All.Count(c => c.Action?.Def.Id == "L4_Sleep");
            Assert.GreaterOrEqual(sleeping, 6, "새벽에는 대부분 잔다: 깨어 있는 사람 " + Who(c => c.Action?.Def.Id != "L4_Sleep"));
        }

        [Test]
        public void Day_SameSeedSameDecisions()
        {
            string Run()
            {
                var world = NewRun.Create(_data, 5UL, "first_winter", RunPhase.Life);
                var sb = new StringBuilder();
                world.Events.Subscribe(batch =>
                {
                    foreach (var e in batch.OfType<ActionStarted>()) sb.Append($"{e.Tick}:{e.Character.Value}:{e.ActionId};");
                });
                RunMinutes(world, 24 * 60);
                return sb.ToString();
            }
            var a = Run();
            Assert.IsNotEmpty(a);
            Assert.AreEqual(a, Run());
        }

        static bool InMealWindow(long tick)
        {
            int minute = (int)(tick % SimClock.MinutesPerDay);
            int h = minute / 60;
            return h >= 5 && h <= 8 || h >= 11 && h <= 14 || h >= 17 && h <= 20;
        }

        static string FormatTick(long tick) => $"{tick % SimClock.MinutesPerDay / 60:00}:{tick % 60:00}";

        static string Dump(Character c)
        {
            var t = c.Traces?.Latest;
            if (t == null) return "기록 없음";
            return $"선택 {t.Chosen} / 2위 {t.RunnerUp} / 요인 {string.Join(", ", t.Chosen.Factors)}";
        }
    }
}
