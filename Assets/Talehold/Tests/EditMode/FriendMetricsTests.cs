using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>헤드리스 친구 지표와 상호작용 세기 (08 8.9, 05 5.11 단계 17, 2026-12-05).</summary>
    public class FriendMetricsTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static (World w, List<Character> p) People(int n, long tick)
        {
            var w = new World(1UL, tick, RunPhase.Life, _data.Balance.Log);
            var people = new List<Character>();
            for (int i = 0; i < n; i++)
            {
                var c = new Character(w.Ids.NextCharacter(), "t", "F" + i, "human", "adult", _data.Balance.Log);
                w.Characters.Add(c);
                people.Add(c);
            }
            new RelationSystem(_data).CreateFirstImpressions(w);
            foreach (var r in w.Relations.All) r.Label = null;
            return (w, people);
        }

        [Test]
        public void HeadlessMetrics_SeatTaken_NotCountedAsInteraction()
        {
            var (w, p) = People(2, 0);
            var m = new RunMetrics();
            var seat = w.Log.Record(0, LogType.Interaction, SeatMap.SeatTakenKind, 1, new[] { p[0].Id, p[1].Id });
            var chat = w.Log.Record(0, LogType.Interaction, InteractionIds.Chat, 1, new[] { p[0].Id, p[1].Id });
            HeadlessRun.CountInteraction(m, _data, seat);
            HeadlessRun.CountInteraction(m, _data, chat);

            Assert.AreEqual(1, m.SeatTaken, "단골 자리 마찰은 따로 센다");
            Assert.AreEqual(1, m.InteractionCount, "상호작용은 interactions.json의 종류만");
            Assert.IsFalse(m.Interactions.ContainsKey(SeatMap.SeatTakenKind));
            Assert.AreEqual(1, m.Interactions[InteractionIds.Chat]);
            StringAssert.Contains("seat_taken", HeadlessRun.Csv(new[] { m }));
        }

        [Test]
        public void HeadlessMetrics_FriendShare_SampledAtEndOfListedDays()
        {
            // 4일째 23:58에서 시작한다.
            var (w, p) = People(4, 3 * SimClock.MinutesPerDay + SimClock.MinutesPerDay - 2);
            var m = new RunMetrics();
            w.Relations.Get(p[0].Id, p[1].Id).Label = "friend";
            w.Relations.Get(p[2].Id, p[3].Id).Label = HeadlessRun.BestFriendLabel;

            HeadlessRun.SampleFriends(m, w, _data);
            Assert.AreEqual(-1, m.FriendShareByDay[0], "23:59 전에는 재지 않는다");

            w.Clock.Advance(); // 4일째 23:59
            HeadlessRun.SampleFriends(m, w, _data);
            Assert.AreEqual(0.5, m.FriendShareByDay[0], 1e-9, "자기→상대 친구 이상이 있는 주민 2/4 (단짝도 친구로 센다)");

            w.Relations.Get(p[1].Id, p[0].Id).Label = "friend";
            while (w.Clock.Day < 10 || w.Clock.MinuteOfDay != SimClock.MinutesPerDay - 1)
            {
                w.Clock.Advance();
                HeadlessRun.SampleFriends(m, w, _data);
            }
            Assert.AreEqual(0.5, m.FriendShareByDay[0], 1e-9, "4일째 값은 그대로");
            Assert.AreEqual(0.75, m.FriendShareByDay[1], 1e-9, "10일째 23:59에 다시 잰다");
            Assert.AreEqual(-1, m.FriendShareByDay[2], "20일째까지 가지 못했으면 재지 않는다");
            Assert.AreEqual(0.25, HeadlessRun.FriendShares(w, _data).best, 1e-9, "단짝이 있는 주민 1/4");

            string csv = HeadlessRun.Csv(new[] { m });
            StringAssert.Contains("friend_share_d4,friend_share_d10,friend_share_d20,friend_share_d30,best_friend_share_end", csv);
            StringAssert.Contains(",0.5,0.75,,,", csv);
        }
    }
}
