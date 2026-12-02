using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Log;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Front;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>결말·연대기 책 1차·세 단추 (22.10 구현 규칙, 22.12 단계 9).</summary>
    public class ChronicleBookTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World Run(params int[] rerolls)
        {
            var m = new RunSetupModel(_data, "first_winter", 4242, false);
            m.SetLordName("세린");
            foreach (int r in rerolls) m.Reroll(r);
            var w = m.Build(RunPhase.Life);
            for (int i = 0; i < 2 * SimClock.MinutesPerDay; i++) w.Tick();
            return w;
        }

        static string Dump(World w) =>
            string.Join("\n", ChronicleBook.Build(w, _data).Select(p => p.Title + "|" + string.Join("|", p.Lines.Select(l => l.Text + "#" + l.Face?.Value))));

        [Test]
        public void SameLog_SameBook()
        {
            var w = Run();
            Assert.AreEqual(Dump(w), Dump(w));
            Assert.AreEqual(Dump(Run()), Dump(Run()), "같은 시드·같은 입력 → 같은 책");
        }

        [Test]
        public void Pages_CoverTocChaptersPeopleLast()
        {
            var w = Run();
            var pages = ChronicleBook.Build(w, _data);
            Assert.AreEqual("세린 스트롱홀드 연대기", pages[0].Title);
            StringAssert.Contains("버텨 냈다", pages[0].Lines[1].Text, "함락이 아니면 버텨 낸 날");
            Assert.AreEqual(_data.Strings.Get("chronicle.toc"), pages[1].Title);
            Assert.IsTrue(pages.Any(p => p.Title == "1장 · 부임"), "지나온 장마다 한 쪽");
            Assert.Less(pages.FindIndex(p => p.Title.EndsWith("의 이야기")), pages.FindIndex(p => p.Title == "1장 · 부임"), "이야기들이 큰 일보다 먼저");
            var people = pages.First(p => p.Title == _data.Strings.Get("chronicle.people"));
            Assert.AreEqual(w.Characters.All.Count, people.Lines.Count, "주민마다 한 줄");
            Assert.IsTrue(people.Lines.All(l => l.Face.HasValue));
            Assert.AreEqual(_data.Strings.Get("chronicle.last"), pages.Last().Title);
        }

        [Test]
        public void MidnightEnding_UsesCompletedDaysAcrossResultAndProfile()
        {
            var world = new World(23UL, 20L * SimClock.MinutesPerDay, RunPhase.Ending);
            Assert.AreEqual(21, world.Clock.Day);
            StringAssert.Contains("20일을 버텨 냈다", ChronicleBook.Result(world, _data));
            Assert.AreEqual("20일을 버텨 냈다", PlayerProfile.Summarize(world, _data));
            Assert.AreEqual(20, ChronicleArchive.From(world, _data, "test").days);
        }

        [TestCase(1920, 1080, 8)]
        [TestCase(1920, 1080, 14)]
        [TestCase(1280, 720, 8)]
        [TestCase(1280, 720, 14)]
        public void PeoplePage_ScrollReachesLastRowAndKeepsPageControlsVisible(int width, int height, int count)
        {
            var root = new GameObject("Book test", typeof(RectTransform));
            var events = new GameObject("Book events", typeof(EventSystem));
            try
            {
                var rect = (RectTransform)root.transform;
                rect.sizeDelta = new Vector2(width, height);
                var book = new ChronicleArchive.Book();
                var people = new ChronicleArchive.Page { title = _data.Strings.Get("chronicle.people") };
                for (int i = 0; i < count; i++)
                    people.lines.Add(new ChronicleArchive.Line { text = "주민 " + (i + 1) + " · 마지막까지 요새에 남았다" });
                book.pages.Add(people);
                book.pages.Add(new ChronicleArchive.Page { title = _data.Strings.Get("chronicle.last") });
                new BookView(rect, _data, book, () => { }, "ending.next").Show();
                var scroll = root.GetComponentInChildren<ScrollRect>();
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                var viewport = scroll.viewport;
                var last = scroll.content.GetChild(count - 1);
                var next = root.GetComponentsInChildren<Button>().Single(b => b.GetComponentInChildren<Text>().text == _data.Strings.Get("ending.next"));
                var position = next.transform.position;
                Assert.IsFalse(next.transform.IsChildOf(viewport));
                Assert.IsTrue(next.interactable);

                scroll.OnScroll(new PointerEventData(events.GetComponent<EventSystem>()) { scrollDelta = new Vector2(0, -100) });
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, last);
                Assert.GreaterOrEqual(bounds.min.y, viewport.rect.yMin - 1, "마지막 행의 아래까지 읽을 수 있다");
                Assert.LessOrEqual(bounds.max.y, viewport.rect.yMax + 1, "마지막 행이 본문 안에 들어온다");
                Assert.AreEqual(position, next.transform.position);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(events);
            }
        }

        [Test]
        public void Fallen_SaysFallenDayAndSurvivors()
        {
            var w = Run();
            w.Characters.All[0].Status = CharacterStatus.Dead;
            w.Run.TransitionTo(w, RunPhase.Fallen);
            Assert.AreEqual(RunPhase.Chronicle, w.Run.Phase);
            Assert.IsTrue(ChronicleBook.Fallen(w));
            Assert.AreEqual($"세린 스트롱홀드는 {w.Clock.Day}일째 무너졌다", ChronicleBook.Result(w, _data));
            Assert.AreEqual($"{w.Clock.Day}일째 무너졌다", PlayerProfile.Summarize(w, _data));
            Assert.AreEqual(w.Characters.All.Count(c => c.Status == CharacterStatus.Active), ChronicleBook.Survivors(w).Count, "남은 사람 = 아직 요새에 있는 사람");
            Assert.IsFalse(ChronicleBook.Survivors(w).Any(c => c.Id == w.Characters.All[0].Id), "죽은 사람은 빠진다");
            var people = ChronicleBook.Build(w, _data).First(p => p.Title == _data.Strings.Get("chronicle.people"));
            StringAssert.Contains(_data.Strings.Get("chronicle.fate.Dead"), people.Lines[0].Text);
        }

        [Test]
        public void SamePeopleAgain_OpensTheSameDraft()
        {
            var fallen = Run(2, 5);
            fallen.Run.TransitionTo(fallen, RunPhase.Fallen);
            var setup = fallen.Setup;
            // EndingPanel.Restart(again: true)가 만드는 것과 같은 요청
            var request = new FrontRequest.Setup { CampaignId = setup.Campaign, Seed = setup.Seed, LordName = setup.LordName, Rerolls = setup.Rerolls.ToList() };
            var again = new RunSetupModel(_data, "demo", 1, true);
            again.Prefill(request);
            CollectionAssert.AreEqual(new[] { 2, 5 }, again.Rerolls);
            Assert.AreEqual("세린", again.LordName);
            Assert.AreEqual("first_winter", again.CampaignId);
            var rebuilt = again.Build(RunPhase.Prologue);
            CollectionAssert.AreEqual(fallen.Characters.All.Select(c => c.ArchetypeId + c.Name + string.Join(",", c.Traits)),
                rebuilt.Characters.All.Select(c => c.ArchetypeId + c.Name + string.Join(",", c.Traits)), "같은 드래프트 → 같은 8명");
        }

        [Test]
        public void Fallen_HeldPlacesAndWhoFled()
        {
            var w = Run();
            var plan = DeploymentSystem.DefaultPlan(w, _data);
            w.Battle = DeploymentSystem.StartBattle(w, _data, plan);
            var residents = w.Battle.Units.Where(u => u.Character != null && u.Zone != null).OrderBy(u => u.Character.Id.Value).ToList();
            Assert.Greater(residents.Count, 1, "기본 배치에 주민이 있어야 시험이 된다");
            residents[0].Down = true; // 쓰러진 사람은 지킨 자리에 들지 않는다

            var deserter = w.Characters.All.Last();
            var why = w.Log.Record(w.Clock.Tick, LogType.Interaction, "test", 2, new[] { deserter.Id }, textKey: "log.backstory.rivals", textArgs: new[] { "가", "나" });
            w.Log.Record(w.Clock.Tick, LogType.StateChange, Talehold.Sim.AI.Desertion.Kind, 4, new[] { deserter.Id },
                new[] { new CauseCandidate(why.Id, CauseKind.Condition, 1f) });
            deserter.Status = CharacterStatus.Deserted;
            w.Run.TransitionTo(w, RunPhase.Fallen);

            var held = ChronicleBook.HeldPlaces(w, _data);
            Assert.IsNotEmpty(held);
            var all = string.Join(" / ", held);
            var names = held.SelectMany(h => h.Substring(h.IndexOf(": ") + 2).Split(new[] { ", " }, System.StringSplitOptions.None)).ToList();
            CollectionAssert.DoesNotContain(names, residents[0].Character.Name, "쓰러진 사람은 빠진다");
            CollectionAssert.Contains(names, residents[1].Character.Name);
            StringAssert.Contains(_data.Strings.Get("place." + residents[1].Zone), all, "구역 이름으로 묶는다");

            var fled = ChronicleBook.Fled(w, _data);
            Assert.AreEqual(1, fled.Count);
            Assert.AreEqual(_data.Strings.Get("chronicle.fled.line", deserter.Name, _data.Strings.Get("log.backstory.rivals", "가", "나")), fled[0].Line, "이유 = 탈영 사실의 첫 원인 문장");

            var last = ChronicleBook.Build(w, _data).Last();
            Assert.IsTrue(last.Lines.Any(l => l.Text.StartsWith(_data.Strings.Get("chronicle.held"))), "마지막 장에 지킨 자리");
            Assert.IsTrue(last.Lines.Any(l => l.Text == fled[0].Line), "마지막 장에 떠난 사람");
        }

        [Test]
        public void NoBattle_NoHeldPlaces()
        {
            var w = Run();
            w.Run.TransitionTo(w, RunPhase.Fallen);
            Assert.IsEmpty(ChronicleBook.HeldPlaces(w, _data));
        }
    }
}
