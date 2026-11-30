using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>이야기 확장 1차 (17.10, 2026-11-30): 근거에서 자라는 새 사건들.</summary>
    public class StoriesOneTests
    {
        static GameData _data;
        static readonly string[] Ids = { "prewave_dread", "victory_toast", "funeral", "thanks_gift", "apprentice", "craft_pride", "craft_envy", "bonfire", "whispers" };

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile);

        [Test]
        public void AllLoadWithTextAndABasis()
        {
            foreach (var id in Ids)
            {
                var s = _data.Storylets.FirstOrDefault(x => x.Id == id);
                Assert.IsNotNull(s, id);
                Assert.IsTrue(_data.Strings.Has(s.TextKey), id + " 문장");
                string all = string.Join(" ", s.Roles.Select(r => r.Filter).Concat(s.Conditions)) + " " + s.Trigger.Fact;
                Assert.IsTrue(new[] { "memory(", "label(", "relation(", "hoursWorkedNear(", "has(", "daysSince(", "motive(", "skill.job" }.Any(all.Contains) || s.Trigger.Type == "onFact",
                    id + ": 근거 어휘가 문에 있다 (17.2 N1)");
            }
        }

        [Test]
        public void HourAndHoursToWave()
        {
            var w = NewRun.Create(_data, 31UL, "first_winter", RunPhase.Life);
            var ctx = new StoryletContext(w, _data, new Dictionary<string, Character>());
            Assert.AreEqual(w.Clock.MinuteOfDay / SimClock.MinutesPerHour, DslEvaluator.Number(DslParser.Parse("hour"), ctx), 1e-6);
            w.Run.NextWaveTick = w.Clock.Tick + 10 * SimClock.MinutesPerHour;
            Assert.AreEqual(10.0, DslEvaluator.Number(DslParser.Parse("hoursToWave"), ctx), 1e-6);
            w.Run.NextWaveTick = null;
            Assert.AreEqual(9999.0, DslEvaluator.Number(DslParser.Parse("hoursToWave"), ctx), 1e-6);
        }

        [Test]
        public void Rescue_LeadsToAGiftAndTheGiftIsRemembered()
        {
            var w = NewRun.Create(_data, 32UL, "first_winter", RunPhase.Life);
            var cs = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            Character rescuer = cs[0], saved = cs[1];
            var b = _data.Balance.Memory;
            var rescue = w.Log.Record(w.Clock.Tick, LogType.Battle, "Rescue", 3, new[] { rescuer.Id, saved.Id });
            saved.Memories.Add(w, _data.Memory("SavedBy"), rescuer.Id, rescue.Id, b);
            w.Log.Record(w.Clock.Tick, LogType.Battle, "Rescue", 3, new[] { rescuer.Id, saved.Id }); // 기억이 생긴 뒤의 구원 사실
            w.Tick();
            var story = Facts(w).FirstOrDefault(e => e.SubType == "thanks_gift");
            Assert.IsNotNull(story, "구해진 사람이 은혜를 갚는다");
            Assert.IsTrue(rescuer.Memories.Items.Any(m => m.Type == "GiftReceived" && m.Subject == saved.Id), "선물받음 기억이 처음으로 생긴다");
            Assert.IsTrue(_data.Actions.First(a => a.Id == "L7_Socialize").MemoryBonus.ContainsKey("GiftReceived"), "선물받음은 말 걸기에 읽힌다");
        }

        [Test]
        public void WaveDefended_FightersShareADrink()
        {
            var w = NewRun.Create(_data, 33UL, "first_winter", RunPhase.Life);
            var cs = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            var b = _data.Balance.Memory;
            var fought = w.Log.Record(w.Clock.Tick, LogType.Battle, "FoughtTogether", 2, new[] { cs[0].Id, cs[1].Id });
            cs[0].Memories.Add(w, _data.Memory("FoughtTogether"), cs[1].Id, fought.Id, b);
            cs[1].Memories.Add(w, _data.Memory("FoughtTogether"), cs[0].Id, fought.Id, b);
            w.Relations.Get(cs[0].Id, cs[1].Id).Affinity.SetInitial(10f); // 서로 싫어하는 쌍은 잔을 부딪치지 않는다
            w.Relations.Get(cs[1].Id, cs[0].Id).Affinity.SetInitial(10f);
            w.Log.Record(w.Clock.Tick, LogType.Battle, "WaveDefended", 4, cs.Select(c => c.Id).ToArray());
            w.Tick();
            var story = Facts(w).FirstOrDefault(e => e.SubType == "victory_toast");
            Assert.IsNotNull(story, "함께 싸운 둘이 잔을 부딪친다");
            CollectionAssert.AreEquivalent(new[] { cs[0].Id, cs[1].Id }, story.Actors);
        }
    }
}
