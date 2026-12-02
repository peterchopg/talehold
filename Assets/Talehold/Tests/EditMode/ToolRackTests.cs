using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>도구 꺼내기·돌려놓기 (20.3 1b단계): 걸이 들르기, 남은 수, 맨손, 실제 데이터.</summary>
    public class ToolRackTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static readonly Tile RackTile = new Tile(2, 1), Stand = new Tile(2, 2), Yard = new Tile(6, 3);

        static FurnitureDef Rack => new FurnitureDef
        {
            Id = "weapon_rack", Name = "무기 걸이",
            Holds = new HoldsDef { Item = "sword", Count = 2, Stand = new[] { 0, 1 } },
        };

        static World NewWorld(out Character a)
        {
            const int w = 8, h = 6;
            var grid = new WalkableGrid(w, h, Enumerable.Repeat(true, w * h).ToArray());
            var map = new MapDef { Id = "rack_test", Size = new[] { w, h }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["training_ground"] = new List<int[]> { new[] { Yard.X, Yard.Y } };
            map.Furniture.Add(new FurniturePlacementDef { Type = "weapon_rack", Pos = new[] { RackTile.X, RackTile.Y }, Place = "training_ground" });
            var world = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            world.AttachMap(map, new[] { Rack });
            a = AddResident(world, new Tile(0, 3));
            return world;
        }

        static Character AddResident(World world, Tile at)
        {
            var c = new Character(world.Ids.NextCharacter(), "r", "주민", "human", "adult") { Position = at };
            world.Characters.Add(c);
            return c;
        }

        static ActionDef Train => _data.Actions.Find(x => x.Id == "L2_Train");
        static ActionDef Wander => _data.Actions.Find(x => x.Id == "L11_Wander");

        /// <summary>걸이 앞에 닿은 것으로 두고 손 뻗기 시간만큼 흘린다.</summary>
        static void HandleAtRack(World world, Character c, LifeActionSystem life)
        {
            c.Position = Stand;
            c.Move.Clear();
            life.Tick(world); // 닿음: 손을 뻗기 시작
            Assert.GreaterOrEqual(c.Action.ErrandUntil, 0, "걸이 앞에서 손을 뻗는다");
            for (int i = 0; i < _data.Balance.Tools.HandleMinutes; i++) world.Clock.Advance();
            life.Tick(world);
        }

        [Test]
        public void TraineeFetchesSwordOnTheWayAndReturnsItWhenSwitching()
        {
            var world = NewWorld(out var a);
            var life = new LifeActionSystem(_data);
            var holds = ToolRacks.HoldsAt(world.Map, RackTile);
            Assert.AreEqual(2, ToolRacks.Free(world, RackTile, holds));

            var train = LifeActionSystem.Start(world, a, Train, _data);
            Assert.AreEqual(ToolErrandKind.Fetch, train.Errand?.Kind, "훈련은 검이 필요해 걸이에 먼저 들른다");
            Assert.AreEqual(Stand, a.Move.Destination, "걸이 앞 칸으로 걷는다");
            Assert.AreEqual(Yard, train.ThenTo, "들른 뒤 갈 곳은 훈련장");

            HandleAtRack(world, a, life);
            Assert.AreEqual("sword", a.Tool?.Item, "검을 꺼내 든다");
            Assert.AreEqual(RackTile, a.Tool.Rack);
            Assert.AreEqual(1, ToolRacks.Free(world, RackTile, holds), "걸이의 검이 하나 준다");
            Assert.IsNull(train.Errand);
            Assert.AreEqual(Yard, a.Move.Destination, "검을 들고 훈련장으로");

            var wander = LifeActionSystem.Start(world, a, Wander, _data);
            Assert.AreEqual(ToolErrandKind.Return, wander.Errand?.Kind, "검이 필요 없는 행동으로 바꾸면 돌려놓으러 간다");
            HandleAtRack(world, a, life);
            Assert.IsNull(a.Tool, "검을 걸이에 꽂았다");
            Assert.AreEqual(2, ToolRacks.Free(world, RackTile, holds));
        }

        [Test]
        public void FullRackWaitsUntilSwordIsReturnedAndHolderKeepsSameTool()
        {
            var world = NewWorld(out var a);
            var b = AddResident(world, new Tile(7, 5));
            var c = AddResident(world, new Tile(7, 4));
            b.Tool = new ToolHold("sword", RackTile);
            c.Tool = new ToolHold("sword", RackTile);
            Assert.AreEqual(0, ToolRacks.Free(world, RackTile, ToolRacks.HoldsAt(world.Map, RackTile)), "두 칸 다 꺼냈다");

            var s = LifeActionSystem.Start(world, a, Train, _data);
            Assert.IsNull(s.Errand, "걸이가 비면 들르지 않는다");
            Assert.IsNull(a.Tool);
            Assert.AreEqual(Yard, a.Move.Destination);

            var sb = LifeActionSystem.Start(world, b, Train, _data);
            Assert.IsNull(sb.Errand, "같은 도구가 필요하면 든 채로 간다");
            Assert.AreEqual("sword", b.Tool?.Item);

            a.Position = Yard;
            a.Move.Clear();
            var life = new LifeActionSystem(_data);
            life.Tick(world);
            Assert.AreEqual(Activity.Idle, a.Activity);
            Assert.IsFalse(s.Performing);

            LifeActionSystem.Start(world, c, Wander, _data);
            HandleAtRack(world, c, life);
            life.Tick(world);
            Assert.AreEqual(ToolErrandKind.Fetch, s.Errand?.Kind);
            HandleAtRack(world, a, life);
            a.Position = Yard;
            a.Move.Clear();
            life.Tick(world);
            Assert.AreEqual(Activity.Training, a.Activity);
            Assert.AreEqual("sword", a.Tool?.Item);
        }

        [Test]
        public void UnreachableRackIsSkipped()
        {
            var world = NewWorld(out var a);
            var life = new LifeActionSystem(_data);
            a.Tool = new ToolHold("sword", RackTile);
            var s = LifeActionSystem.Start(world, a, Wander, _data);
            Assert.AreEqual(ToolErrandKind.Return, s.Errand?.Kind);
            a.Position = new Tile(5, 5); // 길이 막혀 다른 칸에서 멈췄다
            a.Move.Clear();
            life.Tick(world);
            Assert.IsNull(s.Errand, "닿지 못하면 들르기를 건너뛴다");
            Assert.IsNull(a.Tool, "돌려놓기는 걸이로 돌아간 것으로 본다");
        }

        [Test]
        public void RealDataRacksAndTrainingTools()
        {
            Assert.AreEqual("sword", Train.Exec.Tool, "L2 훈련은 검");
            Assert.AreEqual("sword", _data.Actions.Find(x => x.Id == "L14_Practice").Exec.Tool, "L14 혼자 연습은 검");
            var rack = _data.Furniture.Find(f => f.Id == "weapon_rack");
            Assert.IsNotNull(rack.Holds);
            Assert.AreEqual("sword", rack.Holds.Item);
            Assert.Greater(rack.Holds.Count, 0);

            var world = ClassicRun.Create(_data, 3UL, "first_winter", RunPhase.Life);
            var racks = world.Map.Def.Furniture.Where(p => p.Type == "weapon_rack").ToList();
            Assert.IsNotEmpty(racks, "시작 맵에 무기 걸이가 있다(훈련장)");
            foreach (var p in racks)
            {
                var stand = ToolRacks.StandOf(new Tile(p.Pos[0], p.Pos[1]), rack.Holds, world.Map.Grid);
                Assert.IsTrue(world.Map.Grid.IsWalkable(stand), $"걸이 {p.Pos[0]},{p.Pos[1]} 앞 칸 {stand.X},{stand.Y}은 걸을 수 있다");
            }
        }

        [Test]
        public void TraineesCarrySwordsInARealDay()
        {
            var world = ClassicRun.Create(_data, 5UL, "first_winter", RunPhase.Life);
            int maxHeld = 0;
            for (int i = 0; i < 24 * 60; i++)
            {
                world.Tick();
                int held = world.Characters.Present().Count(c => c.Tool != null);
                maxHeld = System.Math.Max(maxHeld, held);
                foreach (var p in world.Map.Def.Furniture.Where(f => f.Type == "weapon_rack"))
                {
                    var t = new Tile(p.Pos[0], p.Pos[1]);
                    var h = ToolRacks.HoldsAt(world.Map, t);
                    int taken = world.Characters.Present().Count(c => c.Tool != null && c.Tool.Rack == t);
                    Assert.LessOrEqual(taken, h.Count, $"틱 {i}: 걸이 칸보다 많이 꺼내지 않는다");
                }
            }
            Assert.Greater(maxHeld, 0, "하루 동안 누군가 검을 꺼내 훈련한다");
        }
    }
}
