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
        public void SleepingSpeakerLosesBubbleBeforeItsTimerExpires()
        {
            var board = new BubbleBoard(4, 3f);
            board.Add(B(1, 1, at: 10f));
            board.Add(B(2, 2, at: 10f));

            var active = board.Update(10.5f, Near, id => id.Value != 1);
            Assert.AreEqual(1, active.Count);
            Assert.AreEqual(2, active[0].FactId);
            Assert.AreEqual(1, board.Update(10.6f, Near).Count, "잠든 화자의 이전 말풍선은 다시 나타나지 않는다");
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
        public void PlaceSpreadsSidewaysBeforeStacking()
        {
            var view = new Rect(-10, -10, 20, 20);
            var free = BubbleLayout.Place(new Rect(0, 0, 2, 1), new List<Rect>(), new List<Rect>(), view, 0.1f, 1.6f);
            Assert.AreEqual(new Rect(0, 0, 2, 1), free, "장애물이 없으면 그대로");

            // 같은 자리 말풍선: 옆 2.1 이동이 위 1.1 × 세로 비용 3보다 싸서 옆으로, 좌우 같으면 왼쪽
            var obstacles = new List<Rect> { new Rect(0, 0, 2, 1) };
            var side = BubbleLayout.Place(new Rect(0, 0, 2, 1), obstacles, new List<Rect>(), view, 0.1f, 2.5f, 3f);
            Assert.AreEqual(0f, side.y, 1e-4f, "옆이 비면 위로 쌓지 않는다");
            Assert.AreEqual(-2.1f, side.x, 1e-4f, "같은 거리면 왼쪽");

            // 가로 이동 한도보다 멀면 위로 쌓는다
            var up = BubbleLayout.Place(new Rect(0, 0, 2, 1), obstacles, new List<Rect>(), view, 0.1f, 1f, 3f);
            Assert.AreEqual(0f, up.x, 1e-4f);
            Assert.AreEqual(1.1f, up.y, 1e-4f);

            // 반쯤 겹치면 가까운 오른쪽으로 조금만
            var near = BubbleLayout.Place(new Rect(1.5f, 0, 2, 1), obstacles, new List<Rect>(), view, 0.1f, 1.6f, 3f);
            var plain = BubbleLayout.Place(new Rect(0, 0, 2, 1), obstacles, new List<Rect>(), view, 0.1f, 2.5f, 1f);
            Assert.AreEqual(1.1f, plain.y, 1e-4f, "세로 비용이 1이면 짧은 위로");
            Assert.AreEqual(2.1f, near.x, 1e-4f);
            Assert.AreEqual(0f, near.y, 1e-4f);
        }

        [Test]
        public void PlaceStaysInsideViewAndAvoidsHud()
        {
            var view = new Rect(0, 0, 10, 10);
            // 화면 오른쪽 밖으로 나가면 안으로 밀어 넣는다(한도보다 멀어도)
            var edge = BubbleLayout.Place(new Rect(9.5f, 2, 3, 1), new List<Rect>(), new List<Rect>(), view, 0.1f, 0.5f);
            Assert.AreEqual(7f, edge.x, 1e-4f);
            Assert.AreEqual(2f, edge.y, 1e-4f);

            // 왼쪽 위 HUD 패널 밑이면 패널을 피한다(아래로는 내려가지 않는다)
            var hud = new List<Rect> { new Rect(0, 6, 4, 4) };
            var avoid = BubbleLayout.Place(new Rect(1, 5.5f, 2, 1), new List<Rect>(), hud, view, 0.1f, 4f);
            Assert.IsFalse(hud[0].Overlaps(avoid), avoid.ToString());
            Assert.GreaterOrEqual(avoid.y, 5.5f - 1e-4f, "꼬리가 머리를 가리키도록 아래로 가지 않는다");
            Assert.IsTrue(avoid.xMin >= view.xMin && avoid.xMax <= view.xMax && avoid.yMax <= view.yMax);

            // HUD를 피할 곳이 없으면 HUD를 빼고 말풍선만 피한다(화면 밖으로 쌓지 않는다)
            var wall = new List<Rect> { new Rect(0, 0, 10, 10) };
            var underHud = BubbleLayout.Place(new Rect(4, 2, 2, 1), new List<Rect>(), wall, view, 0.1f, 1f);
            Assert.AreEqual(new Rect(4, 2, 2, 1), underHud);

            // 말풍선끼리도 둘 곳이 없으면 위로 쌓는다
            var crowd = new List<Rect> { new Rect(3, 2, 4, 1) };
            var stacked = BubbleLayout.Place(new Rect(4, 2, 2, 1), crowd, new List<Rect>(), view, 0.1f, 1f, 100f);
            Assert.AreEqual(4f, stacked.x, 1e-4f);
            Assert.AreEqual(3.1f, stacked.y, 1e-4f);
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
        public void MindFacts_GetBubbles_WithKnownIconsAndArgs()
        {
            // 마음의 말풍선 (07, 17.2 N5): 태업·동기 생김 사실이 대사와 아이콘을 얻는다
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            var data = result.Data;
            foreach (var rule in data.Balance.Bubbles.Facts.Values)
            {
                CollectionAssert.Contains(Talehold.View.Ui.UiIcons.Known, rule.Icon, rule.LineKey + " 아이콘");
                Assert.IsTrue(data.Strings.Has(rule.LineKey), rule.LineKey + " 문자열");
            }
            var world = Talehold.Sim.Run.NewRun.Create(data, 11UL, "first_winter", Talehold.Sim.Run.RunPhase.Life);
            var a = world.Characters.All[0];
            var b = world.Characters.All[1];
            var shirk = world.Log.Record(0, Talehold.Sim.Log.LogType.Decision, "Shirked", 3, new[] { a.Id }, null, Talehold.Sim.Log.LogFlags.None,
                "log.grievance.Shirked", a.Name, "내 일이 아님");
            var sb = Talehold.View.Bubbles.BubbleLayout.FactBubble(data, shirk);
            Assert.IsNotNull(sb);
            StringAssert.Contains("내 일이 아님", sb.Value.text, "태업 이유가 말풍선에");
            new Talehold.Sim.Social.InteractionSystem(data).ApplyOutcome(world, a, b, data.Interaction("insult"), true);
            new Talehold.Sim.Social.InteractionSystem(data).ApplyOutcome(world, a, b, data.Interaction("insult"), true);
            var formed = world.Log.Permanent.Concat(world.Log.Volatile).First(e => e.SubType == "MotiveFormed");
            var gb = Talehold.View.Bubbles.BubbleLayout.FactBubble(data, formed);
            Assert.IsNotNull(gb);
            StringAssert.Contains(a.Name, gb.Value.text, "앙금 말풍선에 상대 이름");
            var chat = world.Log.Record(0, Talehold.Sim.Log.LogType.StateChange, "Recovered", 2, new[] { a.Id });
            Assert.IsNull(Talehold.View.Bubbles.BubbleLayout.FactBubble(data, chat), "규칙 없는 사실은 말풍선 없음");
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
