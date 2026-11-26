using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Events
{
    /// <summary>
    /// 결정 창·알림함 (07 7.6 W6 UI 3차). HUD 캔버스 위 양피지 판으로 그린다. urgent는 바로 열리고,
    /// HUD 명령 메뉴의 [알림함]이 request 목록을 연다. 상태는 ChooseDecision Command로만 바꾼다.
    /// </summary>
    public sealed class DecisionPanel : MonoBehaviour
    {
        public sealed class ChoiceModel
        {
            public string Id, Label;
            public List<string> Likes = new List<string>(), Dislikes = new List<string>();
        }

        public sealed class WindowModel
        {
            public int Id;
            public bool Urgent, Warn;
            public string Title, Prompt, Remaining, DefaultLine;
            public List<ChoiceModel> Choices = new List<ChoiceModel>();

            /// <summary>내용이 바뀌었는지 보는 열쇠: 같으면 판을 다시 짓지 않는다.</summary>
            public string Signature => string.Join("\u001f", new[] { Id.ToString(), Title, Prompt, Remaining, DefaultLine, Warn.ToString() }
                .Concat(Choices.Select(c => c.Label + "|" + string.Join(",", c.Likes) + "|" + string.Join(",", c.Dislikes))));
        }

        public sealed class InboxRow
        {
            public int Id;
            public string Title, Remaining;
            public bool Warn;
        }

        // 판 배치 (기준 해상도 1920×1080 픽셀, 07 7.6 W6 UI 3차)
        const float WindowWidth = 640f, InboxWidth = 520f, Pad = 20f, HeaderHeight = 52f;
        const float ChoiceHeight = 40f, PreviewHeight = 24f, RowHeight = 40f, Gap = 6f, CloseWidth = 100f, CloseHeight = 34f;
        const float InboxTop = -84f; // 상단 바 바로 아래 (HUD 소식·주민 패널과 같은 높이)

        SimRunner _runner;
        GameData _data;
        RectTransform _root, _window, _inbox;
        string _windowSig, _inboxSig;
        bool _inboxOpen;
        int? _open;
        readonly HashSet<int> _answered = new HashSet<int>(); // 고른 뒤 Sim이 처리하기 전까지 다시 열지 않는다

        /// <summary>결정 창이나 알림함이 떠 있다 (HUD 쪽지를 숨긴다, 07 7.13).</summary>
        public bool Showing => _inboxOpen || _open.HasValue;

        /// <summary>알림함 목록을 열고 닫는다 (HUD 명령 메뉴).</summary>
        public void ToggleInbox()
        {
            _inboxOpen = !_inboxOpen;
            Refresh();
        }

        /// <summary>결정 창을 연다 (알림함 항목, 에디터 스냅샷 도구).</summary>
        public void Open(int id)
        {
            _open = id;
            _inboxOpen = false;
            Refresh();
        }

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        /// <summary>HUD 캔버스에 붙인다. HUD 패널이 되므로 말풍선이 피한다(05 5.9).</summary>
        public void Mount(RectTransform root)
        {
            _root = root;
            Refresh();
        }

        /// <summary>선택지에 대한 주민 반응 미리보기 (3.11 반응 부호): 좋아함·싫어함 이름.</summary>
        public static (List<string> likes, List<string> dislikes) Preview(World world, DecisionChoiceDef choice)
        {
            var likes = new List<string>();
            var dislikes = new List<string>();
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value))
            {
                int r = DecisionSystem.Reaction(c, choice);
                if (r > 0) likes.Add(c.Name);
                else if (r < 0) dislikes.Add(c.Name);
            }
            return (likes, dislikes);
        }

        static long HoursLeft(World world, PendingDecision d) => System.Math.Max(0, d.ExpiresAt - world.Clock.Tick) / SimClock.MinutesPerHour;

        /// <summary>①②③… 선택지 번호.</summary>
        public static string Number(int index) => index < 20 ? ((char)('①' + index)).ToString() : (index + 1) + ".";

        /// <summary>결정 창 문구 (씬 없이 시험한다).</summary>
        public static WindowModel Model(World world, GameData data, PendingDecision d)
        {
            var s = data.Strings;
            var dec = d.Storylet.Decision;
            var m = new WindowModel
            {
                Id = d.Id,
                Urgent = d.Urgent,
                Title = s.Get(d.Storylet.TextKey, d.Args),
                Prompt = s.Get(d.Storylet.PromptKey, d.Args),
            };
            if (!d.Urgent)
            {
                long hours = HoursLeft(world, d);
                m.Remaining = s.Get("decision.remaining", hours.ToString());
                m.Warn = hours < data.Balance.Decisions.InboxWarnHours;
                m.DefaultLine = s.Get("decision.default", s.Get(d.Storylet.ChoiceKey(dec.DefaultChoice), d.Args));
            }
            for (int i = 0; i < dec.Choices.Count; i++)
            {
                var choice = dec.Choices[i];
                var (likes, dislikes) = Preview(world, choice);
                m.Choices.Add(new ChoiceModel
                {
                    Id = choice.Id,
                    Label = Number(i) + " " + s.Get(d.Storylet.ChoiceKey(choice.Id), d.Args),
                    Likes = likes,
                    Dislikes = dislikes,
                });
            }
            return m;
        }

        /// <summary>알림함 항목: request 결정, 남은 시간 적은 순 (씬 없이 시험한다).</summary>
        public static List<InboxRow> InboxRows(World world, GameData data)
        {
            var s = data.Strings;
            return world.Decisions.Inbox.Where(d => !d.Urgent).Select(d =>
            {
                long hours = HoursLeft(world, d);
                return new InboxRow
                {
                    Id = d.Id,
                    Title = s.Get(d.Storylet.TextKey, d.Args),
                    Remaining = s.Get("decision.remaining", hours.ToString()),
                    Warn = hours < data.Balance.Decisions.InboxWarnHours,
                };
            }).ToList();
        }

        void Update() => Refresh();

        /// <summary>그리기만. 모델이 바뀐 판만 다시 짓는다. 에디터 스냅샷 도구도 부른다.</summary>
        public void Refresh()
        {
            var world = _runner?.World;
            if (world == null || _root == null) return;
            _answered.RemoveWhere(id => world.Decisions.Get(id) == null);

            var urgent = world.Decisions.Items.FirstOrDefault(d => d.Urgent && !_answered.Contains(d.Id));
            if (urgent != null) _open = urgent.Id;
            var open = _open.HasValue && !_answered.Contains(_open.Value) ? world.Decisions.Get(_open.Value) : null;
            if (open == null) _open = null;

            var model = open != null ? Model(world, _data, open) : null;
            string sig = model?.Signature;
            if (sig != _windowSig)
            {
                Remove(ref _window);
                if (model != null) _window = BuildWindow(world, model);
                _windowSig = sig;
            }

            var rows = _inboxOpen && urgent == null ? InboxRows(world, _data) : null;
            string inboxSig = rows == null ? null : string.Join(";", rows.Select(r => r.Id + ":" + r.Remaining + ":" + r.Warn));
            if (inboxSig != _inboxSig)
            {
                Remove(ref _inbox);
                if (rows != null) _inbox = BuildInbox(rows);
                _inboxSig = inboxSig;
            }
        }

        static void Remove(ref RectTransform r)
        {
            if (r == null) return;
            r.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(r.gameObject);
            else DestroyImmediate(r.gameObject); // 에디터 스냅샷 도구
            r = null;
        }

        /// <summary>판 안쪽 왼쪽 위 기준으로 (x, y)에 너비·높이.</summary>
        static RectTransform Top(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        static Text Wrapped(Transform parent, string name, string text, int size, Color color, float x, float y, float w, out float height)
        {
            var t = UiKit.Text(parent, name, size, color, TextAnchor.UpperLeft);
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.text = text;
            Top(t.rectTransform, x, y, w, size + 8f);
            height = Mathf.Max(size + 6f, t.preferredHeight);
            t.rectTransform.sizeDelta = new Vector2(w, height);
            return t;
        }

        RectTransform BuildWindow(World world, WindowModel m)
        {
            var s = _data.Strings;
            var panel = UiKit.Panel(_root, "Decision").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(WindowWidth, 200f));
            var inner = UiKit.Inner(panel);
            var head = UiKit.Header(inner, m.Title, "!", "hud_inbox");
            FitTitle(head.Find("Title").GetComponent<Text>(), WindowWidth - 80f);

            float w = WindowWidth - Pad * 2f;
            float y = HeaderHeight + Gap * 2f;
            Wrapped(inner, "Prompt", m.Prompt, 19, UiTheme.Ink, Pad, y, w, out float h);
            y += h + Gap;
            if (m.DefaultLine != null) // 남은 시간(기준 미만이면 빨강) · 답하지 않으면 → 기본 선택
            {
                string remaining = m.Warn ? Colored(UiTheme.Bad, m.Remaining) : m.Remaining;
                Wrapped(inner, "Default", remaining + " · " + m.DefaultLine, 15, UiTheme.InkMuted, Pad, y, w, out h);
                y += h + Gap;
            }
            y += Gap;

            foreach (var c in m.Choices)
            {
                string choiceId = c.Id;
                int decisionId = m.Id;
                bool urgent = m.Urgent;
                var b = UiKit.Button(inner, "Choice " + c.Id, () => Choose(decisionId, choiceId, urgent), out var label, 18);
                Top(b.GetComponent<RectTransform>(), Pad, y, w, ChoiceHeight);
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.Fill(14, 2, 10, 2);
                label.text = c.Label;
                y += ChoiceHeight + 2f;

                var parts = new List<string>();
                if (c.Likes.Count > 0) parts.Add(Colored(UiTheme.Good, s.Get("decision.likes", string.Join(", ", c.Likes))));
                if (c.Dislikes.Count > 0) parts.Add(Colored(UiTheme.Bad, s.Get("decision.dislikes", string.Join(", ", c.Dislikes))));
                var preview = UiKit.Text(inner, "Preview " + c.Id, 15, UiTheme.InkMuted);
                Top(preview.rectTransform, Pad + 14f, y, w - 14f, PreviewHeight);
                preview.text = string.Join("    ", parts);
                y += PreviewHeight + Gap;
            }

            if (!m.Urgent)
            {
                var close = UiKit.Button(inner, "Close", () => { _open = null; Refresh(); }, out var closeLabel, 16);
                Top(close.GetComponent<RectTransform>(), WindowWidth - Pad - CloseWidth, y + Gap, CloseWidth, CloseHeight);
                closeLabel.text = s.Get("decision.close");
                y += CloseHeight + Gap * 2f;
            }
            panel.sizeDelta = new Vector2(WindowWidth, y + Pad);
            return panel;
        }

        RectTransform BuildInbox(List<InboxRow> rows)
        {
            var s = _data.Strings;
            var panel = UiKit.Panel(_root, "Inbox").Place(new Vector2(0.5f, 1f), new Vector2(0, InboxTop), new Vector2(InboxWidth, 200f));
            var inner = UiKit.Inner(panel);
            UiKit.Header(inner, s.Get("decision.inbox.title", rows.Count.ToString()), "!", "hud_inbox");

            float w = InboxWidth - Pad * 2f;
            float y = HeaderHeight + Gap * 2f;
            if (rows.Count == 0)
            {
                Wrapped(inner, "Empty", s.Get("decision.inbox.empty"), 16, UiTheme.InkMuted, Pad, y, w, out float h);
                y += h + Gap;
            }
            foreach (var row in rows)
            {
                int id = row.Id;
                var b = UiKit.Button(inner, "Row " + id, () => Open(id), out var label, 17);
                b.GetComponent<Image>().color = UiTheme.Parchment;
                Top(b.GetComponent<RectTransform>(), Pad, y, w, RowHeight);
                label.alignment = TextAnchor.MiddleLeft;
                label.fontStyle = FontStyle.Normal;
                label.rectTransform.Fill(12, 2, 150, 2);
                label.text = row.Title;
                label.resizeTextForBestFit = true; // 긴 사건 이름은 칸에 맞춰 줄인다
                label.resizeTextMinSize = 11;
                label.resizeTextMaxSize = 17;
                var left = UiKit.Text(b.transform, "Remaining", 15, row.Warn ? UiTheme.Bad : UiTheme.InkMuted, TextAnchor.MiddleRight, FontStyle.Bold);
                left.rectTransform.Fill(w - 150f, 2, 12, 2);
                left.text = row.Remaining;
                y += RowHeight + Gap;
            }
            panel.sizeDelta = new Vector2(InboxWidth, y + Pad - Gap);
            return panel;
        }

        /// <summary>머리띠 제목: 너비 안에서 한 줄로, 길면 글자를 줄인다.</summary>
        static void FitTitle(Text t, float width)
        {
            t.rectTransform.sizeDelta = new Vector2(width, 34f);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 13;
            t.resizeTextMaxSize = t.fontSize;
        }

        static string Colored(Color c, string text) => $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{text}</color>";

        void Choose(int decisionId, string choiceId, bool urgent)
        {
            _runner.World.Enqueue(new ChooseDecisionCommand(decisionId, choiceId));
            if (urgent) _runner.Paused = false;
            _answered.Add(decisionId);
            _open = null;
            Refresh();
        }
    }
}
