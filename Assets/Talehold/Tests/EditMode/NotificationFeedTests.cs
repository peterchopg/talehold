using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Feed;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class NotificationFeedTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static FeedBalance Balance(int max = 30) => new FeedBalance { MinImportance = 2, MaxItems = max, HighlightImportance = 4 };

        static FeedFact F(long id, LogType type, string sub, int importance, int actor = 1, string text = null, string kind = null) =>
            new FeedFact(id, type, sub, importance, id, new[] { new CharacterId(actor) }, text ?? "사실 " + id, kind);

        [Test]
        public void SkipsBelowMinImportance()
        {
            var feed = new NotificationFeed(Balance());
            Assert.IsFalse(feed.Add(F(1, LogType.Interaction, "chat", 1)));
            Assert.IsTrue(feed.Add(F(2, LogType.Interaction, "deep_talk", 2)));
            Assert.AreEqual(1, feed.Items.Count);
            Assert.AreEqual(2, feed.Items[0].FirstFactId);
        }

        [Test]
        public void GroupsOnlyConsecutiveSameKind()
        {
            var feed = new NotificationFeed(Balance());
            feed.Add(F(1, LogType.Interaction, "deep_talk", 2, actor: 1));
            feed.Add(F(2, LogType.Interaction, "deep_talk", 2, actor: 3, text: "최근"));
            feed.Add(F(3, LogType.Interaction, "compliment", 2));
            feed.Add(F(4, LogType.Interaction, "deep_talk", 2));

            Assert.AreEqual(3, feed.Items.Count, "끼어든 종류가 있으면 다시 새 칸");
            var grouped = feed.Items[2];
            Assert.AreEqual(2, grouped.Count);
            Assert.AreEqual(1, grouped.FirstFactId);
            Assert.AreEqual(2, grouped.LastFactId);
            Assert.AreEqual("최근", grouped.Text, "묶인 칸은 가장 최근 문구");
            Assert.AreEqual(3, grouped.Actors[0].Value, "묶인 칸은 가장 최근 관련 캐릭터");
            Assert.AreEqual(4, feed.Items[0].FirstFactId, "새 것이 앞");

            feed.Add(F(5, LogType.Threshold, "deep_talk", 3));
            Assert.AreEqual(4, feed.Items.Count, "세부 종류가 같아도 종류가 다르면 묶지 않는다");
        }

        [Test]
        public void KeepsAtMostMaxItemsAndGroupCountsAsOne()
        {
            var feed = new NotificationFeed(Balance(max: 3));
            for (int i = 1; i <= 5; i++) feed.Add(F(i, LogType.Threshold, "Stress70", 3));
            Assert.AreEqual(1, feed.Items.Count);
            Assert.AreEqual(5, feed.Items[0].Count);

            for (int i = 6; i <= 9; i++) feed.Add(F(i, LogType.Economy, "Kind" + i, 2));
            Assert.AreEqual(3, feed.Items.Count);
            CollectionAssert.AreEqual(new long[] { 9, 8, 7 }, feed.Items.Select(x => x.FirstFactId).ToArray(), "오래된 것부터 빠진다");
        }

        [Test]
        public void GroupTakesHighestImportanceForHighlight()
        {
            var feed = new NotificationFeed(Balance());
            feed.Add(F(1, LogType.Decision, "X3_Outburst", 3));
            Assert.IsFalse(feed.Items[0].Highlight);
            feed.Add(F(2, LogType.Decision, "X3_Outburst", 4));
            feed.Add(F(3, LogType.Decision, "X3_Outburst", 2));
            Assert.AreEqual(4, feed.Items[0].Importance);
            Assert.IsTrue(feed.Items[0].Highlight, "중요도 4 이상은 강조(7.7)");
        }

        [Test]
        public void LabelsSingleNamedAndUnnamedGroups()
        {
            var feed = new NotificationFeed(Balance());
            feed.Add(F(1, LogType.Threshold, "Stress70", 3, text: "가론은 한계에 가까워지고 있다."));
            Assert.AreEqual("가론은 한계에 가까워지고 있다.", feed.Items[0].Label(_data.Strings));
            feed.Add(F(2, LogType.Threshold, "Stress70", 3, text: "리엘은 한계에 가까워지고 있다."));
            feed.Add(F(3, LogType.Threshold, "Stress70", 3, text: "브루는 한계에 가까워지고 있다."));
            Assert.AreEqual("브루는 한계에 가까워지고 있다. 외 2건", feed.Items[0].Label(_data.Strings));

            feed.Add(F(4, LogType.Interaction, "deep_talk", 2, text: "가론과 브루가 속 깊은 이야기를 나눴다.", kind: "깊은 대화"));
            feed.Add(F(5, LogType.Interaction, "deep_talk", 2, text: "리엘과 브루가 속 깊은 이야기를 나눴다.", kind: "깊은 대화"));
            Assert.AreEqual("깊은 대화 2건 · 리엘과 브루가 속 깊은 이야기를 나눴다.", feed.Items[0].Label(_data.Strings));
        }

        [Test]
        public void Run_FeedFollowsRecordedFacts()
        {
            var world = NewRun.Create(_data, 2UL, "first_winter", RunPhase.Life);
            var feed = new NotificationFeed(_data.Balance.Feed);
            long lastShown = 0;
            int shown = 0;
            world.Events.Subscribe(batch =>
            {
                foreach (var e in batch.OfType<FactRecorded>().Select(f => f.Entry))
                {
                    if (!feed.Add(FeedFact.From(e, _data))) continue;
                    shown++;
                    lastShown = e.Id.Value;
                }
            });
            for (int i = 0; i < 10 * SimClock.MinutesPerDay; i++) world.Tick();

            Assert.Greater(shown, 0);
            Assert.LessOrEqual(feed.Items.Count, _data.Balance.Feed.MaxItems);
            Assert.AreEqual(lastShown, feed.Items[0].LastFactId);
            for (int i = 0; i < feed.Items.Count; i++)
            {
                var item = feed.Items[i];
                Assert.GreaterOrEqual(item.Importance, _data.Balance.Feed.MinImportance);
                StringAssert.DoesNotContain("‹", item.Label(_data.Strings), "문구가 없는 사실");
                if (i > 0)
                    Assert.IsFalse(item.Type == feed.Items[i - 1].Type && item.SubType == feed.Items[i - 1].SubType, "이웃한 칸은 종류가 다르다");
            }
        }
    }
}
