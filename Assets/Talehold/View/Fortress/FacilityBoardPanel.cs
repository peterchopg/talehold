using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Fortress
{
    /// <summary>
    /// 시설 보드 (16.11 구현 규칙 단계 9a): HUD 명령 [시설] 또는 B로 열고, 열면 시간이 멈춘다(직무 보드와 같다).
    /// 시설마다 레벨·공사 진행·다음 단계 비용과 [짓기]/[강화]를 보여 주고, 누르면 OrderBuild·OrderUpgrade를 보낸다.
    /// </summary>
    public sealed class FacilityBoardPanel : MonoBehaviour
    {
        const float Width = 900f, Pad = 18f, HeaderHeight = 52f, StatusHeight = 30f, Gap = 6f;
        const float RowPreferred = 48f, RowMin = 30f, ButtonWidth = 96f, ScreenMargin = 104f;

        SimRunner _runner;
        GameData _data;
        RectTransform _root, _panel;
        string _sig;
        bool _open, _pausedByBoard;
        string _error;
        readonly List<Command> _sent = new List<Command>();

        public bool IsOpen => _open;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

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
            _pausedByBoard = !_runner.Paused;
            _runner.Paused = true;
            _error = null;
            Refresh();
        }

        void Close()
        {
            _open = false;
            if (_pausedByBoard) _runner.Paused = false;
            _pausedByBoard = false;
            Refresh();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && _runner != null)
            {
                if (keyboard.bKey.wasPressedThisFrame) Toggle();
                if (_open && keyboard.escapeKey.wasPressedThisFrame) Close();
            }
            Refresh();
        }

        /// <summary>보낸 명령의 결과: 거절되면 사유를 보여 준다.</summary>
        void Collect(World world)
        {
            if (_sent.Count == 0) return;
            foreach (var r in world.Commands.History.Reverse().Take(64))
            {
                if (!_sent.Contains(r.Command)) continue;
                _sent.Remove(r.Command);
                if (!r.Result.Accepted) _error = _data.Strings.Get(r.Result.ErrorKey);
            }
        }

        public void Refresh()
        {
            var world = _runner?.World;
            if (world == null || _root == null) return;
            Collect(world);
            if (!_open) { Remove(); return; }

            var rows = FacilityBoardModel.Rows(world);
            string status = _error ?? (_sent.Count > 0 ? _data.Strings.Get("facilities.sent") : _data.Strings.Get("facilities.hint"));
            string sig = FacilityBoardModel.Signature(rows, status) + "|" + Mathf.RoundToInt(_root.rect.height);
            if (sig == _sig && _panel != null) return;
            Remove();
            _panel = BuildPanel(world, rows, status, _error != null);
            _sig = sig;
        }

        void Remove()
        {
            _sig = null;
            if (_panel == null) return;
            _panel.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_panel.gameObject);
            else DestroyImmediate(_panel.gameObject);
            _panel = null;
        }

        static RectTransform Top(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        RectTransform BuildPanel(World world, List<FacilityRow> rows, string status, bool statusBad)
        {
            var s = _data.Strings;
            float fixedHeight = HeaderHeight + Gap + StatusHeight + Gap + Pad * 2f;
            float available = Mathf.Max(0f, _root.rect.height - ScreenMargin - fixedHeight);
            float rowHeight = Jobs.JobBoardModel.RowHeight(rows.Count, available, RowPreferred, RowMin);
            float height = fixedHeight + rows.Count * rowHeight;

            var panel = UiKit.Panel(_root, "Facility Board").Place(new Vector2(0.5f, 0.5f), new Vector2(0, -ScreenMargin / 4f), new Vector2(Width, height));
            var inner = UiKit.Inner(panel);
            var head = UiKit.Header(inner, s.Get("facilities.title"), s.Get("facilities.icon"), "hud_material");
            UiKit.Button(head, "Close", Close, out var closeLabel, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(84, 30));
            closeLabel.text = s.Get("jobs.close");

            float w = Width - Pad * 2f;
            float y = HeaderHeight + Gap;
            var statusText = UiKit.Text(inner, "Status", 16, statusBad ? UiTheme.Bad : UiTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(statusText.rectTransform, Pad, y, w, StatusHeight);
            statusText.text = status;
            y += StatusHeight + Gap;

            for (int i = 0; i < rows.Count; i++)
            {
                BuildRow(inner, world, rows[i], Pad, y, w, rowHeight - 4f, i);
                y += rowHeight;
            }
            return panel;
        }

        void BuildRow(Transform parent, World world, FacilityRow row, float x, float y, float w, float h, int index)
        {
            var s = _data.Strings;
            var band = UiKit.Image(parent, "Row " + row.Def.Id, UiTheme.PanelPlain, index % 2 == 0 ? UiTheme.ParchmentDark : new Color(0.93f, 0.88f, 0.76f));
            Top(band.rectTransform, x, y, w, h);
            var t = band.transform;

            var name = UiKit.Text(t, "Name", 18, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(name.rectTransform, 12f, 0f, 180f, h);
            name.text = FacilityOrders.PlaceName(_data, row.Def.Id);

            var level = UiKit.Text(t, "Level", 15, UiTheme.Ink, TextAnchor.MiddleLeft);
            Top(level.rectTransform, 196f, 0f, 150f, h);
            level.text = row.Level == 0 ? s.Get("facilities.unbuilt") : s.Get("facilities.level", row.Level.ToString(), row.MaxLevel.ToString());

            var info = UiKit.Text(t, "Info", 14, UiTheme.InkMuted, TextAnchor.MiddleLeft);
            Top(info.rectTransform, 350f, 0f, w - 350f - ButtonWidth - 20f, h);
            info.text = Info(row);

            if (row.Build == null || row.Building != null) return;
            string id = row.Def.Id;
            bool build = row.Build.Value;
            var button = UiKit.Button(t, "Order", () => Order(world, id, build), out var label, 16);
            button.GetComponent<Image>().color = row.Blocked == null ? UiTheme.Gold : UiTheme.Parchment;
            button.interactable = row.Blocked == null;
            label.text = s.Get(build ? "facilities.build" : "facilities.upgrade");
            float bh = Mathf.Min(30f, h - 6f);
            Top(button.GetComponent<RectTransform>(), w - ButtonWidth - 8f, (h - bh) / 2f, ButtonWidth, bh);
        }

        string Info(FacilityRow row)
        {
            var s = _data.Strings;
            if (row.Building != null) return s.Get("facilities.building", row.Building.Value.ToString(), row.Progress.ToString());
            if (row.Build == null)
                return s.Get(row.Level >= row.MaxLevel ? "facilities.max" : "facilities.demand");
            var c = row.NextCost;
            string cost = s.Get("facilities.cost", c.Silver.ToString(), c.Material.ToString(), c.Work.ToString());
            return row.Blocked == null ? cost : cost + " · " + s.Get(row.Blocked);
        }

        void Order(World world, string id, bool build)
        {
            Command cmd = build ? (Command)new OrderBuildCommand(id) : new OrderUpgradeCommand(id);
            world.Enqueue(cmd);
            _sent.Add(cmd);
            _error = null;
            Refresh();
        }

        /// <summary>에디터 스냅샷 도구: 보드를 연다.</summary>
        public void OpenForSnapshot()
        {
            if (!_open) Open();
            Refresh();
        }
    }
}
