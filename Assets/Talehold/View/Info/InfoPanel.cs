using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.View.Art;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Info
{
    /// <summary>
    /// 캐릭터 정보창 (07 7.8, W6 UI 3차: HUD 양피지 판). 탭 3개(개요·관계·인생 기록).
    /// 열면 일시정지하고, 닫으면 열기 전 상태로 되돌린다. Sim 상태는 읽기만 한다.
    /// </summary>
    public sealed class InfoPanel : MonoBehaviour
    {
        public enum Tab { Overview, Relations, Life }

        public enum LineKind { Section, Text, Reason, Bar, LifeRow, Cause, AllToggle }

        /// <summary>본문 한 줄 (씬 없이 시험한다).</summary>
        public sealed class Line
        {
            public LineKind Kind;
            public string Text;
            public float Value;
            public string Number;
            public bool Star, Open, Bad; // Bad: 높을수록 나쁜 막대(스트레스)는 빨간색
            public int Entry;
            public override string ToString() => Kind + ":" + Text + ":" + Value + ":" + Number + ":" + Star + ":" + Open + ":" + Bad;
        }

        // 판 배치 (기준 해상도 픽셀, 07 7.8 W6 UI 3차)
        const float Width = 760f, Top = 84f, Bottom = 20f, Pad = 16f, HeaderHeight = 52f, TabHeight = 36f, TabWidth = 150f, Gap = 6f;
        const float BarLabelWidth = 190f, BarWidth = 300f, BarHeight = 26f, ReasonIndent = 22f, CauseIndent = 44f;
        const float IllustrationWidth = 340f;

        SimRunner _runner;
        GameData _data;
        ResidentInfo _info;
        long _builtTick = -1;
        bool _allLife;
        readonly HashSet<int> _expanded = new HashSet<int>();
        RectTransform _root, _panel, _content;
        ScrollRect _scroll;
        string _panelSig, _bodySig;

        public CharacterId? Open { get; private set; }
        public Tab Current { get; set; }
        public ResidentInfo Info => Refresh();

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        /// <summary>HUD 캔버스에 붙인다 (07 7.8 W6 UI 3차).</summary>
        public void Mount(RectTransform root)
        {
            _root = root;
            Draw();
        }

        /// <summary>정해진 탭으로 연다. 카드·고민 한 줄의 [왜?]는 개요 탭(07 7.3).</summary>
        public void Show(CharacterId id, Tab tab)
        {
            Current = tab;
            Show(id);
        }

        public void Show(CharacterId id)
        {
            Open = id;
            _runner.Hold("info", true); // 열면 시간이 멈춘다 (7.8)
            _builtTick = -1;
            _expanded.Clear();
            Draw();
        }

        /// <summary>소식에서 해당 주민의 인생 기록과 그 사실의 직접 원인을 연다.</summary>
        public bool ShowFact(CharacterId id, long factId)
        {
            if (_runner?.World == null || factId > int.MaxValue) return false;
            var info = ResidentInfo.Build(_runner.World, _data, id, true);
            var hit = info?.Life.FirstOrDefault(line => line.Entries.Any(x => x.Value == factId)); // 접힌 줄이면 그 줄 (17.14)
            if (hit == null) return false;
            factId = hit.Entry.Value;
            _allLife = true;
            Current = Tab.Life;
            Show(id);
            _expanded.Add((int)factId);
            _builtTick = -1;
            Draw();
            return true;
        }

        public void Close()
        {
            if (!Open.HasValue) return;
            Open = null;
            _info = null;
            _runner.Hold("info", false);
            Draw();
        }

        ResidentInfo Refresh()
        {
            if (!Open.HasValue) return null;
            if (_info == null || _builtTick != _runner.World.Clock.Tick)
            {
                _info = ResidentInfo.Build(_runner.World, _data, Open.Value, _allLife);
                _builtTick = _runner.World.Clock.Tick;
                if (_info == null) Close();
            }
            return _info;
        }

        void Update()
        {
            if (Open.HasValue && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
            Draw();
        }

        // ---------- 줄 목록 (씬 없이 시험) ----------

        /// <summary>탭 본문 줄 목록 (07 7.8 W6 UI 3차).</summary>
        public static List<Line> Lines(ResidentInfo info, Tab tab, bool allLife, ICollection<int> expanded, Talehold.Data.Text.Strings s)
        {
            var lines = new List<Line>();
            void Add(LineKind kind, string text, float value = 0f, string number = null) => lines.Add(new Line { Kind = kind, Text = text, Value = value, Number = number });
            if (info == null) return lines;
            switch (tab)
            {
                case Tab.Overview:
                    Add(LineKind.Section, info.Action);
                    if (info.Injury != null) Add(LineKind.Text, info.Injury); // 부상 상태 (07, 04 단계 9b)
                    foreach (var l in info.ActionWhy) Add(LineKind.Reason, l);
                    if (info.Concerns.Count > 0) // 마음에 걸리는 것 (07 7.8): 동기·직무 불만, 강도 막대 + 왜
                    {
                        Add(LineKind.Section, s.Get("info.concerns"));
                        foreach (var (label, value, why) in info.Concerns)
                        {
                            Add(LineKind.Bar, label, value, value.ToString("0"));
                            lines[lines.Count - 1].Bad = true;
                            if (why != null) Add(LineKind.Reason, why);
                        }
                    }
                    Add(LineKind.Section, info.Mood);
                    foreach (var l in info.MoodFactors) Add(LineKind.Reason, l);
                    if (info.Memories.Count > 0)
                    {
                        Add(LineKind.Section, s.Get("info.memories"));
                        foreach (var l in info.Memories) Add(LineKind.Reason, l);
                    }
                    foreach (var (label, value) in info.Needs) Add(LineKind.Bar, label, value, value.ToString("0"));
                    Add(LineKind.Bar, info.Loyalty, info.LoyaltyValue);
                    foreach (var l in info.LoyaltyWhy) Add(LineKind.Reason, l);
                    Add(LineKind.Bar, info.Stress, info.StressValue);
                    lines[lines.Count - 1].Bad = true;
                    foreach (var l in info.StressWhy) Add(LineKind.Reason, l);
                    Add(LineKind.Text, info.Wallet);
                    if (info.Arrears != null) Add(LineKind.Text, info.Arrears);
                    break;
                case Tab.Relations:
                    foreach (var r in info.Relations)
                    {
                        Add(LineKind.Section, r.Text);
                        Add(LineKind.Text, r.Axes);
                        if (r.Recent != null) Add(LineKind.Reason, r.Recent);
                    }
                    break;
                case Tab.Life:
                    Add(LineKind.AllToggle, (allLife ? "☑ " : "☐ ") + s.Get("info.life.all"));
                    Add(LineKind.Section, info.LifeTitle);
                    foreach (var line in info.Life)
                    {
                        bool open = expanded.Contains(line.Entry.Value);
                        string days = line.FirstDay != line.Day ? s.Get("info.life.days", line.FirstDay.ToString(), line.Day.ToString()) : line.Day.ToString();
                        string body = line.Repeats > 1 ? s.Get("info.life.repeat", line.Text, line.Repeats.ToString()) : line.Text; // 접은 줄 (17.14)
                        string text = (open ? "▼ " : "▶ ") + s.Get("info.life.line", days, body) + (line.Star ? "  " + s.Get("info.life.star") : "");
                        lines.Add(new Line { Kind = LineKind.LifeRow, Text = text, Star = line.Star, Open = open, Entry = line.Entry.Value });
                        if (!open) continue;
                        if (line.Causes.Count == 0) Add(LineKind.Cause, line.Root ?? s.Get("info.cause.none")); // 뿌리 사실 (07 7.8)
                        foreach (var cause in line.Causes) Add(LineKind.Cause, cause.Text);
                        foreach (var effect in line.Effects) Add(LineKind.Cause, effect); // 남긴 것 (07 7.8)
                        if (line.Repeats > 1) Add(LineKind.Cause, s.Get("info.life.repeat.days", string.Join("·", line.Days))); // 같은 일이 있던 날 (17.14)
                    }
                    break;
            }
            return lines;
        }

        /// <summary>본문을 다시 지을지 정하는 열쇠: 탭과 줄 내용.</summary>
        public static string Signature(Tab tab, IEnumerable<Line> lines) => tab + "\n" + string.Join("\n", lines.Select(l => l.ToString()));

        // ---------- 그리기 ----------

        /// <summary>그리기만. 바뀐 부분만 다시 짓는다. 에디터 스냅샷 도구도 부른다.</summary>
        public void Draw()
        {
            if (_root == null || _runner?.World == null) return;
            var info = Refresh();
            string panelSig = info == null ? null : info.Id.Value + "|" + info.Header + "|" + Current + "|" + Mathf.RoundToInt(_root.rect.height) + "|" + Mathf.RoundToInt(_root.rect.width);
            if (panelSig != _panelSig)
            {
                RemovePanel();
                if (info != null) BuildPanel(info);
                _panelSig = panelSig;
            }
            if (info == null) return;

            var lines = Lines(info, Current, _allLife, _expanded, _data.Strings);
            string bodySig = Signature(Current, lines);
            if (bodySig == _bodySig) return;
            bool sameTab = _bodySig != null && _bodySig.StartsWith(Current + "\n");
            UiKit.Clear(_content);
            foreach (var line in lines) BuildLine(line);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            if (!sameTab) _scroll.verticalNormalizedPosition = 1f; // 탭을 바꾸면 맨 위로
            _bodySig = bodySig;
        }

        void RemovePanel()
        {
            _panelSig = _bodySig = null;
            if (_panel == null) return;
            _panel.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_panel.gameObject);
            else DestroyImmediate(_panel.gameObject); // 에디터 스냅샷 도구
            _panel = _content = null;
            _scroll = null;
        }

        static RectTransform AtTop(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        void BuildPanel(ResidentInfo info)
        {
            var s = _data.Strings;
            float height = Mathf.Max(300f, _root.rect.height - Top - Bottom);
            var resident = _runner.World.Characters.Get(info.Id);
            var illustration = ArtRegistry.Current.Find(new ArtKey(ArtKind.Portrait, resident.ArchetypeId, "full"));
            float width = Mathf.Min(_root.rect.width - 2 * Pad, Width + (illustration != null ? IllustrationWidth : 0f));
            float artWidth = illustration != null ? Mathf.Min(IllustrationWidth, width * 0.3f) : 0f;
            _panel = UiKit.Panel(_root, "Info").Place(new Vector2(0.5f, 1f), new Vector2(0, -Top), new Vector2(width, height));
            var inner = UiKit.Inner(_panel);
            var head = UiKit.Header(inner, info.Header, "i", "hud_info");
            var title = head.Find("Title").GetComponent<Text>();
            title.rectTransform.sizeDelta = new Vector2(width - 170f, 34f);
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 13;
            title.resizeTextMaxSize = title.fontSize;
            UiKit.Button(head, "Close", Close, out var closeLabel, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(84, 30));
            closeLabel.text = s.Get("info.close");

            var tabs = new[] { (Tab.Overview, "info.tab.overview"), (Tab.Relations, "info.tab.relations"), (Tab.Life, "info.tab.life") };
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = tabs[i].Item1;
                var b = UiKit.Button(inner, "Tab " + tab, () => { Current = tab; Draw(); }, out var label, 17);
                b.GetComponent<Image>().color = tab == Current ? UiTheme.Gold : UiTheme.ParchmentDark;
                label.text = s.Get(tabs[i].Item2);
                AtTop(b.GetComponent<RectTransform>(), Pad + i * (TabWidth + Gap), HeaderHeight + Gap, TabWidth, TabHeight);
            }

            // 굴리는 본문
            float bodyTop = HeaderHeight + Gap + TabHeight + Gap;
            if (illustration != null)
            {
                var art = UiKit.Image(inner, "Resident Illustration", illustration, Color.white, false);
                art.preserveAspect = true;
                art.raycastTarget = false;
                art.rectTransform.anchorMin = Vector2.zero;
                art.rectTransform.anchorMax = Vector2.up;
                art.rectTransform.offsetMin = new Vector2(Pad, Pad);
                art.rectTransform.offsetMax = new Vector2(artWidth, -bodyTop);
            }
            var viewport = UiKit.Image(inner, "Viewport", UiTheme.PanelPlain, new Color(0.36f, 0.27f, 0.18f, 0.06f)).rectTransform;
            viewport.GetComponent<Image>().raycastTarget = true; // 휠·끌기를 받는다
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(Pad + artWidth, Pad);
            viewport.offsetMax = new Vector2(-Pad, -bodyTop);

            _content = UiKit.Rect("Content", viewport);
            _content.anchorMin = new Vector2(0, 1);
            _content.anchorMax = new Vector2(1, 1);
            _content.pivot = new Vector2(0.5f, 1);
            _content.offsetMin = _content.offsetMax = Vector2.zero;
            var layout = _content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 10, 14);
            layout.spacing = 3f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            _content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.content = _content;
            _scroll.viewport = viewport;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 30f;
        }

        /// <summary>들여쓰기 칸 안에 글 한 줄.</summary>
        Text TextRow(string name, string text, int size, Color color, float indent, FontStyle style = FontStyle.Normal, float topSpace = 0f)
        {
            var row = UiKit.Rect(name, _content);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(Mathf.RoundToInt(indent), 0, Mathf.RoundToInt(topSpace), 0);
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = false;
            var t = UiKit.Text(row, "Text", size, color, TextAnchor.UpperLeft, style);
            t.text = text;
            return t;
        }

        void BuildLine(Line line)
        {
            switch (line.Kind)
            {
                case LineKind.Section:
                    TextRow("Section", line.Text, 19, UiTheme.Ink, 0f, FontStyle.Bold, 8f);
                    break;
                case LineKind.Text:
                    TextRow("Text", line.Text, 17, UiTheme.Ink, 0f);
                    break;
                case LineKind.Reason:
                    TextRow("Reason", line.Text, 15, UiTheme.InkMuted, ReasonIndent);
                    break;
                case LineKind.Cause:
                    TextRow("Cause", line.Text, 15, UiTheme.InkMuted, CauseIndent);
                    break;
                case LineKind.Bar:
                    BarRow(line);
                    break;
                case LineKind.LifeRow:
                {
                    int entry = line.Entry;
                    var t = TextRow("Life " + entry, line.Text, 16, line.Star ? UiTheme.Gold : UiTheme.Ink, 0f, line.Star ? FontStyle.Bold : FontStyle.Normal);
                    Clickable(t.transform.parent, () =>
                    {
                        if (!_expanded.Remove(entry)) _expanded.Add(entry);
                        Draw();
                    });
                    break;
                }
                case LineKind.AllToggle:
                {
                    var t = TextRow("All", line.Text, 15, UiTheme.Ink, 0f, FontStyle.Bold);
                    Clickable(t.transform.parent, () =>
                    {
                        _allLife = !_allLife;
                        _builtTick = -1;
                        Draw();
                    });
                    break;
                }
            }
        }

        static void Clickable(Transform row, System.Action onClick)
        {
            var hit = row.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f); // 줄 전체를 누르는 자리
            var b = row.gameObject.AddComponent<Button>();
            b.targetGraphic = hit;
            var colors = b.colors;
            colors.highlightedColor = new Color(UiTheme.GoldLight.r, UiTheme.GoldLight.g, UiTheme.GoldLight.b, 0.6f);
            colors.normalColor = new Color(1f, 1f, 1f, 0f);
            b.colors = colors;
            b.onClick.AddListener(() => onClick());
        }

        void BarRow(Line line)
        {
            var row = UiKit.Rect("Bar", _content);
            row.gameObject.AddComponent<LayoutElement>().minHeight = BarHeight;
            var label = UiKit.Text(row, "Label", 17, UiTheme.Ink);
            label.rectTransform.Place(new Vector2(0, 0.5f), Vector2.zero, new Vector2(BarLabelWidth, BarHeight));
            label.text = line.Text;
            var bar = UiKit.Bar(row, "Meter", out var fill, out var fillImage);
            bar.Place(new Vector2(0, 0.5f), new Vector2(BarLabelWidth, 0), new Vector2(BarWidth, 12f));
            UiKit.SetBar(fill, line.Value / 100f);
            fillImage.color = line.Bad ? UiTheme.Bad : UiTheme.Good;
            if (line.Number == null) return;
            var number = UiKit.Text(row, "Number", 15, UiTheme.InkMuted);
            number.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(BarLabelWidth + BarWidth + 10f, 0), new Vector2(60f, BarHeight));
            number.text = line.Number;
        }
    }
}
