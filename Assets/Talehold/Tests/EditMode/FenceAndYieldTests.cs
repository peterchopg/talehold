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
        public void OccupiedTrainingStationsCannotStartAnotherTrainingAction()
        {
            var world = ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var action = _data.Actions.First(a => a.Exec?.Activity == nameof(Activity.Training));
            var trainees = world.Characters.Present().ToArray();
            var stations = world.Map.Seats.All.Where(s => s.Serves(action.Exec.Place, action.Exec.Activity))
                .Select(s => s.Tile).Distinct().ToArray();
            Assert.IsNotEmpty(stations);
            Assert.Less(stations.Length, trainees.Length);
            for (int i = 0; i < stations.Length; i++) trainees[i].Position = stations[i];
            var next = trainees.Last();
            Assert.IsTrue(Talehold.Sim.AI.LifeActionSystem.SeatBlocked(world, next, action, _data));
            Assert.IsTrue(Talehold.Sim.AI.LifeActionSystem.Start(world, next, action, _data).Completed);
            Assert.IsFalse(next.Move.Moving);
            trainees[0].Position = world.Map.Spawn;
            Assert.IsFalse(Talehold.Sim.AI.LifeActionSystem.SeatBlocked(world, next, action, _data));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GathererDeliversOnceAtBusyDropoff(bool working)
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            data.Economy.OutdoorGathering.FruitTreeEvery = 0;
            data.Economy.OutdoorGathering.FruitMarketTarget = 0;
            var world = ClassicRun.Create(data, 41UL, "first_winter", RunPhase.Life);
            world.Enqueue(new Talehold.Sim.Economy.OrderOutdoorGatherCommand(new Tile(30, 63)));
            for (int i = 0; i < SimClock.MinutesPerDay && !world.Outdoor.Returning; i++) world.Tick();
            Assert.IsTrue(world.Outdoor.Returning);
            var carrier = world.Characters.Get(world.Outdoor.Worker.Value);
            var home = Talehold.Sim.Economy.OutdoorGathering.Dropoff(world).Value;
            var idle = world.Characters.Present().First(c => c != carrier && c.Carrying == null);
            world.Map.Seats.Release(idle.Id);
            idle.Action = null;
            idle.Activity = working ? Activity.Working : Activity.Idle;
            idle.BusyUntilTick = -1;
            idle.Move.Clear();
            idle.Position = home;
            int stock = world.Economy.Stockpile.Material, load = world.Outdoor.Load;
            var movement = new MovementSystem(_data);
            for (int i = 0; i < SimClock.MinutesPerDay && world.Outdoor.Trips.Count == 0; i++)
            {
                world.Outdoor.Tick(world);
                movement.Tick(world);
            }
            if (working) Assert.AreEqual(home, idle.Position);
            else Assert.AreNotEqual(home, idle.Position);
            Assert.AreEqual(1, world.Outdoor.Trips.Count);
            Assert.AreEqual(stock, world.Economy.Stockpile.Material);
            Assert.AreEqual(load, world.Economy.Market.Lots.Single(lot => lot.Owner == carrier.Id &&
                lot.Item == ItemIds.Material && lot.DepositTick == world.Outdoor.Trips[0].DeliveredAt).Quantity);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DoorwayTrafficClearsWithoutGivingUp(bool stationary)
        {
            // A one-tile hall with a passing bay two steps behind the blocker.
            const int width = 9;
            var cells = new bool[width * 3];
            for (int x = 0; x < width; x++) cells[width + x] = true;
            cells[3] = cells[7] = true;
            var grid = new WalkableGrid(width, 3, cells);
            var map = new MapDef { Id = "door", Size = new[] { width, 3 }, Grid = grid,
                Walkable = grid.Encode(), Spawn = new[] { 0, 1 } };
            var world = new World(3UL, 0, RunPhase.Life, _data.Balance.Log);
            world.AttachMap(map, new FurnitureDef[0]);
            Character Add(int x)
            {
                var c = new Character(world.Ids.NextCharacter(), "worker", "worker", "human", "adult")
                    { Position = new Tile(x, 1) };
                world.Characters.Add(c);
                return c;
            }
            var blocker = Add(5);
            var first = Add(6);
            var follower = Add(8);
            if (!stationary) MovementSystem.StartMove(world, blocker, new Tile(8, 1));
            MovementSystem.StartMove(world, first, new Tile(0, 1));
            MovementSystem.StartMove(world, follower, new Tile(1, 1));
            var system = new MovementSystem(_data);
            for (int tick = 0; tick < 100; tick++)
            {
                system.Tick(world);
                Assert.AreEqual(3, world.Characters.Present().Select(c => c.Position).Distinct().Count());
            }
            Assert.AreEqual(new Tile(0, 1), first.Position);
            Assert.AreEqual(new Tile(1, 1), follower.Position);
            if (!stationary) Assert.AreEqual(new Tile(8, 1), blocker.Position);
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
