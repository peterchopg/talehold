using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 결말 카드 → 연대기 책 → 세 단추 (22.10 구현 규칙 단계 9). Main3D의 HUD 덮개 위에 그린다.
    /// </summary>
    public sealed class EndingPanel : MonoBehaviour
    {
        SimRunner _runner;
        RectTransform _root, _view;
        CanvasGroup _fade;
        float _shownAt;
        enum Stage { None, Card, Book, Over }
        Stage _stage;
        List<ChronicleBook.Page> _pages;
        int _page;
        bool _sent;

        GameData Data => _runner.Data;

        public void Build(SimRunner runner, RectTransform root)
        {
            _runner = runner;
            _root = root;
        }

        void Update()
        {
            var world = _runner.World;
            if (world == null) return;
            var phase = world.Run.Phase;
            if ((phase == RunPhase.Ending || phase == RunPhase.Chronicle) && _stage == Stage.None) ShowCard();
            else if (phase == RunPhase.Chronicle && _stage == Stage.Card && _sent) { _sent = false; ShowBook(); } // 엔딩 카드 확인 뒤
            else if (phase == RunPhase.Over && _stage != Stage.Over) ShowOver();
            if (_fade != null) _fade.alpha = Mathf.Clamp01((Time.unscaledTime - _shownAt) / Mathf.Max(0.01f, Data.Balance.Front.FallFadeSeconds));
        }

        RectTransform Screen(string name, float dim)
        {
            if (_view != null) Destroy(_view.gameObject);
            _view = UiKit.Rect(name, _root).Fill();
            var back = UiKit.Image(_view, "Dim", null, new Color(0, 0, 0, dim));
            back.rectTransform.Fill();
            back.raycastTarget = true; // 뒤의 게임 화면을 누르지 않게
            return _view;
        }

        // ---------- 결말 카드 ----------

        void ShowCard()
        {
            _stage = Stage.Card;
            var world = _runner.World;
            var s = Data.Strings;
            var view = Screen("Ending Card", 0.88f);
            _fade = view.gameObject.AddComponent<CanvasGroup>(); // 화면이 어두워지며 자막 (22.10)
            _fade.alpha = 0;
            _shownAt = Time.unscaledTime;

            var ending = ChronicleBook.Ending(world, Data); // 엔딩 판정 (02 2.7)
            var caption = UiKit.Text(view, "Result", 52, ChronicleBook.Fallen(world) ? UiTheme.Bad : UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            caption.font = UiTheme.TitleFont;
            caption.text = ChronicleBook.Result(world, Data);
            caption.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0, ending != null ? 270 : 220), new Vector2(1600, 90));

            if (ending != null)
            {
                var campaign = Data.Campaign(world.Setup.Campaign);
                var name = UiKit.Text(view, "Ending", 30, UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
                name.font = UiTheme.TitleFont;
                name.text = s.Get(campaign.EndingKey(ending.Ending) + ".name");
                name.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0, 350), new Vector2(1200, 50));
                var text = UiKit.Text(view, "Ending Text", 22, UiTheme.Parchment, TextAnchor.MiddleCenter);
                text.text = s.Get(campaign.EndingKey(ending.Ending) + ".text");
                text.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0, 180), new Vector2(1300, 70));
            }

            var head = UiKit.Text(view, "Survivors Head", 24, UiTheme.Parchment, TextAnchor.MiddleCenter, FontStyle.Bold);
            head.text = s.Get("ending.survivors");
            head.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0, 100), new Vector2(800, 36));
            var survivors = ChronicleBook.Survivors(world);
            if (survivors.Count == 0)
            {
                var none = UiKit.Text(view, "None", 22, UiTheme.Parchment, TextAnchor.MiddleCenter);
                none.text = s.Get("chronicle.survivors.none");
                none.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(800, 40));
            }
            float w = 130, x0 = -(survivors.Count - 1) * w / 2f;
            for (int i = 0; i < survivors.Count; i++)
            {
                var c = survivors[i];
                var face = UiKit.Image(view, "Face", Art.ArtRegistry.Current.Portrait(c.ArchetypeId, EmotionIds.Calm)
                    ?? PlaceholderPortrait.Get(Data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, EmotionIds.Calm), Color.white, false);
                face.preserveAspect = true;
                face.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(x0 + i * w, 20), new Vector2(104, 104));
                var name = UiKit.Text(view, "Name", 20, UiTheme.Parchment, TextAnchor.MiddleCenter);
                name.text = c.Name;
                name.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(x0 + i * w, -50), new Vector2(124, 30));
            }

            if (ChronicleBook.Fallen(world)) // 끝까지 지킨 자리와 떠난 사람 (02 2.7)
            {
                var lines = new List<string>();
                var held = ChronicleBook.HeldPlaces(world, Data);
                if (held.Count > 0) lines.Add(s.Get("chronicle.held") + " — " + string.Join(" · ", held));
                lines.AddRange(ChronicleBook.Fled(world, Data).Select(f => f.Line));
                var cost = UiKit.Text(view, "Cost", 20, UiTheme.Parchment, TextAnchor.UpperCenter);
                cost.text = string.Join("\n", lines);
                cost.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0, -100), new Vector2(1400, 90));
            }

            var b = UiKit.Button(view, "Open", OpenChronicle, out var label, 26);
            label.text = s.Get("ending.open");
            ((RectTransform)b.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0, -230), new Vector2(380, 64));
        }

        void OpenChronicle()
        {
            var world = _runner.World;
            if (world.Run.Phase == RunPhase.Ending)
            {
                if (_sent) return;
                _sent = true;
                world.Enqueue(new AcknowledgeCommand()); // 엔딩 카드 확인 → 연대기 (02 2.3)
                _runner.Paused = false;
                return;
            }
            ShowBook();
        }

        // ---------- 연대기 책 ----------

        void ShowBook()
        {
            _stage = Stage.Book;
            _fade = null;
            _pages = ChronicleBook.Build(_runner.World, Data);
            _page = 0;
            DrawPage();
        }

        void DrawPage()
        {
            var s = Data.Strings;
            var view = Screen("Chronicle", 0.7f);
            var book = UiKit.Panel(view, "Book").Place(new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(1100, 820));
            var inner = UiKit.Inner(book);
            var page = _pages[_page];
            var title = UiKit.Text(inner, "Title", 40, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.font = UiTheme.TitleFont;
            title.text = page.Title;
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(1000, 64));

            float y = -120;
            bool dense = page.Lines.Count > 6; // 사람들 쪽은 촘촘하게
            foreach (var (text, faceId) in page.Lines)
            {
                var c = faceId.HasValue ? _runner.World.Characters.Get(faceId.Value) : null;
                float h = dense ? 70 : 64;
                if (c != null)
                {
                    var face = UiKit.Image(inner, "Face", Art.ArtRegistry.Current.Portrait(c.ArchetypeId, EmotionIds.Calm)
                        ?? PlaceholderPortrait.Get(Data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, EmotionIds.Calm), Color.white, false);
                    face.preserveAspect = true;
                    face.rectTransform.Place(new Vector2(0, 1), new Vector2(60, y), new Vector2(h - 6, h - 6));
                }
                var line = UiKit.Text(inner, "Line", dense ? 18 : 22, UiTheme.Ink, TextAnchor.MiddleLeft);
                line.text = text;
                line.rectTransform.Place(new Vector2(0, 1), new Vector2(c != null ? 60 + h + 6 : 60, y), new Vector2(c != null ? 980 - h - 6 : 980, h));
                y -= h + 6;
            }

            var counter = UiKit.Text(inner, "Page", 18, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            counter.text = s.Get("ending.page", (_page + 1).ToString(), _pages.Count.ToString());
            counter.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(200, 30));
            var prev = UiKit.Button(inner, "Prev", () => { _page--; DrawPage(); }, out var prevLabel, 20);
            prevLabel.text = s.Get("ending.prev");
            prev.interactable = _page > 0;
            ((RectTransform)prev.transform).Place(new Vector2(0, 0), new Vector2(40, 20), new Vector2(180, 50));
            bool lastPage = _page == _pages.Count - 1;
            var next = UiKit.Button(inner, "Next", lastPage ? (System.Action)CloseBook : () => { _page++; DrawPage(); }, out var nextLabel, 20);
            nextLabel.text = s.Get(lastPage ? "ending.close" : "ending.next");
            ((RectTransform)next.transform).Place(new Vector2(1, 0), new Vector2(-40, 20), new Vector2(lastPage ? 220 : 180, 50));
        }

        void CloseBook()
        {
            var world = _runner.World;
            if (world.Run.Phase != RunPhase.Chronicle) return;
            world.Enqueue(new AcknowledgeCommand()); // 연대기 확인 → Over (저장 삭제·프로필 한 줄은 SimRunner)
            _runner.Paused = false;
        }

        // ---------- 세 단추 ----------

        void ShowOver()
        {
            _stage = Stage.Over;
            _fade = null;
            var world = _runner.World;
            var s = Data.Strings;
            var view = Screen("Over", 0.8f);
            var panel = UiKit.Panel(view, "Panel").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 460));
            var inner = UiKit.Inner(panel);
            var title = UiKit.Text(inner, "Title", 40, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.font = UiTheme.TitleFont;
            title.text = s.Get("ending.over");
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(560, 60));
            var result = UiKit.Text(inner, "Result", 22, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            result.text = ChronicleBook.Result(world, Data);
            result.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -100), new Vector2(560, 36));

            float y = -170;
            Row(inner, s.Get("ending.again"), () => Restart(again: true), ref y);
            Row(inner, s.Get("ending.new"), () => Restart(again: false), ref y);
            Row(inner, s.Get("ending.menu"), () => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex), ref y);
        }

        static void Row(Transform parent, string text, System.Action click, ref float y)
        {
            var b = UiKit.Button(parent, "Button " + text, click, out var label, 24);
            label.text = text;
            ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(440, 60));
            y -= 76;
        }

        /// <summary>같은 사람들로 다시: 같은 캠페인·시드·이름·다시 뽑기. 새 판: 새 시드, 이름만 이어서 (22.10).</summary>
        void Restart(bool again)
        {
            var setup = _runner.World.Setup;
            FrontRequest.Pending = new FrontRequest.Setup
            {
                CampaignId = setup?.Campaign,
                Seed = again && setup != null ? setup.Seed : SimRunner.FreshSeed(),
                LordName = setup?.LordName,
                Rerolls = again && setup?.Rerolls != null ? setup.Rerolls.ToList() : new List<int>(),
            };
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
