using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class FortressMetricsTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>종족을 지정한 주민들, 관계 호감 0·신뢰 10·존경 10, 라벨 없음.</summary>
        static (World w, List<Character> p, RelationSystem rel) Fortress(params string[] races)
        {
            var w = new World(1UL, 8 * SimClock.MinutesPerHour, RunPhase.Life, _data.Balance.Log);
            var people = new List<Character>();
            foreach (var race in races)
            {
                var c = new Character(w.Ids.NextCharacter(), "t", "F" + people.Count, race, "adult", _data.Balance.Log);
                w.Characters.Add(c);
                people.Add(c);
            }
            var rel = new RelationSystem(_data);
            rel.CreateFirstImpressions(w);
            foreach (var r in w.Relations.All)
            {
                r.Affinity.SetInitial(0f);
                r.Trust.SetInitial(10f);
                r.Respect.SetInitial(10f);
                rel.RefreshLabel(w, r);
            }
            return (w, people, rel);
        }

        static string Race(int i) => _data.Races[i % _data.Races.Count].Id;

        [Test]
        public void MoodAndSupportAverageActiveResidentsOnly()
        {
            var (w, p, _) = Fortress(Race(0), Race(0), Race(0));

            p[0].Mood = 10; p[1].Mood = -4; p[2].Mood = 50;
            p[0].LoyaltyTrack.SetInitial(80f); p[1].LoyaltyTrack.SetInitial(40f); p[2].LoyaltyTrack.SetInitial(0f);
            p[2].Status = CharacterStatus.Away;
            new FortressMetricsSystem(_data).Compute(w);
            Assert.AreEqual(3f, w.Metrics.Mood, 1e-4, "Active만: (10 − 4) / 2");
            Assert.AreEqual(60f, w.Metrics.Support, 1e-4);
            Assert.AreEqual(w.Clock.Tick, w.Metrics.ComputedTick);
        }

        [Test]
        public void CohesionCountsDirectedFriendPairs()
        {
            var (w, p, rel) = Fortress(Race(0), Race(0), Race(0));
            var sys = new FortressMetricsSystem(_data);
            sys.Compute(w);
            Assert.AreEqual(0f, w.Metrics.Cohesion, "친구 없음");

            var f = w.Log.Record(0, LogType.Interaction, "seed", 1, null);
            var friend = _data.Balance.Relations.Labels.First(l => l.Id == "friend");
            var ab = w.Relations.Get(p[0].Id, p[1].Id);
            ab.AddAffinity(f.Id, friend.Affinity[0].Value + 5f, 0);
            ab.AddTrust(f.Id, friend.Trust[0].Value + 5f, 0);
            rel.RefreshLabel(w, ab);
            Assert.AreEqual("friend", ab.Label);
            sys.Compute(w);
            Assert.AreEqual(100f / 6f, w.Metrics.Cohesion, 1e-3, "방향 쌍 6개 중 1개 (A→B만, B→A는 따로)");
            CollectionAssert.AreEqual(new[] { ab }, sys.CohesionPairs(w).ToList(), "[왜?]가 따라갈 구성 요소");
        }

        [Test]
        public void RaceTensionIsNegatedMixedAffinityAverage()
        {
            Assume.That(_data.Races.Count >= 2, "종족이 둘 이상 필요");
            var (w, p, _) = Fortress(Race(0), Race(0), Race(1));
            var sys = new FortressMetricsSystem(_data);
            var f = w.Log.Record(0, LogType.Interaction, "seed", 1, null);
            w.Relations.Get(p[0].Id, p[2].Id).AddAffinity(f.Id, -40f, 0);
            w.Relations.Get(p[2].Id, p[1].Id).AddAffinity(f.Id, -20f, 0);
            w.Relations.Get(p[0].Id, p[1].Id).AddAffinity(f.Id, -90f, 0); // 같은 종족: 세지 않음
            sys.Compute(w);
            Assert.AreEqual(4, FortressMetricsSystem.RaceTensionPairs(w).Count(), "서로 다른 종족 방향 쌍 4개");
            Assert.AreEqual(15f, w.Metrics.RaceTension, 1e-4, "(−40 − 20 + 0 + 0) / 4 × −1");

            var (w2, _, _) = Fortress(Race(0), Race(0));
            sys.Compute(w2);
            Assert.AreEqual(0f, w2.Metrics.RaceTension, "다른 종족 쌍이 없으면 0");
        }

        [Test]
        public void EmptyFortressIsZero()
        {
            var w = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            new FortressMetricsSystem(_data).Compute(w);
            Assert.AreEqual(0f, w.Metrics.Mood);
            Assert.AreEqual(0f, w.Metrics.Cohesion);
            Assert.AreEqual(0f, w.Metrics.Support);
            Assert.AreEqual(0f, w.Metrics.RaceTension);
        }

        [Test]
        public void Run_CachedOnTheHourAndStableBetween()
        {
            var world = NewRun.Create(_data, 4UL, "first_winter", RunPhase.Life);
            Assert.AreEqual(world.Clock.Tick, world.Metrics.ComputedTick, "런 시작 때 한 번 계산");
            for (int i = 0; i < 3 * SimClock.MinutesPerHour + 30; i++)
            {
                world.Tick();
                if (world.Clock.Minute == 0) Assert.AreEqual(world.Clock.Tick, world.Metrics.ComputedTick, "정시마다 다시 계산");
                else Assert.Less(world.Metrics.ComputedTick, world.Clock.Tick, "정시 사이에는 캐시");
            }
            var expected = world.Metrics.Support;
            Assert.AreEqual((float)FortressMetricsSystem.Active(world).Average(c => (double)c.Loyalty), expected, 1.0f,
                "캐시는 직전 정시의 공식 값 (그 뒤 30분 변화는 작다)");
        }

        [Test]
        public void Validator_CatchesUnknownCohesionLabel()
        {
            var labels = _data.Balance.Relations.CohesionLabels;
            _data.Balance.Relations.CohesionLabels = new List<string> { "soulmate" };
            var errors = new List<DataError>();
            try
            {
                Validator.Validate(new GameData { Balance = _data.Balance, Traits = _data.Traits, MoodFactors = _data.MoodFactors, Skills = _data.Skills }, errors);
            }
            finally { _data.Balance.Relations.CohesionLabels = labels; }
            StringAssert.Contains("soulmate", string.Join("\n", errors));
        }
    }
}
