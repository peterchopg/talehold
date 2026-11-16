using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Battle
{
    /// <summary>
    /// 배치 화면 1차 (07 7.9 W6 배치 화면 1차). 경보가 울리면 열리고, 생활 중에는 HUD [전투 준비]로 연다.
    /// 계획은 복사본을 고치고, 바꾸는 일은 SaveDeployment·ConfirmDeployment Command로만 한다.
    /// </summary>
    public sealed class DeploymentPanel : MonoBehaviour
    {
        // 판 배치 (기준 해상도 픽셀, 07 7.9 W6 배치 화면 1차)
        const float Width = 1120f, Pad = 18f, HeaderHeight = 52f, ReportHeight = 28f, Gap = 8f;
        const float RightWidth = 250f, Columns = 3f, CardGap = 10f, ChipHeight = 32f, ChipGap = 4f, FaceSize = 24f;
        const float LineHeight = 28f, OrderHeight = 28f, ActionHeight = 30f, FooterHeight = 44f;

        SimRunner _runner;
        GameData _data;
        RectTransform _root, _panel;
        string _sig;
        bool _open, _pausedByBoard, _alertHandled;
        DeploymentPlan _plan;
        CharacterId? _selected;
        string _status;
        bool _statusBad;
        readonly List<SaveDeploymentCommand> _sent = new List<SaveDeploymentCommand>();

        public bool IsOpen => _open;
        public DeploymentPlan Plan => _plan;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        /// <summary>HUD 캔버스에 붙인다.</summary>
        public void Mount(RectTransform root)
        {
            _root = root;
            Refresh();
        }

        /// <summary>HUD 명령 [전투 준비]: 생활 중에는 열고 닫는다. 경보 중에는 연다.</summary>
        public void Toggle()
        {
            if (_open && _runner.World.Run.Phase == RunPhase.Life) Close();
            else Open();
        }

        public void Open()
        {
            var phase = _runner.World.Run.Phase;
            if (phase != RunPhase.Life && phase != RunPhase.WaveAlert) return;
            if (!_open)
            {
                _pausedByBoard = !_runner.Paused; // 열면 시간이 멈춘다 (직무 보드와 같다)
                _runner.Paused = true;
                _plan = DeploymentBoard.Start(_runner.World, _data);
                _selected = null;
                _status = null;
                _statusBad = false;
            }
            _open = true;
            Refresh();
        }

        void Close()
        {
            if (!_open) return;
            _open = false;
            _selected = null;
            if (_pausedByBoard) _runner.Paused = false;
            _pausedByBoard = false;
            Refresh();
        }

        void Update()
        {
            var world = _runner?.World;
            if (world == null) return;
            if (world.Run.Phase == RunPhase.WaveAlert && !_alertHandled) // 경보가 울리면 연다
            {
                _alertHandled = true;
                Open();
            }
            if (world.Run.Phase != RunPhase.WaveAlert) _alertHandled = false;
            if (_open && world.Run.Phase == RunPhase.Life && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
            Refresh();
        }

        /// <summary>보낸 저장 명령의 결과.</summary>
        void Collect(World world)
        {
            if (_sent.Count == 0) return;
            foreach (var r in world.Commands.History.Reverse().Take(64))
            {
                if (!(r.Command is SaveDeploymentCommand cmd) || !_sent.Contains(cmd)) continue;
                _sent.Remove(cmd);
                _status = r.Result.Accepted ? _data.Strings.Get("deploy.saved") : _data.Strings.Get(r.Result.ErrorKey);
                _statusBad = !r.Result.Accepted;
            }
        }

        /// <summary>그리기만. 내용이 바뀐 때만 판을 다시 짓는다. 에디터 스냅샷 도구도 부른다.</summary>
        public void Refresh()
        {
            var world = _runner?.World;
            if (world == null || _root == null) return;
            Collect(world);
            var phase = world.Run.Phase;
            if (_open && phase != RunPhase.Life && phase != RunPhase.WaveAlert)
            {
                _open = false; // 확정 뒤 집결로 넘어가면 닫는다
                _pausedByBoard = false;
            }
            if (!_open)
            {
                Remove();
                return;
            }
            var s = _data.Strings;
            var selected = _selected.HasValue ? world.Characters.Get(_selected.Value) : null;
            string status = _status ?? (selected == null ? s.Get("deploy.pick") : s.Get("deploy.selected", selected.Name));
            string sig = DeploymentBoard.Signature(_plan) + "|" + _selected?.Value + "|" + status + "|" + _statusBad + "|" + phase
                         + "|" + Mathf.RoundToInt(_root.rect.height);
            if (sig == _sig && _panel != null) return;
            Remove();
            _panel = BuildPanel(world, selected, status);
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

        static RectTransform AtTop(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        // ---------- 고치기 ----------

        void Edit(DeploymentPlan next)
        {
            _plan = next;
            _selected = null;
            _status = null;
            _statusBad = false;
            Refresh();
        }

        void Pick(CharacterId id)
        {
            _selected = _selected == id ? (CharacterId?)null : id;
            _status = null;
            _statusBad = false;
            Refresh();
        }

        void Save(bool confirm)
        {
            var world = _runner.World;
            var cmd = new SaveDeploymentCommand(DeploymentBoard.Copy(_plan));
            world.Enqueue(cmd);
            _sent.Add(cmd);
            if (!confirm)
            {
                // 멈춘 동안에는 다음 틱에 처리된다. 결과는 Sim 검증(읽기만)으로 미리 보여 주고, 처리되면 Collect가 덮어쓴다.
                string error = new DeploymentSystem(_data).Validate(world, cmd.Plan);
                _status = _data.Strings.Get(error ?? "deploy.saved");
                _statusBad = error != null;
                Refresh();
                return;
            }
            world.Enqueue(new ConfirmDeploymentCommand());
            _runner.Paused = false;
            _pausedByBoard = false;
            _open = false;
            Refresh();
        }

        // ---------- 짓기 ----------

        RectTransform BuildPanel(World world, Character selected, string status)
        {
            var s = _data.Strings;
            bool alert = world.Run.Phase == RunPhase.WaveAlert;
            var zones = DeploymentBoard.Zones(world, _data, _plan);
            var evacuees = DeploymentBoard.Evacuees(world, _plan);

            float leftWidth = Width - Pad * 2f - RightWidth - CardGap;
            float cardWidth = (leftWidth - CardGap * (Columns - 1f)) / Columns;
            int perRow = Mathf.Max(1, Mathf.FloorToInt((cardWidth - 16f) / 118f)); // 칩 두 개쯤
            int rows = Mathf.CeilToInt(zones.Count / Columns);
            var cardHeights = new float[rows];
            for (int i = 0; i < zones.Count; i++)
            {
                int chipRows = Mathf.Max(1, Mathf.CeilToInt(zones[i].Members.Count / (float)perRow));
                float h = LineHeight + chipRows * (ChipHeight + ChipGap) + OrderHeight + Gap + (selected != null ? ActionHeight + Gap : 0f) + 12f;
                int row = Mathf.FloorToInt(i / Columns);
                cardHeights[row] = Mathf.Max(cardHeights[row], h);
            }
            float gridHeight = cardHeights.Sum() + CardGap * Mathf.Max(0, rows - 1);
            float rightHeight = LineHeight + evacuees.Count * (ChipHeight + ChipGap) + (selected != null ? ActionHeight + Gap : 0f) + 12f;
            float bodyHeight = Mathf.Max(gridHeight, rightHeight);
            float height = HeaderHeight + ReportHeight + Gap + bodyHeight + Gap + FooterHeight + Pad;

            var panel = UiKit.Panel(_root, "Deployment").Place(new Vector2(0.5f, 0.5f), new Vector2(0, -20f), new Vector2(Width, height));
            var inner = UiKit.Inner(panel);
            var head = UiKit.Header(inner, alert ? PhasePanel.AlertTitle(world, _data) : s.Get("deploy.title"), "!", "hud_wave");
            var icon = head.Find("Icon hud_wave")?.GetComponent<Image>();
            if (icon != null) icon.color = UiTheme.IconWave;

            var wave = world.Waves.FirstOrDefault(w => !w.Fought);
            var report = UiKit.Text(inner, "Report", 16, UiTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            AtTop(report.rectTransform, Pad, HeaderHeight + 2f, Width - Pad * 2f, ReportHeight);
            report.text = PhasePanel.ReportText(world, _data, wave);

            float top = HeaderHeight + ReportHeight + Gap;
            float y = top;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < Columns; c++)
                {
                    int i = r * (int)Columns + c;
                    if (i >= zones.Count) break;
                    BuildCard(inner, world, zones[i], selected, Pad + c * (cardWidth + CardGap), y, cardWidth, cardHeights[r], perRow);
                }
                y += cardHeights[r] + CardGap;
            }
            BuildEvacuees(inner, evacuees, selected, Pad + leftWidth + CardGap, top, RightWidth, bodyHeight);

            // 아래 줄: 안내 + 버튼
            float fy = top + bodyHeight + Gap;
            var statusText = UiKit.Text(inner, "Status", 16, _statusBad ? UiTheme.Bad : UiTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            AtTop(statusText.rectTransform, Pad, fy, Width - Pad * 2f - 400f, FooterHeight - 6f);
            statusText.text = status;
            float bx = Width - Pad;
            if (alert) bx = FooterButton(inner, s.Get("deploy.confirm"), () => Save(true), bx, fy, UiTheme.Gold);
            bx = FooterButton(inner, s.Get("deploy.save"), () => Save(false), bx, fy, UiTheme.ParchmentDark);
            if (!alert) FooterButton(inner, s.Get("deploy.close"), Close, bx, fy, UiTheme.ParchmentDark);
            return panel;
        }

        static float FooterButton(Transform parent, string text, System.Action onClick, float right, float y, Color color)
        {
            const float w = 120f;
            var b = UiKit.Button(parent, "Btn " + text, onClick, out var label, 18);
            b.GetComponent<Image>().color = color;
            label.text = text;
            AtTop(b.GetComponent<RectTransform>(), right - w, y, w, 36f);
            return right - w - 10f;
        }

        void BuildCard(Transform parent, World world, ZoneCard zone, Character selected, float x, float y, float w, float h, int perRow)
        {
            var s = _data.Strings;
            var card = UiKit.Image(parent, "Zone " + zone.Id, UiTheme.PanelPlain, UiTheme.ParchmentDark);
            AtTop(card.rectTransform, x, y, w, h);
            var t = card.transform;

            var name = UiKit.Text(t, "Name", 18, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            AtTop(name.rectTransform, 10f, 2f, w - 20f, LineHeight);
            name.text = zone.Name + "  <size=14><color=#" + ColorUtility.ToHtmlStringRGB(UiTheme.InkMuted) + ">"
                        + s.Get("deploy.count", zone.Members.Count.ToString(), zone.Slots.ToString()) + "</color></size>";

            float cy = LineHeight + 2f;
            float chipW = (w - 16f - ChipGap * (perRow - 1)) / perRow;
            for (int i = 0; i < zone.Members.Count; i++)
            {
                int col = i % perRow;
                if (i > 0 && col == 0) cy += ChipHeight + ChipGap;
                Chip(t, world, zone.Members[i], 8f + col * (chipW + ChipGap), cy, chipW);
            }
            cy += ChipHeight + ChipGap + 2f;

            // 교전 방침
            var orders = _data.Balance.Battle.Orders.Engagements;
            float ow = (w - 16f - 4f * (orders.Count - 1)) / Mathf.Max(1, orders.Count);
            for (int i = 0; i < orders.Count; i++)
            {
                string id = orders[i].Id;
                string zoneId = zone.Id;
                var b = UiKit.Button(t, "Order " + id, () => Edit(DeploymentBoard.SetEngagement(_plan, zoneId, id)), out var label, 14);
                b.GetComponent<Image>().color = zone.Engagement == id ? UiTheme.Gold : UiTheme.Parchment;
                label.text = s.Get("deploy.order." + id);
                AtTop(b.GetComponent<RectTransform>(), 8f + i * (ow + 4f), cy, ow, OrderHeight - 2f);
            }
            cy += OrderHeight + Gap;

            if (selected == null) return;
            var entry = _plan.Of(selected.Id);
            bool inZone = entry.HasValue && entry.Value.Zone == zone.Id;
            float bx = 8f;
            if (!inZone)
            {
                var who = selected.Id;
                string zoneId = zone.Id;
                var here = UiKit.Button(t, "Here", () => Edit(DeploymentBoard.Move(world, _plan, who, zoneId)), out var hereLabel, 15);
                here.GetComponent<Image>().color = UiTheme.GoldLight;
                hereLabel.text = s.Get("deploy.here");
                AtTop(here.GetComponent<RectTransform>(), bx, cy, 100f, ActionHeight);
            }
            else if (!zone.Members.Any(m => m.Id == selected.Id && m.Leader))
            {
                var who = selected.Id;
                string zoneId = zone.Id;
                var leader = UiKit.Button(t, "Leader", () => Edit(DeploymentBoard.SetLeader(_plan, zoneId, who)), out var leaderLabel, 15);
                leader.GetComponent<Image>().color = UiTheme.GoldLight;
                leaderLabel.text = s.Get("deploy.leader");
                AtTop(leader.GetComponent<RectTransform>(), bx, cy, 120f, ActionHeight);
            }
        }

        void BuildEvacuees(Transform parent, List<DeployChip> chips, Character selected, float x, float y, float w, float h)
        {
            var s = _data.Strings;
            var box = UiKit.Image(parent, "Evacuees", UiTheme.PanelPlain, new Color(0.84f, 0.80f, 0.72f));
            AtTop(box.rectTransform, x, y, w, h);
            var t = box.transform;
            var title = UiKit.Text(t, "Title", 17, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            AtTop(title.rectTransform, 10f, 2f, w - 20f, LineHeight);
            title.text = s.Get("deploy.evac") + "  " + chips.Count;
            float cy = LineHeight + 2f;
            foreach (var chip in chips)
            {
                Chip(t, _runner.World, chip, 8f, cy, w - 16f);
                cy += ChipHeight + ChipGap;
            }
            if (selected == null || !_plan.Of(selected.Id).HasValue) return;
            var who = selected.Id;
            var b = UiKit.Button(t, "Evacuate", () => Edit(DeploymentBoard.Evacuate(_plan, who)), out var label, 15);
            b.GetComponent<Image>().color = UiTheme.GoldLight;
            label.text = s.Get("deploy.evacuate");
            AtTop(b.GetComponent<RectTransform>(), 8f, cy + 2f, 100f, ActionHeight);
        }

        void Chip(Transform parent, World world, DeployChip chip, float x, float y, float w)
        {
            var s = _data.Strings;
            var id = chip.Id;
            var b = UiKit.Button(parent, "Chip " + chip.Name, () => Pick(id), out var text, 15);
            var image = b.GetComponent<Image>();
            image.color = _selected == chip.Id ? UiTheme.GoldLight : UiTheme.Parchment;
            AtTop(b.GetComponent<RectTransform>(), x, y, w, ChipHeight);
            if (chip.Injured) // 중상 경고: 빨간 테두리 (막지는 않는다, 06 6.5)
            {
                var ring = UiKit.Image(b.transform, "Warn", UiTheme.Panel, UiTheme.Bad);
                ring.rectTransform.Fill(-2, -2, -2, -2);
                ring.transform.SetAsFirstSibling();
            }
            text.alignment = TextAnchor.MiddleLeft;
            text.fontStyle = chip.Leader ? FontStyle.Bold : FontStyle.Normal;
            text.text = (chip.Leader ? "★ " : "") + chip.Name + (chip.Injured ? " " + s.Get("deploy.injured") : "") + (chip.ZoneOnly ? " " + s.Get("deploy.zoneOnly") : "");
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 11;
            text.resizeTextMaxSize = 15;
            text.rectTransform.Fill(FaceSize + 10f, 1, 4, 1);

            var c = world.Characters.Get(chip.Id);
            if (c == null) return;
            string emotion = PortraitList.EmotionOf(c, _data, false);
            var face = UiKit.Image(b.transform, "Face", Art.ArtRegistry.Current.Portrait(c.ArchetypeId, emotion)
                ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, emotion), Color.white, false);
            face.preserveAspect = true;
            face.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(4, 0), new Vector2(FaceSize, FaceSize));
            face.enabled = face.sprite != null;
        }

        /// <summary>에디터 스냅샷 도구: 열고 주민 하나를 고른다.</summary>
        public void OpenForSnapshot(CharacterId? select)
        {
            Open();
            _selected = select;
            Refresh();
        }
    }
}
