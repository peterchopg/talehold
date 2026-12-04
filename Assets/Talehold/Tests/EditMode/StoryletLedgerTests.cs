using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>스토리렛 장부는 World의 상태이고 상태 해시에 든다 (05 5.7, 08 8.5, 2026-12-05).</summary>
    public class StoryletLedgerTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>시스템 없이 만든 빈 세계. 같은 시드면 덤프가 같다.</summary>
        static World Bare() => new World(7UL);

        static string Hash(World w) => StateHasher.HashText(w);

        [Test]
        public void StateHash_EmptyLedger_DumpUnchangedFromBefore()
        {
            var w = Bare();
            // 이 변경(장부를 해시에 넣기) 바로 전 커밋 b1ac98c에서 빠른 고리로 잰 빈 세계(시드 7)의 해시
            Assert.AreEqual("03b242b58c47d7ac", Hash(w), "장부가 비어 있으면 덤프가 예전과 같다");
            StringAssert.DoesNotContain("storylet ", StateHasher.Dump(w));
        }

        [Test]
        public void StateHash_FiredChanges_HashChanges()
        {
            var a = Bare();
            var b = Bare();
            b.StoryletLedger.MarkFired("welcome", 360);
            Assert.AreNotEqual(Hash(a), Hash(b), "발생 기록");
            var c = Bare();
            c.StoryletLedger.MarkFired("welcome", 361);
            Assert.AreNotEqual(Hash(b), Hash(c), "마지막 발생 시각");
        }

        [Test]
        public void StateHash_RoleCooldownChanges_HashChanges()
        {
            var a = Bare();
            var b = Bare();
            b.StoryletLedger.SetRoleCooldown("gossip", 3, 600);
            Assert.AreNotEqual(Hash(a), Hash(b), "배역 쿨다운");
            var c = Bare();
            c.StoryletLedger.SetRoleCooldown("gossip", 4, 600);
            Assert.AreNotEqual(Hash(b), Hash(c), "쿨다운을 받은 사람");
        }

        [Test]
        public void StateHash_PendingFactChanges_HashChanges()
        {
            var a = Bare();
            var b = Bare();
            var fa = a.Log.Record(0, LogType.Interaction, "Argument", 2, null);
            var fb = b.Log.Record(0, LogType.Interaction, "Argument", 2, null);
            Assert.AreEqual(Hash(a), Hash(b));
            b.StoryletLedger.EnqueueFact(fb, 0);
            Assert.AreNotEqual(Hash(a), Hash(b), "대기 중인 계기 사실");
            a.StoryletLedger.EnqueueFact(fa, 1);
            Assert.AreNotEqual(Hash(a), Hash(b), "대기 사실의 깊이");
        }

        [Test]
        public void StateHash_PendingSceneChanges_HashChanges()
        {
            var a = Bare();
            var b = Bare();
            var def = new StoryletDef { Id = "thanks_gift" };
            var ca = new Character(a.Ids.NextCharacter(), "t", "T", "human", "adult");
            var cb = new Character(b.Ids.NextCharacter(), "t", "T", "human", "adult");
            var fa = a.Log.Record(0, LogType.Storylet, def.Id, 3, new[] { ca.Id });
            var fb = b.Log.Record(0, LogType.Storylet, def.Id, 3, new[] { cb.Id });
            Assert.AreEqual(Hash(a), Hash(b));
            b.StoryletLedger.Scenes.Add(def, new Dictionary<string, Character> { ["giver"] = cb }, fb.Id, 120);
            Assert.AreNotEqual(Hash(a), Hash(b), "대기 중인 장면");
            a.StoryletLedger.Scenes.Add(def, new Dictionary<string, Character> { ["giver"] = ca }, fa.Id, 121);
            Assert.AreNotEqual(Hash(a), Hash(b), "장면의 기한");
        }

        [Test]
        public void StateHash_SameContentDifferentOrder_SameHash()
        {
            var a = Bare();
            a.StoryletLedger.MarkFired("b_story", 100);
            a.StoryletLedger.MarkFired("a_story", 200);
            a.StoryletLedger.SetRoleCooldown("b_story", 5, 100);
            a.StoryletLedger.SetRoleCooldown("a_story", 9, 200);
            a.StoryletLedger.SetRoleCooldown("a_story", 2, 300);

            var b = Bare();
            b.StoryletLedger.SetRoleCooldown("a_story", 2, 300);
            b.StoryletLedger.SetRoleCooldown("a_story", 9, 200);
            b.StoryletLedger.SetRoleCooldown("b_story", 5, 100);
            b.StoryletLedger.MarkFired("a_story", 200);
            b.StoryletLedger.MarkFired("b_story", 100);

            Assert.AreEqual(Hash(a), Hash(b), "집합과 사전은 정렬해서 넣는다");
            Assert.AreEqual(StateHasher.Dump(a), StateHasher.Dump(b));
        }

        [Test]
        public void StateHash_SameSeedTwiceWithStorylets_SameHash()
        {
            World Run()
            {
                var w = NewRun.Create(_data, 18UL, "first_winter", RunPhase.Life, "demo", new RunOptions { Tutorial = true });
                for (int i = 0; i < 2 * SimClock.MinutesPerDay; i++) w.Tick();
                return w;
            }
            var a = Run();
            var b = Run();
            StringAssert.Contains("storylet fired ", StateHasher.Dump(a), "스토리렛이 실제로 발생한 판");
            Assert.AreEqual(Hash(a), Hash(b));
        }

        [Test]
        public void StateHash_SaveLoad_MatchesUninterruptedRunWithLedger()
        {
            var a = NewRun.Create(_data, 18UL, "first_winter", RunPhase.Life, "demo", new RunOptions { Tutorial = true });
            for (int i = 0; i < 2 * SimClock.MinutesPerDay; i++) a.Tick();
            StringAssert.Contains("storylet fired ", StateHasher.Dump(a), "장부가 비어 있지 않은 판을 저장한다");
            var json = SaveSerializer.ToJson(SaveBuilder.Build(a, _data, 1.0));
            var b = SaveBuilder.Load(_data, SaveSerializer.FromJson(json));
            Assert.AreEqual(StateHasher.Dump(a), StateHasher.Dump(b), "불러온 판의 장부가 끊지 않은 판과 같다");
            for (int i = 0; i < SimClock.MinutesPerDay; i++) { a.Tick(); b.Tick(); }
            Assert.AreEqual(Hash(a), Hash(b), "이어 돌려도 같다");
        }
    }
}
