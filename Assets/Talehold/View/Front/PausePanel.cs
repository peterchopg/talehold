using System;
using Talehold.Data;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 지난 이야기 카드와 일시정지 메뉴 (22.9 구현 규칙 단계 8). HUD 덮개 위에 그린다.
    /// </summary>
    public sealed class PausePanel : MonoBehaviour
    {
        SimRunner _runner;
        RectTransform _root, _menu, _resume;
        bool _wasPaused;

        GameData Data => _runner.Data;
        public bool MenuOpen => _menu != null;
        public bool CardOpen => _resume != null;

        public void Build(SimRunner runner, RectTransform root)
        {
            _runner = runner;
            _root = root;
        }

        // ---------- 지난 이야기 카드 ----------

        public void ShowResume()
        {
            var world = _runner.World;
            if (world == null) return;
            var card = ResumeModel.For(world, Data);
            var s = Data.Strings;
            _runner.Paused = true; // 카드 동안과 [계속] 뒤에도 멈춘 채 (22.9)

            _resume = UiKit.Panel(_root, "Resume Card").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 680));
            var inner = UiKit.Inner(_resume);
            var title = UiKit.Text(inner, "Title", 36, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.font = UiTheme.TitleFont;
            title.text = card.Title;
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 20; title.resizeTextMaxSize = 36;
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(760, 60));

            float y = -100;
            Head(inner, s.Get("resume.recent"), ref y);
            if (card.Recent.Count == 0) Line(inner, s.Get("resume.recent.none"), null, ref y);
            foreach (var h in card.Recent) Line(inner, h.Text, h.Face, ref y);

            if (card.Next != null)
            {
                Head(inner, s.Get("resume.next"), ref y);
                Line(inner, card.Next, null, ref y);
            }

            Head(inner, s.Get("resume.worried.head"), ref y);
            if (card.Worried.Count == 0) Line(inner, s.Get("resume.worried.none"), null, ref y);
            foreach (var w in card.Worried) Line(inner, w.Line, w.Id, ref y);

            var button = UiKit.Button(inner, "Continue", CloseResume, out var label, 24);
            label.text = s.Get("resume.continue");
            ((RectTransform)button.transform).Place(new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(320, 56));
        }

        void CloseResume()
        {
            if (_resume != null) Destroy(_resume.gameObject);
            _resume = null;
        }

        void Head(Transform parent, string text, ref float y)
        {
            if (y < -100) y -= 14; // 앞 묶음과 띄운다
            var t = UiKit.Text(parent, "Head", 21, UiTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.text = text;
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(40, y), new Vector2(740, 30));
            y -= 36;
        }

        void Line(Transform parent, string text, Talehold.Sim.Core.CharacterId? face, ref float y)
        {
            var c = face.HasValue ? _runner.World.Characters.Get(face.Value) : null;
            if (c != null)
            {
                var img = UiKit.Image(parent, "Face", Art.ArtRegistry.Current.Portrait(c.ArchetypeId, EmotionIds.Calm)
                    ?? PlaceholderPortrait.Get(Data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, EmotionIds.Calm), Color.white, false);
                img.preserveAspect = true;
                img.rectTransform.Place(new Vector2(0, 1), new Vector2(40, y + 4), new Vector2(52, 52));
            }
            var t = UiKit.Text(parent, "Line", 19, UiTheme.Ink, TextAnchor.MiddleLeft);
            t.text = text;
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(c != null ? 104 : 40, y), new Vector2(c != null ? 676 : 740, 48));
            y -= c != null ? 56 : 40;
        }

        // ---------- 일시정지 메뉴 ----------

        public void ToggleMenu()
        {
            if (_reading != null) { _reading.Destroy(); _reading = null; _menu?.gameObject.SetActive(true); return; }
            if (_menu != null) { CloseMenu(); return; }
            if (_runner.World == null) return;
            var s = Data.Strings;
            _wasPaused = _runner.Paused;
            _runner.Paused = true;

            _menu = UiKit.Rect("Pause Menu", _root).Fill();
            var dim = UiKit.Image(_menu, "Dim", null, new Color(0, 0, 0, 0.45f));
            dim.rectTransform.Fill();
            dim.raycastTarget = true; // 뒤의 화면을 누르지 않게
            var panel = UiKit.Panel(_menu, "Panel").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(480, 480));
            var inner = UiKit.Inner(panel);
            var title = UiKit.Text(inner, "Title", 40, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.font = UiTheme.TitleFont;
            title.text = s.Get("pause.title");
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(420, 60));

            float y = -110;
            Row(inner, s.Get("pause.continue"), CloseMenu, true, ref y);
            Row(inner, s.Get("pause.settings"), () => { _menu.gameObject.SetActive(false); new SettingsScreen(_root, Data, () => _menu.gameObject.SetActive(true)).Show(); }, true, ref y); // 설정 (07 7.14)
            Row(inner, s.Get("pause.chronicle"), OpenChronicle, true, ref y); // 지금 시점까지의 연대기 책, 읽기만 (22.9)
            Row(inner, s.Get("pause.menu"), SaveToMenu, true, ref y);
            Row(inner, s.Get("pause.quit"), SaveAndQuit, true, ref y);
        }

        void Row(Transform parent, string text, Action click, bool enabled, ref float y)
        {
            var b = UiKit.Button(parent, "Button " + text, click, out var label, 22);
            label.text = text;
            b.interactable = enabled;
            ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(400, 54));
            y -= 66;
        }

        BookView _reading;

        void OpenChronicle()
        {
            _menu.gameObject.SetActive(false);
            var book = ChronicleArchive.From(_runner.World, Data, System.DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            _reading = new BookView(_root, Data, book, () => { _reading.Destroy(); _reading = null; _menu.gameObject.SetActive(true); }, "archive.back");
            _reading.Show(0);
        }

        void CloseMenu()
        {
            if (_menu != null) Destroy(_menu.gameObject);
            _menu = null;
            _runner.Paused = _wasPaused;
        }

        void SaveToMenu()
        {
            _runner.SaveNow();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); // 장면을 다시 읽으면 타이틀·메뉴부터 (22.9)
        }

        void SaveAndQuit()
        {
            _runner.SaveNow();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
