using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>치료 (04 4.6 단계 9b, 03 3.9, 2026-11-24).</summary>
    public class TreatmentTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static (World world, List<LogEntry> facts) Life(ulong seed = 7UL)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var facts = new List<LogEntry>();
            world.Log.Recorded += e => facts.Add(e);
            return (world, facts);
        }

        /// <summary>아무도 치료하지 못하게: 치료 기술을 0으로, 치료 기술 직무는 직무 없음으로.</summary>
        static void NoHealers(World world)
        {
            foreach (var c in world.Characters.All)
            {
                var s = c.Skill(_data.Balance.Treatment.Skill);
                if (s != null) s.Level = 0;
                if (_data.Job(c.JobId ?? JobKinds.None)?.Skill == _data.Balance.Treatment.Skill) c.JobId = null;
            }
        }

        static Character MakeHealer(World world, Character except, int level)
        {
            var h = world.Characters.All.First(c => c != except);
            var s = h.Skill(_data.Balance.Treatment.Skill);
            if (s == null) h.Skills.Add(new SkillState(_data.Balance.Treatment.Skill, level)); else s.Level = level;
            return h;
        }

        static void Run(World world, float hours)
        {
            for (int i = 0; i < hours * SimClock.MinutesPerHour; i++) world.Tick();
        }

        [Test]
        public void InjuryInputAndComplicationChanceFollowSpec()
        {
            Assert.AreEqual(0.4f, Treatment.InjuryInput(InjuryLevel.Light));
            Assert.AreEqual(0.8f, Treatment.InjuryInput(InjuryLevel.Severe));
            Assert.AreEqual(1f, Treatment.InjuryInput(InjuryLevel.Dying));
            var b = _data.Balance.Treatment;
            Assert.AreEqual(0.30f, Treatment.ComplicationChance(b, 0), 1e-4, "서툰 사람 30%");
            Assert.AreEqual(0.175f, Treatment.ComplicationChance(b, 5), 1e-4, "치유 5면 17.5%");
            Assert.AreEqual(0.05f, Treatment.ComplicationChance(b, 10), 1e-4, "최소 5%");
        }

        [Test]
        public void DyingResidentLiesStillAndHealerComesToTreat()
        {
            var (world, facts) = Life();
            var patient = world.Characters.All.Last();
            NoHealers(world);
            var healer = MakeHealer(world, patient, 5);
            Aftermath.Injure(world, _data, patient, InjuryLevel.Dying);
            float treatedAt = -1f;
            world.Log.Recorded += e => { if (e.SubType == "Treated") treatedAt = Talehold.Sim.Social.InteractionSystem.Distance(healer, patient); };
            var at = patient.Position;
            Run(world, 1);
            Assert.AreEqual(at, patient.Position, "빈사는 그 자리에 쓰러져 있다");
            Assert.AreEqual(Activity.Resting, patient.Activity);
            Run(world, 11);
            var treated = facts.FirstOrDefault(e => e.SubType == "Treated" && e.Actors.Contains(patient.Id));
            Assert.IsNotNull(treated, "치유사가 찾아와 치료한다");
            Assert.AreEqual(healer.Id, treated.Actors[0]);
            Assert.That(treatedAt, Is.InRange(0f, _data.Balance.Treatment.ApproachDistance), "바로 곁에서 치료한다");
            Assert.IsTrue(treated.Causes.Any(x => x.Entry == patient.InjuryFact), "원인 = 부상 사실");
            Assert.AreEqual(CharacterStatus.Active, patient.Status, "치료를 시작하면 시한이 멈춘다");
            Assert.AreEqual(InjuryLevel.Severe, patient.Injury);
            Assert.IsTrue(patient.InjuryTreated);
        }

        [Test]
        public void UntreatedSevereWoundGetsDailyDeathCheck()
        {
            var t = _data.Balance.Treatment;
            float saved = t.SevereUntreatedDailyDeath;
            try
            {
                t.SevereUntreatedDailyDeath = 1f;
                var (world, facts) = Life();
                NoHealers(world);
                var c = world.Characters.All.First();
                var injury = Aftermath.Injure(world, _data, c, InjuryLevel.Severe);
                Run(world, 23);
                Assert.AreEqual(CharacterStatus.Active, c.Status, "판정은 하루 뒤");
                Run(world, 2);
                Assert.AreEqual(CharacterStatus.Dead, c.Status);
                var death = facts.Single(e => e.SubType == "DiedOfWounds");
                Assert.IsTrue(death.Causes.Any(x => x.Entry == injury.Id), "원인 = 부상 사실");

                t.SevereUntreatedDailyDeath = 0f;
                (world, facts) = Life();
                NoHealers(world);
                c = world.Characters.All.First();
                Aftermath.Injure(world, _data, c, InjuryLevel.Severe);
                Run(world, 24 * t.SevereUntreatedDays + 2);
                Assert.AreEqual(t.SevereUntreatedDays - 1, facts.Count(e => e.SubType == "WoundFestering" && e.Actors.Contains(c.Id)), "살아남은 날마다 징후");
                Assert.AreEqual(InjuryLevel.Light, c.Injury, "끝까지 버티면 경상으로");
                Assert.IsTrue(facts.Any(e => e.SubType == "WoundEased"));
            }
            finally { t.SevereUntreatedDailyDeath = saved; }
        }

        [Test]
        public void TreatedSevereFacesOneComplicationCheck()
        {
            var t = _data.Balance.Treatment;
            float saved = t.SevereTreatedDeathMin, savedBase = t.SevereTreatedDeathBase;
            try
            {
                t.SevereTreatedDeathMin = 1f; t.SevereTreatedDeathBase = 1f;
                var (world, facts) = Life();
                var c = world.Characters.All.First();
                var healer = MakeHealer(world, c, 3);
                Aftermath.Injure(world, _data, c, InjuryLevel.Severe);
                var treated = Treatment.Apply(world, _data, healer, c);
                Assert.IsTrue(c.InjuryTreated);
                Run(world, t.ComplicationHours + 1);
                Assert.AreEqual(CharacterStatus.Dead, c.Status, "고비 판정");
                var death = facts.Single(e => e.SubType == "DiedOfWounds");
                Assert.IsTrue(death.Causes.Any(x => x.Entry == treated.Id), "원인에 치료 사실");

                t.SevereTreatedDeathMin = 0f; t.SevereTreatedDeathBase = 0f;
                (world, facts) = Life();
                c = world.Characters.All.First();
                healer = MakeHealer(world, c, 3);
                Aftermath.Injure(world, _data, c, InjuryLevel.Severe);
                Treatment.Apply(world, _data, healer, c);
                Run(world, 24 * _data.Balance.Battle.Aftermath.SevereDays + 2);
                Assert.AreEqual(CharacterStatus.Active, c.Status);
                Assert.AreEqual(InjuryLevel.None, c.Injury, "고비를 넘기면 회복");
            }
            finally { t.SevereTreatedDeathMin = saved; t.SevereTreatedDeathBase = savedBase; }
        }

        [Test]
        public void TreatingLightWoundShortensRecovery()
        {
            var (world, _) = Life();
            var c = world.Characters.All.First();
            var healer = MakeHealer(world, c, 3);
            Aftermath.Injure(world, _data, c, InjuryLevel.Light);
            long untreated = c.InjuryUntil;
            Treatment.Apply(world, _data, healer, c);
            Assert.Less(c.InjuryUntil, untreated, "치료하면 그때부터 1일");
            Assert.IsFalse(TargetSelection.NeedsHelp(c), "치료받은 부상은 도움이 필요 없다");
        }

        [Test]
        public void TreatmentTimeDependsOnSkill()
        {
            var (world, _) = Life();
            var c = world.Characters.All.First();
            var h = MakeHealer(world, c, 0);
            Aftermath.Injure(world, _data, c, InjuryLevel.Severe);
            int clumsy = Treatment.Minutes(_data, h, c);
            h.Skill(_data.Balance.Treatment.Skill).Level = 5;
            int skilled = Treatment.Minutes(_data, h, c);
            Assert.AreEqual(360, clumsy, "중상 4시간 × 1.5");
            Assert.AreEqual(264, skilled, "× (1.5 − 0.4) = 1.1");
        }
    }
}
