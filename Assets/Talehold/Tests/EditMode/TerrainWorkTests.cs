using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using UnityEngine;

namespace Talehold.Tests
{
    public sealed class TerrainWorkTests
    {
        const string Campaign = "first_winter";
        const ulong Seed = 41;
        GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors));
            _data = result.Data;
        }

        World New(string terrain) => NewRun.Create(_data, Seed, Campaign, RunPhase.Life, Campaign,
            new RunOptions { TerrainId = terrain });

        World Reload(World w) => SaveBuilder.Load(_data,
            SaveSerializer.FromJson(SaveSerializer.ToJson(SaveBuilder.Build(w, _data))));

        static LogEntry[] Facts(World w, string kind) =>
            w.Log.Permanent.Concat(w.Log.Volatile).Where(e => e.SubType == kind).ToArray();

        static void Until(World w, Func<bool> reached)
        {
            for (int i = 0; i < SimClock.MinutesPerDay && !reached(); i++) w.Tick();
            Assert.IsTrue(reached(), $"시각 {w.Clock.Tick} 작업 {w.TerrainWork.Current}, {w.TerrainWork.Stage}");
        }

        static void Order(World w, TerrainJob job)
        {
            Assert.IsNull(w.TerrainWork.Check(w, job), job.ToString());
            w.Enqueue(new OrderTerrainWorkCommand(job));
            w.Tick();
            Assert.AreEqual(job, w.TerrainWork.Current);
        }

        static void Finish(World w) => Until(w, () => !w.TerrainWork.Worker.HasValue);

        static void AssertCausedBy(World w, LogEntry entry, string kind) =>
            Assert.IsTrue(entry.Causes.Any(c => w.Log.Get(c.Entry)?.SubType == kind), kind);

        [Test]
        public void OutsideWorkOf_TerrainWorker_IsTerrainWorkButNotOutsideDecision()
        {
            // 12.10 상황 문장: 지형 작업의 일꾼은 결정 밖의 일 갈래 TerrainWork. 상호작용 묶임으로 이미 빠지므로 OutsideDecision은 그대로 거짓
            var w = New("coast");
            Assert.IsTrue(w.Characters.Present().All(c => Talehold.Sim.AI.DecisionSystem.OutsideWorkOf(w, c) == Talehold.Sim.AI.OutsideWork.None), "일을 맡기기 전");
            Order(w, TerrainJob.BuildDock);
            var worker = w.Characters.Get(w.TerrainWork.Worker.Value);
            long busy = worker.BusyUntilTick;
            Assert.AreEqual(Talehold.Sim.AI.OutsideWork.TerrainWork, Talehold.Sim.AI.DecisionSystem.OutsideWorkOf(w, worker));
            Assert.IsFalse(Talehold.Sim.AI.DecisionSystem.OutsideDecision(w, worker));
            Assert.IsNull(Talehold.Sim.Social.InteractionSystem.BoundPartner(w, worker, out _), "상호작용이 아닌 묶임은 상대가 없다");
            Assert.AreEqual(busy, worker.BusyUntilTick, "읽기 질의는 상태를 바꾸지 않는다");
        }

        [Test]
        public void CoastMaterialsWalkToLandingAndOnlyWindAtReturnDelaysTheVoyage()
        {
            var calm = New("coast");
            Assert.AreEqual("err.terrain_dock", calm.TerrainWork.Check(calm, TerrainJob.ScoutCoast));
            int stock = calm.Economy.Stockpile.Material;
            Order(calm, TerrainJob.BuildDock);
            Until(calm, () => calm.TerrainWork.Load > 0);
            var work = calm.TerrainWork;
            var builder = calm.Characters.Get(work.Worker.Value);
            Assert.AreEqual(work.Load, builder.Carrying.Total);
            Assert.AreEqual(stock - work.Load, calm.Economy.Stockpile.Material);
            Assert.AreNotEqual(work.Site, builder.Position);
            Assert.IsFalse(work.DockBuilt);
            Assert.AreEqual("err.terrain_busy", work.Check(calm, TerrainJob.BuildDock));
            Assert.AreEqual(StateHasher.HashText(calm), StateHasher.HashText(Reload(calm)));
            Finish(calm);
            Assert.AreEqual(work.CostOf(TerrainJob.BuildDock), work.DeliveredMaterial(TerrainJob.BuildDock));
            AssertCausedBy(calm, Facts(calm, "CoastDockBuilt").Single(), "TerrainMaterialDelivered");

            var windy = Reload(calm);
            Order(calm, TerrainJob.ScoutCoast);
            Until(calm, () => calm.TerrainWork.Stage == TerrainWorkStage.Away);
            var sailor = calm.Characters.Get(work.Worker.Value);
            var port = work.Site;
            Assert.AreEqual(CharacterStatus.Away, sailor.Status);
            Assert.IsFalse(work.AnchorageFound);
            Assert.AreEqual(StateHasher.HashText(calm), StateHasher.HashText(Reload(calm)));
            Finish(calm);
            Assert.IsTrue(work.AnchorageFound);
            Assert.AreEqual(CharacterStatus.Active, sailor.Status);
            Assert.AreEqual(port, sailor.Position);
            Assert.IsEmpty(Facts(calm, "COAST_RETURN_LATE"));
            Assert.AreEqual(work.MinutesOf(TerrainJob.ScoutCoast),
                Facts(calm, "CoastReturned").Single().Tick - Facts(calm, "CoastDeparted").Single().Tick);

            long gust = windy.TerrainWork.NextWindChange(windy).Value;
            Until(windy, () => windy.Clock.Tick >= gust - windy.TerrainWork.MinutesOf(TerrainJob.ScoutCoast) + 10);
            if (windy.TerrainWork.Check(windy, TerrainJob.ScoutCoast) == "err.timber_worker")
            {
                var volunteer = windy.Characters.Present().First(c => c.JobId != "gatherer" && c.Carrying == null &&
                    c.BusyUntilTick <= windy.Clock.Tick);
                windy.Enqueue(new AssignJobCommand(volunteer.Id, "gatherer"));
                windy.Enqueue(new OrderTerrainWorkCommand(TerrainJob.ScoutCoast));
                windy.Tick();
                Assert.AreEqual(TerrainJob.ScoutCoast, windy.TerrainWork.Current);
            }
            else Order(windy, TerrainJob.ScoutCoast);
            Until(windy, () => Facts(windy, "COAST_RETURN_LATE").Length > 0);
            var delay = Facts(windy, "COAST_RETURN_LATE").Single();
            AssertCausedBy(windy, delay, "CoastStrongWind");
            AssertCausedBy(windy, delay, "CoastDeparted");
            Assert.AreEqual(TerrainWorkStage.Away, windy.TerrainWork.Stage);
            Assert.IsFalse(windy.TerrainWork.AnchorageFound);
            Finish(windy);
            Assert.AreEqual(1, Facts(windy, "COAST_RETURN_LATE").Length);
            Assert.IsTrue(windy.TerrainWork.AnchorageFound);
        }

        [Test]
        public void ReinforcementChangesARecordedCaveCollapseIntoPhysicalOreDelivery()
        {
            var unsafeRun = New("cave");
            Assert.AreEqual("err.terrain_survey", unsafeRun.TerrainWork.Check(unsafeRun, TerrainJob.MineCave));
            Order(unsafeRun, TerrainJob.SurveyCave);
            Finish(unsafeRun);
            var safe = Reload(unsafeRun);

            Order(unsafeRun, TerrainJob.MineCave);
            Finish(unsafeRun);
            Assert.IsTrue(unsafeRun.TerrainWork.CaveClosed);
            AssertCausedBy(unsafeRun, Facts(unsafeRun, "CAVE_GALLERY_CLOSED").Single(), "CaveCracksObserved");
            AssertCausedBy(unsafeRun, Facts(unsafeRun, "CAVE_GALLERY_CLOSED").Single(), "CaveMiningShookGallery");
            Assert.AreEqual("err.terrain_closed", unsafeRun.TerrainWork.Check(unsafeRun, TerrainJob.MineCave));
            Assert.IsEmpty(Facts(unsafeRun, "CaveOreDelivered"));
            var deposit = unsafeRun.Map.Def.Terrain.Sites.Single(s => s.Id == "gallery").Resources.First();
            Assert.AreEqual("err.terrain_gallery", unsafeRun.Outdoor.Check(unsafeRun, Tile.From(deposit)));
            Order(unsafeRun, TerrainJob.ReinforceCave);
            Finish(unsafeRun);
            Assert.IsFalse(unsafeRun.TerrainWork.CaveClosed);
            AssertCausedBy(unsafeRun, Facts(unsafeRun, "CaveReopened").Single(), "CAVE_GALLERY_CLOSED");
            Assert.IsNull(unsafeRun.TerrainWork.Check(unsafeRun, TerrainJob.MineCave));

            Order(safe, TerrainJob.ReinforceCave);
            Finish(safe);
            Assert.IsTrue(safe.TerrainWork.Reinforced);
            int stock = safe.Economy.Stockpile.Material;
            int ore = safe.TerrainWork.CaveMaterialRemaining;
            Order(safe, TerrainJob.MineCave);
            Until(safe, () => safe.TerrainWork.Stage == TerrainWorkStage.Returning);
            int load = safe.TerrainWork.Load;
            Assert.AreEqual(Math.Min(ore, safe.Haul.Capacity(safe, ItemIds.Material)), load);
            Assert.AreEqual(stock, safe.Economy.Stockpile.Material);
            Finish(safe);
            Assert.AreEqual(stock + load, safe.Economy.Stockpile.Material);
            Assert.AreEqual(ore - load, safe.TerrainWork.CaveMaterialRemaining);
            AssertCausedBy(safe, Facts(safe, "CaveOreMined").Single(), "CaveReinforced");
            Assert.IsEmpty(Facts(safe, "CAVE_GALLERY_CLOSED"));
        }

        [TestCase(66)]
        [TestCase(60)]
        public void FloodDivertsTheLoadedCarrierAndDryConditionsKeepTheDirectRoute(int minutesBeforeRise)
        {
            var diverted = New("ford");
            var dry = New("ford");
            var terrain = diverted.Map.Def.Terrain;
            var closure = terrain.Cells(terrain.ClosureFeature).ToArray();
            var highCrossing = terrain.Cells(terrain.AlternateFeature).ToArray();
            Assert.IsNotEmpty(closure);
            Assert.IsTrue(closure.All(diverted.Map.Grid.IsWalkable));
            long rise = diverted.TerrainWork.NextWaterChange(diverted).Value;
            Until(diverted, () => diverted.Clock.Tick >= rise - minutesBeforeRise);
            int before = diverted.Economy.Stockpile.Food;
            Order(diverted, TerrainJob.HaulFord);
            Until(diverted, () => diverted.TerrainWork.Stage == TerrainWorkStage.Returning);
            var carrier = diverted.Characters.Get(diverted.TerrainWork.Worker.Value);
            int delivered = diverted.TerrainWork.Load;
            Assert.Greater(delivered, 0);
            Assert.AreEqual(before, diverted.Economy.Stockpile.Food);
            Until(diverted, () => diverted.TerrainWork.WaterHigh);
            var diversion = Facts(diverted, "FORD_CARGO_STRANDED").Single();
            Assert.AreEqual(rise, diversion.Tick);
            AssertCausedBy(diverted, diversion, "FordWaterRose");
            AssertCausedBy(diverted, diversion, "FordCargoPickedUp");
            Assert.AreEqual(before, diverted.Economy.Stockpile.Food);
            Assert.AreEqual(delivered, carrier.Carrying.Total);
            Assert.IsTrue(closure.All(t => !diverted.Map.Grid.IsWalkable(t)));
            Assert.IsTrue(diverted.Map.Grid.IsWalkable(carrier.Position));
            Assert.IsTrue(carrier.Move.Path.Any(highCrossing.Contains));
            Assert.AreEqual(StateHasher.HashText(diverted), StateHasher.HashText(Reload(diverted)));
            Finish(diverted);
            Assert.AreEqual(before + delivered, diverted.Economy.Stockpile.Food);
            Assert.AreEqual(1, Facts(diverted, "FORD_CARGO_STRANDED").Length);

            int dryStock = dry.Economy.Stockpile.Food;
            long depart = dry.Clock.Tick;
            Order(dry, TerrainJob.HaulFord);
            Until(dry, () => dry.TerrainWork.Stage == TerrainWorkStage.Returning);
            var directCarrier = dry.Characters.Get(dry.TerrainWork.Worker.Value);
            Assert.IsTrue(directCarrier.Move.Path.Any(closure.Contains));
            Finish(dry);
            Assert.AreEqual(dryStock + delivered, dry.Economy.Stockpile.Food);
            Assert.IsEmpty(Facts(dry, "FORD_CARGO_STRANDED"));
            Assert.Greater(diverted.Clock.Tick - (rise - minutesBeforeRise), dry.Clock.Tick - depart);
        }

        [Test]
        public void AnotherWorkerCanRecoverSuppliesSetDownByAnInterruptedWorker()
        {
            var w = New("coast");
            int stock = w.Economy.Stockpile.Material;
            Order(w, TerrainJob.BuildDock);
            Until(w, () => w.TerrainWork.Load > 0);
            var former = w.Characters.Get(w.TerrainWork.Worker.Value);
            former.Status = CharacterStatus.Deserted;
            Finish(w);
            Assert.IsNull(former.Carrying);
            Assert.AreEqual(stock - w.TerrainWork.CostOf(TerrainJob.BuildDock), w.Economy.Stockpile.Material);
            Order(w, TerrainJob.BuildDock);
            Assert.AreNotEqual(former.Id, w.TerrainWork.Worker);
            Finish(w);
            var pickedUp = Facts(w, "TerrainCargoRecovered").Single();
            AssertCausedBy(w, pickedUp, "TerrainCargoSetDown");
            Assert.IsTrue(w.TerrainWork.DockBuilt);
            Assert.AreEqual(stock - w.TerrainWork.CostOf(TerrainJob.BuildDock), w.Economy.Stockpile.Material);
        }

        [Test]
        public void TerrainWorkHashIsScopedToRegionalSaves()
        {
            var regional = SaveBuilder.Build(New("ford"), _data);
            Assert.IsNotEmpty(regional.TerrainWorkHash);
            regional.TerrainWorkHash = "changed";
            Assert.AreEqual("err.save_data", Assert.Throws<SaveLoadException>(() => SaveBuilder.Load(_data, regional)).ErrorKey);
            var legacy = SaveBuilder.Build(NewRun.Create(_data, Seed, Campaign, RunPhase.Life, Campaign), _data);
            Assert.IsNull(legacy.TerrainWorkHash);
            Assert.AreEqual(_data.ContentHashHex, legacy.DataHash);
            Assert.IsNull(SaveBuilder.Load(_data, legacy).TerrainWork);
        }
    }
}
