using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>시설 열림 (23.5, 23.10 단계 3): 네 종류 조건, 06:00 판정, 원인.</summary>
    public class FacilityUnlockTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld(ulong seed = 41UL) => NewRun.Create(_data, seed, "first_winter", RunPhase.Life);

        static System.Collections.Generic.List<LogEntry> Unlocks(World w, string facility = null) =>
            w.Log.Permanent.Concat(w.Log.Volatile).Where(e => e.SubType == FacilityUnlockSystem.UnlockedKind
                && (facility == null || e.TextArgs.Contains(FacilityOrders.PlaceName(_data, facility)))).ToList();

        /// <summary>그 시설을 다시 잠그고, 사람으로 채워지는 조건(관심·기술)을 아무도 못 채우게 한다.</summary>
        static void Relock(World w, string id)
        {
            var e = w.Map.Facilities.Find(id);
            e.Unlocked = false;
            foreach (var u in e.Def.Unlock.Where(u => u.Skill != null))
                foreach (var c in w.Characters.All)
                {
                    var s = c.Skill(u.Skill);
                    if (s == null) continue;
                    s.Level = 0;
                    s.Interest = InterestLevel.None;
                }
        }

        /// <summary>다음 열림 판정(06:00)이 끝날 때까지.</summary>
        static void RunPastNextCheck(World w, System.Action beforeCheck = null)
        {
            int at = _data.Balance.Facilities.UnlockHour * SimClock.MinutesPerHour;
            long start = w.Clock.Tick;
            do
            {
                if (w.Clock.MinuteOfDay == at - 1) beforeCheck?.Invoke();
                w.Tick();
            } while (w.Clock.Tick <= start + 1 || w.Clock.MinuteOfDay != at + 1);
        }

        [Test]
        public void StartEvaluation_UnlocksOnlyWhatResidentsAlreadyJustify()
        {
            foreach (ulong seed in new ulong[] { 1, 2, 3, 41 })
            {
                var w = NewWorld(seed);
                var people = w.Characters.All.ToList();
                foreach (var e in w.Map.Facilities.All.Where(e => e.Def.Start == FacilityStarts.Locked))
                {
                    bool justified = e.Def.Unlock.Any(u =>
                        (u.Type == UnlockTypes.Interest && people.Count(c => (int)(c.Skill(u.Skill)?.Interest ?? 0) >= u.Min) >= u.Count) ||
                        (u.Type == UnlockTypes.Skill && people.Count(c => (c.Skill(u.Skill)?.Level ?? 0) >= u.Min) >= u.Count));
                    Assert.AreEqual(justified, e.Unlocked, $"seed {seed} {e.Def.Id}");
                    if (e.Unlocked)
                    {
                        var fact = Unlocks(w, e.Def.Id).Single();
                        Assert.AreEqual(1, fact.Actors.Count, "열게 한 사람이 주어");
                    }
                }
            }
        }

        [Test]
        public void FactCondition_UnlocksAtSixWithThatFactAsCause()
        {
            var w = NewWorld();
            Relock(w, "infirmary");
            var injury = w.Log.Record(w.Clock.Tick, Talehold.Sim.Log.LogType.StateChange, "InjuryLight", 3, new[] { w.Characters.All[0].Id }, null);
            Assert.IsFalse(w.Map.Facilities.Find("infirmary").Unlocked, "06:00 전에는 열리지 않는다");
            RunPastNextCheck(w);
            Assert.IsTrue(w.Map.Facilities.Find("infirmary").Unlocked);
            var fact = Unlocks(w, "infirmary").Last();
            Assert.AreEqual(injury.Id, fact.Causes.Single().Entry);
            Assert.AreNotEqual("err.facility_locked", FacilityOrders.Check(w, "infirmary", true));
        }

        [Test]
        public void InterestCondition_NamesThePerson()
        {
            var w = NewWorld();
            Relock(w, "workshop");
            var u = w.Map.Facilities.Find("workshop").Def.Unlock.First(x => x.Type == UnlockTypes.Interest);
            var people = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            for (int i = 0; i < u.Count; i++) people[people.Count - u.Count + i].Skill(u.Skill).Interest = (InterestLevel)(int)u.Min;
            var who = people.Last(); // ID 순으로 count번째 = 마지막
            RunPastNextCheck(w);
            Assert.IsTrue(w.Map.Facilities.Find("workshop").Unlocked);
            var fact = Unlocks(w, "workshop").Last();
            CollectionAssert.AreEqual(new[] { who.Id }, fact.Actors);
            StringAssert.Contains(who.Name, string.Join(" ", fact.TextArgs));
        }

        [Test]
        public void SkillCondition_NeedsEnoughPeople()
        {
            var w = NewWorld();
            Relock(w, "barracks");
            var u = w.Map.Facilities.Find("barracks").Def.Unlock.First(x => x.Type == UnlockTypes.Skill);
            var people = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            for (int i = 0; i < u.Count - 1; i++) people[i].Skill(u.Skill).Level = (int)u.Min;
            RunPastNextCheck(w);
            Assert.IsFalse(w.Map.Facilities.Find("barracks").Unlocked, "한 명 모자라면 닫혀 있다");
            people[u.Count - 1].Skill(u.Skill).Level = (int)u.Min;
            RunPastNextCheck(w);
            Assert.IsTrue(w.Map.Facilities.Find("barracks").Unlocked);
        }

        [Test]
        public void MetricCondition_NeedsConsecutiveDays()
        {
            var w = NewWorld();
            Relock(w, "shrine");
            var u = w.Map.Facilities.Find("shrine").Def.Unlock.First(x => x.Type == UnlockTypes.Metric);
            void Stress() { foreach (var c in w.Characters.All) c.StressTrack.SetInitial(u.Min + 10f); }
            for (int day = 1; day < u.Days; day++)
            {
                RunPastNextCheck(w, Stress);
                Assert.IsFalse(w.Map.Facilities.Find("shrine").Unlocked, $"{day}일째는 아직");
            }
            RunPastNextCheck(w, Stress);
            Assert.IsTrue(w.Map.Facilities.Find("shrine").Unlocked);
        }

        /// <summary>사당은 죽음 사실 셋을 합쳐 센다 (23.5, 05 5.7 "죽음의 세 갈래", 2026-12-05).</summary>
        [Test]
        public void Shrine_DiedOfWounds_Unlocks()
        {
            var w = NewWorld();
            Relock(w, "shrine");
            var dead = w.Characters.All.OrderBy(c => c.Id.Value).First();
            Talehold.Sim.Combat.Aftermath.Kill(w, _data, dead, "DiedOfWounds");
            var death = w.Log.Permanent.Concat(w.Log.Volatile).Single(e => e.SubType == "DiedOfWounds");
            RunPastNextCheck(w);
            Assert.IsTrue(w.Map.Facilities.Find("shrine").Unlocked, "상처로 죽어도 사당이 열린다");
            Assert.AreEqual(death.Id, Unlocks(w, "shrine").Last().Causes.Single().Entry, "원인 = 그 죽음 사실");
        }

        [Test]
        public void UnlockState_IsInTheStateHash()
        {
            var a = NewWorld();
            var b = NewWorld();
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b));
            var e = b.Map.Facilities.All.First(x => x.Def.Start == FacilityStarts.Locked);
            e.Unlocked = !e.Unlocked;
            Assert.AreNotEqual(StateHasher.HashText(a), StateHasher.HashText(b));
        }
    }
}
