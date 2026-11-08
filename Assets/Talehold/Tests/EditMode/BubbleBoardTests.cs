using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.View.Bubbles;
using UnityEngine;

namespace Talehold.Tests
{
    public class BubbleBoardTests
    {
        static Bubble B(long fact, int speaker, int importance = 1, float at = 0f) =>
            new Bubble { FactId = fact, Speaker = new CharacterId(speaker), Icon = "잡담", Importance = importance, ShownAt = at };

        static float Near(CharacterId id) => id.Value; // ID가 작을수록 카메라에 가깝다고 둔다

        [Test]
        public void ExpiresAfterRealSeconds()
        {
            var board = new BubbleBoard(4, 3f);
            board.Add(B(1, 1, at: 10f));
            Assert.AreEqual(1, board.Update(12.9f, Near).Count);
            Assert.AreEqual(0, board.Update(13f, Near).Count, "3초가 지나면 사라진다");
        }

        [Test]
        public void SameSpeakerReplacesOldBubble()
        {
            var board = new BubbleBoard(4, 3f);
            board.Add(B(1, 1));
            board.Add(B(2, 1));
            var active = board.Update(0f, Near);
            Assert.AreEqual(1, active.Count);
            Assert.AreEqual(2, active[0].FactId);
        }

        [Test]
        public void OverflowKeepsImportanceThenDistanceThenNewerAndDropsTheRest()
        {
            var board = new BubbleBoard(4, 3f);
            board.Add(B(1, 9, importance: 3)); // 멀지만 중요
            board.Add(B(2, 5));
            board.Add(B(3, 1));
            board.Add(B(4, 2));
            board.Add(B(5, 7));
            board.Add(B(6, 3));
            var kept = board.Update(0f, Near).Select(b => b.FactId).OrderBy(x => x).ToList();
            CollectionAssert.AreEqual(new long[] { 1, 3, 4, 6 }, kept, "중요도 3 하나 + 가까운 셋");

            board.Add(B(7, 4, importance: 1));
            board.Update(0f, Near);
            Assert.IsFalse(board.Active.Any(b => b.FactId == 2 || b.FactId == 5), "밀려난 것은 다시 나오지 않는다");
        }

        [Test]
        public void TieBreaksOnNewerFact()
        {
            var board = new BubbleBoard(1, 3f);
            board.Add(B(1, 1));
            board.Add(B(2, 2));
            Assert.AreEqual(2, board.Update(0f, _ => 0f).Single().FactId, "같은 중요도·거리면 나중 사실");
        }

        [Test]
        public void DataHasBubbleSettingsAndInteractionNames()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            Assert.Greater(result.Data.Balance.Bubbles.MaxVisible, 0);
            Assert.Greater(result.Data.Balance.Bubbles.Seconds, 0f);
            Assert.IsTrue(result.Data.Interactions.All(x => !string.IsNullOrEmpty(x.Name)), "말풍선 아이콘 자리에 쓸 이름");
        }
    }
}
