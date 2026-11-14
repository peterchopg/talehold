using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.View.Battle
{
    /// <summary>
    /// 화이트박스 단계 창 (07 7.9 화이트박스 전투): 경보 → [기본 배치로 확정], 전투 상황 줄, 결과 → [확인], 함락.
    /// 상태는 Command로만 바꾼다.
    /// </summary>
    public sealed class PhasePanel : MonoBehaviour
    {
        SimRunner _runner;
        GameData _data;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        /// <summary>경보 창의 문구 (테스트·스냅샷용).</summary>
        public static string AlertText(World world, GameData data)
        {
            var s = data.Strings;
            var wave = world.Waves.FirstOrDefault(w => !w.Fought);
            string title = s.Get("hud.alert.title", wave == null ? "" : s.Get("wave.size." + wave.Def.Size));
            return title + "\n" + ReportText(world, data, wave);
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

        void OnGUI()
        {
            if (_runner == null || _runner.World == null) return;
            var world = _runner.World;
            var s = _data.Strings;
            Ui.UiTheme.ApplyImgui(); // HUD와 같은 색 (07 7.3 W6 UI 2차)
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, fontSize = 16 };

            switch (world.Run.Phase)
            {
                case RunPhase.WaveAlert:
                    if (Window(AlertText(world, _data), s.Get("hud.alert.confirm"), style))
                    {
                        world.Enqueue(new ConfirmDeploymentCommand());
                        _runner.Paused = false;
                    }
                    break;
                case RunPhase.Battle:
                    var bar = new Rect(Screen.width / 2f - 360f, WhiteboxBootstrap.TopBarHeight + 4f, 720f, 26f);
                    GUI.Box(bar, GUIContent.none);
                    GUI.Label(bar, BattleText(world, _data), style);
                    break;
                case RunPhase.BattleResult:
                    if (Window(s.Get("hud.result.title") + "\n" + ResultText(world, _data), s.Get("hud.result.ok"), style))
                    {
                        world.Enqueue(new AcknowledgeCommand());
                        _runner.Paused = false;
                    }
                    break;
                case RunPhase.Fallen:
                case RunPhase.Chronicle:
                    // 연대기 화면(05 5.8) 전까지: 결과를 보여 주고 확인하면 런을 끝낸다(Over, 저장 삭제).
                    bool fallen = world.Battle != null && world.Battle.Outcome == Talehold.Sim.Combat.BattleOutcome.Fallen;
                    string title = s.Get(fallen ? "hud.result.fallen" : "hud.result.chronicle");
                    if (Window(title + "\n" + ResultText(world, _data), s.Get("hud.result.ok"), style)) world.Enqueue(new AcknowledgeCommand());
                    break;
                case RunPhase.Over:
                    Window(s.Get("hud.result.over"), null, style);
                    break;
            }
        }

        static bool Window(string text, string button, GUIStyle style)
        {
            var area = new Rect(Screen.width / 2f - 230f, Screen.height / 2f - 90f, 460f, 180f);
            GUI.Box(area, GUIContent.none);
            GUI.Label(new Rect(area.x + 12f, area.y + 10f, area.width - 24f, 110f), text, style);
            return button != null && GUI.Button(new Rect(area.x + area.width / 2f - 90f, area.y + area.height - 50f, 180f, 36f), button);
        }
    }
}
