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
            Assert.AreEqual(3, _data.Balance.Feed.HighlightImportance, "개인 전환점부터 화면에서 강조한다");
        }

        static FeedBalance Balance(int max = 30) => new FeedBalance { MinImportance = 2, MaxItems = max, HighlightImportance = 3 };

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
            for (int i = 1; i <= 5; i++) feed.Add(F(i, LogType.Interaction, "deep_talk", 2));
            Assert.AreEqual(1, feed.Items.Count);
            Assert.AreEqual(5, feed.Items[0].Count);

            for (int i = 6; i <= 9; i++) feed.Add(F(i, LogType.Economy, "Kind" + i, 2));
            Assert.AreEqual(3, feed.Items.Count);
            CollectionAssert.AreEqual(new long[] { 9, 8, 7 }, feed.Items.Select(x => x.FirstFactId).ToArray(), "오래된 것부터 빠진다");
        }

        [Test]
        public void PersonalTurningPointsStaySeparateAndHighlighted()
        {
            var feed = new NotificationFeed(Balance());
            feed.Add(F(1, LogType.Threshold, "LabelChanged", 3, actor: 1, text: "가론과 브론이 친구가 되었다."));
            feed.Add(F(2, LogType.Threshold, "LabelChanged", 3, actor: 3, text: "리엘과 엘라가 멀어졌다."));
            Assert.AreEqual(2, feed.Items.Count, "서로 다른 주민의 관계 변화는 합치지 않는다");
            Assert.IsTrue(feed.Items[0].Highlight, "중요도 3의 전환점부터 강조한다");
            Assert.AreEqual(3, feed.Items[0].Actors[0].Value);
            Assert.AreEqual(1, feed.Items[1].Actors[0].Value);

            feed.Add(F(3, LogType.Interaction, "deep_talk", 2));
            feed.Add(F(4, LogType.Interaction, "deep_talk", 3));
            Assert.AreEqual(4, feed.Items.Count, "가벼운 소식 뒤의 중요한 사건도 따로 남긴다");
            Assert.IsTrue(feed.Items[0].Highlight);
            Assert.IsFalse(feed.Items[1].Highlight);
        }

        [Test]
        public void Feed_UngroupedSubType_ConcernsStayOnSeparateLines()
        {
            // 부름의 근심 둘(24.6)은 같은 문구 키지만 줄마다 내용이 다르다: 묶으면 둘째가 첫째를 덮는다
            var balance = Balance();
            balance.UngroupedSubTypes.Add("ConcernHeard");
            var feed = new NotificationFeed(balance);
            feed.Add(new FeedFact(1, LogType.Outcome, "ConcernHeard", 3, 1, new[] { new CharacterId(1) }, "가론의 근심: 친구가 아직 없다", textKey: "log.occasion.Concern"));
            feed.Add(new FeedFact(2, LogType.Outcome, "ConcernHeard", 3, 2, new[] { new CharacterId(1) }, "가론의 근심: 끼니를 걸렀다", textKey: "log.occasion.Concern"));
            Assert.AreEqual(2, feed.Items.Count, "근심마다 한 줄");
            Assert.AreEqual("가론의 근심: 끼니를 걸렀다", feed.Items[0].Text);
            Assert.AreEqual("가론의 근심: 친구가 아직 없다", feed.Items[1].Text);

            var plain = new NotificationFeed(Balance());
            plain.Add(new FeedFact(1, LogType.Outcome, "Other", 3, 1, new[] { new CharacterId(1) }, "하나", textKey: "log.same"));
            plain.Add(new FeedFact(2, LogType.Outcome, "Other", 3, 2, new[] { new CharacterId(1) }, "둘", textKey: "log.same"));
            Assert.AreEqual(1, plain.Items.Count, "목록에 없는 세부 종류는 그대로 같은 문구 키끼리 묶는다");
            Assert.IsTrue(_data.Balance.Feed.UngroupedSubTypes.Contains("ConcernHeard"), "실제 데이터에도 근심이 들어 있다");
        }

        [Test]
        public void LabelsSingleNamedAndUnnamedGroups()
        {
            var feed = new NotificationFeed(Balance());
            feed.Add(F(1, LogType.Economy, "Work", 2, text: "가론이 일을 마쳤다."));
            Assert.AreEqual("가론이 일을 마쳤다.", feed.Items[0].Label(_data.Strings));
            feed.Add(F(2, LogType.Economy, "Work", 2, text: "리엘이 일을 마쳤다."));
            feed.Add(F(3, LogType.Economy, "Work", 2, text: "브루가 일을 마쳤다."));
            Assert.AreEqual("브루가 일을 마쳤다. 외 2건", feed.Items[0].Label(_data.Strings));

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
                    Assert.IsFalse(item.Type == feed.Items[i - 1].Type && item.SubType == feed.Items[i - 1].SubType
                        && !item.Highlight && !feed.Items[i - 1].Highlight, "가벼운 소식만 이웃하면 묶인다");
            }
        }
    }
}
