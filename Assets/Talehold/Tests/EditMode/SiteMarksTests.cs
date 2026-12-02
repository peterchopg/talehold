using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>공사 표시와 새 소품 그림 (16.11 구현 규칙 단계 9c).</summary>
    public class SiteMarksTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
        static World3dPixel2dConstruction Look => _data.Balance.World3d.Pixel2d.Construction;

        [Test]
        public void EmptyPlotsGetSignsAndSitesGetScaffoldAndPiles()
        {
            var w = NewWorld();
            var marks = SiteMarks.From(w, Look);
            var plot = w.Map.Facilities.Find("shrine").Def.Plot;
            var center = new Tile(plot[0] + plot[2] / 2, plot[1] + plot[3] / 2);
            Assert.IsTrue(marks.Props.Contains((center, Look.Sign)), "빈 부지 가운데에 표지판");
            Assert.IsEmpty(marks.Scaffold);

            w.Enqueue(new OrderBuildCommand("shrine"));
            w.Tick();
            marks = SiteMarks.From(w, Look);
            Assert.IsFalse(marks.Props.Contains((center, Look.Sign)), "공사가 시작되면 표지판 대신 현장");
            CollectionAssert.AreEqual(w.Map.ConstructionTiles, marks.Scaffold, "비계 = 공사 칸");
            Assert.IsTrue(marks.Props.Any(p => p.prop == Look.Pile), "현장에 자재 더미");
            var site = w.Map.Facilities.Pending("shrine");
            Assert.IsTrue(marks.Props.Where(p => p.prop == Look.Pile || p.prop == Look.Barrow).All(p => ConstructionSite.AtSite(site, p.tile)));
        }

        [Test]
        public void OutdoorFacilityHidesOverlappingTemplateSignDuringAndAfterConstruction()
        {
            var w = NewWorld();
            var facilities = w.Map.Facilities;
            var farm = facilities.Find("farm");
            var plot = facilities.Find("shrine").Def.Plot;
            var center = new Tile(plot[0] + plot[2] / 2, plot[1] + plot[3] / 2);
            Assert.IsTrue(SiteMarks.From(w, Look).Props.Contains((center, Look.Sign)));

            // 지붕 없는 시설을 다른 시설의 견본 표지가 있던 위치로 옮긴다.
            var shape = ConstructionSite.ShapeRect(farm.Def, farm.Level);
            var anchor = new Tile(center.X - shape[2] / 2, center.Y - shape[3] / 2);
            var origin = MapComposer.ShiftRect(shape, farm.Offset);
            facilities.Enqueue(farm.Def, farm.Level, 60, default, ConstructionSite.OffsetFor(shape, anchor), origin);
            var site = facilities.Pending(farm.Def.Id);
            Assert.IsFalse(SiteMarks.From(w, Look).Props.Contains((center, Look.Sign)), "공사 범위와 겹친 견본 표지를 숨긴다");

            facilities.Finish(site);
            Assert.IsFalse(SiteMarks.From(w, Look).Props.Contains((center, Look.Sign)), "야외 시설 완공 뒤에도 표지가 다시 뜨지 않는다");
        }

        [Test]
        public void DustCoversTheChangedBuildingEdge()
        {
            var shrine = _data.FacilitiesOf("first_winter").First(f => f.Id == "shrine");
            var tiles = SiteMarks.DustTiles(shrine, 1);
            Assert.IsNotEmpty(tiles);
            Assert.IsTrue(tiles.All(t => shrine.Level(1).Building.IsBorder(t)), "먼지는 건물 테두리 칸");
        }

        [Test]
        public void OutdoorFacilityFloorsFollowBuiltPlots()
        {
            var w = NewWorld();
            var siteFloors = _data.Balance.World3d.Pixel2d.SiteFloors;
            var marks = SiteMarks.From(w, Look, siteFloors);
            foreach (var id in new[] { "farm", "training_ground", "market" })
            {
                var plot = w.Map.Facilities.Find(id).Def.Plot;
                Assert.IsTrue(marks.Floors.Any(f => f.sprite == siteFloors[id].Sprite &&
                    f.tile.X >= plot[0] && f.tile.X < plot[0] + plot[2] &&
                    f.tile.Y >= plot[1] && f.tile.Y < plot[1] + plot[3]), id + " 야외 바닥");
                Assert.IsNotNull(Resources.Load<Sprite>("Pixel2D/Floors/" + siteFloors[id].Sprite));
            }
            Assert.IsTrue(marks.Floors.All(f => w.Map.Def.Grid.IsWalkable(f.tile)), "막힌 칸에는 바닥을 덮지 않는다");
        }

        [Test]
        public void NewPropSpritesExist()
        {
            var p = _data.Balance.World3d.Pixel2d;
            var names = new[] { Look.Scaffold, Look.Pile, Look.Barrow, Look.Sign, Look.Dust, p.Props["altar"], p.Props["workbench"], p.Props["weapon_rack"], p.Props["wheelbarrow"] };
            foreach (var n in names)
                Assert.IsNotNull(Resources.Load<Sprite>("Pixel2D/Props/" + n), $"그림 Pixel2D/Props/{n}");
        }
    }
}
