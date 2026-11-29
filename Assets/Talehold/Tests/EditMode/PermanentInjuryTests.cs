using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>영구 부상 (03 3.9, 2026-11-30): 특성과 능력치 감소, 원인 = 부상.</summary>
    public class PermanentInjuryTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void Roll_AddsTraitAndLowersItsStat()
        {
            var w = NewRun.Create(_data, 21UL, "first_winter", RunPhase.Life);
            var c = w.Characters.All.First();
            var injury = Aftermath.Injure(w, _data, c, InjuryLevel.Severe);
            var before = c.Stats.Clone();
            var fact = PermanentInjury.Roll(w, _data, c, 1f, c.InjuryFact);
            Assert.IsNotNull(fact);
            var trait = _data.Traits.Single(t => t.PermanentInjury != null && c.HasTrait(t.Id) && fact.TextArgs[1] == t.Name);
            var stat = StatBlock.Parse(trait.PermanentInjury.Stat);
            int drop = before[stat] - c.Stats[stat];
            Assert.IsTrue(drop >= 0 && drop <= _data.Balance.Treatment.PermanentStatDropMax, "능력치가 최대 3 떨어진다");
            Assert.IsTrue(fact.Causes.Any(x => x.Entry == c.InjuryFact), "원인 = 부상 사실");
            Assert.IsTrue(_data.Strings.Has(fact.TextKey));
            Assert.IsNull(PermanentInjury.Roll(w, _data, c, 0f, c.InjuryFact), "확률 0이면 없다");
        }

        [Test]
        public void SevereLeftUntreatedForADay_CanLeaveAPermanentMark()
        {
            var t = _data.Balance.Treatment;
            float death = t.SevereUntreatedDailyDeath, perm = t.PermanentSevereUntreated;
            t.SevereUntreatedDailyDeath = 0f;
            t.PermanentSevereUntreated = 1f;
            try
            {
                var w = NewRun.Create(_data, 22UL, "first_winter", RunPhase.Life);
                var c = w.Characters.All.First();
                foreach (var o in w.Characters.All.Skip(1)) o.Status = CharacterStatus.Away; // 치료할 사람이 없다
                Aftermath.Injure(w, _data, c, InjuryLevel.Severe);
                for (int i = 0; i < 26 * SimClock.MinutesPerHour; i++) w.Tick();
                Assert.IsTrue(c.Traits.Any(id => _data.Traits.First(x => x.Id == id).PermanentInjury != null), "24시간 미치료 중상은 영구 부상을 남길 수 있다");
                Assert.AreEqual(1, w.Log.Permanent.Concat(w.Log.Volatile).Count(e => e.SubType == PermanentInjury.Kind), "한 번만 판정한다");
            }
            finally { t.SevereUntreatedDailyDeath = death; t.PermanentSevereUntreated = perm; }
        }
    }
}
