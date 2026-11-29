using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>04 4.16 단계 13: 헤드리스 동기 지표가 사실과 일치하고 보고서에 나온다.</summary>
    public class MotiveMetricsTests
    {
        [Test]
        public void OnFact_SeesEveryRecordedFact()
        {
            // 사건 실측 (18.5): 러너가 사실마다 콜백을 받는다. 지표의 사실 수와 같다.
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            int seen = 0;
            var m = HeadlessRun.Run(data, 5UL, 1, Bots.Create("basic", data), HeadlessRun.DefaultMap, "first_winter", e => seen++);
            Assert.Greater(seen, 0);
            Assert.AreEqual(m.FactsByType.Values.Sum(), seen);
        }

        [Test]
        public void MotiveMetrics_CountFactsAndAppearInReports()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var m = HeadlessRun.Run(data, 3UL, 17, Bots.Create("basic", data), HeadlessRun.DefaultMap, "first_winter");
            Assert.GreaterOrEqual(m.MotivesFormed, m.MotivesResolved, "풀린 동기는 생긴 동기보다 많을 수 없다");
            Assert.AreEqual(m.MotivesFormed, m.MotivesByType.Values.Sum(), "종류별 합 = 전체");
            Assert.AreEqual(m.Residents == 0 ? 0 : (double)m.MotivesFormed / m.Residents, m.MotivesPerResident, 1e-9);
            string csv = HeadlessRun.Csv(new[] { m });
            StringAssert.Contains("motives_formed", csv);
            StringAssert.Contains("motive_resolved_share", csv);
            string summary = HeadlessRun.Summary(new[] { m });
            StringAssert.Contains("동기 생김/주민", summary);
            StringAssert.Contains("풀린 동기 비율", summary);
            // 스트레스 예산 실측 (18.4 단계 2)
            Assert.Greater(m.ResidentMinutes, 0);
            Assert.IsTrue(m.MoodFactorMinutes.Count > 0, "기분 요인 켜진 시간을 센다");
            Assert.LessOrEqual(m.MoodFactorShare(m.MoodFactorMinutes.Keys.First()), 1.0);
            StringAssert.Contains("하루 스트레스: 기분 몫", summary);
        }
    }
}
