using System;
using System.IO;
using Talehold.Data;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 연대기 책 한 쪽 그리기 (07 7.10). 결말 화면과 이야기 보관소가 함께 쓴다. 보관 형식만 읽는다.
    /// </summary>
    public sealed class BookView
    {
        readonly GameData _data;
        readonly RectTransform _root;
        readonly ChronicleArchive.Book _book;
        readonly Action _close;
        readonly string _closeKey;
        RectTransform _view;
        Text _message;
        int _page;

        public BookView(RectTransform root, GameData data, ChronicleArchive.Book book, Action close, string closeKey)
        {
            _root = root;
            _data = data;
            _book = book;
            _close = close;
            _closeKey = closeKey;
        }

        public void Destroy()
        {
            if (_view != null) UnityEngine.Object.Destroy(_view.gameObject);
            _view = null;
        }

        Sprite Portrait(ChronicleArchive.FaceRef f) =>
            Art.ArtRegistry.Current.Portrait(f.archetype, EmotionIds.Calm)
            ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, f.archetype, f.race, f.job, EmotionIds.Calm);

        public void Show(int page = 0)
        {
            _page = Mathf.Clamp(page, 0, _book.pages.Count - 1);
            Destroy();
            var s = _data.Strings;
            _view = UiKit.Rect("Chronicle", _root).Fill();
            var dim = UiKit.Image(_view, "Dim", null, new Color(0, 0, 0, 0.7f));
            dim.rectTransform.Fill();
            dim.raycastTarget = true;
            var bookPanel = UiKit.Panel(_view, "Book").Place(new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(1100, 860));
            var inner = UiKit.Inner(bookPanel);
            var p = _book.pages[_page];
            var title = UiKit.Text(inner, "Title", 40, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.font = UiTheme.TitleFont;
            title.text = p.title;
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 24; title.resizeTextMaxSize = 40;
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(1000, 64));

            float y = -100;
            if (p.cast.Count > 0) // 삽화 칸: 배역 초상화 2~3개 (07 7.10 구현 규칙)
            {
                var frame = UiKit.Image(inner, "Illustration", UiTheme.ButtonFace, UiTheme.ParchmentDark);
                frame.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(140 * p.cast.Count + 40, 150));
                for (int i = 0; i < p.cast.Count; i++)
                {
                    var img = UiKit.Image(frame.transform, "Face", Portrait(p.cast[i]), Color.white, false);
                    img.preserveAspect = true;
                    img.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(20 + i * 140, 0), new Vector2(130, 130));
                }
                y -= 166;
            }

            bool dense = p.lines.Count > 6;
            foreach (var l in p.lines)
            {
                float h = dense ? 68 : 60;
                if (l.hasFace && l.face != null)
                {
                    var face = UiKit.Image(inner, "Face", Portrait(l.face), Color.white, false);
                    face.preserveAspect = true;
                    face.rectTransform.Place(new Vector2(0, 1), new Vector2(60, y), new Vector2(h - 6, h - 6));
                }
                bool withFace = l.hasFace && l.face != null;
                var line = UiKit.Text(inner, "Line", dense ? 18 : 21, UiTheme.Ink, TextAnchor.MiddleLeft);
                line.text = l.text;
                line.rectTransform.Place(new Vector2(0, 1), new Vector2(withFace ? 60 + h + 6 : 60, y), new Vector2(withFace ? 980 - h - 6 : 980, h));
                y -= h + 4;
            }

            var counter = UiKit.Text(inner, "Page", 18, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            counter.text = s.Get("ending.page", (_page + 1).ToString(), _book.pages.Count.ToString());
            counter.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(200, 30));
            Btn(inner, s.Get("ending.prev"), () => Show(_page - 1), _page > 0, new Vector2(0, 0), new Vector2(40, 20), 160);
            bool last = _page == _book.pages.Count - 1;
            Btn(inner, s.Get(last ? _closeKey : "ending.next"), last ? _close : () => Show(_page + 1), true, new Vector2(1, 0), new Vector2(-40, 20), 200);

            // 내보내기: 이 쪽 PNG, 책 전체 글 (07 7.10)
            Btn(_view, s.Get("chronicle.save.page"), SavePage, true, new Vector2(0.5f, 0), new Vector2(-130, 14), 240);
            Btn(_view, s.Get("chronicle.save.book"), SaveBook, true, new Vector2(0.5f, 0), new Vector2(130, 14), 240);
            _message = UiKit.Text(_view, "Message", 18, UiTheme.Parchment, TextAnchor.MiddleCenter);
            _message.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(1400, 30));
        }

        void SavePage()
        {
            Directory.CreateDirectory(ChronicleArchive.DefaultDir);
            string path = Path.Combine(ChronicleArchive.DefaultDir, _book.id + "-p" + (_page + 1) + ".png");
            ScreenCapture.CaptureScreenshot(path);
            _message.text = _data.Strings.Get("chronicle.saved", path);
        }

        void SaveBook()
        {
            string path = ChronicleArchive.ExportText(_book, ChronicleArchive.DefaultDir);
            _message.text = _data.Strings.Get("chronicle.saved", path);
        }

        static void Btn(Transform parent, string text, Action click, bool enabled, Vector2 anchor, Vector2 pos, float width)
        {
            var b = UiKit.Button(parent, "Button " + text, click, out var label, 20);
            label.text = text;
            b.interactable = enabled;
            ((RectTransform)b.transform).Place(anchor, pos, new Vector2(width, 50));
        }
    }
}
