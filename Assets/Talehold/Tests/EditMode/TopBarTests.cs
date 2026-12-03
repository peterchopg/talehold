using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Hud;
using UnityEngine;

namespace Talehold.Tests
{
    public class TopBarTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [TestCase(1, "season.autumn")]
        [TestCase(60, "season.autumn")]
        [TestCase(61, "season.late_autumn")]
        [TestCase(75, "season.late_autumn")]
        [TestCase(76, "season.early_winter")]
        [TestCase(95, "season.early_winter")]
        public void SeasonKeyFollowsProductionSeasons(int day, string key)
        {
            Assert.AreEqual(key, TopBar.SeasonKey(_data, day));
            Assert.IsTrue(_data.Strings.Has(key));
        }

        [Test]
        public void CellsReadWorldState()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < SimClock.MinutesPerDay + 125; i++) world.Tick();

            world.Economy.Market.Deposit(world, world.Characters.All[0].Id, ItemIds.Material, 13);
            var bar = TopBar.Build(world, _data, false, 0);
            var clock = world.Clock;
            Assert.AreEqual($"{clock.Day}일 {clock.Hour:00}:{clock.Minute:00} · 가을", bar.Date.Text);

            var eco = world.Economy;
            Assert.AreEqual($"은화 {eco.Treasury.Balance}", bar.Silver.Text);
            int food = eco.Stockpile.Food, foodMarket = eco.Market.Stock(ItemIds.Food);
            Assert.AreEqual($"식량 {food + foodMarket}", bar.Food.Text, "창고 + 시장");
            Assert.AreEqual($"창고 {food} · 시장 {foodMarket}", bar.Food.Tooltip);
            int mat = eco.Stockpile.Material, matMarket = eco.Market.Stock(ItemIds.Material);
            Assert.AreEqual($"자재 {mat}", bar.Material.Text);
            Assert.AreEqual($"창고 {mat} · 시장 {matMarket}", bar.Material.Tooltip);

            foreach (var cell in new[] { bar.Date, bar.Silver, bar.Food, bar.Material })
                StringAssert.DoesNotContain("‹", cell.Text + cell.Tooltip);
        }

        [Test]
        public void SpeedButtonsMarkCurrent()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            int n = _data.Balance.SpeedMultipliers.Length;

            var paused = TopBar.Build(world, _data, true, 1);
            Assert.AreEqual(n + 1, paused.Speeds.Count);
            Assert.AreEqual(TopBar.PauseIndex, paused.Speeds[0].Index);
            CollectionAssert.AreEqual(new[] { true }.Concat(Enumerable.Repeat(false, n)).ToArray(), paused.Speeds.Select(b => b.Current).ToArray(), "일시정지면 일시정지만 강조");

            var running = TopBar.Build(world, _data, false, 1);
            Assert.AreEqual(1, running.Speeds.Count(b => b.Current));
            var current = running.Speeds.Single(b => b.Current);
            Assert.AreEqual(1, current.Index);
            Assert.AreEqual(_data.Balance.SpeedMultipliers[1] + "×", current.Text);
        }

        [Test]
        public void HudKeysExist()
        {
            foreach (var key in new[] { "hud.date", "hud.silver", "hud.food", "hud.material", "hud.stock.tooltip", "hud.silver.tooltip", "hud.pause", "hud.speed",
                "hud.paused", "hud.moving", "hud.debug.selected", "hud.debug.why", "hud.rejected", "hud.help", "feed.title" })
                Assert.IsTrue(_data.Strings.Has(key), key);
        }
    }
}
