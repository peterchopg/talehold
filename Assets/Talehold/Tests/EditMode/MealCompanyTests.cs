using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>함께 먹는 자리 — 밥상머리 이야기 (05 5.4, 05 5.11 단계 17, 2026-12-05).</summary>
    public class MealCompanyTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>네 자리 식탁 둘: A (3,3) 자리 (2,3)·(4,3)·(3,2)·(3,4), B (7,3) 자리 (6,3)·(8,3)·(7,2)·(7,4).</summary>
        static readonly Tile[] TableA = { new Tile(2, 3), new Tile(4, 3), new Tile(3, 2), new Tile(3, 4) };
        static readonly Tile[] TableB = { new Tile(6, 3), new Tile(8, 3), new Tile(7, 2), new Tile(7, 4) };

        static FurnitureDef Table => new FurnitureDef
        {
            Id = "table", Name = "식탁", Activities = { "Eating" },
            Seats =
            {
                new SeatDef { Offset = new[] { -1, 0 }, Facing = "E" }, new SeatDef { Offset = new[] { 1, 0 }, Facing = "W" },
                new SeatDef { Offset = new[] { 0, -1 }, Facing = "S" }, new SeatDef { Offset = new[] { 0, 1 }, Facing = "N" },
            },
        };

        sealed class Setup
        {
            public World World;
            public List<Character> People;
            public InteractionSystem Interactions;
            public LifeActionSystem Life;
            public FacilityLevels.Entry Canteen;
        }

        /// <summary>식당(지어진 시설) 하나, 식탁 둘, 주민 n명. 시작은 낮 12시. 관계는 호감 0·신뢰 10.</summary>
        /// <param name="tables">1이면 식탁 A만: 미운 사람도 같은 식탁에 앉을 수밖에 없다.</param>
        static Setup Make(int n, ulong seed = 7UL, int tables = 2)
        {
            const int w = 11, h = 7;
            var grid = new WalkableGrid(w, h, Enumerable.Repeat(true, w * h).ToArray());
            var map = new MapDef { Id = "meal_test", Size = new[] { w, h }, Walkable = grid.Encode(), Grid = grid, Spawn = new[] { 0, 0 } };
            map.Workplaces["canteen"] = new List<int[]> { new[] { 5, 5 } };
            map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 3, 3 }, Place = "canteen" });
            if (tables > 1) map.Furniture.Add(new FurniturePlacementDef { Type = "table", Pos = new[] { 7, 3 }, Place = "canteen" });

            var world = new World(seed, 12 * SimClock.MinutesPerHour, RunPhase.Life, _data.Balance.Log);
            world.AttachMap(map, new[] { Table }, new[] { new FacilityDef { Id = "canteen", Start = FacilityStarts.Built } });
            var people = new List<Character>();
            for (int i = 0; i < n; i++)
            {
                var c = new Character(world.Ids.NextCharacter(), "m" + i, "M" + i, "human", "adult", _data.Balance.Log) { Position = new Tile(0, i) };
                world.Characters.Add(c);
                people.Add(c);
            }
            var rel = new RelationSystem(_data);
            rel.CreateFirstImpressions(world);
            foreach (var r in world.Relations.All)
            {
                r.Affinity.SetInitial(0f);
                r.Trust.SetInitial(10f);
                r.Label = null;
            }
            var inter = new InteractionSystem(_data, rel);
            return new Setup { World = world, People = people, Interactions = inter, Life = new LifeActionSystem(_data, inter), Canteen = world.Map.Facilities.Find("canteen") };
        }

        /// <summary>c를 자리 칸에 세우고 식사를 시작해, 한 번의 행동 진행으로 자리에 앉아 먹기 시작하게 한다.</summary>
        /// <summary>
        /// 자리 고르기(15.3)는 미운 사람 곁을 피하므로 고른 자리가 선 칸과 다를 수 있다. 그때는 걷는 대신 그 자리로 옮겨 세운다.
        /// </summary>
        static Seat Sit(Setup s, Character c, Tile stand)
        {
            c.Position = stand;
            LifeActionSystem.Start(s.World, c, _data.Actions.Find(x => x.Id == "L3_Eat"), _data);
            var seat = s.World.Map.Seats.Of(c.Id);
            Assert.IsNotNull(seat, $"{c.Name}: 식당 자리를 쥔다");
            c.Position = seat.Tile;
            c.Move.Clear();
            s.Life.Tick(s.World);
            Assert.AreEqual(Activity.Eating, c.Activity, $"{c.Name}: 먹기 시작");
            return seat;
        }

        static void Advance(World w, int minutes)
        {
            for (int i = 0; i < minutes; i++) w.Clock.Advance();
        }

        static List<LogEntry> Facts(World w, string subType) =>
            w.Log.Permanent.Concat(w.Log.Volatile).Where(e => e.SubType == subType).OrderBy(e => e.Id.Value).ToList();

        static string MealTalk => _data.Balance.Passive.MealTalkInteraction;

        /// <summary>마찰 경계(passive.frictionAffinityAtMost). 사이가 나쁜 쌍의 호감은 이 값에서 끌어와 정한다.</summary>
        static float FrictionBorder => _data.Balance.Passive.FrictionAffinityAtMost;

        /// <summary>확률을 잠시 바꿔 본다 (공유 데이터는 끝나면 되돌린다).</summary>
        static void WithChances(float talk, float friction, Action body)
        {
            var p = _data.Balance.Passive;
            float oldTalk = p.MealTalkChance, oldFriction = p.MealFrictionChance;
            p.MealTalkChance = talk;
            p.MealFrictionChance = friction;
            try { body(); }
            finally { p.MealTalkChance = oldTalk; p.MealFrictionChance = oldFriction; }
        }

        [Test]
        public void MealCompany_Data_MealTalkIsNotSelectable()
        {
            Assert.IsNotNull(MealTalk, "balance.passive.mealTalkInteraction");
            var def = _data.Interaction(MealTalk);
            Assert.IsNotNull(def);
            Assert.IsFalse(def.Selectable, "L7 뽑기 밖");
            Assert.IsTrue(def.RestoresSocialOnSuccess, "사교 회복은 그대로");
        }

        [Test]
        public void MealCompany_SameTable_OneRollPerEaterAlreadyThere_OtherTableNone()
        {
            // 확률이 아주 작으면 판정만 하고 결과는 없음: Social 스트림을 몇 번 뽑았는지로 판정 횟수를 센다.
            WithChances(1e-9f, 0f, () =>
            {
                var s = Make(4);
                var p = s.People;
                var start = s.World.Rng[RngStream.Social].Snapshot; // 첫인상(05)이 이미 뽑은 뒤
                var reference = Pcg32.FromSnapshot(start.State, start.Increment);
                Sit(s, p[0], TableA[0]);
                Assert.AreEqual(reference.Snapshot, s.World.Rng[RngStream.Social].Snapshot, "혼자 앉으면 판정 없음");
                Sit(s, p[1], TableA[1]);
                reference.NextDouble();
                Assert.AreEqual(reference.Snapshot, s.World.Rng[RngStream.Social].Snapshot, "먼저 먹던 1명 → 한 번");
                Sit(s, p[2], TableA[2]);
                reference.NextDouble(); reference.NextDouble();
                Assert.AreEqual(reference.Snapshot, s.World.Rng[RngStream.Social].Snapshot, "먼저 먹던 2명 → 사람마다 한 번");
                Sit(s, p[3], TableB[0]);
                Assert.AreEqual(reference.Snapshot, s.World.Rng[RngStream.Social].Snapshot, "다른 식탁은 판정 없음");
            });

            WithChances(1f, 0f, () =>
            {
                var s = Make(4);
                var p = s.People;
                Sit(s, p[0], TableA[0]);
                Sit(s, p[1], TableA[1]);
                Sit(s, p[2], TableA[2]);
                Sit(s, p[3], TableB[0]);
                var talks = Facts(s.World, MealTalk);
                var pairs = talks.Select(e => (e.Actors[0].Value, e.Actors[1].Value)).ToList();
                CollectionAssert.AreEqual(new[] { (p[1].Id.Value, p[0].Id.Value), (p[2].Id.Value, p[0].Id.Value), (p[2].Id.Value, p[1].Id.Value) }, pairs,
                    "나중에 온 사람 → 먼저 먹던 사람, ID 순");
                Assert.IsFalse(talks.Any(e => e.Actors.Contains(p[3].Id)), "다른 식탁 사람과는 없다");
            });
        }

        [Test]
        public void MealCompany_Cooldown_OncePerMealThenDailyPairCap()
        {
            WithChances(1f, 0f, () =>
            {
                var s = Make(2);
                var (a, b) = (s.People[0], s.People[1]);
                Sit(s, a, TableA[0]);
                Sit(s, b, TableA[1]);
                Assert.AreEqual(1, Facts(s.World, MealTalk).Count);

                Sit(s, b, TableA[1]); // 같은 끼니에 다시 앉음 (쿨다운 안)
                Assert.AreEqual(1, Facts(s.World, MealTalk).Count, "쿨다운 안에는 한 끼에 한 번");
                Assert.AreEqual(0f, new MealCompany(_data, s.Interactions).Chances(s.World, b, a).talk, "쿨다운 중 이야기 확률 0");

                int cooldown = (int)(_data.Interaction(MealTalk).CooldownHours * SimClock.MinutesPerHour);
                Advance(s.World, cooldown);
                // a가 다시 앉는 틱: ID 순으로 a가 먼저 앉고, 그때 b는 아직 앞 끼니를 먹고 있다(b의 행동은 같은 틱 뒤에 끝난다).
                Sit(s, a, TableA[0]);
                Assert.AreEqual(2, Facts(s.World, MealTalk).Count, "쿨다운이 지나면 다시");

                var chat = _data.Interaction(InteractionIds.Chat);
                while (s.World.Interactions.Today(a.Id, b.Id) < _data.Balance.Interactions.DailyPairCap)
                    s.Interactions.ApplyOutcome(s.World, a, b, chat, success: true);
                Advance(s.World, cooldown);
                Sit(s, a, TableA[0]);
                Sit(s, b, TableA[1]);
                Assert.Greater(new MealCompany(_data, s.Interactions).Chances(s.World, b, a).talk, 0f, "쿨다운은 지났다");
                Assert.AreEqual(2, Facts(s.World, MealTalk).Count, "하루 쌍 상한에 닿으면 없다");
            });
        }

        [Test]
        public void MealCompany_Talk_RaisesBothWaysAndCausePointsAtFacilityFact()
        {
            WithChances(1f, 0f, () =>
            {
                var s = Make(2);
                var (a, b) = (s.People[0], s.People[1]);
                var built = s.World.Log.Record(s.World.Clock.Tick, LogType.Economy, "FacilityBuilt", 3, null, textKey: "log.facility.Built", textArgs: new[] { "식당", "1" });
                s.Canteen.LastChangeFact = built.Id;
                float ab = s.World.Relations.Get(a.Id, b.Id).Affinity.Value, ba = s.World.Relations.Get(b.Id, a.Id).Affinity.Value;
                float tab = s.World.Relations.Get(a.Id, b.Id).Trust.Value, tba = s.World.Relations.Get(b.Id, a.Id).Trust.Value;

                Sit(s, a, TableA[0]);
                Sit(s, b, TableA[1]);
                var talk = Facts(s.World, MealTalk).Single();
                Assert.Greater(s.World.Relations.Get(a.Id, b.Id).Affinity.Value, ab, "호감 양쪽");
                Assert.Greater(s.World.Relations.Get(b.Id, a.Id).Affinity.Value, ba);
                Assert.Greater(s.World.Relations.Get(a.Id, b.Id).Trust.Value, tab, "신뢰 양쪽");
                Assert.Greater(s.World.Relations.Get(b.Id, a.Id).Trust.Value, tba);
                Assert.AreEqual(1, talk.Causes.Count);
                Assert.AreEqual(built.Id, talk.Causes[0].Entry, "원인 = 그 식당의 마지막 시설 사실");
                Assert.AreEqual(CauseKind.Trigger, talk.Causes[0].Kind);
            });
        }

        [Test]
        public void MealCompany_NoFacilityFact_NoCause()
        {
            WithChances(1f, 0f, () =>
            {
                var s = Make(2);
                Sit(s, s.People[0], TableA[0]);
                Sit(s, s.People[1], TableA[1]);
                Assert.AreEqual(0, Facts(s.World, MealTalk).Single().Causes.Count, "시설 사실이 없으면 원인 없음");
                Assert.IsNull(MealCompany.FacilityFact(s.World, "canteen"));
            });
        }

        [Test]
        public void MealCompany_HostilePair_CanGetFriction()
        {
            WithChances(0f, 1f, () =>
            {
                var s = Make(2, tables: 1);
                var (a, b) = (s.People[0], s.People[1]);
                s.World.Relations.Get(b.Id, a.Id).Affinity.SetInitial(FrictionBorder - 20f);
                Sit(s, a, TableA[0]);
                Sit(s, b, TableA[1]);
                var friction = Facts(s.World, InteractionIds.Friction).Single();
                Assert.AreEqual(b.Id, friction.Actors[0], "상대 호감이 낮은 쪽이 시작한다");
                Assert.AreEqual(a.Id, friction.Actors[1]);
                Assert.AreEqual(0, Facts(s.World, MealTalk).Count);
            });
            WithChances(0f, 1f, () =>
            {
                var s = Make(2);
                Sit(s, s.People[0], TableA[0]);
                Sit(s, s.People[1], TableA[1]);
                Assert.AreEqual(0, Facts(s.World, InteractionIds.Friction).Count, "근거(호감 ≤ frictionAffinityAtMost)가 없으면 마찰 없음");
            });
        }

        [Test]
        public void MealCompany_Talk_KeepsBothEatingAndUnbound()
        {
            WithChances(1f, 0f, () =>
            {
                var s = Make(2);
                var (a, b) = (s.People[0], s.People[1]);
                Sit(s, a, TableA[0]);
                Sit(s, b, TableA[1]);
                Assert.AreEqual(1, Facts(s.World, MealTalk).Count);
                foreach (var c in new[] { a, b })
                {
                    Assert.AreEqual(Activity.Eating, c.Activity, $"{c.Name}: 계속 먹는다");
                    Assert.IsFalse(c.Move.Moving, "걷지 않는다");
                    Assert.LessOrEqual(c.BusyUntilTick, s.World.Clock.Tick, "묶지 않는다");
                    Assert.AreEqual("L3_Eat", c.Action.Def.Id);
                    Assert.IsFalse(c.Action.Completed);
                }
            });
        }

        [Test]
        public void MealCompany_ReservedSeatGuests_NoMealTalk()
        {
            // 성주의 식탁(막힌 자리)에 앉은 손님 쌍은 함께 먹는 자리 판정을 받지 않는다: 식탁의 대화가 대신한다 (24.5, 05 5.4).
            WithChances(1f, 0f, () =>
            {
                var s = Make(4);
                var p = s.People;
                Sit(s, p[0], TableA[0]);                                     // 막기 전에 앉아 있던 사람(내쫓지 않는다)
                s.World.Map.Seats.Block(0, new OccasionId(1), new[] { p[0].Id, p[1].Id, p[2].Id });
                Sit(s, p[1], TableA[1]);
                Sit(s, p[2], TableA[2]);
                Assert.AreEqual(0, Facts(s.World, MealTalk).Count, "막힌 자리에서는 판정이 없다");
                Assert.AreEqual(0, Facts(s.World, InteractionIds.Friction).Count);

                // 비교: 다른 식탁(막히지 않음)에서는 그대로 돈다.
                Sit(s, p[3], TableB[0]);
                Sit(s, p[0], TableB[1]);
                Assert.AreEqual(1, Facts(s.World, MealTalk).Count, "막히지 않은 식탁은 그대로");
            });
        }

        [Test]
        public void MealCompany_MealTalk_NotInL7Draw()
        {
            var s = Make(2);
            var (a, b) = (s.People[0], s.People[1]);
            s.World.Relations.Get(a.Id, b.Id).Affinity.SetInitial(80f);
            Assert.AreEqual(0f, s.Interactions.TendencyWeight(s.World, a, b, _data.Interaction(MealTalk)), "L7 상호작용 뽑기의 가중치 0");
            Assert.Greater(s.Interactions.TendencyWeight(s.World, a, b, _data.Interaction(InteractionIds.Chat)), 0f, "비교: 잡담은 뽑힌다");
        }

        [Test]
        public void MealCompany_SameSeedTwice_SameFacts()
        {
            List<string> Run(ulong seed)
            {
                var s = Make(4, seed, tables: 1);
                var p = s.People;
                s.World.Relations.Get(p[3].Id, p[0].Id).Affinity.SetInitial(FrictionBorder - 30f);
                Sit(s, p[0], TableA[0]);
                Sit(s, p[1], TableA[1]);
                Sit(s, p[2], TableA[2]);
                Sit(s, p[3], TableA[3]);
                return s.World.Log.Permanent.Concat(s.World.Log.Volatile).OrderBy(e => e.Id.Value)
                    .Select(e => $"{e.Tick}:{e.SubType}:{string.Join(",", e.Actors.Select(x => x.Value))}:{e.LineId}").ToList();
            }
            WithChances(0.5f, 0.5f, () =>
            {
                var first = Run(11UL);
                Assert.IsTrue(first.Any(x => x.Contains(":" + MealTalk + ":") || x.Contains(":" + InteractionIds.Friction + ":")),
                    "판정이 실제로 이야기나 마찰을 낸다 (빈 목록끼리 같은 것이 아니다)");
                CollectionAssert.AreEqual(first, Run(11UL), "같은 시드 → 같은 사실");
            });
        }
    }
}
