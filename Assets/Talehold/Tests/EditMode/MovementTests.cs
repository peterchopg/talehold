using System.Collections.Generic;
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
    public class MovementTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static Tile T(int x, int y) => new Tile(x, y);

        /// <summary>
        /// 이동 규칙 테스트용 고정 수치(3 + 민첩 × 0.1, 대각선 1.4). 튜닝값이 바뀌어도 규칙 테스트는 그대로 둔다.
        /// 실제 튜닝값은 Move_RealDataSpeedMatchesSpec이 확인한다.
        /// </summary>
        static readonly GameData MechanicsData = new GameData
        {
            Balance = new BalanceDef { Movement = new MovementBalance { LifeSpeedBase = 3f, LifeSpeedPerAgi = 0.1f, DiagonalStepLength = 1.4f } },
        };

        /// <summary>20×5 빈 맵 + 이동 시스템 + 민첩 10 주민 한 명(규칙 테스트 속도 4타일/분).</summary>
        static (World world, Character c, MovementSystem movement) Setup(string[] rows = null)
        {
            rows = rows ?? Enumerable.Repeat(new string('.', 20), 5).ToArray();
            int w = rows[0].Length, h = rows.Length;
            var cells = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    cells[y * w + x] = rows[y][x] != '#';
            var grid = new WalkableGrid(w, h, cells);

            var world = new World(1UL);
            world.AttachMap(new MapDef { Id = "test", Size = new[] { w, h }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } });
            var movement = new MovementSystem(MechanicsData);
            world.Pipeline.Register(TickStage.Movement, movement);
            movement.RegisterCommands(world);

            var c = new Character(world.Ids.NextCharacter(), "t", "T", "human", "adult");
            c.Stats[StatId.Agi] = 10;
            c.Position = T(0, 0);
            world.Characters.Add(c);
            return (world, c, movement);
        }

        // ---------- 이동 ----------

        [Test]
        public void ResidentsDetourAroundAnOccupiedTile()
        {
            var (world, walker, _) = Setup(new[] { ".....", ".....", "....." });
            walker.Position = T(0, 1);
            var blocker = new Character(world.Ids.NextCharacter(), "blocker", "B", "human", "adult")
            {
                Position = T(2, 1),
            };
            world.Characters.Add(blocker);
            Assert.IsTrue(MovementSystem.StartMove(world, walker, T(4, 1)));
            for (int i = 0; i < 4; i++)
            {
                world.Tick();
                Assert.AreNotEqual(blocker.Position, walker.Position);
                Assert.AreNotEqual(blocker.Position, walker.Move.NextTile);
            }
            Assert.AreEqual(T(4, 1), walker.Position);
        }

        [Test]
        public void ResidentsCannotSwapThroughEachOtherInASingleTilePassage()
        {
            var (world, left, _) = Setup(new[] { "...." });
            left.Position = T(1, 0);
            var right = new Character(world.Ids.NextCharacter(), "right", "R", "human", "adult")
            {
                Position = T(2, 0),
            };
            world.Characters.Add(right);
            Assert.IsTrue(MovementSystem.StartMove(world, left, right.Position));
            Assert.IsTrue(MovementSystem.StartMove(world, right, left.Position));
            // 막다른 1칸 통로: 비켜도(최대 2번, 15 마주쳐 비키기) 서로를 통과하지 못하고 결국 멈춘다
            for (int i = 0; i < 80; i++)
            {
                world.Tick();
                Assert.Less(left.Position.X, right.Position.X, $"틱 {i}: 서로를 통과하지 않는다");
            }
            Assert.IsFalse(left.Move.Moving || right.Move.Moving, "끝없이 물러서지 않고 멈춘다");
        }

        [Test]
        public void Move_RealDataSpeedMatchesSpec()
        {
            var movement = new MovementSystem(_data);
            var c = new Character(new CharacterId(1), "t", "T", "human", "adult");
            c.Stats[StatId.Agi] = 10;
            Assert.AreEqual(0.9f, movement.SpeedOf(c), 0.0001, "03 3.7: 0.6 + 민첩 × 0.03 (2026-11-24 ×3)");
            c.Stats[StatId.Agi] = 20;
            Assert.AreEqual(1.2f, movement.SpeedOf(c), 0.0001);
        }

        [Test]
        public void Move_SpeedFollowsAgility()
        {
            var (world, c, movement) = Setup();
            Assert.AreEqual(4f, movement.SpeedOf(c), 0.0001, "3 + 민첩 10 / 10");

            Assert.IsTrue(MovementSystem.StartMove(world, c, T(10, 0)));
            world.Tick();
            Assert.AreEqual(T(4, 0), c.Position);
            world.Tick();
            Assert.AreEqual(T(8, 0), c.Position);
            world.Tick();
            Assert.AreEqual(T(10, 0), c.Position);
            Assert.IsFalse(c.Move.Moving);
        }

        [Test]
        public void Move_DiagonalStepsAreLonger()
        {
            var (world, c, _) = Setup();
            MovementSystem.StartMove(world, c, T(4, 4));
            world.Tick();
            // 대각선 한 칸 = 1.4 → 4타일 예산으로 2칸(2.8) + 세 번째 칸 진행률 1.2/1.4
            Assert.AreEqual(T(2, 2), c.Position);
            Assert.AreEqual(1.2f / 1.4f, c.Move.Progress, 0.0001);
            var (x, y) = MovementSystem.ContinuousPosition(c);
            Assert.AreEqual(2f + 1.2f / 1.4f, x, 0.0001);
            Assert.AreEqual(2f + 1.2f / 1.4f, y, 0.0001);
        }

        [Test]
        public void Move_ArrivalRaisesEventOnce()
        {
            var (world, c, _) = Setup();
            var arrived = new List<CharacterArrived>();
            world.Events.Subscribe(batch => arrived.AddRange(batch.OfType<CharacterArrived>()));

            MovementSystem.StartMove(world, c, T(6, 0));
            for (int i = 0; i < 5; i++) world.Tick();
            Assert.AreEqual(1, arrived.Count);
            Assert.AreEqual(T(6, 0), arrived[0].At);
            Assert.AreEqual(c.Id, arrived[0].Character);
        }

        [Test]
        public void Move_RetargetFinishesCurrentStepFirst()
        {
            var (world, c, _) = Setup();
            c.Stats[StatId.Agi] = 5; // 3.5타일/분
            MovementSystem.StartMove(world, c, T(10, 0));
            world.Tick();
            Assert.AreEqual(T(3, 0), c.Position);
            Assert.AreEqual(0.5f, c.Move.Progress, 0.0001);

            Assert.IsTrue(MovementSystem.StartMove(world, c, T(0, 0)), "되돌아가기");
            Assert.AreEqual(T(4, 0), c.Move.NextTile, "가던 칸까지는 마저 간다");
            Assert.AreEqual(0.5f, c.Move.Progress, 0.0001, "진행률 유지");
            world.Tick();
            // 0.5 → (4,0), 남은 3 → (1,0)
            Assert.AreEqual(T(1, 0), c.Position);
        }

        [Test]
        public void Move_RoutesAroundWalls()
        {
            var (world, c, _) = Setup(new[]
            {
                ".#....",
                ".#....",
                "......",
            });
            Assert.IsTrue(MovementSystem.StartMove(world, c, T(2, 0)));
            for (int i = 0; i < 5; i++) world.Tick();
            Assert.AreEqual(T(2, 0), c.Position);
        }

        [Test]
        public void Move_PausedDuringBattle()
        {
            var (world, c, _) = Setup();
            MovementSystem.StartMove(world, c, T(10, 0));
            world.Run.TransitionTo(world, RunPhase.WaveAlert);
            world.Run.TransitionTo(world, RunPhase.Muster);
            world.Run.TransitionTo(world, RunPhase.Battle);
            world.Tick();
            Assert.AreEqual(T(0, 0), c.Position, "전투 중 이동은 전투 시뮬레이션이 맡는다");
        }

        // ---------- DebugMove ----------

        [Test]
        public void DebugMove_AcceptedAndRejectedWithSpecKeys()
        {
            var (world, c, _) = Setup(new[] { "..#..", "..#..", "..#.." });
            world.Enqueue(new DebugMoveCommand(c.Id, T(1, 2)));
            world.Enqueue(new DebugMoveCommand(new CharacterId(99), T(1, 2)));
            world.Enqueue(new DebugMoveCommand(c.Id, T(4, 0)));
            world.Tick();

            var history = world.Commands.History;
            Assert.IsTrue(history[0].Result.Accepted);
            Assert.AreEqual("err.no_character", history[1].Result.ErrorKey);
            Assert.AreEqual("err.unreachable", history[2].Result.ErrorKey);
            Assert.AreEqual(T(1, 2), c.Position, "거절된 명령은 받아들인 이동을 바꾸지 않는다");
        }

        [Test]
        public void DebugMove_RejectedOutsideLifeAndMuster()
        {
            var (world, c, _) = Setup();
            world.Run.TransitionTo(world, RunPhase.WaveAlert);
            world.Enqueue(new DebugMoveCommand(c.Id, T(3, 0)));
            world.Tick();
            Assert.AreEqual("err.wrong_phase", world.Commands.History[0].Result.ErrorKey);
        }

        // ---------- 새 런 ----------

        [Test]
        public void NewRun_PlacesStartingResidentsAroundSpawn()
        {
            var world = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            var residents = world.Characters.All;
            Assert.AreEqual(_data.Balance.Generation.StartingResidents, residents.Count);
            Assert.AreEqual(world.Map.Spawn, residents[0].Position, "첫 주민은 spawn 칸");
            CollectionAssert.AllItemsAreUnique(residents.Select(r => r.Position));
            Assert.IsTrue(residents.All(r => world.Map.Grid.IsWalkable(r.Position)));
        }

        [Test]
        public void NewRun_SameSeedSameRunAndResidentsWalk()
        {
            var a = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            var b = NewRun.Create(_data, 7UL, "first_winter", RunPhase.Life);
            CollectionAssert.AreEqual(a.Characters.All.Select(c => c.Name), b.Characters.All.Select(c => c.Name));

            // 주민은 결정 시스템(04)이 움직인다. 같은 시드면 같은 곳으로 간다.
            const int ticks = 240;
            for (int i = 0; i < ticks; i++)
            {
                a.Tick();
                b.Tick();
            }
            CollectionAssert.AreEqual(a.Characters.All.Select(c => c.Position), b.Characters.All.Select(c => c.Position));
            Assert.IsTrue(a.Characters.All.Any(c => c.Position != a.Map.Spawn), "주민이 스스로 움직였다");
            Assert.AreEqual(_data.Balance.StartHour * 60 + ticks, a.Clock.Tick, "주민 상태 시스템과 함께 시계가 흐른다");
        }
    }
}
