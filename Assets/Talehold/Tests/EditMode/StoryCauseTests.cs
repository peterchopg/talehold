using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>문구와 원인 다듬기 (17.12, 2026-11-30): 조건 항의 원인(12.7 경로 E 표), 시간 문구, 조사.</summary>
    public class StoryCauseTests
    {
        static GameData _data;
        static int Hunger => NeedIds.All.ToList().IndexOf(NeedIds.Hunger);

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

        static List<SourceRef> Sources(World w, Dictionary<string, Character> roles, string expr)
        {
            var src = new List<SourceRef>();
            DslEvaluator.Test(DslParser.Parse(expr), new StoryletContext(w, _data, roles), src);
            return src;
        }

        [Test]
        public void QuietKindness_HungerIsExplainedByTheReceiversBrokeFact()
        {
            Only("quiet_kindness", () =>
            {
                var (w, cs) = Cast(301UL, 2);
                Character giver = cs[0], receiver = cs[1];
                var broke = w.Log.Record(w.Clock.Tick, LogType.Threshold, "Broke", 3, new[] { receiver.Id });
                At(w, 9, () =>
                {
                    giver.MoodFactors.Add(new MoodFactorDef { Id = "test_joy", Value = 20 }, w.Clock.Tick);
                    receiver.Needs[Hunger] = 20f;
                    giver.Needs[Hunger] = 90f;
                    w.Relations.Get(giver.Id, receiver.Id).Affinity.SetInitial(30f);
                });
                var story = Facts(w, "quiet_kindness").FirstOrDefault();
                Assert.IsNotNull(story, "굶주린 친구에게 먹을 것을 나눈다");
                Assert.IsTrue(story.Causes.Any(c => c.Entry == broke.Id), "'왜?' = 받는 쪽이 곤궁했다 (기록된 원인 없음이 아니다)");
            });
        }

        [Test]
        public void ConditionSources_FollowWhatTheComparisonAsksFor()
        {
            var (w, cs) = Cast(302UL, 2);
            Character a = cs[0], b = cs[1];
            var roles = new Dictionary<string, Character> { ["a"] = a, ["b"] = b };
            var broke = w.Log.Record(w.Clock.Tick, LogType.Threshold, "Broke", 3, new[] { a.Id });
            var together = w.Log.Record(w.Clock.Tick, LogType.StateChange, PassiveInteractionSystem.WorkedTogetherTrust, 1, new[] { a.Id, b.Id });
            a.Needs[Hunger] = 20f;
            w.Interactions.AddWorkedNear(a.Id, b.Id, 8);

            Assert.IsTrue(Sources(w, roles, "a.need.hunger <= 40").Any(s => s.Type == SourceType.Fact && s.Key == broke.Id.Value), "모자람 ← 곤궁");
            Assert.IsFalse(Sources(w, roles, "a.need.hunger >= 10").Any(s => s.Type == SourceType.Fact), "넉넉함을 묻는 비교에는 곤궁이 원인이 아니다");
            Assert.IsTrue(Sources(w, roles, "hoursWorkedNear(a, b) >= 6").Any(s => s.Type == SourceType.FactBasis && s.Key == together.Id.Value), "함께 일함 ← 그 사실");
            Assert.IsFalse(Sources(w, roles, "hoursWorkedNear(a, b) < 20").Any(s => s.Type == SourceType.FactBasis), "적음을 묻는 비교에는 원인이 아니다");

            var order = w.Log.Record(w.Clock.Tick, LogType.Command, "AssignJob", 3, new[] { a.Id });
            a.JobId = "farmer";
            a.JobChangeFact = order.Id;
            Assert.IsTrue(Sources(w, roles, "a.job != 'none'").Any(s => s.Type == SourceType.Command && s.Key == order.Id.Value), "직무 ← 맡긴 명령");
        }

        [Test]
        public void MotiveConditions_ReachTheStorysCauses()
        {
            Only("gossip", () =>
            {
                var (w, cs) = Cast(301UL, 3); // 303은 22.6 카드 줄기 뒤 화자가 "명예로움"이라 10시 전에 앙금이 풀린다
                Character speaker = cs[0], subject = cs[1], listener = cs[2];
                var social = new InteractionSystem(_data);
                social.ApplyOutcome(w, subject, speaker, _data.Interaction("insult"), true);
                social.ApplyOutcome(w, subject, speaker, _data.Interaction("insult"), true);
                var grudge = speaker.Motives.Find("grudge", subject.Id);
                Assert.IsNotNull(grudge);
                At(w, 10, () =>
                {
                    speaker.StressTrack.SetInitial(30f);
                    w.Relations.Get(speaker.Id, listener.Id).Affinity.SetInitial(25f);
                    w.Relations.Get(listener.Id, speaker.Id).Affinity.SetInitial(35f);
                    w.Relations.Get(listener.Id, subject.Id).Affinity.SetInitial(0f);
                });
                var story = Facts(w, "gossip").SingleOrDefault();
                Assert.IsNotNull(story, "뒷말");
                Assert.IsTrue(story.Causes.Any(c => c.Entry == grudge.CauseEntry), "뒷말의 원인 = 앙금을 만든 모욕 (동기 출처가 버려지지 않는다)");
            });
        }

        [Test]
        public void FriendshipToast_OnlyInTheEvening()
        {
            Only("friendship_toast", () =>
            {
                var (w, cs) = Cast(304UL, 2);
                Character host = cs[0], guest = cs[1];
                void Setup()
                {
                    host.MoodFactors.Add(new MoodFactorDef { Id = "test_joy", Value = 30 }, w.Clock.Tick);
                    w.Relations.Get(host.Id, guest.Id).Affinity.SetInitial(60f);
                    w.Relations.Get(guest.Id, host.Id).Affinity.SetInitial(60f);
                    w.Relations.Get(host.Id, guest.Id).Label = "friend";
                }
                At(w, 10, Setup);
                Assert.IsEmpty(Facts(w, "friendship_toast"), "낮에는 '저녁에 술잔'이 없다");
                At(w, 19, Setup);
                Assert.IsNotEmpty(Facts(w, "friendship_toast"), "저녁");
                Assert.IsFalse(_data.Strings.Get("story.victory_toast", "가", "나").Contains("저녁"), "승전 건배는 낮에도 나므로 '저녁'이라 하지 않는다");
            });
        }

        [Test]
        public void ArcStep_IsRecordedOnTheStoryFact()
        {
            Only("friendship_toast", () =>
            {
                var def = _data.Storylets.Single();
                def.Arc = new StoryArcDef { Id = "test_arc", Step = 2, Final = true };
                try
                {
                    var (w, cs) = Cast(304UL, 2);
                    Character host = cs[0], guest = cs[1];
                    At(w, 19, () =>
                    {
                        host.MoodFactors.Add(new MoodFactorDef { Id = "test_joy", Value = 30 }, w.Clock.Tick);
                        w.Relations.Get(host.Id, guest.Id).Affinity.SetInitial(60f);
                        w.Relations.Get(guest.Id, host.Id).Affinity.SetInitial(60f);
                        w.Relations.Get(host.Id, guest.Id).Label = "friend";
                    });
                    var story = Facts(w, "friendship_toast").Single();
                    Assert.AreEqual("test_arc", story.ArcId, "줄기 단계 사실은 줄기를 함께 기록한다 (12.9)");
                    Assert.AreEqual(2, story.ArcStep);
                    Assert.IsTrue(story.ArcFinal);
                    StringAssert.Contains(" arc test_arc 2", StateHasher.Dump(w), "줄기는 상태 해시에 든다");
                }
                finally { def.Arc = null; }
            });
        }

        [Test]
        public void LogStrings_HaveNoFixedParticleAfterANameOrNumber()
        {
            // strings/ko.json과 strings/ko/*.json 모두 본다 (07 7.12).
            var strings = Path.Combine(Application.streamingAssetsPath, "Data", "strings");
            var files = new List<string> { Path.Combine(strings, "ko.json") };
            var folder = Path.Combine(strings, "ko");
            if (Directory.Exists(folder)) files.AddRange(Directory.GetFiles(folder, "*.json"));
            var bad = new Regex(@"\{\d+\}(이\(가\)|을\(를\)|은\(는\)|와\(과\))");
            var hits = files.Where(File.Exists).SelectMany(File.ReadAllLines).Where(l => bad.IsMatch(l)).ToList();
            Assert.IsEmpty(hits, string.Join("\n", hits));
        }
    }
}
