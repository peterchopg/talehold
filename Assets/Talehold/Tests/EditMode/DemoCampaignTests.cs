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
            var sb = new StringBuilder("seed defended deaths imp3 storylets decisions moments traits\n");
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
                  .Append(f.Count(e => e.SubType == "TraitChanged")).Append('\n');
            }
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "DemoSeedSurvey.txt"), sb.ToString());
            TestContext.WriteLine(sb.ToString());
        }
    }
}
