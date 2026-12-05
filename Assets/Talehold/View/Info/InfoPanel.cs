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

        /// <summary>
        /// Why: 행동 이유 문장(Detail = 툴팁 요인 줄), WhyToggle: 그 아래 접힌 [자세히], WhyTitle: 전투 결정 요인 줄 위의 작은 제목(누를 수 없다) (12.10, 07 7.8).
        /// </summary>
        public enum LineKind { Section, Text, Reason, Bar, LifeRow, Cause, AllToggle, Wallet, Stat, Skill, State, Warning, Why, WhyToggle, WhyTitle }
        public enum CardKind { None, Status, Stat, Skill }

        /// <summary>본문 한 줄 (씬 없이 시험한다).</summary>
        public sealed class Line
        {
            public LineKind Kind;
            public string Text;
            public float Value;
            public string Number;
            public string Label, Detail;
            public CardKind Card;
            public bool Star, Open, Bad; // Bad: 높을수록 나쁜 막대(스트레스)는 빨간색
            public int Entry;
            public override string ToString() => Kind + ":" + Text + ":" + Value + ":" + Number + ":" + Star + ":" + Open + ":" + Bad + ":" + Label + ":" + Detail + ":" + Card;
        }

        // 판 배치 (기준 해상도 픽셀, 07 7.8 W6 UI 3차)
        const float Width = 920f, Top = 84f, Bottom = 20f, Pad = 16f, HeaderHeight = 52f, TabHeight = 36f, TabWidth = 150f, Gap = 6f;
        const float BarHeight = 26f, ReasonIndent = 22f, CauseIndent = 44f;
        const float IllustrationWidth = 320f;

        SimRunner _runner;
        GameData _data;
        ResidentInfo _info;
        long _builtTick = -1;
        bool _allLife;
        bool _whyOpen; // 행동 이유의 [자세히] (07 7.8). 열 때마다 접힌다
        readonly HashSet<int> _expanded = new HashSet<int>();
        RectTransform _root, _panel, _content;
        ScrollRect _scroll;
        string _bodySig;
        float _bodyWidth;
        // 매 프레임 줄 목록·열쇠를 만들지 않게 (07 7.8 다시 짓기): 판 열쇠와 줄 목록을 만든 때의 상태
        bool _panelBuilt;
        CharacterId _panelId;
        string _panelHeader;
        Tab _panelTab;
        int _panelHeight = -1, _panelWidth = -1;
        int _version; // 줄 목록에 닿는 상태(펼침·전체 보기·[자세히])가 바뀌면 올린다
        ResidentInfo _linesInfo;
        int _linesVersion = -1;
        Tab _linesTab;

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
            _whyOpen = false;
            _version++;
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
            _version++;
            Draw();
            return true;
        }

        /// <summary>
        /// 자동 캡처용 (`-main3dShotWhy`): 행동 이유의 [자세히]를 펼치거나 접고, 이유 문장이 보이게 본문을 굴린다.
        /// 문장 줄이 없으면 아무것도 하지 않는다.
        /// </summary>
        public void RevealWhy(bool open)
        {
            if (_whyOpen != open) { _whyOpen = open; _version++; }
            Draw();
            if (_content == null || _scroll == null) return;
            var row = _content.Find("Why") as RectTransform;
            if (row == null) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            float view = _scroll.viewport.rect.height, total = _content.rect.height;
            if (total <= view) return;
            float top = -_content.InverseTransformPoint(row.position).y - 60f; // 제목 줄까지 보이게
            _scroll.verticalNormalizedPosition = Mathf.Clamp01(1f - top / (total - view));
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

        /// <summary>탭 본문 줄 목록 (07 7.8 W6 UI 3차). whyOpen: 행동 이유의 [자세히]를 펼쳤는가.</summary>
        public static List<Line> Lines(ResidentInfo info, Tab tab, bool allLife, ICollection<int> expanded, Talehold.Data.Text.Strings s, bool whyOpen = false)
        {
            var lines = new List<Line>();
            void Add(LineKind kind, string text, float value = 0f, string number = null) => lines.Add(new Line { Kind = kind, Text = text, Value = value, Number = number });
            if (info == null) return lines;
            switch (tab)
            {
                case Tab.Overview:
                    Add(LineKind.Section, info.Action);
                    var sentence = info.Why;
                    if (sentence != null && sentence.Kind == WhyKind.Battle)
                    {
                        // 전투 결정은 문장 없이 지금 줄 아래에 작은 제목과 요인 줄을 펼쳐 둔다 (11 Q92, 07 7.8)
                        if (info.ActionWhy.Count > 0)
                        {
                            Add(LineKind.WhyTitle, s.Get("info.detail.action_why"));
                            foreach (var l in info.ActionWhy) Add(LineKind.Reason, l);
                        }
                    }
                    else if (sentence != null && sentence.Kind != WhyKind.None)
                    {
                        // 지금 줄 바로 아래 이유 문장 + 접힌 [자세히] (12.10, 07 7.8). 문장 줄의 툴팁은 요인 줄
                        lines.Add(new Line { Kind = LineKind.Why, Text = sentence.Text, Detail = info.ActionWhyTip });
                        if (info.ActionWhy.Count > 0)
                        {
                            lines.Add(new Line { Kind = LineKind.WhyToggle, Text = s.Get(whyOpen ? "why.detail.open" : "why.detail.closed"), Open = whyOpen });
                            if (whyOpen) foreach (var l in info.ActionWhy) Add(LineKind.Reason, l);
                        }
                    }
                    if (info.Injury != null) Add(LineKind.Warning, info.Injury); // 부상 상태 (07, 04 단계 9b)
                    lines.Add(new Line { Kind = LineKind.Wallet, Text = info.Wallet, Number = info.Silver, Detail = info.Arrears ?? s.Get("info.detail.no_arrears"), Bad = info.Arrears != null });

                    Add(LineKind.Section, s.Get("info.detail.status"));
                    void State(LineKind kind, string text, string label, float value, string number, bool bad = false)
                        => lines.Add(new Line { Kind = kind, Text = text, Label = label, Value = value, Number = number, Card = CardKind.Status, Bad = bad });
                    State(LineKind.State, info.Mood, s.Get("info.detail.mood"), (info.MoodValue + 100f) / 2f, info.MoodValue.ToString("+0;-0;0"), info.MoodValue < 0);
                    State(LineKind.State, s.Get("info.detail.fatigue"), s.Get("info.detail.fatigue"), info.Fatigue, info.Fatigue.ToString("0"), true);
                    foreach (var (label, value) in info.Needs) State(LineKind.Bar, label, label, value, value.ToString("0"));
                    State(LineKind.Bar, info.Loyalty, s.Get("info.effect.loyalty"), info.LoyaltyValue, info.LoyaltyValue.ToString("0"));
                    State(LineKind.Bar, info.Stress, s.Get("info.effect.stress"), info.StressValue, info.StressValue.ToString("0"), true);

                    Add(LineKind.Section, s.Get("info.detail.stats"));
                    foreach (var (label, value, max) in info.Stats)
                        lines.Add(new Line { Kind = LineKind.Stat, Text = label, Label = label, Number = $"{value}/{max}", Value = max > 0 ? value * 100f / max : 0f, Card = CardKind.Stat });

                    Add(LineKind.Section, s.Get("info.detail.skills"));
                    foreach (var (label, level, max, xp, nextXp, interest) in info.Skills)
                    {
                        var detail = level >= max ? s.Get("info.detail.max_level", interest) : s.Get("info.detail.xp", xp.ToString("0"), nextXp.ToString("0"), interest);
                        lines.Add(new Line { Kind = LineKind.Skill, Text = label, Label = label, Number = s.Get("info.detail.level", level.ToString()), Detail = detail,
                            Value = max > 0 ? level * 100f / max : 0f, Card = CardKind.Skill });
                    }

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
                    if (info.LoyaltyWhy.Count > 0)
                    {
                        Add(LineKind.Section, s.Get("info.detail.loyalty_why"));
                        foreach (var l in info.LoyaltyWhy) Add(LineKind.Reason, l);
                    }
                    if (info.StressWhy.Count > 0)
                    {
                        Add(LineKind.Section, s.Get("info.detail.stress_why"));
                        foreach (var l in info.StressWhy) Add(LineKind.Reason, l);
                    }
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
            // 판 열쇠: 주민·머리띠·탭·창 크기. 매 프레임 문자열을 만들지 않고 값으로 견준다.
            int height = Mathf.RoundToInt(_root.rect.height), width = Mathf.RoundToInt(_root.rect.width);
            bool samePanel = info == null
                ? !_panelBuilt
                : _panelBuilt && _panelId.Equals(info.Id) && string.Equals(_panelHeader, info.Header) && _panelTab == Current
                  && _panelHeight == height && _panelWidth == width;
            if (!samePanel)
            {
                RemovePanel();
                if (info != null)
                {
                    BuildPanel(info);
                    _panelBuilt = true;
                    _panelId = info.Id;
                    _panelHeader = info.Header;
                    _panelTab = Current;
                    _panelHeight = height;
                    _panelWidth = width;
                }
            }
            if (info == null) return;

            // 줄 목록은 모델(틱마다 새로 지음)·탭·펼침 상태가 바뀐 프레임에만 만든다 (07 7.8 다시 짓기)
            if (_bodySig != null && ReferenceEquals(info, _linesInfo) && _linesVersion == _version && _linesTab == Current) return;
            _linesInfo = info;
            _linesVersion = _version;
            _linesTab = Current;
            var lines = Lines(info, Current, _allLife, _expanded, _data.Strings, _whyOpen);
            string bodySig = Signature(Current, lines);
            if (bodySig == _bodySig) return;
            bool sameTab = _bodySig != null && _bodySig.StartsWith(Current + "\n");
            UiKit.Clear(_content);
            for (int i = 0; i < lines.Count;)
            {
                if (lines[i].Card == CardKind.None) BuildLine(lines[i++]);
                else
                {
                    var card = lines[i].Card;
                    int start = i;
                    while (i < lines.Count && lines[i].Card == card) i++;
                    BuildGrid(lines.GetRange(start, i - start), card);
                }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            if (!sameTab) _scroll.verticalNormalizedPosition = 1f; // 탭을 바꾸면 맨 위로
            _bodySig = bodySig;
        }

        void RemovePanel()
        {
            _bodySig = null;
            _panelBuilt = false;
            _linesInfo = null;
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
            bool fullArt = illustration != null;
            illustration ??= ArtRegistry.Current.Find(new ArtKey(ArtKind.Portrait, resident.ArchetypeId, EmotionIds.Calm));
            float width = Mathf.Min(_root.rect.width - 2 * Pad, Width + (illustration != null ? IllustrationWidth : 0f));
            float artWidth = illustration != null && width >= 650f ? Mathf.Min(IllustrationWidth, width * 0.28f) : 0f;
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
                float tabWidth = Mathf.Min(TabWidth, (width - 2 * Pad - 2 * Gap) / 3f);
                AtTop(b.GetComponent<RectTransform>(), Pad + i * (tabWidth + Gap), HeaderHeight + Gap, tabWidth, TabHeight);
            }

            // 굴리는 본문
            float bodyTop = HeaderHeight + Gap + TabHeight + Gap;
            if (artWidth > 0f)
            {
                var field = UiKit.Image(inner, "Illustration Panel", UiTheme.PanelPlain, Color.Lerp(UiTheme.ParchmentDark, UiTheme.BorderLight, 0.20f));
                field.rectTransform.anchorMin = Vector2.zero;
                field.rectTransform.anchorMax = Vector2.up;
                field.rectTransform.offsetMin = new Vector2(Pad, Pad);
                field.rectTransform.offsetMax = new Vector2(artWidth + Pad - Gap, -bodyTop);
                var art = UiKit.Image(field.transform, "Resident Illustration", illustration, Color.white, false);
                art.preserveAspect = true;
                art.raycastTarget = false;
                if (fullArt) art.rectTransform.Fill(6, 12, 6, 12);
                else AtTop(art.rectTransform, 12, 12, artWidth - Gap - 24, artWidth - Gap - 24);
            }
            var viewport = UiKit.Image(inner, "Viewport", UiTheme.PanelPlain, new Color(0.36f, 0.27f, 0.18f, 0.06f)).rectTransform;
            viewport.GetComponent<Image>().raycastTarget = true; // 휠·끌기를 받는다
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(Pad + artWidth, Pad);
            viewport.offsetMax = new Vector2(-Pad, -bodyTop);
            _bodyWidth = width - 2 * Pad - artWidth - 28f;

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
                case LineKind.Warning:
                    TextRow("Injury", line.Text, 17, UiTheme.Bad, 0f, FontStyle.Bold);
                    break;
                case LineKind.Wallet:
                    WalletRow(line);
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
                        _version++;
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
                        _version++;
                        Draw();
                    });
                    break;
                }
                case LineKind.Why:
                {
                    // 이유 문장 (12.10). 마우스를 올리면 요인 줄 툴팁 (07 7.4)
                    var t = TextRow("Why", line.Text, 17, UiTheme.Ink, 0f);
                    string tip = line.Detail;
                    if (tip != null) HudTip.On(t, () => tip);
                    break;
                }
                case LineKind.WhyTitle:
                    TextRow("Why Title", line.Text, 15, UiTheme.InkMuted, ReasonIndent, FontStyle.Bold);
                    break;
                case LineKind.WhyToggle:
                {
                    var t = TextRow("Why Detail", line.Text, 15, UiTheme.InkMuted, ReasonIndent, FontStyle.Bold);
                    Clickable(t.transform.parent, () =>
                    {
                        _whyOpen = !_whyOpen;
                        _version++;
                        Draw();
                    });
                    break;
                }
            }
        }

        void WalletRow(Line line)
        {
            var row = UiKit.Image(_content, "Wallet", UiTheme.PanelPlain, Color.Lerp(UiTheme.ParchmentDark, UiTheme.GoldLight, 0.45f)).rectTransform;
            row.gameObject.AddComponent<LayoutElement>().minHeight = 56f;
            var icon = UiKit.Icon(row, "은", UiTheme.IconSilver, 38f, "hud_silver");
            icon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(12f, 0f), new Vector2(38f, 38f));
            var label = UiKit.Text(row, "Label", 14, UiTheme.InkMuted);
            AtTop(label.rectTransform, 62, 5, 130, 21);
            label.text = _data.Strings.Get("info.detail.wallet");
            var balance = UiKit.Text(row, "Balance", 21, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            AtTop(balance.rectTransform, 62, 22, Mathf.Max(120, _bodyWidth * 0.40f), 29);
            balance.text = line.Number;
            var arrears = UiKit.Text(row, "Arrears", 15, line.Bad ? UiTheme.Bad : UiTheme.InkMuted, TextAnchor.MiddleRight, line.Bad ? FontStyle.Bold : FontStyle.Normal);
            arrears.rectTransform.anchorMin = new Vector2(0.5f, 0);
            arrears.rectTransform.anchorMax = Vector2.one;
            arrears.rectTransform.offsetMin = new Vector2(4, 4);
            arrears.rectTransform.offsetMax = new Vector2(-12, -4);
            arrears.text = line.Detail;
        }

        // 카드의 폭은 레이아웃이 나누고, 좁은 창에선 열 수를 줄인다.
        void BuildGrid(List<Line> lines, CardKind kind)
        {
            int columns = kind == CardKind.Stat ? (_bodyWidth >= 470f ? 3 : 2) : (_bodyWidth >= 780f ? 4 : 2);
            if (_bodyWidth < 300f) columns = 1;
            float height = kind == CardKind.Skill ? 66f : 43f;
            for (int i = 0; i < lines.Count; i += columns)
            {
                var row = UiKit.Rect(kind + " Row", _content);
                row.gameObject.AddComponent<LayoutElement>().minHeight = height;
                var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.spacing = 6f;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = layout.childForceExpandHeight = true;
                for (int col = 0; col < columns; col++)
                {
                    if (i + col < lines.Count) BuildCard(row, lines[i + col], kind);
                    else UiKit.Rect("Empty", row).gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
                }
            }
        }

        static void BuildCard(Transform row, Line line, CardKind kind)
        {
            Color accent = kind == CardKind.Stat ? UiTheme.Gold : kind == CardKind.Skill ? UiTheme.IconPeople : line.Bad ? UiTheme.Bad : UiTheme.Good;
            var card = UiKit.Image(row, line.Label, UiTheme.PanelPlain, Color.Lerp(UiTheme.Parchment, accent, 0.13f)).rectTransform;
            card.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var label = UiKit.Text(card, "Label", 15, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.anchorMin = new Vector2(0, 1);
            label.rectTransform.anchorMax = new Vector2(0.59f, 1);
            label.rectTransform.offsetMin = new Vector2(9, -25);
            label.rectTransform.offsetMax = new Vector2(-2, -4);
            label.text = line.Label;
            var number = UiKit.Text(card, "Value", 16, UiTheme.Ink, TextAnchor.MiddleRight, FontStyle.Bold);
            number.rectTransform.anchorMin = new Vector2(0.45f, 1);
            number.rectTransform.anchorMax = Vector2.one;
            number.rectTransform.offsetMin = new Vector2(0, -25);
            number.rectTransform.offsetMax = new Vector2(-9, -4);
            number.text = line.Number;
            var bar = UiKit.Bar(card, "Meter", out var fill, out var fillImage);
            bar.anchorMin = new Vector2(0, 1);
            bar.anchorMax = Vector2.one;
            bar.offsetMin = new Vector2(9, -36);
            bar.offsetMax = new Vector2(-9, -29);
            UiKit.SetBar(fill, line.Value / 100f);
            fillImage.color = accent;
            if (kind != CardKind.Skill) return;
            var detail = UiKit.Text(card, "Detail", 13, UiTheme.InkMuted, TextAnchor.MiddleLeft);
            detail.rectTransform.anchorMin = new Vector2(0, 0);
            detail.rectTransform.anchorMax = new Vector2(1, 0);
            detail.rectTransform.offsetMin = new Vector2(9, 3);
            detail.rectTransform.offsetMax = new Vector2(-9, 29);
            detail.resizeTextForBestFit = true;
            detail.resizeTextMinSize = 11;
            detail.resizeTextMaxSize = 13;
            detail.text = line.Detail;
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
            float labelWidth = Mathf.Min(210f, _bodyWidth * 0.42f);
            float barWidth = Mathf.Max(30f, _bodyWidth - labelWidth - 64f);
            var label = UiKit.Text(row, "Label", 17, UiTheme.Ink);
            label.rectTransform.Place(new Vector2(0, 0.5f), Vector2.zero, new Vector2(labelWidth, BarHeight));
            label.text = line.Text;
            var bar = UiKit.Bar(row, "Meter", out var fill, out var fillImage);
            bar.Place(new Vector2(0, 0.5f), new Vector2(labelWidth, 0), new Vector2(barWidth, 12f));
            UiKit.SetBar(fill, line.Value / 100f);
            fillImage.color = line.Bad ? UiTheme.Bad : UiTheme.Good;
            if (line.Number == null) return;
            var number = UiKit.Text(row, "Number", 15, UiTheme.InkMuted);
            number.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(labelWidth + barWidth + 10f, 0), new Vector2(48f, BarHeight));
            number.text = line.Number;
        }
    }
}
