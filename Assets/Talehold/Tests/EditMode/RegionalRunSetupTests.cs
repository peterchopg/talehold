using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.Front;
using UnityEngine;

namespace Talehold.Tests
{
    public sealed class RegionalRunSetupTests
    {
        GameData _data;

        [OneTimeSetUp]
        public void Load()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(data.IsValid, string.Join("\n", data.Errors));
            _data = data.Data;
        }

        [TestCase("coast")]
        [TestCase("cave")]
        [TestCase("ford")]
        public void DraftPathsMatchPlayableEstate(string region)
        {
            var draft = new RunSetupModel(_data, "first_winter", 41, false) { TerrainChoice = region };
            var initial = draft.Build(RunPhase.Prologue);
            var preview = draft.PreviewTerrain(initial);
            Assert.AreEqual(region, initial.Map.Def.Terrain.Id);
            Assert.AreEqual(2, preview.Routes.Count);
            Assert.IsTrue(preview.Routes.All(r => r.Passable && r.RoundTripTiles > 0));
            Assert.IsTrue(draft.Reroll(0));
            var actual = draft.Build(RunPhase.Life);
            var routes = draft.PreviewTerrain(actual);
            for (int i = 0; i < routes.Routes.Count; i++)
                CollectionAssert.AreEqual(preview.Routes[i].Outbound, routes.Routes[i].Outbound);
            if (region == "ford")
            {
                var shallow = actual.Map.Def.Terrain.Cells(actual.Map.Def.Terrain.ClosureFeature).ToArray();
                Assert.IsTrue(routes.Routes[0].Outbound.Intersect(shallow).Any());
                Assert.IsFalse(routes.Routes[1].Outbound.Intersect(shallow).Any());
                Assert.Greater(routes.Routes[1].RoundTripTiles.Value, routes.Routes[0].RoundTripTiles.Value);
            }
        }

        [Test]
        public void SeedSelectionCanDrawAllFourAndKeepsFixedReplay()
        {
            var draft = new RunSetupModel(_data, "first_winter", 1, false) { TerrainChoice = "auto" };
            var choices = Enumerable.Range(1, 128).Select(seed => { draft.SetSeed((ulong)seed); return draft.SelectedTerrain; }).Distinct();
            CollectionAssert.AreEquivalent(new[] { "old_growth", "coast", "cave", "ford" }, choices);
            draft.Prefill(new FrontRequest.Setup { Seed = 41, GenerateOldGrowth = false });
            Assert.IsNull(draft.SelectedTerrain);
        }
    }
}
