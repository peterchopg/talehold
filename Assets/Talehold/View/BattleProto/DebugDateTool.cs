using System.Collections;
using System.Diagnostics;
using System.Linq;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>
    /// 임시 디버그 도구: 날짜·웨이브로 건너뛰기 (` 키 또는 F11). 전투 화면을 바로 보려고 쓴다.
    /// 시간을 되돌리지는 않고, 실제 Sim 틱을 빠르게 돌려 앞으로만 간다(생활·정찰·경보 규칙이 그대로 돈다).
    /// 가는 길의 경보는 기본 배치로 확정하고 전투 보고서는 확인한다(옵션). 쓰면 연대기에 디버그 사용으로 남는다.
    /// </summary>
    public sealed class DebugDateTool : MonoBehaviour
    {
        enum Goal { Date, Alert, Battle }

        SimRunner _runner;
        Canvas _canvas;
        RectTransform _root, _panel;
        Text _status, _progress;
        int _day = 1, _hour = 6;
        bool _autoHandle = true;
        bool _running, _stop;

        public bool Open { get; private set; }
        public bool Running => _running;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            var go = new GameObject("DebugDate Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32400;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)go.transform;
            _canvas.enabled = false;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.backquoteKey.wasPressedThisFrame || kb.f11Key.wasPressedThisFrame)) Toggle();
            if (Open && _status != null && _runner.World != null) _status.text = StatusText();
        }

        public void Toggle()
        {
            if (_running) return;
            Open = !Open;
            _canvas.enabled = Open;
            if (Open)
            {
                var w = _runner.World;
                if (w != null) { _day = Mathf.Max(_day, w.Clock.Day); }
                Rebuild();
            }
        }

        // ───────────────────────── 화면 ─────────────────────────

        string StatusText()
        {
            var w = _runner.World;
            var next = w.Waves.FirstOrDefault(p => !p.Fought);
            return $"지금 {w.Clock}  ·  단계 {w.Run.Phase}" + (next != null ? $"  ·  다음 웨이브 {WaveLabel(next)}" : "  ·  남은 웨이브 없음")
                   + (w.Run.DebugUsed ? "  ·  (디버그 사용됨)" : "");
        }

        static string Dir(string a) => a == "north" ? "북" : a == "south" ? "남" : a == "west" ? "서" : a == "east" ? "동" : a;
        static string WaveLabel(WavePlan p) => $"{p.Def.Day}일 {p.Def.Hour:00}:00 {p.Def.Id}{(p.Def.Final ? " (최종전)" : "")}";

        void Rebuild()
        {
            UiKit.Clear(_root);
            var w = _runner.World;
            if (w == null) return;
            _panel = UiKit.Panel(_root, "DebugDate");
            _panel.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 760f));
            var inner = UiKit.Inner(_panel);
            Label(inner, "Title", 28, UiTheme.Ink, FontStyle.Bold, new Vector2(30, -34), new Vector2(700, 40), "디버그 · 날짜 이동 (임시)");
            Btn(inner, "Close", "닫기 (`)", new Vector2(1, 1), new Vector2(-24, -34), new Vector2(140, 40), Toggle, 16);
            _status = Label(inner, "Status", 16, UiTheme.InkMuted, FontStyle.Bold, new Vector2(30, -74), new Vector2(920, 26), StatusText());

            // 웨이브로 바로
            float y = -116f;
            Label(inner, "WaveTitle", 21, UiTheme.Ink, FontStyle.Bold, new Vector2(30, y), new Vector2(900, 30), "웨이브로 건너뛰기");
            y -= 38f;
            foreach (var p in w.Waves.Take(8))
            {
                var plan = p;
                string dirs = string.Join("·", p.Approaches.Select(Dir));
                Label(inner, "W " + p.Def.Id, 16, p.Fought ? UiTheme.InkMuted : UiTheme.Ink, FontStyle.Normal, new Vector2(30, y), new Vector2(470, 34),
                    $"{WaveLabel(p)} · {dirs} · 적 {p.Units.Count}{(p.Fought ? " · 치름" : "")}");
                if (!p.Fought)
                {
                    Btn(inner, "A " + p.Def.Id, "경보까지", new Vector2(0, 1), new Vector2(510, y), new Vector2(170, 34), () => StartCoroutine(Run(Goal.Alert, plan.Tick)), 15);
                    Btn(inner, "B " + p.Def.Id, "전투 시작까지 ▶", new Vector2(0, 1), new Vector2(690, y), new Vector2(240, 34), () => StartCoroutine(Run(Goal.Battle, plan.Tick)), 15);
                }
                y -= 40f;
            }
            if (w.Waves.Count == 0)
            {
                Label(inner, "NoWave", 16, UiTheme.InkMuted, FontStyle.Normal, new Vector2(30, y), new Vector2(900, 30), "이 런에는 웨이브 일정이 없다 (SimRunner의 캠페인이 비어 있음).");
                y -= 40f;
            }

            // 날짜 직접
            y -= 14f;
            Label(inner, "DateTitle", 21, UiTheme.Ink, FontStyle.Bold, new Vector2(30, y), new Vector2(900, 30), "날짜로 건너뛰기 (앞으로만)");
            y -= 44f;
            Btn(inner, "D-", "−1일", new Vector2(0, 1), new Vector2(30, y), new Vector2(90, 40), () => { _day = Mathf.Max(w.Clock.Day, _day - 1); Rebuild(); }, 16);
            Label(inner, "Day", 24, UiTheme.Ink, FontStyle.Bold, new Vector2(130, y), new Vector2(200, 40), $"{_day}일 {_hour:00}:00").alignment = TextAnchor.MiddleCenter;
            Btn(inner, "D+", "+1일", new Vector2(0, 1), new Vector2(340, y), new Vector2(90, 40), () => { _day++; Rebuild(); }, 16);
            Btn(inner, "D+5", "+5일", new Vector2(0, 1), new Vector2(440, y), new Vector2(90, 40), () => { _day += 5; Rebuild(); }, 16);
            float hx = 560f;
            foreach (var h in new[] { 6, 12, 18, 22 })
            {
                int hh = h;
                var b = Btn(inner, "H" + h, $"{h:00}시", new Vector2(0, 1), new Vector2(hx, y), new Vector2(84, 40), () => { _hour = hh; Rebuild(); }, 15);
                if (h == _hour) { var img = b.GetComponent<Image>(); if (img != null) img.color = UiTheme.GoldLight; }
                hx += 90f;
            }
            y -= 52f;
            long target = Waves.TickOf(_day, _hour);
            bool past = target <= w.Clock.Tick;
            Btn(inner, "GoDate", past ? "이미 지난 시각" : $"{_day}일 {_hour:00}:00 으로 이동 ▶", new Vector2(0, 1), new Vector2(30, y), new Vector2(400, 46), () => { if (!past) StartCoroutine(Run(Goal.Date, target)); }, 18);

            y -= 64f;
            Btn(inner, "Auto", (_autoHandle ? "● " : "○ ") + "가는 길의 경보는 기본 배치로 확정, 전투는 자동으로 치르고 보고서 확인", new Vector2(0, 1), new Vector2(30, y), new Vector2(900, 40),
                () => { _autoHandle = !_autoHandle; Rebuild(); }, 15);
            y -= 50f;
            _progress = Label(inner, "Progress", 17, UiTheme.Ink, FontStyle.Bold, new Vector2(30, y), new Vector2(900, 30), "");
            Label(inner, "Note", 14, UiTheme.InkMuted, FontStyle.Normal, new Vector2(30, -716), new Vector2(920, 40),
                "실제 Sim 틱을 빠르게 돌린다(되돌리기 없음). 쓰면 연대기에 '디버그 사용'이 남고, 자동 저장되면 이어하기에도 이 상태가 남는다.\n전투 시작 뒤에는 F6(필드 전투)·F7·Tab 같은 전투 프로토타입 키를 그대로 쓸 수 있다.");
        }

        // ───────────────────────── 빨리 감기 ─────────────────────────

        IEnumerator Run(Goal goal, long target)
        {
            if (_running) yield break;
            var w = _runner.World;
            if (w == null) yield break;
            _running = true;
            _stop = false;
            bool wasPaused = _runner.Paused;
            _runner.Paused = true;
            w.Run.MarkDebugUsed();
            UiKit.Clear(_root);
            var box = UiKit.Panel(_root, "Running");
            box.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 220f));
            var bi = UiKit.Inner(box);
            _progress = Label(bi, "P", 20, UiTheme.Ink, FontStyle.Bold, new Vector2(30, -40), new Vector2(700, 60), "빨리 감는 중…");
            Btn(bi, "Stop", "중지", new Vector2(0.5f, 0f), new Vector2(0, 26), new Vector2(200, 46), () => _stop = true, 18);

            long start = w.Clock.Tick;
            var sw = new Stopwatch();
            long ackTick = -1;
            RunPhase ackPhase = RunPhase.Over;
            string end = null;
            while (end == null)
            {
                sw.Restart();
                while (sw.ElapsedMilliseconds < 25)
                {
                    var phase = w.Run.Phase;
                    // 도착했나
                    if (goal == Goal.Date && w.Clock.Tick >= target && phase != RunPhase.Battle) { end = $"{w.Clock}에 도착"; break; }
                    if (goal == Goal.Alert && phase == RunPhase.WaveAlert && w.Run.NextWaveTick == target) { end = "웨이브 경보 — 배치 화면에서 확정하면 집결 후 전투"; break; }
                    if (goal == Goal.Battle && phase == RunPhase.Battle && w.Battle != null && w.Battle.Wave != null && w.Battle.Wave.Tick == target) { end = "전투 시작!"; break; }
                    if (phase == RunPhase.Ending || phase == RunPhase.Chronicle || phase == RunPhase.Over || phase == RunPhase.Fallen) { end = $"런이 끝났다 ({phase})"; break; }
                    if (_stop) { end = $"중지 — {w.Clock}"; break; }

                    // 멈추는 단계는 확인 Command를 한 번 넣고 다음 틱에 처리
                    bool needsAck = phase == RunPhase.Prologue || phase == RunPhase.BattleResult || phase == RunPhase.WaveAlert;
                    if (needsAck && !(ackPhase == phase && ackTick == w.Clock.Tick))
                    {
                        bool ours = phase == RunPhase.WaveAlert && w.Run.NextWaveTick == target && goal == Goal.Battle;
                        if (phase != RunPhase.Prologue && !_autoHandle && !ours) { end = $"{phase}에서 멈춤 (자동 처리 꺼짐)"; break; }
                        w.Enqueue(phase == RunPhase.WaveAlert ? (Command)new ConfirmDeploymentCommand() : new AcknowledgeCommand());
                        ackPhase = phase;
                        ackTick = w.Clock.Tick;
                    }
                    w.Tick();
                }
                long span = System.Math.Max(1, target - start);
                if (end == null && _progress != null)
                    _progress.text = $"빨리 감는 중… {w.Clock} · {w.Run.Phase}" + (goal == Goal.Date ? $"  ({Mathf.Clamp01((w.Clock.Tick - start) / (float)span) * 100f:0}%)" : "");
                yield return null;
            }
            _running = false;
            _runner.Paused = goal == Goal.Battle ? false : true;
            if (goal == Goal.Date && wasPaused) _runner.Paused = true;
            UnityEngine.Debug.Log("[DebugDate] " + end);
            Open = true;
            Rebuild();
            if (_progress != null) _progress.text = end + (goal == Goal.Battle ? " — 창을 닫고 보면 된다 (`)" : "");
            if (goal == Goal.Battle) { Open = false; _canvas.enabled = false; }
        }

        // ───────────────────────── 도우미 ─────────────────────────

        static Text Label(Transform parent, string name, int size, Color color, FontStyle style, Vector2 pos, Vector2 box, string text)
        {
            var t = UiKit.Text(parent, name, size, color, TextAnchor.MiddleLeft, style);
            t.rectTransform.Place(new Vector2(0, 1), pos, box);
            t.text = text;
            return t;
        }

        static Button Btn(Transform parent, string name, string text, Vector2 at, Vector2 pos, Vector2 box, System.Action onClick, int fontSize = 18)
        {
            var b = UiKit.Button(parent, name, onClick, out var label, fontSize);
            label.text = text;
            ((RectTransform)b.transform).Place(at, pos, box);
            return b;
        }
    }
}
