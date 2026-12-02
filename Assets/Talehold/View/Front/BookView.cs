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
            if (_view != null)
            {
                _view.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_view.gameObject);
            }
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
            var bookPanel = UiKit.Panel(_view, "Book");
            bookPanel.anchorMin = new Vector2(0.20f, 0.11f);
            bookPanel.anchorMax = new Vector2(0.80f, 0.92f);
            bookPanel.offsetMin = bookPanel.offsetMax = Vector2.zero;
            var inner = UiKit.Inner(bookPanel);
            var p = _book.pages[_page];
            var title = UiKit.Text(inner, "Title", 40, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.font = UiTheme.TitleFont;
            title.text = p.title;
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 24; title.resizeTextMaxSize = 40;
            title.rectTransform.Fill(28, 0, 28, 0);
            title.rectTransform.anchorMin = new Vector2(0, 1);
            title.rectTransform.offsetMin = new Vector2(28, -88);
            title.rectTransform.offsetMax = new Vector2(-28, -24);

            var content = ScrollBody(inner);
            if (p.cast.Count > 0) // 삽화 칸: 배역 초상화 2~3개 (07 7.10 구현 규칙)
            {
                var frame = UiKit.Image(content, "Illustration", UiTheme.ButtonFace, UiTheme.ParchmentDark);
                var layout = frame.gameObject.AddComponent<LayoutElement>();
                layout.preferredWidth = 140 * p.cast.Count + 40;
                layout.preferredHeight = 150;
                for (int i = 0; i < p.cast.Count; i++)
                {
                    var img = UiKit.Image(frame.transform, "Face", Portrait(p.cast[i]), Color.white, false);
                    img.preserveAspect = true;
                    img.rectTransform.anchorMin = new Vector2((float)i / p.cast.Count, 0);
                    img.rectTransform.anchorMax = new Vector2((float)(i + 1) / p.cast.Count, 1);
                    img.rectTransform.offsetMin = new Vector2(8, 10);
                    img.rectTransform.offsetMax = new Vector2(-8, -10);
                }
            }

            bool dense = p.lines.Count > 6;
            foreach (var l in p.lines)
            {
                var row = UiKit.Rect("Row", content);
                var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.spacing = 12;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = false;
                var rowSize = row.gameObject.AddComponent<LayoutElement>();
                rowSize.minHeight = dense ? 68 : 60;
                rowSize.flexibleWidth = 1;
                if (l.hasFace && l.face != null)
                {
                    var slot = UiKit.Rect("Portrait", row);
                    var size = slot.gameObject.AddComponent<LayoutElement>();
                    size.minWidth = size.preferredWidth = rowSize.minHeight - 6;
                    var face = UiKit.Image(slot, "Face", Portrait(l.face), Color.white, false);
                    face.preserveAspect = true;
                    face.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size.minWidth);
                }
                var line = UiKit.Text(row, "Line", dense ? 18 : 21, UiTheme.Ink, TextAnchor.MiddleLeft);
                line.text = l.text;
                var textSize = line.gameObject.AddComponent<LayoutElement>();
                textSize.minWidth = textSize.preferredWidth = 0;
                textSize.flexibleWidth = 1;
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

        static RectTransform ScrollBody(Transform parent)
        {
            var viewport = UiKit.Image(parent, "Body", null, Color.clear, false);
            viewport.raycastTarget = true;
            viewport.rectTransform.Fill(52, 88, 52, 100);
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = UiKit.Rect("Content", viewport.transform);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var track = UiKit.Image(parent, "Scrollbar", UiTheme.ButtonFace, UiTheme.ParchmentDark);
            track.raycastTarget = true;
            track.rectTransform.anchorMin = new Vector2(1, 0);
            track.rectTransform.anchorMax = Vector2.one;
            track.rectTransform.offsetMin = new Vector2(-42, 88);
            track.rectTransform.offsetMax = new Vector2(-26, -100);
            var slide = UiKit.Rect("Sliding Area", track.transform).Fill(2, 2, 2, 2);
            var thumb = UiKit.Image(slide, "Handle", UiTheme.ButtonFace, UiTheme.Gold);
            thumb.raycastTarget = true;
            thumb.rectTransform.Fill();
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = thumb.rectTransform;
            bar.targetGraphic = thumb;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.value = 1;

            var scroll = UiKit.Rect("Scroll", parent).Fill().gameObject.AddComponent<ScrollRect>();
            viewport.transform.SetParent(scroll.transform, false);
            track.transform.SetParent(scroll.transform, false);
            scroll.viewport = viewport.rectTransform;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return content;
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
