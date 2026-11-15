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

        // ---------- W6 말풍선 정리 (05 5.9) ----------

        [Test]
        public void WrapSplitsOnSpacesWithinLineChars()
        {
            var lines = BubbleLayout.Wrap("이 일 끝나면 좀 쉬자고. 다들 지쳤어.", 14, 2);
            CollectionAssert.AreEqual(new[] { "이 일 끝나면 좀 쉬자고.", "다들 지쳤어." }, lines);
            Assert.IsTrue(lines.All(l => l.Length <= 14));
            CollectionAssert.AreEqual(new[] { "짧다." }, BubbleLayout.Wrap("짧다.", 14, 2));
            Assert.AreEqual(0, BubbleLayout.Wrap(null, 14, 2).Count, "대사가 없으면 줄도 없다");
            Assert.AreEqual(0, BubbleLayout.Wrap("   ", 14, 2).Count);
        }

        [Test]
        public void WrapCutsLongWordsAndEllipsizesOverflow()
        {
            CollectionAssert.AreEqual(new[] { "가나다라마", "바사" }, BubbleLayout.Wrap("가나다라마바사", 5, 3), "한 줄보다 긴 낱말은 글자 단위로");
            var lines = BubbleLayout.Wrap("하나 둘 셋 넷 다섯 여섯 일곱 여덟 아홉", 6, 2);
            Assert.AreEqual(2, lines.Count);
            Assert.IsTrue(lines[1].EndsWith(BubbleLayout.Ellipsis), "넘치면 마지막 줄을 …로");
            Assert.IsTrue(lines.All(l => l.Length <= 6), string.Join("|", lines));
        }

        [Test]
        public void StackMovesUpAboveOverlappingBoxes()
        {
            var placed = new List<Rect> { new Rect(0, 0, 2, 1) };
            var free = BubbleLayout.Stack(new Rect(5, 0, 2, 1), placed, 0.1f);
            Assert.AreEqual(0f, free.y, "겹치지 않으면 그대로");

            var moved = BubbleLayout.Stack(new Rect(1, 0.5f, 2, 1), placed, 0.1f);
            Assert.AreEqual(1.1f, moved.y, 1e-4f, "겹친 상자 윗변 + 간격");
            placed.Add(moved);
            var third = BubbleLayout.Stack(new Rect(0.5f, 0.2f, 2, 1), placed, 0.1f);
            Assert.IsFalse(placed.Any(r => r.Overlaps(third)), "여러 번 겹쳐도 끝내 빈 자리로");
            Assert.AreEqual(2.2f, third.y, 1e-4f);
        }

        [Test]
        public void CoveredLabelsAndFailureKeys()
        {
            var bubbles = new List<Rect> { new Rect(0, 0, 2, 1) };
            Assert.IsTrue(BubbleLayout.Covered(new Rect(1, 0.5f, 1, 0.3f), bubbles));
            Assert.IsFalse(BubbleLayout.Covered(new Rect(3, 0, 1, 0.3f), bubbles));
            Assert.IsTrue(BubbleLayout.IsFailure("log.interaction.chat.fail"));
            Assert.IsFalse(BubbleLayout.IsFailure("log.interaction.chat"));
            Assert.IsFalse(BubbleLayout.IsFailure(null));
        }

        [Test]
        public void EveryInteractionHasADrawnBubbleIcon()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            var b = result.Data.Balance.Bubbles;
            Assert.Greater(b.LineChars, 0);
            Assert.Greater(b.MaxLines, 0);
            foreach (var x in result.Data.Interactions)
            {
                Assert.IsTrue(b.Icons.TryGetValue(x.Id, out var icon), x.Id + ": bubbles.icons에 없음");
                CollectionAssert.Contains(Talehold.View.Ui.UiIcons.Known, icon, x.Id + " → " + icon);
            }
        }
    }
}
