using System.IO;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using UnityEngine;

namespace Talehold.Tests
{
    public class CoreTests
    {
        [Test]
        public void SimClock_StartsAtSixAndRollsOverDays()
        {
            var clock = new SimClock(6 * SimClock.MinutesPerHour);
            Assert.AreEqual(1, clock.Day);
            Assert.AreEqual(6, clock.Hour);
            Assert.AreEqual("1일 06:00", clock.ToString());

            for (int i = 0; i < SimClock.MinutesPerDay; i++) clock.Advance();

            Assert.AreEqual(2, clock.Day);
            Assert.AreEqual(6, clock.Hour);
            Assert.AreEqual(0, clock.Minute);
        }

        [Test]
        public void World_Tick_AdvancesOneMinute()
        {
            var world = new World(1UL, 0);
            world.Tick();
            Assert.AreEqual(1, world.Clock.Tick);
            Assert.AreEqual(1, world.Clock.Minute);
        }

        [Test]
        public void BalanceJson_LoadsFromStreamingAssets()
        {
            var path = Path.Combine(Application.streamingAssetsPath, "Data", "balance.json");
            var balance = JsonData.LoadFile<BalanceDef>(path);
            Assert.AreEqual(270f, balance.SecondsPerGameDay);
            CollectionAssert.AreEqual(new[] { 1, 2, 4 }, balance.SpeedMultipliers);
            Assert.AreEqual(6, balance.StartHour);
        }

        [Test]
        public void JsonData_RejectsUnknownKeys()
        {
            Assert.Throws<InvalidDataException>(
                () => JsonData.Parse<BalanceDef>("{ \"secondsPerGameDya\": 30 }"));
        }
    }
}
