using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>탈영 1단계 (04 단계 9c, 03 3.17 탈영의 반응, 2026-11-30): 성문까지 걸어가 떠남, 친구·적의 반응.</summary>
    public class DesertionTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static ActionDef Desert => _data.Actions.First(a => a.Exec?.Kind == ExecKinds.Desert);

        /// <summary>c가 탈영을 시작한 런. 결정 사실을 하나 만들어 원인으로 건다.</summary>
        static (World w, Character c, EntryId decision) Deserting(ulong seed = 71UL)
        {
            var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First();
            var decision = w.Log.Record(w.Clock.Tick, LogType.Decision, Desert.Id, 4, new[] { c.Id }).Id;
            var state = LifeActionSystem.Start(w, c, Desert, _data);
            state.DecisionFact = decision;
            return (w, c, decision);
        }

        static void RunUntilGone(World w, Character c)
        {
            for (int i = 0; i < 6 * SimClock.MinutesPerHour && c.Status == CharacterStatus.Active; i++)
            {
                foreach (var x in w.Characters.Present()) for (int n = 0; n < x.Needs.Length; n++) x.Needs[n] = Character.NeedMax; // 욕구 인터럽트로 돌아서지 않게
                w.Tick();
            }
        }

        [Test]
        public void DeserterWalksToTheGateAndLeaves()
        {
            Assert.IsNotNull(Desert.Exec, "탈영에 실행이 있다 (18.5 사전·점검 '실행 없음')");
            var (w, c, decision) = Deserting();
            Assert.IsTrue(c.Move.Moving, "성문으로 걷기 시작한다");
            RunUntilGone(w, c);
            Assert.AreEqual(CharacterStatus.Deserted, c.Status, "성문에 닿으면 떠난다");
            Assert.IsFalse(w.Characters.Present().Contains(c), "떠난 사람은 요새에 없다");
            var fact = w.Log.Permanent.Concat(w.Log.Volatile).Single(e => e.SubType == Desertion.Kind);
            Assert.AreEqual(c.Id, fact.Actors[0]);
            Assert.IsTrue(fact.Causes.Any(x => x.Entry == decision && x.Kind == CauseKind.Trigger), "원인 = 탈영을 고른 결정");
            Assert.AreEqual(_data.Balance.Desertion.Importance, fact.Importance);
            Assert.IsTrue(_data.Strings.Has(fact.TextKey));
        }

        [Test]
        public void FriendsGrieveAndEnemiesAreRelieved()
        {
            var (w, c, _) = Deserting();
            var others = w.Characters.All.Where(x => x != c).OrderBy(x => x.Id.Value).ToList();
            Character friend = others[0], enemy = others[1], stranger = others[2];
            w.Relations.Get(friend.Id, c.Id).Label = "friend";
            w.Relations.Get(enemy.Id, c.Id).Label = "hostile";
            w.Relations.Get(stranger.Id, c.Id).Label = null;
            RunUntilGone(w, c);
            var fact = w.Log.Permanent.Concat(w.Log.Volatile).Single(e => e.SubType == Desertion.Kind);
            var b = _data.Balance.Desertion;

            var missing = friend.MoodFactors.Items.Single(f => f.DefId == b.FriendMoodFactor);
            Assert.AreEqual(fact.Id, missing.Source, "친구의 기분: 원인 = 탈영 사실");
            Assert.Less(missing.Value, 0);
            Assert.IsNotNull(friend.Motives.Find("grief", c.Id), "친구는 떠난 사람을 두고 슬퍼한다");

            var relief = enemy.MoodFactors.Items.Single(f => f.DefId == b.EnemyMoodFactor);
            Assert.Greater(relief.Value, 0, "적대하던 사람은 눈엣가시가 사라졌다");
            Assert.IsNull(enemy.Motives.Find("grief", c.Id));

            Assert.IsFalse(stranger.MoodFactors.Has(b.FriendMoodFactor) || stranger.MoodFactors.Has(b.EnemyMoodFactor), "관계가 없으면 반응도 없다");
        }

        [Test]
        public void ArrearsInputCountsDaysUnpaid()
        {
            // 탈영의 고려 요소 self.arrears = 밀린 급여 일수 / 7, 최대 1 (04 4.4)
            var w = NewRun.Create(_data, 73UL, "first_winter", RunPhase.Life);
            var c = w.Characters.All.First();
            var inputs = new CharacterInputs(c, new Schedule(_data.Schedule), 600, _data.Balance.Ai, _data, w);
            var cons = new ConsiderationDef { Input = "self.arrears" };
            Assert.AreEqual(0f, inputs.Get(cons), "밀린 급여가 없으면 0");
            var start = w.Log.Record(w.Clock.Tick, LogType.Threshold, "WageArrearsStarted", 3, new[] { c.Id }).Id;
            w.Economy.Arrears.Add(new Talehold.Sim.Economy.WageArrears(c.Id, 10, w.Clock.Day - 2, start));
            Assert.AreEqual(3f / _data.Balance.Ai.ArrearsInputDays, inputs.Get(cons), 1e-4, "사흘째 밀림");
            w.Economy.Arrears.Clear();
            w.Economy.Arrears.Add(new Talehold.Sim.Economy.WageArrears(c.Id, 10, w.Clock.Day - 20, start));
            Assert.AreEqual(1f, inputs.Get(cons), "7일 넘게 밀리면 1");
        }

        [Test]
        public void NoGateMeansNothingHappens()
        {
            var w = NewRun.Create(_data, 72UL, "first_winter", RunPhase.Life);
            var c = w.Characters.All.First();
            var gate = w.Map.Def.Zones.Find(z => z.Kind == ZoneKinds.Gate);
            var keep = gate.Fallback;
            gate.Fallback = null;
            try
            {
                var state = LifeActionSystem.Start(w, c, Desert, _data);
                Assert.IsTrue(state.Completed, "떠날 곳이 없으면 아무 일 없이 끝난다");
                Assert.AreEqual(CharacterStatus.Active, c.Status);
            }
            finally { gate.Fallback = keep; }
        }
    }
}
