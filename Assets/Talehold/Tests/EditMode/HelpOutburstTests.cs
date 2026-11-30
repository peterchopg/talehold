using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>04 4.6 단계 9a: 대상 선택기 help·outburst, 돕기·폭발 실행, 주먹다짐 경상 (05 5.3.1).</summary>
    public class HelpOutburstTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>주민 두 명(a, b)만 남기고 b를 a에서 dist칸 떨어진 걸을 수 있는 칸에 둔다. 시계는 hour시.</summary>
        static (World world, Character a, Character b) Pair(int dist, int hour, ulong seed = 11)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var a = world.Characters.All[0];
            var b = world.Characters.All[1];
            foreach (var other in world.Characters.All.Skip(2)) other.Status = CharacterStatus.Away;
            while (world.Clock.Hour != hour) world.Clock.Advance();
            b.Position = WalkableAt(world, a.Position, dist);
            return (world, a, b);
        }

        static Tile WalkableAt(World world, Tile from, int dist)
        {
            foreach (var t in new[] { new Tile(from.X + dist, from.Y), new Tile(from.X - dist, from.Y), new Tile(from.X, from.Y + dist), new Tile(from.X, from.Y - dist) })
                if (world.Map.Grid.InBounds(t) && world.Map.Grid.IsWalkable(t) && world.Map.Pathfinder.FindPath(from, t) != null) return t;
            Assert.Fail("걸을 수 있는 칸이 없다");
            return from;
        }

        static void FillNeeds(Character c)
        {
            for (int i = 0; i < c.Needs.Length; i++) c.Needs[i] = Character.NeedMax;
        }

        // ---------- 대상 선택기 ----------

        [Test]
        public void HelpSelector_PicksInjuredInRadius_AndRespectsCooldown()
        {
            var (world, a, b) = Pair(3, 19);
            var targets = _data.Balance.Ai.Targets;
            Assert.IsNull(TargetSelection.Help(world, a, targets).target, "다친 사람이 없으면 대상이 없다");

            Aftermath.Injure(world, _data, b, InjuryLevel.Severe);
            var (t, need, distance) = TargetSelection.Help(world, a, targets);
            Assert.AreEqual(b.Id, t.Id);
            Assert.AreEqual(2f / 3f, need, 1e-4f, "중상 = 2/3");
            Assert.Greater(distance, 0f);
            Assert.AreEqual(1, TargetSelection.HelpCount(world, a, targets));

            var help = _data.Interaction("help");
            world.Interactions.Record(a.Id, b.Id, help.Id, world.Clock.Tick);
            Assert.IsNull(TargetSelection.Help(world, a, targets, help).target, "쿨다운 동안은 같은 사람을 또 돌보지 않는다");

            b.Position = WalkableAt(world, a.Position, (int)targets.HelpRadius + 6);
            Assert.AreEqual(0, TargetSelection.HelpCount(world, a, targets), "반경 밖 부상자는 세지 않는다");
        }

        [Test]
        public void OutburstSelector_PicksLowestAffinityNearby()
        {
            var (world, a, b) = Pair(2, 10);
            var c = world.Characters.All[2];
            c.Status = CharacterStatus.Active;
            c.Position = WalkableAt(world, a.Position, 3);
            var targets = _data.Balance.Ai.Targets;
            var fact = world.Log.Record(world.Clock.Tick, LogType.Interaction, "test", 1, new[] { a.Id });
            world.Relations.Get(a.Id, b.Id).AddAffinity(fact.Id, 30f, world.Clock.Tick);
            world.Relations.Get(a.Id, c.Id).AddAffinity(fact.Id, -40f, world.Clock.Tick);
            var (t, affinity) = TargetSelection.Outburst(world, a, targets);
            Assert.AreEqual(c.Id, t.Id, "가장 싫은 사람에게 터뜨린다");
            Assert.Less(affinity, 0.5f);
        }

        // ---------- 실행 (4.16 단계 9 완료 기준) ----------

        [Test]
        public void KindResident_WalksToInjuredFriendAndHelps()
        {
            var (world, a, b) = Pair(5, 19, 13); // 다른 시드에서는 병사 직무가 돌봄(L8) 대신 치료(L10)로 간다
            a.Traits.Clear();
            a.Traits.Add("kind");
            FillNeeds(a);
            var bond = world.Log.Record(world.Clock.Tick, LogType.Interaction, "test", 1, new[] { a.Id, b.Id });
            world.Relations.Get(a.Id, b.Id).AddAffinity(bond.Id, 50f, world.Clock.Tick);
            var injury = Aftermath.Injure(world, _data, b, InjuryLevel.Severe);
            float trustBefore = world.Relations.Get(b.Id, a.Id).Trust.Value;

            LogEntry helped = null;
            for (int i = 0; i < 120 && helped == null; i++)
            {
                world.Tick();
                helped = world.Log.Volatile.Concat(world.Log.Permanent)
                    .FirstOrDefault(e => e.Type == LogType.Interaction && e.SubType == "help");
            }
            Assert.IsNotNull(helped, "다정한 주민은 2시간 안에 다친 친구를 돌본다");
            CollectionAssert.AreEqual(new[] { a.Id, b.Id }, helped.Actors);
            Assert.Greater(world.Relations.Get(b.Id, a.Id).Trust.Value, trustBefore, "돌봄 받은 사람의 신뢰가 오른다");
            Assert.IsTrue(b.Memories.About(a.Id).Any(m => m.Type == "Comforted"));
        }

        [Test]
        public void StressedSharpTongue_LashesOutAtNeighbor_WithDecisionAsCause()
        {
            // 자유 시간(19시)에 곁에 싫은 사람이 있는 스트레스 95 독설가
            var (world, a, b) = Pair(2, 19);
            a.Traits.Clear();
            a.Traits.Add("sharp_tongue");
            FillNeeds(a);
            var fact = world.Log.Record(world.Clock.Tick, LogType.Interaction, "test", 1, new[] { a.Id });
            a.StressTrack.Change(fact.Id, 95f - a.Stress, world.Clock.Tick);
            world.Relations.Get(a.Id, b.Id).AddAffinity(fact.Id, -40f, world.Clock.Tick);
            a.MoodFactors.Add(_data.MoodFactors.First(m => m.Id == "insulted"), world.Clock.Tick, 1f, 0, fact.Id); // 마음의 짐 (17.2 N1)

            var trace = new DecisionSystem(_data).Decide(world, a, StartReason.Initial);
            Assert.AreEqual("X3_Outburst", trace.Chosen.ActionId, "스트레스 95 독설가는 폭발을 고른다");
            Assert.AreEqual(b.Id, trace.Chosen.Target);
            var decision = a.Action.DecisionFact;
            Assert.AreNotEqual(0, decision.Value, "폭발은 의미 있는 결정 사실을 남긴다");

            float stressBefore = a.Stress;
            LogEntry outburst = null;
            for (int i = 0; i < 60 && outburst == null; i++)
            {
                world.Tick();
                outburst = world.Log.Volatile.Concat(world.Log.Permanent)
                    .FirstOrDefault(e => e.Type == LogType.Interaction && e.SubType == "outburst");
            }
            Assert.IsNotNull(outburst, "근처 주민에게 폭발한다");
            Assert.IsTrue(outburst.Causes.Any(cause => cause.Entry == decision), "폭발 사실의 원인은 폭발 결정 사실 (P1)");
            Assert.Less(a.Stress, stressBefore, "터뜨리고 나면 스트레스가 내려간다");
            Assert.IsTrue(b.Memories.About(a.Id).Any(m => m.Type == "Insulted"));
        }

        // ---------- 주먹다짐 경상 (05 5.3.1) ----------

        [Test]
        public void Brawl_InjuresEachSideAboutFortyPercent_WithBrawlAsCause()
        {
            var (world, a, b) = Pair(1, 10);
            var brawl = _data.Interaction("brawl");
            var system = new InteractionSystem(_data);
            int injured = 0, trials = 300;
            for (int i = 0; i < trials; i++)
            {
                a.Injury = InjuryLevel.None;
                b.Injury = InjuryLevel.None;
                var fact = system.ApplyOutcome(world, a, b, brawl, true);
                foreach (var c in new[] { a, b })
                {
                    if (c.Injury == InjuryLevel.None) continue;
                    Assert.AreEqual(InjuryLevel.Light, c.Injury, "주먹다짐은 경상까지만");
                    injured++;
                }
                if (i == 0 && (a.Injury != InjuryLevel.None || b.Injury != InjuryLevel.None))
                {
                    var hurt = world.Log.Volatile.Concat(world.Log.Permanent).Last(e => e.SubType == "InjuryLight");
                    Assert.IsTrue(hurt.Causes.Any(cause => cause.Entry == fact.Id), "부상의 원인은 주먹다짐 사실");
                }
            }
            float rate = injured / (2f * trials);
            Assert.That(rate, Is.InRange(0.3f, 0.5f), $"경상 비율 {rate:0.00} (기대 0.4)");
        }

        [Test]
        public void SevereInjury_IsNotDowngradedByBrawl()
        {
            var (world, a, b) = Pair(1, 10);
            Aftermath.Injure(world, _data, a, InjuryLevel.Severe);
            var system = new InteractionSystem(_data);
            for (int i = 0; i < 30; i++) system.ApplyOutcome(world, a, b, _data.Interaction("brawl"), true);
            Assert.AreEqual(InjuryLevel.Severe, a.Injury);
        }
    }
}
