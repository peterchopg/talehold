using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>헤드리스 v2: 캠페인·전투 지표 (08 8.9 v2).</summary>
    public class HeadlessCampaignTests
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
        public void BasicBotRunsCampaignWavesByClockDays()
        {
            // 시드 4: 2웨이브까지 함락하지 않는 시드 (2026-11-30 이야기 확장 2차 뒤 시드 5가 2웨이브에서 함락 — 30시드 함락률은 7/30 → 6/30으로 그대로,
            // 시드의 런만 달라졌다. 30시드 × 17일 측정에서 시드 4는 함락·사망 0. 이전: 2026-11-26 시드 1 → 5)
            var m = HeadlessRun.Run(_data, 4UL, 17, Bots.Create("basic", _data), HeadlessRun.DefaultMap, "first_winter");
            Assert.AreEqual("first_winter", m.Campaign);
            Assert.AreEqual(2, m.WavesFought, "7일·16일 웨이브 (러너가 경보 확정·보고서 확인)");
            Assert.AreEqual(-1, m.FallWave);
            Assert.AreEqual(2, m.Battles);
            Assert.Greater(m.BattleSecondsAverage, 0);
            Assert.AreEqual(18, m.EndDay, "시계 기준 17일 (전투 스텝은 날짜를 늘리지 않는다)");
            Assert.AreEqual("Life", m.FinalPhase);
            Assert.AreEqual(0, m.ConservationViolationDays, "은화 보존 위반 0 (13.13)");

            string csv = HeadlessRun.Csv(new[] { m });
            StringAssert.Contains("fall_wave", csv);
            StringAssert.Contains("rescues", csv);
            string summary = HeadlessRun.Summary(new[] { m });
            StringAssert.Contains("함락 0/1", summary);
            StringAssert.Contains("치른 웨이브", summary);
        }

        [Test]
        public void IdleBotDoesNotStallAndRunStopsAtFall()
        {
            var m = HeadlessRun.Run(_data, 3UL, 40, Bots.Create("idle", _data), HeadlessRun.DefaultMap, "first_winter");
            Assert.GreaterOrEqual(m.WavesFought, 1, "idle도 기본 배치로 싸운다");
            if (m.FallWave > 0)
            {
                Assert.AreEqual("Chronicle", m.FinalPhase, "함락 → 즉시 연대기, 런 끝");
                Assert.AreEqual(m.WavesFought, m.FallWave);
            }
            else Assert.AreEqual(41, m.EndDay);
        }

        [Test]
        public void NoCampaignKeepsOldBehaviour()
        {
            var m = HeadlessRun.Run(_data, 2UL, 2, Bots.Create("basic", _data));
            Assert.AreEqual("-", m.Campaign);
            Assert.AreEqual(0, m.WavesFought);
            Assert.AreEqual(3, m.EndDay);
            StringAssert.DoesNotContain("함락 웨이브 분포", HeadlessRun.Summary(new[] { m }));
        }
    }
}
