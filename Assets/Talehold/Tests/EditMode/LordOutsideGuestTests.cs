using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>
    /// 식탁의 성 밖 손님 (24.4 5번 "오는 중"·"성 밖의 손님"). 성 밖 채집은 맵의 성 안팎·고목림·창고가 있어야 돌므로
    /// 성 밖 채집의 다른 시험(HaulTests)처럼 실제 데이터의 새 런(first_winter)을 쓴다. 상태는 직접 바꾸지 않고 시간만 돌린다.
    /// </summary>
    public class LordOutsideGuestTests
    {
        static GameData _real;

        static GameData Real()
        {
            if (_real != null) return _real;
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            return _real = result.Data;
        }

        static void TickTo(World w, int day, int hour)
        {
            int minute = hour * SimClock.MinutesPerHour;
            while (w.Clock.Day < day || (w.Clock.Day == day && w.Clock.MinuteOfDay < minute)) w.Tick();
        }

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);

        /// <summary>평소 채집 길에 나가 있는 사람(돌아오는 시간을 셀 수 있는 사람). 없으면 null.</summary>
        static Character OnRoutineTrip(World w) => w.Characters.All.Where(c => w.Outdoor?.WorkOf(c.Id)?.RoutineTrip == true &&
            Occasions.ReturnMinutes(w, c) > 0).OrderBy(c => c.Id.Value).FirstOrDefault();

        /// <summary>시드마다 1일 12시까지 돌려 평소 채집 길에 나간 채집꾼과 같이 부를 둘을 고른다. 처음 맞는 시드를 쓴다.</summary>
        static (World w, Character gatherer, CharacterId[] guests) NoonWithGathererOut()
        {
            var def = Real().Occasions.Find(o => o.Id == "dinner");
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var w = NewRun.Create(Real(), seed, "first_winter", RunPhase.Life);
                TickTo(w, 1, 12);
                var g = OnRoutineTrip(w);
                if (g == null) continue;
                var others = w.Characters.All.Where(c => c.Id != g.Id && Occasions.CanAttend(w, def, c) && !OutsideWork.IsOut(w, c))
                    .OrderBy(c => c.Id.Value).Take(2).Select(c => c.Id).ToList();
                if (others.Count < 2) continue;
                others.Add(g.Id);
                return (w, g, others.ToArray());
            }
            Assert.Fail("전제: 시드 1~8 가운데 1일 12시에 평소 채집 길에 나간 채집꾼이 있다");
            return default;
        }

        static OccasionRecord Book(World w, CharacterId[] guests)
        {
            var cmd = new HoldOccasionCommand("dinner", guests);
            Assert.IsNull(Occasions.Check(w, cmd), "평소 채집 길의 채집꾼도 저녁 손님으로 받는다");
            w.Enqueue(cmd);
            w.Tick();
            Assert.IsTrue(w.Commands.History.Last().Result.Accepted);
            return w.Occasions.All.Last();
        }

        static void RunUntilSettled(World w, OccasionRecord r)
        {
            for (int i = 0; i < 2 * SimClock.MinutesPerDay && (r.Status == OccasionStatus.Booked || r.Status == OccasionStatus.Gathering); i++) w.Tick();
        }

        [Test]
        public void Dinner_RoutineGathererAtNoon_IsComingNotUnavailable()
        {
            var (w, g, _) = NoonWithGathererOut();
            Assert.IsTrue(OutsideWork.IsOut(w, g), "전제: 성 밖에 있다");
            Assert.IsNull(Occasions.UnavailableReason(w, w.Occasions.Def("dinner"), g), "오는 중이지 못 오는 사람이 아니다 (24.4 5번)");
        }

        [Test]
        public void Dinner_RoutineGatherer_ReturnsAndSitsAtTable()
        {
            var (w, g, guests) = NoonWithGathererOut();
            var r = Book(w, guests);
            RunUntilSettled(w, r);
            Assert.AreEqual(OccasionStatus.Held, r.Status, "식탁이 차려졌다");
            Assert.IsTrue(r.AtTable.Contains(g.Id), $"{g.Name}: 성 밖에서 돌아와 앉았다");
        }

        [Test]
        public void Dinner_BookedGatherer_StartsNoTripNearGather()
        {
            var (w, g, guests) = NoonWithGathererOut();
            var r = Book(w, guests);
            var def = w.Occasions.Def("dinner");
            long gatherTick = w.Clock.Tick + Occasions.MinutesUntilGather(w, def, r);
            RunUntilSettled(w, r);
            var late = Facts(w).Where(e => e.SubType == "OutdoorGatherShiftStarted" && e.Actors.Contains(g.Id) &&
                e.Tick >= gatherTick - def.Gather.NoNewOutsideMinutes && e.Tick <= w.Clock.Tick).ToList();
            CollectionAssert.IsEmpty(late, "모이는 시각 noNewOutsideMinutes 안에는 성 밖 일을 새로 잡지 않는다");
        }

        /// <summary>
        /// 저녁 가까이(15~17시) 짐 없이 나가 있는 채집꾼을 부른다: 남은 분이 돌아오는 시간 + 여유 이하라 곧 불러들인다.
        /// 낮 12시에 부르면 진행 중인 길이 18시 전에 저절로 끝나 불러들일 일이 거의 없다.
        /// </summary>
        static (World w, Character gatherer, CharacterId[] guests) LateWithGathererOut()
        {
            var def = Real().Occasions.Find(o => o.Id == "dinner");
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var w = NewRun.Create(Real(), seed, "first_winter", RunPhase.Life);
                TickTo(w, 1, 15);
                while (w.Clock.MinuteOfDay < 17 * SimClock.MinutesPerHour + 30)
                {
                    long left = def.Gather.Hour * SimClock.MinutesPerHour - w.Clock.MinuteOfDay;
                    var g = w.Characters.All.Where(c => w.Outdoor.WorkOf(c.Id) is { RoutineTrip: true, Returning: false } &&
                            Occasions.ReturnMinutes(w, c) is int back && back > 0 && left <= back + def.Gather.ReturnMarginMinutes &&
                            Occasions.UnavailableReason(w, def, c) == null)
                        .OrderBy(c => c.Id.Value).FirstOrDefault();
                    if (g != null)
                    {
                        var others = w.Characters.All.Where(c => c.Id != g.Id && Occasions.CanAttend(w, def, c) && !OutsideWork.IsOut(w, c))
                            .OrderBy(c => c.Id.Value).Take(2).Select(c => c.Id).ToList();
                        if (others.Count == 2) { others.Add(g.Id); return (w, g, others.ToArray()); }
                    }
                    w.Tick();
                }
            }
            Assert.Fail("전제: 시드 1~8 가운데 1일 15~17시에 짐 없이 먼 길에 나간 채집꾼이 있다");
            return default;
        }

        [Test]
        public void Dinner_RecalledGatherer_InterruptCausedByCommand()
        {
            var (w, g, guests) = LateWithGathererOut();
            var r = Book(w, guests);
            var recall = Facts(w).LastOrDefault(e => e.SubType == "OutdoorGatherInterrupted" && e.Actors.Contains(g.Id));
            Assert.IsNotNull(recall, "자리를 잡은 틱에 길을 접는다");
            Assert.IsTrue(recall.Causes.Any(c => c.Entry == r.CommandFact && c.Kind == CauseKind.Command), "불러들임의 원인 = 자리를 잡은 명령 사실");
            Assert.IsTrue(OutsideWork.IsOut(w, g), "짐 없이 창고로 걷는 동안은 아직 성 밖 일이다");
            RunUntilSettled(w, r);
            Assert.IsNull(w.Outdoor.WorkOf(g.Id), "창고에 닿으면 성 밖 일이 끝난다");
        }

        /// <summary>경계: 돌아오는 시간이 남은 분 + 기다림 한도와 같으면 올 수 있고, 1분 넘으면 못 온다.</summary>
        [Test]
        public void Occasions_OutsideGuest_ComesBackWithinTimeoutBoundary()
        {
            var (w, g, _) = NoonWithGathererOut();
            int back = Occasions.ReturnMinutes(w, g);
            Assert.Greater(back, 0, "전제: 돌아오는 데 시간이 든다");
            var now = new OccasionDef { Id = "probe", UnavailableCategories = new List<string>(),
                Gather = new OccasionGatherDef { When = OccasionWhen.Now, TimeoutMinutes = back } };
            Assert.IsNull(Occasions.UnavailableReason(w, now, g), "돌아오는 시간 = 기다림 한도: 올 수 있다");
            now.Gather.TimeoutMinutes = back - 1;
            Assert.AreEqual(OccasionWhy.Outside, Occasions.UnavailableReason(w, now, g), "1분 모자라면 못 온다");
        }

        [Test]
        public void Dinner_LordOrderedOutsideWork_StillUnavailable()
        {
            var w = NewRun.Create(Real(), 1UL, "first_winter", RunPhase.Life);
            // 런 첫 틱: 채집꾼이 아직 성 안에 있다.
            // 나무 하나를 직접 맡긴다(구역만 고르면 채집꾼이 나가 있을 때 다음 길의 구역만 바뀐다, 13 "성밖 채집 근무와 구역 지정").
            var tree = w.Outdoor.Areas.SelectMany(a => a.Trees).Select(Tile.From).First(t => w.Outdoor.Check(w, t) == null);
            w.Enqueue(new OrderOutdoorGatherCommand(tree));
            w.Tick();
            Assert.IsTrue(w.Commands.History.Last().Result.Accepted, w.Commands.History.Last().Result.ErrorKey);
            var worker = w.Characters.All.Single(c => w.Outdoor.WorkOf(c.Id) is { RoutineTrip: false });
            Assert.AreEqual(-1, Occasions.ReturnMinutes(w, worker), "성주가 맡긴 성 밖 일은 불러들이지 않는다");
            Assert.AreEqual(OccasionWhy.Outside, Occasions.UnavailableReason(w, w.Occasions.Def("dinner"), worker), "그대로 못 오는 까닭이다");
        }
    }
}
