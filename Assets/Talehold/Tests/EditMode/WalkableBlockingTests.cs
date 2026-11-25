using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>걸을 수 있는 곳과 막힌 곳 (15.3 2026-11-23): 자동 꾸밈·막기 검사·마당 소품.</summary>
    public class WalkableBlockingTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static (BuildingDef def, List<FurniturePlacementDef> furniture) Canteen(int level)
        {
            var lv = _data.Facilities.Values.SelectMany(l => l).First(f => f.Id == "canteen").Level(level);
            var def = lv.Building;
            def.Place = "canteen";
            return (def, lv.Furniture.Select(f => new FurniturePlacementDef { Type = f.Type, Pos = f.Pos, Place = "canteen" }).ToList());
        }

        static DecorRuleDef Rule => _data.Decor.First(r => r.Place == "canteen");

        /// <summary>모든 시설·레벨의 (건물, 가구, 꾸밈 규칙). 규칙이 없는 건물은 뺀다.</summary>
        static IEnumerable<(string id, int level, BuildingDef def, List<FurniturePlacementDef> furn, DecorRuleDef rule)> DecoratedLevels()
        {
            foreach (var f in _data.Facilities.Values.SelectMany(l => l))
            {
                var rule = _data.Decor.FirstOrDefault(r => r.Place == f.Id);
                if (rule == null) continue;
                for (int level = 1; level <= f.Levels.Count; level++)
                {
                    var lv = f.Level(level);
                    if (lv?.Building == null || !lv.Building.Valid) continue;
                    var def = lv.Building;
                    def.Place = f.Id;
                    yield return (f.Id, level, def, lv.Furniture.Select(x => new FurniturePlacementDef { Type = x.Type, Pos = x.Pos, Place = f.Id }).ToList(), rule);
                }
            }
        }

        static List<Tile> SeatTiles(List<FurniturePlacementDef> furn) =>
            furn.SelectMany(f => _data.Furniture.First(d => d.Id == f.Type).Seats
                .Where(s => s.Offset != null && s.Offset.Length >= 2)
                .Select(s => new Tile(f.Pos[0] + s.Offset[0], f.Pos[1] + s.Offset[1]))).ToList();

        [Test]
        public void Decor_KeepsEverySeatWithinDetour_AndUnderDensityCap()
        {
            int checkedLevels = 0;
            foreach (var (id, level, def, furn, rule) in DecoratedLevels())
            {
                Assert.GreaterOrEqual(rule.MaxDetour, 0, id + ": maxDetour를 데이터에 둔다");
                Assert.Greater(rule.MaxShare, 0f, id + ": maxShare를 데이터에 둔다");
                var blocked = new HashSet<Tile>(furn.Where(f => _data.Furniture.First(d => d.Id == f.Type).Seats.All(s => s.Offset == null || s.Offset[0] != 0 || s.Offset[1] != 0))
                    .Select(f => new Tile(f.Pos[0], f.Pos[1])));
                var before = DecorPlanner.Steps(def, blocked);
                var decor = DecorPlanner.Plan(def, furn, _data.Furniture, rule);
                foreach (var d in decor) blocked.Add(new Tile(d.Pos[0], d.Pos[1]));
                var after = DecorPlanner.Steps(def, blocked);
                foreach (var s in SeatTiles(furn))
                {
                    if (!before.TryGetValue(s, out int b)) continue;
                    Assert.IsTrue(after.TryGetValue(s, out int a), $"{id} L{level}: 자리 {s.X},{s.Y}에 닿지 못한다");
                    Assert.LessOrEqual(a, b + rule.MaxDetour, $"{id} L{level}: 자리 {s.X},{s.Y} 걸음 {b}→{a}");
                }
                int floor = 0;
                for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                    for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                        if (DecorPlanner.IsFloor(def, new Tile(x, y))) floor++;
                Assert.LessOrEqual(decor.Count, (int)System.Math.Floor(floor * rule.MaxShare), $"{id} L{level}: 꾸밈 밀도 상한");
                checkedLevels++;
            }
            Assert.Greater(checkedLevels, 10);
        }

        [Test]
        public void Decor_DetourGuardRejectsABlockingPiece()
        {
            // 폭 3칸·길이 6칸 방: 문(1,0) → 왼쪽 끝 침상(1,6). 벽 꾸밈이 왼쪽 줄을 막으면 가운데 줄로 돌아가야 한다.
            var def = new BuildingDef { Place = "t", Rect = new[] { 0, 0, 5, 8 }, Doors = new List<int[]> { new[] { 1, 0 } } };
            var furn = new List<FurniturePlacementDef> { new FurniturePlacementDef { Type = "bedroll", Pos = new[] { 1, 6 }, Place = "t" } };
            DecorRuleDef Rule(int detour) => new DecorRuleDef { Place = "t", Near = new List<DecorNearDef>(), Corner = new List<string>(), Wall = new List<string> { "crate" }, WallEvery = 1, MaxDetour = detour };
            int StepsToBed(DecorRuleDef r) =>
                DecorPlanner.Steps(def, new HashSet<Tile>(DecorPlanner.Plan(def, furn, _data.Furniture, r).Select(d => new Tile(d.Pos[0], d.Pos[1]))))[new Tile(1, 6)];
            int baseline = DecorPlanner.Steps(def, new HashSet<Tile>())[new Tile(1, 6)];
            Assert.Greater(StepsToBed(Rule(-1)), baseline, "검사가 없으면 벽 꾸밈이 침상 길을 돌게 만든다");
            Assert.AreEqual(baseline, StepsToBed(Rule(0)), "검사하면 침상까지 걸음이 그대로");
        }

        [Test]
        public void Decor_DensityCapLimitsCount()
        {
            var def = new BuildingDef { Place = "t", Rect = new[] { 0, 0, 7, 7 }, Doors = new List<int[]> { new[] { 3, 6 } } };
            var rule = new DecorRuleDef { Place = "t", Corner = new List<string> { "crate" }, Wall = new List<string> { "barrel" }, WallEvery = 1, MaxShare = 0.1f };
            var decor = DecorPlanner.Plan(def, new List<FurniturePlacementDef>(), _data.Furniture, rule);
            Assert.AreEqual(2, decor.Count, "방 칸 25 × 0.1 = 2");
        }

        [Test]
        public void Facilities_LeaveEnoughFloorBeforeDecor()
        {
            // 건물 크기 점검: 가구(자리 칸 포함)를 놓고도 방 칸의 절반 이상이 비어야 꾸밈·통행 여유가 있다. 모자라면 건물을 넓히거나 가구를 줄인다.
            var report = new List<string>();
            foreach (var f in _data.Facilities.Values.SelectMany(l => l))
                for (int level = 1; level <= f.Levels.Count; level++)
                {
                    var lv = f.Level(level);
                    if (lv?.Building == null || !lv.Building.Valid) continue;
                    var def = lv.Building;
                    int floor = 0, used = 0;
                    var occupied = new HashSet<Tile>();
                    foreach (var p in lv.Furniture)
                    {
                        occupied.Add(new Tile(p.Pos[0], p.Pos[1]));
                        foreach (var s in _data.Furniture.First(d => d.Id == p.Type).Seats)
                            if (s.Offset != null && s.Offset.Length >= 2) occupied.Add(new Tile(p.Pos[0] + s.Offset[0], p.Pos[1] + s.Offset[1]));
                    }
                    for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                        for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                        {
                            var t = new Tile(x, y);
                            if (!DecorPlanner.IsFloor(def, t)) continue;
                            floor++;
                            if (occupied.Contains(t)) used++;
                        }
                    float free = floor == 0 ? 0 : 1f - (float)used / floor;
                    report.Add($"{f.Id} L{level}: 방 {floor} · 가구·자리 {used} · 빈 {free:P0}");
                    Assert.GreaterOrEqual(free, 0.5f, $"{f.Id} L{level}: 빈 바닥 {free:P0} — 건물을 넓히거나 가구를 줄인다");
                }
            Debug.Log("[건물 여유] " + string.Join(" | ", report));
        }

        [Test]
        public void Decor_KeepsDoorsSeatsFurnitureClearAndRoomsReachable()
        {
            foreach (int level in new[] { 1, 2, 3 })
            {
                var (def, furn) = Canteen(level);
                var decor = DecorPlanner.Plan(def, furn, _data.Furniture, Rule);
                Assert.IsNotEmpty(decor, $"L{level} 꾸밈");
                var keep = new HashSet<Tile>(furn.Select(f => new Tile(f.Pos[0], f.Pos[1])));
                foreach (var f in furn)
                    foreach (var s in _data.Furniture.First(x => x.Id == f.Type).Seats) keep.Add(new Tile(f.Pos[0] + s.Offset[0], f.Pos[1] + s.Offset[1]));
                foreach (var d in def.Doors) foreach (var o in new[] { (0, 1), (1, 0), (0, -1), (-1, 0) }) keep.Add(new Tile(d[0] + o.Item1, d[1] + o.Item2));
                var blocked = new HashSet<Tile>(furn.Where(f => !_data.Furniture.First(x => x.Id == f.Type).Seats.Any(s => s.Offset[0] == 0 && s.Offset[1] == 0)).Select(f => new Tile(f.Pos[0], f.Pos[1])));
                foreach (var d in decor)
                {
                    var t = new Tile(d.Pos[0], d.Pos[1]);
                    Assert.IsTrue(DecorPlanner.IsFloor(def, t), $"L{level} {d.Type} 방 칸 위");
                    Assert.IsFalse(keep.Contains(t), $"L{level} {d.Type} {t}: 문·자리·가구 칸은 비운다");
                    Assert.AreEqual("canteen", d.Place);
                    Assert.IsTrue(_data.Furniture.First(x => x.Id == d.Type).Seats.Count == 0, "꾸밈은 자리 없는 가구");
                    blocked.Add(t);
                }
                Assert.IsTrue(DecorPlanner.AllRoomsReachable(def, blocked), $"L{level}: 꾸밈을 놓아도 모든 방 칸에 닿는다");
                Assert.AreEqual(decor.Count, decor.Select(d => d.Pos[0] * 1000 + d.Pos[1]).Distinct().Count());
            }
        }

        [Test]
        public void Decor_RejectsPieceThatWouldCutOffARoom()
        {
            // 3칸 폭 복도(방 칸 x=1, y=1..3) 끝의 칸 하나를 남기는 꾸밈은 놓지 않는다
            var def = new BuildingDef { Place = "t", Rect = new[] { 0, 0, 3, 6 }, Doors = new List<int[]> { new[] { 1, 5 } } };
            var blocked = new HashSet<Tile> { new Tile(1, 2) };
            Assert.IsFalse(DecorPlanner.AllRoomsReachable(def, blocked), "가운데를 막으면 위 칸이 끊긴다");
            var rule = new DecorRuleDef { Place = "t", Wall = { "crate" }, WallEvery = 1 };
            var decor = DecorPlanner.Plan(def, new List<FurniturePlacementDef>(), _data.Furniture, rule);
            var all = new HashSet<Tile>(decor.Select(d => new Tile(d.Pos[0], d.Pos[1])));
            Assert.IsTrue(DecorPlanner.AllRoomsReachable(def, all), "놓은 꾸밈 전체도 길을 끊지 않는다");
        }

        [Test]
        public void Decor_SameInputSameResult()
        {
            var (def, furn) = Canteen(3);
            var a = DecorPlanner.Plan(def, furn, _data.Furniture, Rule).Select(d => d.Type + d.Pos[0] + "," + d.Pos[1]).ToList();
            furn.Reverse();
            var b = DecorPlanner.Plan(def, furn, _data.Furniture, Rule).Select(d => d.Type + d.Pos[0] + "," + d.Pos[1]).ToList();
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void ComposedMap_HasDecorAndSimBlocksIt()
        {
            var w = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            var decor = w.Map.Def.Furniture.Where(f => f.Place == "canteen" && _data.Furniture.First(x => x.Id == f.Type).Seats.Count == 0 && Rule.Corner.Concat(Rule.Wall).Concat(Rule.Near.Select(n => n.Type)).Contains(f.Type)).ToList();
            Assert.IsNotEmpty(decor, "합친 맵에 식당 꾸밈");
            foreach (var d in decor) Assert.IsFalse(w.Map.Grid.IsWalkable(new Tile(d.Pos[0], d.Pos[1])), $"{d.Type}: Sim이 막는다");
        }

        [Test]
        public void SolidProps_BlockedOnlyWhenNothingIsCutOff()
        {
            var w = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);
            Assert.IsNotEmpty(w.Map.SolidProps, "마당 소품 일부는 막힌다");
            foreach (var t in w.Map.SolidProps) Assert.IsFalse(w.Map.Grid.IsWalkable(t));
            // 모든 자리 칸과 작업장 칸은 여전히 성 안 시작 칸에서 닿는다
            var start = w.Map.NearestWalkable(w.Map.Spawn).Value;
            var reach = w.Map.Grid.Reachable(start);
            foreach (var s in w.Map.Seats.All) Assert.IsTrue(reach[w.Map.Grid.Index(s.Tile)], $"자리 {s.Index} {s.Tile}");
            foreach (var c in w.Characters.All) Assert.IsTrue(w.Map.Grid.IsWalkable(c.Position), $"{c.Name} 시작 칸");
        }
    }
}
