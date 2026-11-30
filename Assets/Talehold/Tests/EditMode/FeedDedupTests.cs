using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Feed;
using Talehold.View.Info;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>알림 도배 줄이기 (17.14, 2026-11-30): 바뀔 때만 기록, 알림창 묶기, 인생 기록 접기.</summary>
    public class FeedDedupTests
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
        public void Broke_StartsOnce_SaysHowLong_AndEnds()
        {
            var world = NewRun.Create(_data, 3UL, "first_winter", RunPhase.Life);
            var facts = new List<LogEntry>();
            var c = world.Characters.All.First();
            world.Log.Recorded += e => { if (e.SubType.StartsWith("Broke") && e.Actors.Contains(c.Id)) facts.Add(e); };
            var b = _data.Economy.Broke;
            int hours = (int)(b.EscalateDays * 24) + 2;
            for (int h = 0; h < hours; h++)
            {
                c.Needs[0] = 20f;
                if (c.Wallet.Balance > 0) Silver.Transfer(c.Wallet, world.Economy.Treasury, c.Wallet.Balance); // 급여도 바로 사라진다
                for (int i = 0; i < SimClock.MinutesPerHour; i++) world.Tick();
            }
            Assert.AreEqual(1, facts.Count(e => e.SubType == BrokeWatch.Kind), "시작은 한 번 (매일이 아니다)");
            var ongoing = facts.Where(e => e.SubType == BrokeWatch.Ongoing).ToList();
            Assert.AreEqual(1, ongoing.Count, "escalateDays가 지나면 'N일째' 한 번");
            StringAssert.Contains(((int)b.EscalateDays).ToString() + "일째", _data.Strings.Get(ongoing[0].TextKey, ongoing[0].TextArgs));
            var onset = facts.First(e => e.SubType == BrokeWatch.Kind);
            Assert.IsTrue(ongoing[0].Causes.Any(x => x.Entry == onset.Id), "N일째의 원인 = 시작");

            Silver.Transfer(world.Economy.Treasury, c.Wallet, 50);
            world.Economy.Market.Deposit(world, world.Characters.All.Last().Id, ItemIds.Food, 200); // 돈과 살 식량이 생겼다
            for (int h = 0; h < (int)b.EndHours + 2; h++)
                for (int i = 0; i < SimClock.MinutesPerHour; i++) world.Tick();
            var ended = facts.Where(e => e.SubType == BrokeWatch.Ended).ToList();
            Assert.AreEqual(1, ended.Count, "먹을 방법이 endHours 이어지면 끝");
            Assert.IsTrue(ended[0].Causes.Any(x => x.Entry == onset.Id));
            Assert.IsFalse(c.BrokeOnset.IsValid);
        }

        static FeedFact F(long id, LogType type, string sub, int imp, int actor, long tick, string key, string text) =>
            new FeedFact(id, type, sub, imp, tick, new[] { new CharacterId(actor) }, text, null, key);

        [Test]
        public void Feed_SameKeyWithinAnHourBecomesOneLine()
        {
            var feed = new NotificationFeed(_data.Balance.Feed);
            for (int i = 0; i < 6; i++)
                feed.Add(F(10 + i, LogType.Threshold, "Broke", 3, i + 1, 600 + i, "log.economy.Broke", $"주민{i}은 주머니가 비어 끼니를 해결할 길이 없다."));
            Assert.AreEqual(1, feed.Items.Count, "여섯 명이 한 칸");
            StringAssert.EndsWith("외 5명", feed.Items[0].Label(_data.Strings));

            feed.Add(F(30, LogType.Interaction, "argue", 2, 1, 610, "log.interaction.argue", "언쟁"));
            feed.Add(F(31, LogType.Threshold, "Broke", 3, 7, 620, "log.economy.Broke", "주민7은 …"));
            Assert.AreEqual(2, feed.Items.Count, "사이에 다른 소식이 있어도 같은 키는 묶이고");
            Assert.AreEqual("Broke", feed.Items[0].SubType, "묶인 칸이 맨 위로 온다");
            Assert.AreEqual(7, feed.Items[0].People.Count);

            feed.Add(F(40, LogType.Threshold, "Broke", 3, 1, 620 + _data.Balance.Feed.GroupMinutes + 1, "log.economy.Broke", "주민1은 …"));
            Assert.AreEqual(3, feed.Items.Count, "한 시간이 지나면 새 칸");

            var pair = new NotificationFeed(_data.Balance.Feed);
            pair.Add(new FeedFact(50, LogType.Threshold, "LabelChanged", 3, 600, new[] { new CharacterId(1), new CharacterId(2) }, "가는 나를 …", null, "log.relation.none"));
            pair.Add(new FeedFact(51, LogType.Threshold, "LabelChanged", 3, 600, new[] { new CharacterId(2), new CharacterId(1) }, "나는 가를 …", null, "log.relation.none"));
            StringAssert.EndsWith("(서로)", pair.Items[0].Label(_data.Strings), "같은 두 사람이 양쪽으로 바뀌면 '서로' (외 1명이 아니다)");
            pair.Add(new FeedFact(52, LogType.Threshold, "LabelChanged", 3, 601, new[] { new CharacterId(3), new CharacterId(4) }, "다는 라를 …", null, "log.relation.none"));
            StringAssert.EndsWith("외 1건", pair.Items[0].Label(_data.Strings), "다른 쌍이면 '외 N건'");

            var stories = new NotificationFeed(_data.Balance.Feed);
            stories.Add(F(1, LogType.Storylet, "heart_to_heart", 3, 1, 600, "story.heart_to_heart", "가"));
            stories.Add(F(2, LogType.Storylet, "heart_to_heart", 3, 2, 601, "story.heart_to_heart", "나"));
            Assert.AreEqual(2, stories.Items.Count, "이야기는 한 줄 한 줄이 장면이라 묶지 않는다");
        }

        [Test]
        public void LifeRecord_FoldsRepeatedLines()
        {
            var w = NewRun.Create(_data, 5UL, "first_winter", RunPhase.Life);
            var c = w.Characters.All.First();
            long day = SimClock.MinutesPerDay;
            for (int d = 1; d <= 3; d++)
                w.Log.Record(d * day + 60, LogType.Threshold, "Stress70", 3, new[] { c.Id }, textKey: "log.threshold.Stress70", textArgs: new[] { c.Name });
            var info = ResidentInfo.Build(w, _data, c.Id, true);
            var lines = info.Life.Where(l => l.Text.Contains(_data.Strings.Get("log.threshold.Stress70", c.Name))).ToList();
            Assert.AreEqual(1, lines.Count, "연달아 같은 문장은 한 줄");
            Assert.AreEqual(3, lines[0].Repeats);
            Assert.AreEqual(2, lines[0].FirstDay);
            Assert.AreEqual(4, lines[0].Day);
            CollectionAssert.AreEqual(new[] { 2, 3, 4 }, lines[0].Days);
        }

        [Test]
        public void RelationLines_ReadOneWay()
        {
            Assert.AreEqual("리엘은 이안을 친구로 여기게 되었다.", _data.Strings.Get("log.relation.friend", "리엘", "이안"),
                "관계는 방향이 있다. 두 방향이 각각 바뀌어도 같은 소식 두 번처럼 읽히지 않는다");
        }
    }
}
