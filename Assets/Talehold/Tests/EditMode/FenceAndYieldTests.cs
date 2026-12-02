using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>울타리 벽과 마주쳐 비키기 (15, 21.5 묶음 1).</summary>
    public class FenceAndYieldTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static WalkableGrid Open(int w, int h) => new WalkableGrid(w, h, Enumerable.Repeat(true, w * h).ToArray());

        [Test]
        public void WallsBlockStraightAndDiagonalStepsBothWays()
        {
            var g = Open(4, 4).WithWalls(new[] { (new Tile(1, 1), 1) }); // (1,1)과 (2,1) 사이 동쪽 벽
            Assert.IsFalse(g.CanMove(new Tile(1, 1), new Tile(2, 1)), "동쪽으로 못 간다");
            Assert.IsFalse(g.CanMove(new Tile(2, 1), new Tile(1, 1)), "반대쪽에서도 못 온다");
            Assert.IsFalse(g.CanMove(new Tile(1, 1), new Tile(2, 2)), "벽을 대각선으로 넘지 못한다");
            Assert.IsFalse(g.CanMove(new Tile(1, 0), new Tile(2, 1)), "벽 끝을 스치는 대각선도 막는다");
            Assert.IsTrue(g.CanMove(new Tile(1, 2), new Tile(2, 2)), "옆 줄은 열려 있다");
            Assert.IsTrue(g.WithObstacles(new[] { new Tile(3, 3) }).HasWall(new Tile(1, 1), 1), "막힌 칸을 더해도 벽은 남는다");
            // 벽 줄 전체를 세워도 끝을 돌아가면 닿는다
            var line = Open(4, 4).WithWalls(Enumerable.Range(0, 3).Select(y => (new Tile(1, y), 1)));
            Assert.IsTrue(line.Reachable(new Tile(0, 0))[line.Index(new Tile(3, 0))], "벽 끝(아래 줄)으로 돌아간다");
        }

        [Test]
        public void RealMapRaisesFencesLeavesEntrancesAndKeepsSeatsReachable()
        {
            var world = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            var map = world.Map;
            Assert.IsFalse(map.Grid.HasWalls, "시설이 없는 시작 지도에는 농장·훈련장 울타리가 없다");
            world = ClassicRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            map = world.Map;
            Assert.IsTrue(map.Grid.HasWalls, "울타리 벽이 세워진다");
            var reach = map.Grid.Reachable(map.Spawn);
            foreach (var s in map.Seats.All)
                Assert.IsTrue(reach[map.Grid.Index(s.Tile)] || !map.Def.Grid.IsWalkable(s.Tile), $"자리 {s.Tile} ({s.Place})는 시작점에서 닿는다");
            foreach (var kv in map.Def.Workplaces)
                foreach (var p in kv.Value)
                {
                    var t = Tile.From(p);
                    if (map.Grid.IsWalkable(t)) Assert.IsTrue(reach[map.Grid.Index(t)], $"작업 지점 {t} ({kv.Key})는 닿는다");
                }
        }

        [Test]
        public void HeadOnInCorridorOneStepsAsideAndBothArrive()
        {
            // 7×3, 가운데 줄만 복도이고 (3,0)에 옆으로 빠질 칸 하나
            const int w = 7, h = 3;
            var cells = new bool[w * h];
            for (int x = 0; x < w; x++) cells[1 * w + x] = true;
            cells[0 * w + 3] = true;
            var grid = new WalkableGrid(w, h, cells);
            var map = new MapDef { Id = "corridor", Size = new[] { w, h }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 1 } };
            var world = new World(3UL, 0, RunPhase.Life, _data.Balance.Log);
            world.AttachMap(map, new FurnitureDef[0]);
            var a = new Character(world.Ids.NextCharacter(), "a", "가", "human", "adult") { Position = new Tile(0, 1) };
            var b = new Character(world.Ids.NextCharacter(), "b", "나", "human", "adult") { Position = new Tile(6, 1) };
            world.Characters.Add(a);
            world.Characters.Add(b);
            Assert.IsTrue(MovementSystem.StartMove(world, a, new Tile(6, 1)));
            Assert.IsTrue(MovementSystem.StartMove(world, b, new Tile(0, 1)));
            var movement = new MovementSystem(_data);
            bool stepped = false;
            var trace = new System.Text.StringBuilder();
            for (int i = 0; i < 60 && (a.Position != new Tile(6, 1) || b.Position != new Tile(0, 1)); i++)
            {
                movement.Tick(world);
                stepped |= a.Position == new Tile(3, 0) || b.Position == new Tile(3, 0);
                trace.Append($" {i}:a{a.Position}{(a.Move.Moving ? "m" : "")} b{b.Position}{(b.Move.Moving ? "m" : "")}");
            }
            TestContext.WriteLine(trace.ToString());
            Assert.IsTrue(stepped, "한 사람이 옆 칸으로 비킨다");
            Assert.AreEqual(new Tile(6, 1), a.Position, "둘 다 목적지에 닿는다:" + trace);
            Assert.AreEqual(new Tile(0, 1), b.Position);
        }
    }
}
