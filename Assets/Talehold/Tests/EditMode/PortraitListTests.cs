using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Portraits;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class PortraitListTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life);

        static void Calm(Character c)
        {
            c.MoodFactors.Remove("friend_died");
            c.StressTrack.SetInitial(0f);
            c.Mood = 0;
        }

        [Test]
        public void ListsPresentResidentsByIdAndSkipsGone()
        {
            var world = NewWorld();
            var gone = world.Characters.All.OrderBy(c => c.Id.Value).ElementAt(1);
            gone.Status = CharacterStatus.Dead;
            var away = world.Characters.All.OrderBy(c => c.Id.Value).ElementAt(2);
            away.Status = CharacterStatus.Away;

            var rows = PortraitList.Build(world, _data);
            Assert.AreEqual(world.Characters.All.Count - 1, rows.Count);
            CollectionAssert.IsOrdered(rows.Select(r => r.Id.Value).ToList());
            Assert.IsFalse(rows.Any(r => r.Id == gone.Id), "사망자는 목록에서 빠진다");
            Assert.IsTrue((rows.Single(r => r.Id == away.Id).Warnings & PortraitWarnings.Away) != 0, "성 밖 경고");
        }

        [Test]
        public void EmotionFollowsTableOrder()
        {
            var world = NewWorld();
            var c = world.Characters.All.First();
            var b = _data.Balance.Portraits;

            Calm(c);
            Assert.AreEqual(EmotionIds.Calm, PortraitList.EmotionOf(c, _data, false));
            c.Mood = b.JoyMood;
            Assert.AreEqual(EmotionIds.Joy, PortraitList.EmotionOf(c, _data, false));
            c.StressTrack.SetInitial(b.AnxietyStress);
            Assert.AreEqual(EmotionIds.Anxiety, PortraitList.EmotionOf(c, _data, false), "불안이 기쁨보다 위");
            c.MoodFactors.Add(_data.MoodFactors.Find(f => f.Id == "friend_died"), world.Clock.Tick, stackKey: 99);
            Assert.AreEqual(EmotionIds.Sorrow, PortraitList.EmotionOf(c, _data, false), "슬픔이 불안보다 위");
            Assert.AreEqual(EmotionIds.Anger, PortraitList.EmotionOf(c, _data, true), "분노가 슬픔보다 위");
        }

        [Test]
        public void AngerLastsForAngerHoursAfterInsult()
        {
            var world = NewWorld();
            var ids = world.Characters.All.OrderBy(c => c.Id.Value).Select(c => c.Id).ToArray();
            long window = (long)(_data.Balance.Portraits.AngerHours * SimClock.MinutesPerHour);

            world.Log.Record(world.Clock.Tick, LogType.Interaction, "insult", 3, new[] { ids[0], ids[1] }, textKey: "log.interaction.insult");
            world.Log.Record(world.Clock.Tick, LogType.Interaction, "chat", 1, new[] { ids[2], ids[3] }, textKey: "log.interaction.chat");
            var angry = PortraitList.AngryCharacters(world, _data, window);
            CollectionAssert.AreEquivalent(new[] { ids[0], ids[1] }, angry.ToArray(), "모욕의 관련 캐릭터만, 잡담은 아님");

            long recorded = world.Clock.Tick;
            for (int i = 0; i <= window; i++) world.Tick();
            // 그사이 생활에서 새로 생긴 분노 상호작용이 있으면 그것 때문에 화가 나 있을 수 있다. 우리가 넣은 모욕만으로는 풀려야 한다.
            var angerKinds = new HashSet<string>(_data.Interactions.Where(x => x.Emotion == EmotionIds.Anger).Select(x => x.Id));
            bool newer = world.Log.Permanent.Concat(world.Log.Volatile).Any(e => e.Tick > recorded && e.Type == LogType.Interaction
                && angerKinds.Contains(e.SubType) && e.Actors.Contains(ids[1]) && world.Clock.Tick - e.Tick <= window);
            Assert.AreEqual(newer, PortraitList.AngryCharacters(world, _data, window).Contains(ids[1]), "angerHours가 지나면 넣은 모욕으로는 풀린다");
        }

        [Test]
        public void StressWarningAndTabCycle()
        {
            var world = NewWorld();
            var all = world.Characters.All.OrderBy(c => c.Id.Value).ToArray();
            foreach (var c in all) Calm(c);
            all[1].StressTrack.SetInitial(_data.Balance.Portraits.WarnStress);
            all[3].StressTrack.SetInitial(_data.Balance.Portraits.WarnStress + 10f);

            var rows = PortraitList.Build(world, _data);
            Assert.AreEqual(PortraitWarnings.Stress, rows[1].Warnings & PortraitWarnings.Stress);
            Assert.AreEqual(PortraitWarnings.None, rows[0].Warnings & PortraitWarnings.Stress);

            Assert.AreEqual(all[1].Id, PortraitList.NextWithWarning(rows, null));
            Assert.AreEqual(all[3].Id, PortraitList.NextWithWarning(rows, all[1].Id));
            Assert.AreEqual(all[1].Id, PortraitList.NextWithWarning(rows, all[3].Id), "끝에서 처음으로");
            Assert.AreEqual(all[3].Id, PortraitList.NextWithWarning(rows, all[2].Id), "경고 없는 주민에서 시작해도 다음 경고로");

            var row = rows[1];
            StringAssert.Contains("붕괴 징후", string.Join(",", row.WarningLabels(_data.Strings)));
            Assert.AreEqual($"{all[1].Name} · 불안", row.Label(_data.Strings));
        }

        [Test]
        public void Run_EveryRowHasTextAfterTenDays()
        {
            var world = NewWorld();
            for (int i = 0; i < 10 * SimClock.MinutesPerDay; i++) world.Tick();
            foreach (var row in PortraitList.Build(world, _data))
            {
                CollectionAssert.Contains(EmotionIds.All, row.Emotion);
                StringAssert.DoesNotContain("‹", row.Label(_data.Strings) + string.Concat(row.WarningLabels(_data.Strings)));
            }
        }
    }
}
