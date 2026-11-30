using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Battle
{
    /// <summary>
    /// 단계 창 (07 7.9 화이트박스 전투, W6 UI 3차: HUD 양피지 판): 경보 → [기본 배치로 확정], 전투 상황 줄, 결과 → [확인], 함락.
    /// 상태는 Command로만 바꾼다.
    /// </summary>
    public sealed class PhasePanel : MonoBehaviour
    {
        public enum ViewKind { None, Window, Band }
        public enum PhaseAction { None, Confirm, Acknowledge, AcknowledgeEnd }

        /// <summary>단계별로 보여 줄 것 (씬 없이 시험한다).</summary>
        public sealed class PhaseModel
        {
            public ViewKind Kind;
            public string Title, Body, Button, IconId;
            public bool Danger;
            public PhaseAction Action;
            public string Signature => Kind + "\u001f" + Title + "\u001f" + Body + "\u001f" + Button + "\u001f" + IconId + "\u001f" + Danger + "\u001f" + Action;
        }

        // 판 배치 (기준 해상도 픽셀, 07 7.9 W6 UI 3차)
        const float WindowWidth = 560f, Pad = 22f, HeaderHeight = 52f, Gap = 8f, ButtonWidth = 220f, ButtonHeight = 40f;
        const float BandWidth = 760f, BandHeight = 40f, BandTop = -84f;

        SimRunner _runner;
        GameData _data;
        RectTransform _root, _view;
        string _sig;
        (long, Talehold.Sim.Run.RunPhase, long) _modelKey = (long.MinValue, default, 0);

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        /// <summary>HUD 캔버스에 붙인다 (07 7.9 W6 UI 3차).</summary>
        public void Mount(RectTransform root)
        {
            _root = root;
            Refresh();
        }

        /// <summary>경보 창의 문구 (테스트·스냅샷용).</summary>
        public static string AlertText(World world, GameData data)
        {
            var wave = world.Waves.FirstOrDefault(w => !w.Fought);
            return AlertTitle(world, data) + "\n" + ReportText(world, data, wave);
        }

        public static string AlertTitle(World world, GameData data)
        {
            var s = data.Strings;
            var wave = world.Waves.FirstOrDefault(w => !w.Fought);
            return s.Get("hud.alert.title", wave == null ? "" : s.Get("wave.size." + wave.Def.Size));
        }

        /// <summary>정찰 보고 요약. 보고가 없으면 규모만.</summary>
        public static string ReportText(World world, GameData data, WavePlan wave)
        {
            var s = data.Strings;
            if (wave == null) return s.Get("hud.wave.none");
            if (!world.Reports.TryGetValue(wave.Def.Id, out var r))
                return s.Get("hud.alert.noreport") + " · " + s.Get("hud.wave.size", s.Get("wave.size." + wave.Def.Size));
            string specials = string.Concat(r.Specials.Where(kv => kv.Value).Select(kv => s.Get("hud.wave.special", data.Enemy(kv.Key)?.Name ?? kv.Key)));
            return s.Get("hud.wave.report", s.Get("scout.certainty." + r.Certainty), s.Get("approach." + r.MainApproach), r.Size.ToString(), specials);
        }

        /// <summary>전투 상황 줄.</summary>
        public static string BattleText(World world, GameData data)
        {
            var b = world.Battle;
            if (b == null) return "";
            return data.Strings.Get("hud.battle", BattleEnd.EnemiesLeft(b).ToString(), b.PendingSpawns.ToString(), b.Morale.ToString("0"),
                b.GateOpen ? "0" : b.GateHp.ToString("0"), b.KeepHp.ToString("0"), b.CommandPoints.ToString());
        }

        public static string ResultText(World world, GameData data)
        {
            var fact = world.Log.Permanent.LastOrDefault(e => e.SubType == "WaveDefended" || e.SubType == "WaveFallen");
            return fact == null ? "" : data.Strings.Get(fact.TextKey, fact.TextArgs);
        }

        /// <summary>지금 단계에서 보여 줄 창·줄 (07 7.9 W6 UI 3차).</summary>
        public static PhaseModel Model(World world, GameData data)
        {
            var s = data.Strings;
            switch (world.Run.Phase)
            {
                case RunPhase.WaveAlert:
                    return new PhaseModel { Kind = ViewKind.None }; // 경보는 배치 화면이 연다 (07 7.9 W6 배치 화면 1차)
                case RunPhase.Battle:
                    return new PhaseModel { Kind = ViewKind.Band, Body = BattleText(world, data) };
                case RunPhase.BattleResult:
                    return new PhaseModel
                    {
                        Kind = ViewKind.Window, Title = s.Get("hud.result.title"), Body = ResultText(world, data),
                        Button = s.Get("hud.result.ok"), IconId = "hud_news", Action = PhaseAction.Acknowledge,
                    };
                case RunPhase.Fallen:
                case RunPhase.Chronicle:
                {
                    // 연대기 화면(05 5.8) 전까지: 결과를 보여 주고 확인하면 런을 끝낸다(Over, 저장 삭제).
                    bool fallen = world.Battle != null && world.Battle.Outcome == BattleOutcome.Fallen;
                    string result = ResultText(world, data);
                    return new PhaseModel
                    {
                        Kind = ViewKind.Window, Title = s.Get("hud.result.title"),
                        Body = s.Get(fallen ? "hud.result.fallen" : "hud.result.chronicle") + (result.Length > 0 ? "\n" + result : ""),
                        Button = s.Get("hud.result.ok"), IconId = fallen ? "hud_wave" : "hud_news", Danger = fallen, Action = PhaseAction.AcknowledgeEnd,
                    };
                }
                case RunPhase.Over:
                    return new PhaseModel { Kind = ViewKind.Window, Title = s.Get("hud.result.title"), Body = s.Get("hud.result.over"), IconId = "hud_news" };
                default:
                    return new PhaseModel { Kind = ViewKind.None };
            }
        }

        /// <summary>결말 쪽 창(엔딩·함락·연대기·끝)을 여기서 그릴지. Main3D는 EndingPanel이 그린다.</summary>
        public bool ShowEndWindows = true;

        public static bool EndPhase(RunPhase p) => p == RunPhase.Ending || p == RunPhase.Fallen || p == RunPhase.Chronicle || p == RunPhase.Over;

        void Update() => Refresh();

        /// <summary>그리기만. 모델이 바뀐 때만 다시 짓는다. 에디터 스냅샷 도구도 부른다.</summary>
        public void Refresh()
        {
            var world = _runner?.World;
            if (world == null || _root == null) return;
            // 모델은 Sim 상태에서만 나온다: 틱·단계·전투 스텝이 그대로면 다시 만들지 않는다(매 프레임 문자열 할당 방지)
            var key = (world.Clock.Tick, world.Run.Phase, world.Battle?.StepCount ?? -1);
            if (key.Equals(_modelKey)) return;
            _modelKey = key;
            var m = Model(world, _data);
            if (!ShowEndWindows && EndPhase(world.Run.Phase)) m = new PhaseModel { Kind = ViewKind.None }; // Main3D는 결말 화면이 따로 (22.10)
            if (m.Signature == _sig) return;
            Remove();
            if (m.Kind == ViewKind.Window) _view = BuildWindow(m);
            else if (m.Kind == ViewKind.Band) _view = BuildBand(m);
            _sig = m.Signature;
        }

        void Remove()
        {
            if (_view == null) return;
            _view.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_view.gameObject);
            else DestroyImmediate(_view.gameObject); // 에디터 스냅샷 도구
            _view = null;
        }

        static RectTransform AtTop(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        RectTransform BuildWindow(PhaseModel m)
        {
            var panel = UiKit.Panel(_root, "Phase").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(WindowWidth, 200f));
            var inner = UiKit.Inner(panel);
            var head = UiKit.Header(inner, m.Title, "!", m.IconId);
            var icon = head.Find("Icon " + m.IconId)?.GetComponent<Image>();
            if (icon != null && m.Danger) icon.color = UiTheme.IconWave; // 경보·함락은 붉은 원

            float w = WindowWidth - Pad * 2f;
            float y = HeaderHeight + Gap * 2f;
            var body = UiKit.Text(inner, "Body", 19, UiTheme.Ink, TextAnchor.UpperCenter);
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.text = m.Body ?? "";
            AtTop(body.rectTransform, Pad, y, w, 30f);
            float h = Mathf.Max(30f, body.preferredHeight);
            body.rectTransform.sizeDelta = new Vector2(w, h);
            y += h + Gap * 2f;

            if (m.Button != null)
            {
                var action = m.Action;
                var b = UiKit.Button(inner, "Action", () => Act(action), out var label, 18);
                b.GetComponent<Image>().color = UiTheme.Gold;
                label.text = m.Button;
                AtTop(b.GetComponent<RectTransform>(), (WindowWidth - ButtonWidth) / 2f, y, ButtonWidth, ButtonHeight);
                y += ButtonHeight + Gap;
            }
            panel.sizeDelta = new Vector2(WindowWidth, y + Pad);
            return panel;
        }

        RectTransform BuildBand(PhaseModel m)
        {
            var panel = UiKit.Panel(_root, "Battle Band").Place(new Vector2(0.5f, 1f), new Vector2(0, BandTop), new Vector2(BandWidth, BandHeight));
            var t = UiKit.Text(UiKit.Inner(panel), "Text", 17, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill(12, 0, 12, 0);
            t.text = m.Body;
            return panel;
        }

        void Act(PhaseAction action)
        {
            var world = _runner.World;
            Remove(); // 두 번 누르지 않게: 단계가 바뀌어 모델이 달라질 때 다시 짓는다
            switch (action)
            {
                case PhaseAction.Confirm:
                    world.Enqueue(new ConfirmDeploymentCommand());
                    _runner.Paused = false;
                    break;
                case PhaseAction.Acknowledge:
                    world.Enqueue(new AcknowledgeCommand());
                    _runner.Paused = false;
                    break;
                case PhaseAction.AcknowledgeEnd:
                    world.Enqueue(new AcknowledgeCommand());
                    break;
            }
        }
    }
}
