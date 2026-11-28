using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.View.Fortress;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>시설 보드 모델과 맵 다시 그리기 (16.11 구현 규칙 단계 9a).</summary>
    public class FacilityBoardTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);

        [Test]
        public void RowsShowLevelsOrdersAndReasons()
        {
            var w = NewWorld();
            var rows = FacilityBoardModel.Rows(w);
            Assert.AreEqual(w.Map.Facilities.All.Count, rows.Count);
            int firstEmpty = rows.FindIndex(r => r.Level == 0);
            Assert.IsTrue(rows.Skip(firstEmpty).All(r => r.Level == 0), "지어진 시설이 먼저, 빈 부지는 뒤");

            var workshop = rows.First(r => r.Def.Id == "workshop");
            Assert.AreEqual(true, workshop.Build, "빈 부지는 짓기");
            Assert.AreEqual(ConstructionSite.PlacementError, workshop.Blocked);
            Assert.IsTrue(workshop.SiteObstructed);
            Assert.AreEqual("err.requires", rows.First(r => r.Def.Id == "armory").Blocked, "무기고는 대장간 Lv2가 먼저");
            Assert.IsNotNull(rows.First(r => r.Def.Id == "market").Build, "시장은 거래로 자라고 성주도 앞당긴다 (13.6 단계 16b)");
            var smithy = rows.First(r => r.Def.Id == "smithy");
            Assert.IsFalse(smithy.SiteObstructed);
            Assert.AreEqual(false, smithy.Build, "지어진 시설은 강화");
            Assert.AreEqual(smithy.Def.Level(2).Cost.Silver, smithy.NextCost.Silver);

            w.Enqueue(new OrderUpgradeCommand("smithy"));
            w.Tick();
            smithy = FacilityBoardModel.Rows(w).First(r => r.Def.Id == "smithy");
            Assert.AreEqual(2, smithy.Building, "공사 중 목표 단계");
            Assert.That(smithy.Progress, Is.InRange(0, 100));
            Assert.AreEqual("err.under_construction", smithy.Blocked);
        }

        [Test]
        public void PlacementShowsWhiteOrRedTilesAndCanBeCleared()
        {
            var w = NewWorld();
            var b = _data.Balance;
            var host = new GameObject("Placement preview test");
            try
            {
                var map = host.AddComponent<MapView2D>();
                map.Build(w.Map.Def, b.World3d, b.PlaceholderArt, _data.Furniture);
                foreach (var row in FacilityBoardModel.Rows(w).Where(r => r.Def.Id == "smithy" || r.Def.Id == "workshop"))
                {
                    var tiles = ConstructionSite.PlacementTiles(row.Def, row.Level, row.Level + 1).ToArray();
                    map.ShowPlacement(tiles, row.SiteObstructed);
                    var markers = host.transform.Find("Facility placement").GetComponentsInChildren<SpriteRenderer>();
                    Assert.AreEqual(tiles.Length, markers.Length);
                    Assert.IsTrue(markers.All(s => s.color == (row.SiteObstructed ? new Color(1f, 0.18f, 0.15f) : Color.white)));
                }
                map.ShowPlacement(null, false);
                Assert.IsNull(host.transform.Find("Facility placement"));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void FacilityChangeRaisesEventForView()
        {
            var w = NewWorld();
            var seen = new List<SimEvent>();
            w.Events.Subscribe(batch => seen.AddRange(batch));
            w.Map.Facilities.Find("barracks").Level = 1;
            FacilityChange.Apply(w);
            w.Events.Flush();
            Assert.IsTrue(seen.OfType<FacilitiesChanged>().Any(), "맵을 다시 합치면 View에 알린다");
        }

        [Test]
        public void PixelMapRebuildDrawsNewBuilding()
        {
            var w = NewWorld();
            var b = _data.Balance;
            var go = new GameObject("Map 2D Test");
            try
            {
                var view = go.AddComponent<MapView2D>();
                view.Build(w.Map.Def, b.World3d, b.PlaceholderArt, _data.Furniture);
                int before = view.SpriteCount;

                w.Map.Facilities.Find("barracks").Level = 1;
                FacilityChange.Apply(w);
                view.Rebuild(w.Map.Def, b.World3d, b.PlaceholderArt, _data.Furniture);
                Assert.Greater(view.SpriteCount, before, "병영 벽·침상이 더 그려진다");

                int after = view.SpriteCount;
                view.Rebuild(w.Map.Def, b.World3d, b.PlaceholderArt, _data.Furniture);
                Assert.AreEqual(after, view.SpriteCount, "다시 그려도 쌓이지 않는다");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
