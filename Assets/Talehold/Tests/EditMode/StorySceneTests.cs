using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using Talehold.View.Bubbles;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>이야기 장면과 말풍선 (17.13, 2026-11-30): 이야기가 몸과 머리 위로 보인다.</summary>
    public class StorySceneTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static IEnumerable<LogEntry> Facts(World w, string id) => w.Log.Permanent.Concat(w.Log.Volatile).Where(e => e.SubType == id);

        static void Only(string id, System.Action body)
        {
            var saved = _data.Storylets.ToList();
            float chance = _data.Balance.Storylets.HourlyChance;
            _data.Storylets.RemoveAll(s => s.Id != id);
            _data.Balance.Storylets.HourlyChance = 1f;
            try { body(); }
            finally
            {
                _data.Storylets.Clear();
                _data.Storylets.AddRange(saved);
                _data.Balance.Storylets.HourlyChance = chance;
            }
        }

        static (World w, List<Character> cs) Cast(ulong seed, int n)
        {
            var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var all = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            foreach (var c in all.Skip(n)) c.Status = CharacterStatus.Away;
            return (w, all.Take(n).ToList());
        }

        static void At(World w, int hour, System.Action setup)
        {
            long target = (long)hour * SimClock.MinutesPerHour % SimClock.MinutesPerDay;
            while ((w.Clock.Tick + 1) % SimClock.MinutesPerDay != target) w.Tick();
            setup();
            w.Tick();
        }

        static void HeartToHeartReady(World w, Character a, Character b)
        {
            w.Relations.Get(a.Id, b.Id).Affinity.SetInitial(60f);
            w.Relations.Get(b.Id, a.Id).Affinity.SetInitial(60f);
            w.Relations.Get(a.Id, b.Id).Trust.SetInitial(60f);
            w.Relations.Get(b.Id, a.Id).Trust.SetInitial(60f);
            a.StressTrack.SetInitial(50f);
            b.StressTrack.SetInitial(50f);
        }

        [Test]
        public void SceneActions_AreNeverPickedByScore()
        {
            var scene = _data.Actions.Where(a => a.Category == ActionCategories.Scene).Select(a => a.Id).ToList();
            Assert.That(scene.Count, Is.GreaterThanOrEqualTo(10));
            CollectionAssert.IsEmpty(new DecisionSystem(_data).Candidates.Select(a => a.Id).Intersect(scene), "장면 행동은 이야기만 시킨다");
            foreach (var s in _data.Storylets)
                foreach (var sc in s.Scene)
                    Assert.IsTrue(scene.Contains(sc.Action), $"{s.Id}: {sc.Action}");
        }

        [Test]
        public void HeartToHeart_TheTellerWalksOverAndTheListenerStays()
        {
            Only("heart_to_heart", () =>
            {
                var (w, cs) = Cast(401UL, 2);
                At(w, 15, () => { HeartToHeartReady(w, cs[0], cs[1]); foreach (var c in cs) c.Activity = Activity.Idle; });
                var story = Facts(w, "heart_to_heart").FirstOrDefault();
                Assert.IsNotNull(story, "속 얘기");
                var teller = w.Characters.Get(story.Actors[0]);
                var listener = w.Characters.Get(story.Actors[1]);
                Assert.AreEqual("S1_SceneTalk", teller.Action.Def.Id, "털어놓는 쪽이 다가가 말한다");
                Assert.AreEqual(listener.Id, teller.Action.Target);
                Assert.AreEqual("S2_SceneListen", listener.Action.Def.Id, "듣는 쪽은 그 자리에서 듣는다");
                Assert.AreEqual(story.Id, teller.Action.DecisionFact, "'지금 하는 일 · 왜?' = 그 이야기");
            });
        }

        [Test]
        public void ScenesSkipWhenSomeoneIsAsleep_ButWakeScenesWakeThem()
        {
            var (w, cs) = Cast(402UL, 2);
            var heart = _data.Storylets.Single(s => s.Id == "heart_to_heart");
            var roles = new Dictionary<string, Character> { [heart.Roles[0].Name] = cs[0], [heart.Roles[1].Name] = cs[1] };
            var fact = w.Log.Record(w.Clock.Tick, LogType.Storylet, heart.Id, 3, new[] { cs[0].Id, cs[1].Id });
            cs[1].Activity = Activity.Sleeping;
            string before = cs[0].Action?.Def.Id;
            Assert.IsFalse(Talehold.Sim.Events.StoryScenes.Play(w, _data, heart, roles, fact.Id), "듣는 사람이 자면 장면 없음");
            Assert.AreEqual(before, cs[0].Action?.Def.Id, "말하는 쪽도 움직이지 않는다 (한 사람만 움직이면 장면이 깨진다)");

            var sneak = _data.Storylets.Single(s => s.Id == "sneak_food");
            cs[0].Activity = Activity.Sleeping;
            var f2 = w.Log.Record(w.Clock.Tick, LogType.Storylet, sneak.Id, 3, new[] { cs[0].Id });
            Assert.IsTrue(Talehold.Sim.Events.StoryScenes.Play(w, _data, sneak, new Dictionary<string, Character> { [sneak.Roles[0].Name] = cs[0] }, f2.Id), "몰래 먹기는 일어나서 간다");
            Assert.AreEqual("S10_SceneSneakEat", cs[0].Action.Def.Id);
            Assert.AreEqual("storehouse", cs[0].Action.Def.Exec.Place, "곳간으로");
        }

        [Test]
        public void BattleScenes_WaitForLife_AndExpire()
        {
            var (w, cs) = Cast(405UL, 2);
            var thanks = _data.Storylets.Single(s => s.Id == "thanks_gift");
            var roles = new Dictionary<string, Character> { [thanks.Roles[0].Name] = cs[0], [thanks.Roles[1].Name] = cs[1] };
            var f = w.Log.Record(w.Clock.Tick, LogType.Storylet, thanks.Id, 3, new[] { cs[0].Id, cs[1].Id });
            var pending = new Talehold.Sim.Events.StoryScenes.Pending();
            pending.Add(thanks, roles, f.Id, w.Clock.Tick + 60);
            pending.Flush(w, _data, false);
            Assert.AreEqual(1, pending.Count, "전투 중에는 기다린다");
            pending.Flush(w, _data, true);
            Assert.AreEqual(0, pending.Count);
            Assert.AreEqual("S12_SceneHandOver", cs[1].Action.Def.Id, "생활로 돌아오면 구해진 사람이 건넨다");
            Assert.AreEqual(f.Id, cs[1].Action.DecisionFact);

            var nightmare = _data.Storylets.Single(s => s.Id == "nightmare");
            string before = cs[0].Action.Def.Id;
            pending.Add(nightmare, new Dictionary<string, Character> { [nightmare.Roles[0].Name] = cs[0] }, f.Id, w.Clock.Tick - 1);
            pending.Flush(w, _data, true);
            Assert.AreEqual(before, cs[0].Action.Def.Id, "기한이 지난 장면은 버린다");
        }

        [Test]
        public void ScenesWaitForInteractionsAndSkipOutsideLife()
        {
            var (w, cs) = Cast(403UL, 1);
            var nightmare = _data.Storylets.Single(s => s.Id == "nightmare");
            var roles = new Dictionary<string, Character> { [nightmare.Roles[0].Name] = cs[0] };
            var f = w.Log.Record(w.Clock.Tick, LogType.Storylet, nightmare.Id, 3, new[] { cs[0].Id });
            cs[0].BusyUntilTick = w.Clock.Tick + 30;
            Assert.IsFalse(Talehold.Sim.Events.StoryScenes.Play(w, _data, nightmare, roles, f.Id), "상호작용 중이면 끼어들지 않는다");
            cs[0].BusyUntilTick = -1;
            cs[0].Injury = InjuryLevel.Severe;
            Assert.IsFalse(Talehold.Sim.Events.StoryScenes.Play(w, _data, nightmare, roles, f.Id), "중상이면 움직이지 않는다");
        }

        [Test]
        public void Bubbles_EveryStoryWithASceneHasALine_AndTheRightSpeaker()
        {
            var facts = _data.Balance.Bubbles.Facts;
            foreach (var s in _data.Storylets.Where(s => s.Scene.Count > 0))
            {
                Assert.IsTrue(facts.ContainsKey(s.TextKey), s.Id + " 말풍선 규칙");
                Assert.IsTrue(_data.Strings.Has(facts[s.TextKey].LineKey), s.Id + " 대사");
            }
            var (w, cs) = Cast(404UL, 2);
            var e = w.Log.Record(w.Clock.Tick, LogType.Storylet, "insult_brooding", 3, new[] { cs[0].Id, cs[1].Id },
                textKey: "story.insult_brooding", textArgs: new[] { "가론", "브론" });
            var bubble = BubbleLayout.FactBubble(_data, e);
            Assert.IsNotNull(bubble);
            Assert.AreEqual(1, BubbleLayout.SpeakerIndex(bubble.Value.rule, e), "곱씹는 쪽(모욕당한 사람) 머리 위");
            StringAssert.Contains("가론", bubble.Value.text, "누구의 말을 곱씹는지");
        }
    }
}
