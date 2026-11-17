using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>열린 건물 (15.2, 09 9.17 구현 규칙): 지붕 없음, 앞벽 낮음, 벽은 건물마다 한 메시.</summary>
    public class OpenBuildingTests
    {
        static GameData _data;
        static World3dBalance B => _data.Balance.World3d;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void FrontWallsAreLowBackWallsAndCornersAreHigh()
        {
            var f = World3dPlan.CameraForward(B);
            float full = B.BuildingHeight, low = B.Walls.Low;
            Assert.AreEqual(low, World3dPlan.WallHeight(new[] { Vector3.back }, f, full, low), "남쪽 벽(카메라 쪽)");
            Assert.AreEqual(low, World3dPlan.WallHeight(new[] { Vector3.left }, f, full, low), "서쪽 벽(카메라 쪽)");
            Assert.AreEqual(low, World3dPlan.WallHeight(new[] { Vector3.left, Vector3.back }, f, full, low), "남서 모서리");
            Assert.AreEqual(full, World3dPlan.WallHeight(new[] { Vector3.forward }, f, full, low), "북쪽 벽");
            Assert.AreEqual(full, World3dPlan.WallHeight(new[] { Vector3.right }, f, full, low), "동쪽 벽");
            Assert.AreEqual(full, World3dPlan.WallHeight(new[] { Vector3.left, Vector3.forward }, f, full, low), "북서 모서리는 뒤벽을 잇는다");
            Assert.AreEqual(full, World3dPlan.WallHeight(new[] { Vector3.back, Vector3.right }, f, full, low), "남동 모서리는 뒤벽을 잇는다");
        }

        [Test]
        public void MapBuildsOpenBuildingsWithOneWallMeshEach()
        {
            var host = new GameObject("Open Building Test");
            try
            {
                var map = _data.Map("first_winter");
                var view = host.AddComponent<MapView3D>();
                view.Build(map, B, _data.Balance.PlaceholderArt);
                Assert.AreEqual(map.Buildings.Count, view.Buildings.Count);
                Assert.IsFalse(host.GetComponentsInChildren<Transform>(true).Any(t => t.name.Contains("Roof")), "지붕이 없다");
                foreach (var b in view.Buildings)
                {
                    var def = map.Buildings.First(d => d.Place == b.Place);
                    int border = 2 * (def.Rect[2] + def.Rect[3]) - 4 - def.Doors.Count(d => def.IsBorder(Tile.From(d)));
                    Assert.AreEqual(border, b.LowTiles + b.HighTiles, $"{b.Place}: 문을 뺀 테두리 칸마다 벽");
                    Assert.Greater(b.LowTiles, 0, $"{b.Place}: 낮은 앞벽이 있다");
                    Assert.Greater(b.HighTiles, 0, $"{b.Place}: 높은 뒤벽이 있다");
                    Assert.AreEqual(24 * (border + b.InnerTiles), b.Walls.GetComponent<MeshFilter>().sharedMesh.vertexCount, "벽·칸막이는 한 메시");
                    Assert.AreEqual(2, b.Walls.transform.parent.childCount, "바닥 + 벽 메시");
                }
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
