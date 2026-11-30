using System;
using System.Linq;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 타이틀과 메인 메뉴 (22.3). 디오라마 배경 위 화면 덮개(uGUI). 세계는 메뉴가 고른 뒤에 SimRunner가 만든다.
    /// 타이틀은 titleSeconds 뒤나 아무 키에 메뉴로 넘어간다.
    /// </summary>
    public sealed class FrontMenu : MonoBehaviour
    {
        SimRunner _runner;
        Action _enter;
        RectTransform _root, _title, _menu, _confirm;
        Text _message, _foot;
        RunSetupScreen _setup;
        float _shownAt;

        public bool OnTitle => _title != null && _title.gameObject.activeSelf;

        public void Build(SimRunner runner, Action enter)
        {
            _runner = runner;
            _enter = enter;
            var s = runner.Data.Strings;

            var canvasGo = new GameObject("Front Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32100;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            GameSettings.ExemptFromScale(scaler); // 시작 화면은 화면 전체 배치라 글자 크기 배율을 받지 않는다 (07 7.14)
            canvasGo.AddComponent<GraphicRaycaster>();
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
                es.transform.SetParent(transform, false);
                es.AddComponent<InputSystemUIInputModule>();
            }
            _root = (RectTransform)canvasGo.transform;

            // 타이틀
            _title = UiKit.Rect("Title", _root).Fill();
            var name = UiKit.Text(_title, "Name", 112, UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            name.font = UiTheme.TitleFont;
            name.text = s.Get("front.title");
            name.rectTransform.Place(new Vector2(0.5f, 0.6f), Vector2.zero, new Vector2(1400, 160));
            var sub = UiKit.Text(_title, "Subtitle", 34, UiTheme.Parchment, TextAnchor.MiddleCenter);
            sub.text = s.Get("front.subtitle");
            sub.rectTransform.Place(new Vector2(0.5f, 0.6f), new Vector2(0, -100), new Vector2(1200, 60));
            var press = UiKit.Text(_title, "Press", 24, UiTheme.Parchment, TextAnchor.MiddleCenter);
            press.text = s.Get("front.press");
            press.rectTransform.Place(new Vector2(0.5f, 0.2f), Vector2.zero, new Vector2(800, 40));

            BuildMenu();
            _shownAt = Time.unscaledTime;
            GameSettings.Current.Apply(); // 글자 크기 (07 7.14)
            var request = FrontRequest.Take();
            if (request != null) // 결말의 [같은 사람들로 다시]·[새 판]: 런 준비부터 (22.10)
            {
                _title.gameObject.SetActive(false);
                _foot.gameObject.SetActive(false);
                _setup = new RunSetupScreen(_root, _runner, BackToMenu, _enter, request);
                _setup.ReplayOpening = () => { _setup.Close(); PlayOpening(); };
                _setup.ShowSetup();
            }
        }

        void BuildMenu()
        {
            var s = _runner.Data.Strings;
            _menu = UiKit.Panel(_root, "Menu").Place(new Vector2(0, 0.5f), new Vector2(330, 0), new Vector2(520, 560));
            var inner = UiKit.Inner(_menu);
            var head = UiKit.Text(inner, "Head", 54, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            head.font = UiTheme.TitleFont;
            head.text = s.Get("front.title");
            head.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(460, 80));

            float y = -150;
            bool hasSave = Save.SaveService.Exists;
            if (hasSave)
            {
                var (line, stale) = ContinueInfo();
                Row(inner, ref y, s.Get("front.continue"), Continue, stale == null, stale != null ? s.Get(stale) : line); // 이어할 수 없으면 흐리게, 이유를 적는다
            }
            Row(inner, ref y, s.Get("front.new"), () => { if (Save.SaveService.Exists) ShowConfirm(); else OpenSetup(); }, true, null);
            var profile = PlayerProfile.Load(PlayerProfile.DefaultPath);
            var books = ChronicleArchive.LoadAll(ChronicleArchive.DefaultDir);
            Row(inner, ref y, s.Get("front.archive"), ShowArchive, books.Count > 0, books.Count > 0 ? null : s.Get("archive.empty")); // 이야기 보관소 (07 7.10)
            Row(inner, ref y, s.Get("front.settings"), OpenSettings, true, null); // 설정 (07 7.14)
            Row(inner, ref y, s.Get("front.quit"), Quit, true, null);

            _message = UiKit.Text(_menu, "Message", 18, UiTheme.Parchment, TextAnchor.UpperCenter);
            var messageBack = UiKit.Image(_menu, "Message Back", null, new Color(0, 0, 0, 0.6f)).rectTransform;
            messageBack.Place(new Vector2(0.5f, 0), new Vector2(0, -14), new Vector2(560, 64));
            messageBack.pivot = new Vector2(0.5f, 1); // 판 바로 아래에 매단다 (판 테두리에 가리지 않게)
            _message.transform.SetParent(messageBack, false);
            _message.rectTransform.Fill(12, 4, 12, 4);
            _message.alignment = TextAnchor.MiddleCenter;
            _message.text = "";
            messageBack.gameObject.SetActive(false);

            var foot = _foot = UiKit.Text(_root, "Foot", 18, UiTheme.Parchment, TextAnchor.LowerRight);
            foot.rectTransform.Place(new Vector2(1, 0), new Vector2(-440, 40), new Vector2(820, 60));
            string last = string.IsNullOrEmpty(profile.lastRunSummary) ? "" : s.Get("front.last", profile.lastRunSummary) + "\n";
            foot.text = last + s.Get("front.version", Application.version);

            _menu.gameObject.SetActive(false);
            foot.gameObject.SetActive(true);
        }

        void Row(Transform parent, ref float y, string text, Action click, bool enabled, string line)
        {
            var b = UiKit.Button(parent, "Button " + text, click ?? (() => { }), out var label, 26);
            b.interactable = enabled;
            label.text = text;
            ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(440, 56));
            y -= 62;
            if (line == null) return;
            var t = UiKit.Text(parent, "Line " + text, 17, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            t.text = line;
            t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, y + 8), new Vector2(480, 28));
            y -= 30;
        }

        (string line, string staleKey) ContinueInfo()
        {
            try
            {
                var save = Save.SaveService.Read();
                return (FrontMenuModel.ContinueLine(_runner.Data, save), FrontMenuModel.Incompatible(_runner.Data, save));
            }
            catch (Exception) { return ("", "front.continue.stale.broken"); }
        }

        void ShowConfirm()
        {
            var s = _runner.Data.Strings;
            if (_confirm != null) Destroy(_confirm.gameObject);
            _confirm = UiKit.Panel(_root, "Confirm").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680, 300));
            var inner = UiKit.Inner(_confirm);
            var q = UiKit.Text(inner, "Question", 24, UiTheme.Ink, TextAnchor.MiddleCenter);
            q.text = s.Get("front.new.confirm");
            q.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(600, 90));
            var yes = UiKit.Button(inner, "Yes", OpenSetup, out var yesLabel, 22);
            yesLabel.text = s.Get("front.yes");
            ((RectTransform)yes.transform).Place(new Vector2(0.5f, 0), new Vector2(-150, 56), new Vector2(260, 52));
            var no = UiKit.Button(inner, "No", () => { Destroy(_confirm.gameObject); _confirm = null; }, out var noLabel, 22);
            noLabel.text = s.Get("front.no");
            ((RectTransform)no.transform).Place(new Vector2(0.5f, 0), new Vector2(150, 56), new Vector2(260, 52));
        }

        void Continue()
        {
            if (_runner.Continue()) { _enter(); return; }
            // 이어할 수 없으면 이유를 적고 단추를 흐리게 (22.3): 같은 저장을 다시 눌러도 같은 결과다
            _message.text = string.IsNullOrEmpty(_runner.StartMessage) ? _runner.Data.Strings.Get("front.continue.failed")
                : _runner.StartMessage + "\n" + _runner.Data.Strings.Get("front.continue.failed");
            _message.transform.parent.gameObject.SetActive(true);
            foreach (var b in _menu.GetComponentsInChildren<Button>())
                if (b.name == "Button " + _runner.Data.Strings.Get("front.continue")) b.interactable = false;
        }

        /// <summary>새 판: 영주 이름 → 런 준비 (22.5, 22.6). 뒤로 가면 메뉴.</summary>
        void OpenSetup()
        {
            if (_confirm != null) { Destroy(_confirm.gameObject); _confirm = null; }
            _menu.gameObject.SetActive(false);
            _foot.gameObject.SetActive(false);
            _setup = new RunSetupScreen(_root, _runner, BackToMenu, _enter);
            _setup.ReplayOpening = () => { _setup.Close(); PlayOpening(); };
            if (OpeningModel.AutoPlay(PlayerProfile.Load(PlayerProfile.DefaultPath))) PlayOpening(); // 처음이면 오프닝부터 (22.4)
            else _setup.ShowName();
        }

        void PlayOpening()
        {
            var setup = _setup;
            OpeningScreen.Show(_root, _runner.Data, () => setup.ShowName());
        }

        // ---------- 이야기 보관소 (07 7.10 구현 규칙) ----------

        RectTransform _archive;
        BookView _reading;

        void ShowArchive()
        {
            var s = _runner.Data.Strings;
            _menu.gameObject.SetActive(false);
            _foot.gameObject.SetActive(false);
            if (_archive != null) Destroy(_archive.gameObject);
            var books = ChronicleArchive.LoadAll(ChronicleArchive.DefaultDir);
            _archive = UiKit.Panel(_root, "Archive").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 760));
            var inner = UiKit.Inner(_archive);
            var head = UiKit.Text(inner, "Head", 44, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            head.font = UiTheme.TitleFont;
            head.text = s.Get("archive.title");
            head.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(820, 64));
            float y = -110;
            foreach (var book in books.Take(9)) // 책등: 요새 · 결말 · 날짜
            {
                var b = book;
                string date = b.savedUtc != null && b.savedUtc.Length >= 8 ? b.savedUtc.Substring(0, 4) + "." + b.savedUtc.Substring(4, 2) + "." + b.savedUtc.Substring(6, 2) : "";
                var spine = UiKit.Button(inner, "Spine", () => OpenBook(b), out var label, 20);
                label.text = s.Get("archive.spine", b.fortress, b.result, date);
                ((RectTransform)spine.transform).Place(new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(820, 56));
                y -= 64;
            }
            var back = UiKit.Button(inner, "Back", CloseArchive, out var backLabel, 22);
            backLabel.text = s.Get("archive.back");
            ((RectTransform)back.transform).Place(new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(260, 54));
        }

        void OpenBook(ChronicleArchive.Book book)
        {
            _archive.gameObject.SetActive(false);
            _reading = new BookView(_root, _runner.Data, book, () => { _reading.Destroy(); _reading = null; _archive.gameObject.SetActive(true); }, "archive.back");
            _reading.Show(0);
        }

        void CloseArchive()
        {
            if (_archive != null) Destroy(_archive.gameObject);
            _archive = null;
            _menu.gameObject.SetActive(true);
            _foot.gameObject.SetActive(true);
        }

        void OpenSettings()
        {
            _menu.gameObject.SetActive(false);
            new SettingsScreen(_root, _runner.Data, () => _menu.gameObject.SetActive(true)).Show();
        }

        void BackToMenu()
        {
            _setup?.Close();
            _setup = null;
            _menu.gameObject.SetActive(true);
            _foot.gameObject.SetActive(true);
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void ShowMenu()
        {
            _title.gameObject.SetActive(false);
            _menu.gameObject.SetActive(true);
        }

        void Update()
        {
            if (!OnTitle) return;
            bool key = (Keyboard.current?.anyKey.wasPressedThisFrame ?? false) || (Mouse.current?.leftButton.wasPressedThisFrame ?? false);
            if (key || Time.unscaledTime - _shownAt >= _runner.Data.Balance.Front.TitleSeconds) ShowMenu();
        }
    }
}
