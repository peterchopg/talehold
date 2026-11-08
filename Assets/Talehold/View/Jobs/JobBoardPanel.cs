using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.View.Jobs
{
    /// <summary>
    /// 화이트박스 직무 보드 (07 7.5 구현 규칙). 상단 바 [직무 보드] 또는 J로 열고, 열면 시간이 멈춘다.
    /// 주민 이름을 눌러 고르고 다른 직무 줄의 [배치]를 누르면 AssignJob을 보낸다. 상태는 Command로만 바꾼다.
    /// </summary>
    public sealed class JobBoardPanel : MonoBehaviour
    {
        const float Width = 720f;
        const float RowHeight = 30f;

        SimRunner _runner;
        GameData _data;
        bool _open;
        bool _pausedByBoard;
        CharacterId? _selected;
        string _error;
        Vector2 _scroll;
        readonly List<AssignJobCommand> _sent = new List<AssignJobCommand>();

        public bool IsOpen => _open;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        public void Toggle()
        {
            if (_open) Close();
            else Open();
        }

        void Open()
        {
            _open = true;
            _pausedByBoard = !_runner.Paused; // 열면 시간이 멈춘다 (7.5)
            _runner.Paused = true;
            _error = null;
        }

        void Close()
        {
            _open = false;
            _selected = null;
            if (_pausedByBoard) _runner.Paused = false;
            _pausedByBoard = false;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || _runner == null) return;
            if (keyboard.jKey.wasPressedThisFrame) Toggle();
            if (_open && keyboard.escapeKey.wasPressedThisFrame) Close();
        }

        /// <summary>보낸 명령의 결과: 처리되면 목록에서 빼고, 거절되면 그 사유를 보여 준다.</summary>
        void Collect(World world)
        {
            if (_sent.Count == 0) return;
            foreach (var r in world.Commands.History.Reverse().Take(64))
            {
                if (!(r.Command is AssignJobCommand cmd) || !_sent.Contains(cmd)) continue;
                _sent.Remove(cmd);
                if (!r.Result.Accepted) _error = _data.Strings.Get(r.Result.ErrorKey);
            }
        }

        void OnGUI()
        {
            if (_runner == null || _runner.World == null) return;
            var world = _runner.World;
            var s = _data.Strings;
            GUI.skin.font = WhiteboxSprites.Font;
            Collect(world);

            var button = new Rect(Screen.width - 10f - 4 * 46f - 120f - 118f, 4f, 110f, WhiteboxBootstrap.TopBarHeight - 8f);
            if (GUI.Button(button, s.Get("hud.jobs"))) Toggle();
            if (!_open) return;

            var rows = JobBoardModel.Rows(world, _data);
            float height = Mathf.Min(Screen.height - 120f, 110f + rows.Count * (RowHeight + 4f));
            var area = new Rect(Screen.width / 2f - Width / 2f, Screen.height / 2f - height / 2f, Width, height);
            GUI.Box(area, s.Get("jobs.title"));

            var selected = _selected.HasValue ? world.Characters.Get(_selected.Value) : null;
            bool canAssign = world.Run.Phase == RunPhase.Life || world.Run.Phase == RunPhase.Muster;
            string status = selected == null ? s.Get("jobs.pick")
                : s.Get("jobs.selected", selected.Name, _data.Job(selected.JobId ?? JobKinds.None)?.Name ?? "");
            if (!canAssign) status = s.Get("err.wrong_phase");
            else if (_error != null) status = _error;
            GUI.Label(new Rect(area.x + 12f, area.y + 24f, Width - 24f, 22f), status);

            var view = new Rect(0, 0, Width - 40f, rows.Count * (RowHeight + 4f));
            _scroll = GUI.BeginScrollView(new Rect(area.x + 8f, area.y + 50f, Width - 16f, height - 90f), _scroll, view);
            float y = 0f;
            foreach (var row in rows)
            {
                Row(world, row, selected, canAssign, y);
                y += RowHeight + 4f;
            }
            GUI.EndScrollView();

            GUI.Label(new Rect(area.x + 12f, area.y + height - 32f, Width - 120f, 24f), s.Get("jobs.applyNote"));
            if (GUI.Button(new Rect(area.x + Width - 92f, area.y + height - 34f, 80f, 26f), s.Get("jobs.close"))) Close();
        }

        void Row(World world, JobRow row, Sim.Characters.Character selected, bool canAssign, float y)
        {
            var s = _data.Strings;
            string head = row.Job.Name + " · " + s.Get("jobs.kind." + row.Job.Kind) + " · " + s.Get("jobs.count", row.Members.Count.ToString())
                          + (row.DailyWages > 0 ? " · " + s.Get("jobs.wages", row.DailyWages.ToString()) : "");
            GUI.Label(new Rect(4f, y + 4f, 210f, RowHeight), head);

            float x = 218f;
            foreach (var c in row.Members)
            {
                var pending = _sent.LastOrDefault(cmd => cmd.Character == c.Id);
                string label = pending == null ? c.Name : s.Get("jobs.pending", c.Name + " → " + (_data.Job(pending.Job)?.Name ?? pending.Job));
                float w = Mathf.Max(64f, GUI.skin.button.CalcSize(new GUIContent(label)).x + 8f);
                var normal = GUI.backgroundColor;
                if (_selected == c.Id) GUI.backgroundColor = new Color(1f, 0.85f, 0.4f);
                if (GUI.Button(new Rect(x, y, w, RowHeight - 4f), label)) { _selected = _selected == c.Id ? (CharacterId?)null : c.Id; _error = null; }
                GUI.backgroundColor = normal;
                x += w + 4f;
            }

            if (selected == null || !canAssign) return;
            string hint = JobBoardModel.Hint(_data, selected, row.Job);
            if (hint == null) return; // 이미 그 직무
            var assign = new Rect(Width - 40f - 260f, y, 70f, RowHeight - 4f);
            if (GUI.Button(assign, s.Get("jobs.assign")))
            {
                var cmd = new AssignJobCommand(selected.Id, row.Job.Id);
                world.Enqueue(cmd);
                _sent.Add(cmd);
                _selected = null;
                _error = null;
            }
            GUI.Label(new Rect(assign.xMax + 6f, y + 4f, 190f, RowHeight), hint);
        }
    }
}
