using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Jobs
{
    /// <summary>
    /// 직무 보드 (07 7.5 구현 규칙, W6 UI 3차: HUD 양피지 판). HUD 명령 메뉴 [직무 배치] 또는 J로 열고, 열면 시간이 멈춘다.
    /// 주민 칩을 눌러 고르고 다른 직무 줄의 [배치]를 누르면 AssignJob을 보낸다. 상태는 Command로만 바꾼다.
    /// </summary>
    public sealed class JobBoardPanel : MonoBehaviour
    {
        // 판 배치 (기준 해상도 픽셀, 07 7.5 W6 UI 3차)
        const float Width = 960f, Pad = 18f, HeaderHeight = 52f, StatusHeight = 30f, FooterHeight = 30f, Gap = 6f;
        const float LeftWidth = 230f, RightWidth = 260f, RowPreferred = 60f, RowMin = 36f;
        const float ChipHeight = 32f, FaceSize = 26f, AssignWidth = 72f;
        const float ScreenMargin = 104f; // 상단 바와 아래 여백

        SimRunner _runner;
        GameData _data;
        RectTransform _root, _panel;
        string _sig;
        bool _open;
        CharacterId? _selected;
        World _observedWorld;
        int _historyRead;
        int _requestIndex;
        CharacterId? _lastResult;
        readonly Dictionary<CharacterId, (string Text, bool Rejected)> _results = new Dictionary<CharacterId, (string, bool)>();
        readonly List<AssignJobCommand> _sent = new List<AssignJobCommand>();

        public bool IsOpen => _open;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        /// <summary>HUD 캔버스에 붙인다 (07 7.5 W6 UI 3차).</summary>
        public void Mount(RectTransform root)
        {
            _root = root;
            Refresh();
        }

        public void Toggle()
        {
            if (_open) Close();
            else Open();
        }

        void Open()
        {
            _open = true;
            _runner.Hold("jobs", true); // 열면 시간이 멈춘다 (7.5)
            Refresh();
        }

        void Close()
        {
            _open = false;
            _selected = null;
            _runner.Hold("jobs", false);
            Refresh();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && _runner != null)
            {
                if (keyboard.jKey.wasPressedThisFrame) Toggle();
                if (_open && keyboard.escapeKey.wasPressedThisFrame) Close();
            }
            Refresh();
        }

        /// <summary>보낸 명령의 결과: 처리되면 목록에서 빼고, 거절되면 그 사유를 보여 준다.</summary>
        void Collect(World world)
        {
            var history = world.Commands.History;
            if (_observedWorld != world)
            {
                _observedWorld = world;
                _historyRead = history.Count;
                _sent.Clear();
                _results.Clear();
                _lastResult = null;
            }
            for (; _historyRead < history.Count; _historyRead++)
            {
                var r = history[_historyRead];
                if (!(r.Command is AssignJobCommand cmd) || !_sent.Remove(cmd)) continue;
                var s = _data.Strings;
                var name = world.Characters.Get(cmd.Character)?.Name ?? "-";
                var job = _data.Job(cmd.Job)?.Name ?? cmd.Job;
                _results[cmd.Character] = r.Result.Accepted
                    ? (s.Get("jobs.applied", name, job), false)
                    : (s.Get("jobs.rejected", name, job, s.Get(r.Result.ErrorKey)), true);
                _lastResult = cmd.Character;
            }
        }

        /// <summary>그리기만. 내용이 바뀐 때만 판을 다시 짓는다. 에디터 스냅샷 도구도 부른다.</summary>
        public void Refresh()
        {
            var world = _runner?.World;
            if (world == null || _root == null) return;
            Collect(world);
            if (!_open)
            {
                Remove();
                return;
            }

            var s = _data.Strings;
            var rows = JobBoardModel.Rows(world, _data);
            var selected = _selected.HasValue ? world.Characters.Get(_selected.Value) : null;
            bool canAssign = world.Run.Phase == RunPhase.Life || world.Run.Phase == RunPhase.Muster;
            var resultId = _selected ?? _lastResult;
            var pending = selected == null ? _sent.LastOrDefault() : _sent.LastOrDefault(cmd => cmd.Character == selected.Id);
            var result = resultId.HasValue && _results.TryGetValue(resultId.Value, out var recorded) ? recorded : default;
            string status = !canAssign ? s.Get("err.wrong_phase")
                : pending != null ? PendingLabel(world, pending)
                : result.Text ?? (selected == null ? s.Get("jobs.pick")
                    : s.Get("jobs.selected", selected.Name, _data.Job(selected.JobId ?? JobKinds.None)?.Name ?? ""));
            bool statusBad = !canAssign || (pending == null && result.Rejected);
            string sig = JobBoardModel.Signature(rows, _selected, _sent.Select(c => (c.Character, c.Job)), status, canAssign)
                         + "|" + Mathf.RoundToInt(_root.rect.height); // 화면 높이가 바뀌면 줄 높이를 다시 맞춘다
            var requests = world.Characters.Present().Where(c => c.Status == CharacterStatus.Active && c.RequestedJob != null
                && canAssign && !_sent.Any(cmd => cmd.Character == c.Id)
                && JobBoardModel.AssignmentBlock(world, _data, c.Id, c.RequestedJob) == null).ToList();
            if (_requestIndex >= requests.Count) _requestIndex = 0;
            var request = requests.Count > 0 ? requests[_requestIndex] : null;
            sig += $"|{request?.Id.Value}|{request?.RequestedJob}|{request?.RequestsFoodAccess}|{_requestIndex}|{requests.Count}";
            if (sig == _sig && _panel != null) return;
            Remove();
            _panel = BuildPanel(world, rows, selected, canAssign, status, statusBad, request, requests.Count);
            _sig = sig;
        }

        void Remove()
        {
            _sig = null;
            if (_panel == null) return;
            _panel.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_panel.gameObject);
            else DestroyImmediate(_panel.gameObject); // 에디터 스냅샷 도구
            _panel = null;
        }

        static RectTransform Top(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        RectTransform BuildPanel(World world, List<JobRow> rows, Character selected, bool canAssign, string status, bool statusBad, Character request, int requestCount)
        {
            var s = _data.Strings;
            float fixedHeight = HeaderHeight + Gap + StatusHeight + Gap + FooterHeight + Pad * 2f;
            float available = Mathf.Max(0f, _root.rect.height - ScreenMargin - fixedHeight);
            float rowHeight = JobBoardModel.RowHeight(rows.Count, available, RowPreferred, RowMin);
            float height = fixedHeight + rows.Count * rowHeight;

            var panel = UiKit.Panel(_root, "Job Board").Place(new Vector2(0.5f, 0.5f), new Vector2(0, -ScreenMargin / 4f), new Vector2(Width, height));
            var inner = UiKit.Inner(panel);
            var head = UiKit.Header(inner, s.Get("jobs.title"), s.Get("hud.icon.people"), "hud_people");
            UiKit.Button(head, "Close", Close, out var closeLabel, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(84, 30));
            closeLabel.text = s.Get("jobs.close");

            float w = Width - Pad * 2f;
            float y = HeaderHeight + Gap;
            var statusText = UiKit.Text(inner, "Status", 16, statusBad ? UiTheme.Bad : UiTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(statusText.rectTransform, Pad, y, w, StatusHeight);
            statusText.text = status;
            y += StatusHeight + Gap;

            var note = UiKit.Text(inner, "Note", 14, UiTheme.InkMuted);
            Top(note.rectTransform, Pad, y + rows.Count * rowHeight + Gap, w, FooterHeight - Gap);
            if (request == null) note.text = s.Get("jobs.applyNote");
            else
            {
                note.color = UiTheme.Ink;
                note.fontStyle = FontStyle.Bold;
                note.fontSize = 16;
                var job = _data.Job(request.RequestedJob);
                Top(note.rectTransform, Pad, y + Gap, w - 220, FooterHeight - Gap);
                note.text = s.Get(request.RequestsFoodAccess ? "jobs.request.food" : "jobs.request.pay", request.Name, job.Name);
                var accept = UiKit.Button(inner, "Accept request", () => Assign(world, request.Id, job.Id), out var acceptText, 14);
                Top(accept.GetComponent<RectTransform>(), Pad + w - 212, y, 100, FooterHeight);
                acceptText.text = s.Get("jobs.request.accept");
                if (requestCount > 1)
                {
                    var next = UiKit.Button(inner, "Next request", () => { _requestIndex = (_requestIndex + 1) % requestCount; Refresh(); }, out var nextText, 14);
                    Top(next.GetComponent<RectTransform>(), Pad + w - 106, y, 106, FooterHeight);
                    nextText.text = s.Get("jobs.request.next", (_requestIndex + 1).ToString(), requestCount.ToString());
                }
            }
            if (request != null) y += FooterHeight;
            for (int i = 0; i < rows.Count; i++)
            {
                BuildRow(inner, world, rows[i], selected, canAssign, Pad, y, w, rowHeight - 4f, i);
                y += rowHeight;
            }

            return panel;
        }

        void BuildRow(Transform parent, World world, JobRow row, Character selected, bool canAssign, float x, float y, float w, float h, int index)
        {
            var s = _data.Strings;
            var band = UiKit.Image(parent, "Row " + row.Job.Id, UiTheme.PanelPlain, index % 2 == 0 ? UiTheme.ParchmentDark : new Color(0.93f, 0.88f, 0.76f));
            Top(band.rectTransform, x, y, w, h);
            var t = band.transform;

            // 왼쪽 칸: 이름 + 종류 · 인원 · 하루 급여
            bool tall = h >= 48f;
            var name = UiKit.Text(t, "Name", 18, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(name.rectTransform, 12f, tall ? 4f : 0f, LeftWidth - 16f, tall ? h * 0.55f : h);
            name.text = row.Job.Name;
            string count = row.MissingWorkplace != null ? s.Get("jobs.no_workplace", Talehold.Sim.Fortress.FacilityOrders.PlaceName(_data, row.MissingWorkplace)) // 일터부터 지어야 한다 (13.4)
                : row.Capacity.HasValue ? s.Get("jobs.count_cap", row.Members.Count.ToString(), row.Capacity.Value.ToString()) : s.Get("jobs.count", row.Members.Count.ToString());
            if (row.MissingWorkplace != null) band.color = new Color(0.86f, 0.82f, 0.74f); // 흐리게
            string sub = s.Get("jobs.kind." + row.Job.Kind) + " · " + count
                         + (row.DailyWages > 0 ? " · " + s.Get("jobs.wages", row.DailyWages.ToString()) : "");
            if (tall)
            {
                var info = UiKit.Text(t, "Info", 13, UiTheme.InkMuted);
                Top(info.rectTransform, 12f, h * 0.55f, LeftWidth - 16f, h * 0.45f - 4f);
                info.text = sub;
            }
            else name.text += "  <size=13><color=#" + ColorUtility.ToHtmlStringRGB(UiTheme.InkMuted) + ">" + sub + "</color></size>";

            // 가운데: 주민 칩
            float cx = LeftWidth, maxX = w - RightWidth;
            float chipH = Mathf.Min(ChipHeight, h - 6f);
            foreach (var c in row.Members)
            {
                var pending = _sent.LastOrDefault(cmd => cmd.Character == c.Id);
                string label = pending == null ? c.Name : PendingLabel(world, pending);
                var id = c.Id;
                var b = UiKit.Button(t, "Chip " + c.Name, () => { _selected = _selected == id ? (CharacterId?)null : id; Refresh(); }, out var text, 15);
                b.GetComponent<Image>().color = _selected == c.Id ? UiTheme.GoldLight : UiTheme.Parchment;
                text.text = label;
                text.alignment = TextAnchor.MiddleLeft;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                float chipW = text.preferredWidth + FaceSize + 22f;
                text.rectTransform.Fill(FaceSize + 10f, 1, 6, 1);
                Top(b.GetComponent<RectTransform>(), cx, (h - chipH) / 2f, chipW, chipH);

                var face = UiKit.Image(b.transform, "Face", Face(c), Color.white, false);
                face.preserveAspect = true;
                face.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(4, 0), new Vector2(FaceSize, Mathf.Min(FaceSize, chipH - 4f)));
                face.enabled = face.sprite != null;
                cx += chipW + 6f;
                if (cx > maxX) break; // 칸을 넘으면 더 그리지 않는다(인원 수는 왼쪽 칸에)
            }

            // 오른쪽 칸: [배치] + 미리보기
            if (selected == null || !canAssign) return;
            string hint = JobBoardModel.Hint(_data, selected, row.Job);
            if (hint == null) return; // 이미 그 직무
            string blocked = JobBoardModel.AssignmentBlock(world, _data, selected.Id, row.Job.Id);
            bool pendingForSelected = _sent.Any(cmd => cmd.Character == selected.Id);
            var jobId = row.Job.Id;
            var who = selected.Id;
            var assign = UiKit.Button(t, "Assign", () => Assign(world, who, jobId), out var assignLabel, 16);
            assign.interactable = blocked == null && !pendingForSelected;
            assign.GetComponent<Image>().color = assign.interactable ? UiTheme.Gold : UiTheme.Parchment;
            assignLabel.text = s.Get("jobs.assign");
            float ah = Mathf.Min(30f, h - 8f);
            Top(assign.GetComponent<RectTransform>(), maxX + 6f, (h - ah) / 2f, AssignWidth, ah);
            var hintText = UiKit.Text(t, "Hint", 14, UiTheme.Ink);
            Top(hintText.rectTransform, maxX + AssignWidth + 12f, 2f, RightWidth - AssignWidth - 18f, h - 4f);
            hintText.text = blocked == "err.job_full" ? s.Get("jobs.full") : blocked == null ? hint : s.Get(blocked);
        }

        string PendingLabel(World world, AssignJobCommand cmd) =>
            _data.Strings.Get("jobs.pending", world.Characters.Get(cmd.Character)?.Name + " → " + (_data.Job(cmd.Job)?.Name ?? cmd.Job));

        Sprite Face(Character c)
        {
            string emotion = PortraitList.EmotionOf(c, _data, false);
            return Art.ArtRegistry.Current.Portrait(c.ArchetypeId, emotion)
                   ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, emotion);
        }

        void Assign(World world, CharacterId who, string jobId)
        {
            if (JobBoardModel.AssignmentBlock(world, _data, who, jobId) != null || _sent.Any(cmd => cmd.Character == who)) return;
            var cmd = new AssignJobCommand(who, jobId);
            world.Enqueue(cmd);
            _sent.Add(cmd);
            _selected = null;
            Refresh();
        }

        /// <summary>에디터 스냅샷 도구: 보드를 열고 주민 하나를 고른다.</summary>
        public void OpenForSnapshot(CharacterId? select)
        {
            if (!_open) Open();
            _selected = select;
            Refresh();
        }
    }
}
