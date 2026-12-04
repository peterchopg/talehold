using System.Linq;
using Talehold.Sim.Combat;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Main3D;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>
    /// 전투 화면 프로토타입 전환 (F6): 1) 전선 교전 화면(드래곤 포스식) · 2) 실시간 전장(스트롱홀드식).
    /// 두 방식 모두 같은 Sim 전투를 읽어 보여 주기만 한다. 고른 방식은 PlayerPrefs에 남는다.
    /// F7: 웨이브 경보(배치 화면)에서 살아 있는 주민 모두를 4방면에 고르게 배치하고 확정한다(시험용, Command로).
    /// Tab: 교전 화면 ↔ 지도 (1번 방식) · B: 다음 전선으로 카메라 (2번 방식).
    /// </summary>
    public sealed class BattleProtoController : MonoBehaviour
    {
        public enum Mode { Fronts = 0, Field = 1, Board = 2 }
        /// <summary>표시 방식 저장 키(전황판 방식을 기본으로 바꾸며 새 키를 쓴다).</summary>
        const string PrefKey = "talehold.battleProtoMode.v2";

        SimRunner _runner;
        FrontStage _stage;
        FieldBattle _field;
        Trial.TrialScreen _trial;
        Trial.SiegeScreen _siege;
        Trial.CampaignScreen _campaign;
        BattleBoard _board;
        WaveBoard _wave;
        DebugDateTool _dateTool;
        Text _label;
        float _labelUntil;

        public Mode Current { get; private set; }

        public void Build(SimRunner runner, Main3DArt art, Main3DConfig cfg, Main3DCamera cam, Main3DResidents residents, Canvas hudCanvas)
        {
            _runner = runner;
            Current = (Mode)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, (int)Mode.Board), 0, 2);
            var figures = new BattleFigures(art, cfg);

            _field = new GameObject("FieldBattle").AddComponent<FieldBattle>();
            _field.transform.SetParent(transform, false);
            _field.Build(runner, figures, cam, residents);

            _stage = new GameObject("FrontStage").AddComponent<FrontStage>();
            _stage.transform.SetParent(transform, false);
            _stage.Build(runner, figures, art.rendererIndex, hudCanvas);
            _stage.Enabled = Current == Mode.Fronts;

            _trial = new GameObject("TrialScreen").AddComponent<Trial.TrialScreen>(); // 방법 A: 시험의 장 (F8)
            _trial.transform.SetParent(transform, false);
            _trial.Build(runner, figures, art.rendererIndex, hudCanvas);

            _siege = new GameObject("SiegeScreen").AddComponent<Trial.SiegeScreen>(); // 방법 B: 4방향 쿼터뷰 웨이브 방어 (F10)
            _siege.transform.SetParent(transform, false);
            _siege.Build(runner, figures, cam, residents, hudCanvas, _trial.Config, art.rendererIndex);

            _board = new GameObject("BattleBoard").AddComponent<BattleBoard>(); // 별도 전투 무대(작전판): 부대 지도전과 실제 웨이브 전황판이 함께 쓴다
            _board.transform.SetParent(transform, false);
            _board.Build(figures, art.rendererIndex, figures.Solid(new Color(0.25f, 0.42f, 0.78f)));

            _campaign = new GameObject("CampaignScreen").AddComponent<Trial.CampaignScreen>(); // 부대 지도전: 지도 위 부대 → 교전 → 횡스크롤 (F5)
            _campaign.transform.SetParent(transform, false);
            _campaign.Build(runner, figures, cam, residents, hudCanvas, _trial, _board);

            _wave = new GameObject("WaveBoard").AddComponent<WaveBoard>(); // 실제 웨이브: 전황판 → 교전 전선의 횡스크롤 화면 (기본 표시 방식)
            _wave.transform.SetParent(transform, false);
            _wave.Build(runner, figures, cam, _stage, _board);

            _dateTool = new GameObject("DebugDateTool").AddComponent<DebugDateTool>(); // 임시 디버그: 날짜·웨이브로 건너뛰기 (` 또는 F11)
            _dateTool.transform.SetParent(transform, false);
            _dateTool.Build(runner);

            var go = new GameObject("BattleProto Label", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32200;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _label = UiKit.Text(go.transform, "Mode", 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            _label.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -164f), new Vector2(900f, 30f));
            _label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = _label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            ShowLabel(4f);
        }

        string ModeName(Mode m) => m == Mode.Board ? "전황판 + 교전 화면 (유니콘 오버로드식)" : m == Mode.Fronts ? "마을 지도 + 전선 교전 화면 (드래곤 포스식)" : "마을 지도 실시간 전장 (스트롱홀드식)";

        void ShowLabel(float seconds)
        {
            _label.text = "전투 화면: " + ModeName(Current) + "   ·   F6 바꾸기 · F7 4방면 자동 배치 · F8 시험의 장(방법 A)"
                          + (Current == Mode.Field ? " · B 다음 전선" : " · Tab 교전 화면/지도");
            _labelUntil = Time.unscaledTime + seconds;
        }

        void Update()
        {
            var world = _runner != null ? _runner.World : null;
            if (world == null) return;
            var kb = Keyboard.current;
            if (kb != null && kb.f8Key.wasPressedThisFrame && !_siege.Open && !_campaign.Open && (world.Run.Phase != RunPhase.Battle || _trial.Open)) _trial.Toggle();
            if (kb != null && kb.f10Key.wasPressedThisFrame && !_trial.Open && !_campaign.Open && (world.Run.Phase != RunPhase.Battle || _siege.Open)) _siege.Toggle();
            if (kb != null && kb.f5Key.wasPressedThisFrame && !_siege.Open && (!_trial.Open || _trial.Watching) && (world.Run.Phase != RunPhase.Battle || _campaign.Open)) _campaign.Toggle();
            if (_trial.Open || _siege.Open || _campaign.Open) return; // 샌드박스 화면이 열려 있으면 Talehold 전투 화면 조작은 쉰다
            if (kb != null)
            {
                if (kb.f6Key.wasPressedThisFrame)
                {
                    Current = Current == Mode.Board ? Mode.Fronts : Current == Mode.Fronts ? Mode.Field : Mode.Board;
                    PlayerPrefs.SetInt(PrefKey, (int)Current);
                    _stage.Enabled = Current == Mode.Fronts;
                    if (Current != Mode.Fronts && _stage.Active) _stage.Exit();
                    ShowLabel(3f);
                }
                if (kb.f7Key.wasPressedThisFrame && world.Run.Phase == RunPhase.WaveAlert) AutoDeploy(world);
                if (kb.tabKey.wasPressedThisFrame && Current == Mode.Fronts && world.Run.Phase == RunPhase.Battle) _stage.Toggle(world);
                if (kb.tabKey.wasPressedThisFrame && Current == Mode.Board && world.Run.Phase == RunPhase.Battle) _wave.Toggle();
                if (kb.bKey.wasPressedThisFrame && Current == Mode.Field) _field.NextFront(world);
            }

            _label.enabled = Time.unscaledTime < _labelUntil || world.Run.Phase == RunPhase.WaveAlert;

            float alpha = _runner.Paused ? 1f : _runner.TickAlpha;
            _wave.Tick(world, alpha, Current == Mode.Board);
            _stage.Tick(world, alpha);
            _field.Suppressed = _stage.Active || _wave.Active;
            _field.Tick(world, alpha);
        }

        /// <summary>시험용 배치: 활동 중인 주민을 ID 순으로 성벽·성문 구역에 돌아가며 넣고 확정한다.</summary>
        void AutoDeploy(World world)
        {
            var fronts = BattleFronts.Build(world.Map.Def).Where(f => f.Zone != null).ToList();
            if (fronts.Count == 0) return;
            var zones = fronts.Select(f => world.Map.Def.Zones.Find(z => z.Id == f.Zone)).ToList();
            var used = new int[zones.Count];
            var plan = new DeploymentPlan();
            int i = 0;
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value))
            {
                for (int tries = 0; tries < zones.Count; tries++, i++)
                {
                    int k = i % zones.Count;
                    if (used[k] >= zones[k].Slots.Count) continue;
                    plan.Add(c.Id, zones[k].Id, used[k]++);
                    i++;
                    break;
                }
            }
            world.Enqueue(new SaveDeploymentCommand(plan));
            world.Enqueue(new ConfirmDeploymentCommand());
            _runner.Paused = false;
            _label.text = "4방면 자동 배치: " + plan.Entries.Count + "명";
            _labelUntil = Time.unscaledTime + 3f;
        }
    }
}
