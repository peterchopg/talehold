using System.Collections;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Battle
{
    /// <summary>
    /// 교전 씬 (06 6.15, 1차). 전투 중 새 판정이 생기면 Sim을 멈추고 전장 위에 전체 화면 패널을 연다:
    /// 주인공·쓰러진 친구 초상화 → 상황 문구 → d20이 구르다 Sim이 정한 눈에서 멈춤 → 보정치가 하나씩 붙음 → 결과·대사.
    /// [계속]을 누르면 닫고 원래 일시정지 상태로 돌린다. 4× 배속이면 열지 않는다(알림은 여파 사실로 남는다).
    /// View는 판정을 읽기만 한다. 주사위가 구르는 동안 보이는 눈은 연출용 고정 순서다(무작위 아님).
    /// F9: 전투 없이 교전 씬 미리보기(겁 많은 주민과 그가 아끼는 사람, 눈은 고정 순서로 돌아가며 성공·실패·대성공·대실패를 보여 준다).
    /// </summary>
    public sealed class BattleStagePanel : MonoBehaviour
    {
        // 연출 시간(실제 초). 1차 튜닝값.
        const float IntroSeconds = 1.2f, SpinSeconds = 1.1f, SpinFrame = 0.06f, ModifierSeconds = 0.45f, ResultSeconds = 0.6f;
        const int SkipAtSpeed = 4;
        const float PreviewFear = 45f;
        /// <summary>F9 미리보기의 눈 순서: 성공 · 실패 · 대성공 · 실패 · 대실패 · 성공.</summary>
        static readonly int[] PreviewRolls = { 14, 6, 20, 9, 1, 17 };
        int _previewCount;

        SimRunner _runner;
        GameData _data;
        PlaceholderArtBalance _art;
        Canvas _canvas;
        BattleSim _battle;
        int _seen;
        bool _playing, _continue;

        public bool Playing => _playing;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
            _art = _data.Balance.PlaceholderArt;

            var go = new GameObject("BattleStage Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32500; // HUD(32000)보다 위
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            _canvas.gameObject.SetActive(false);
        }

        void Update()
        {
            var world = _runner != null ? _runner.World : null;
            if (world == null || _playing) return;
            var kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame)
            {
                var (actor, target) = BattleStageModel.PreviewCast(world, _data);
                if (actor != null)
                {
                    int dice = _data.Balance.Battle.Stage.Courage.Dice;
                    int roll = Mathf.Clamp(PreviewRolls[_previewCount++ % PreviewRolls.Length], 1, dice);
                    StartCoroutine(Play(BattleStageModel.Preview(world, _data, actor, target, PreviewFear, roll)));
                }
                return;
            }
            var battle = world.Battle;
            if (battle != _battle)
            {
                _battle = battle;
                _seen = 0;
            }
            if (battle == null || battle.Moments.Count <= _seen) return;

            var moment = battle.Moments[_seen++];
            if (_runner.SpeedMultiplier >= SkipAtSpeed) return; // 빠르게 볼 때는 연출을 건너뛴다
            StartCoroutine(Play(BattleStageModel.Build(world, _data, moment)));
        }

        IEnumerator Play(BattleStageModel m)
        {
            _playing = true;
            bool wasPaused = _runner.Paused;
            _runner.Paused = true; // 연출 동안 전투를 멈춘다 (결과는 이미 정해져 있다)
            _canvas.gameObject.SetActive(true);
            var root = (RectTransform)_canvas.transform;
            UiKit.Clear(root);

            // 어두운 막 + 가운데 판
            var dim = UiKit.Image(root, "Dim", null, new Color(0f, 0f, 0f, 0.72f), false);
            dim.rectTransform.Fill();
            dim.raycastTarget = true; // 뒤의 HUD를 누르지 못하게
            var board = UiKit.Panel(root, "Board");
            board.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180f, 640f));
            var inner = UiKit.Inner(board);

            var title = UiKit.Text(inner, "Title", 40, UiTheme.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.text = m.Title;
            title.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(900f, 56f));

            // 초상화: 왼쪽 주인공(겁먹음), 오른쪽 쓰러진 친구(흐리게)
            var left = Portrait(inner, "Actor", m.ActorArchetype, m.ActorRace, m.ActorJob, EmotionIds.Fear, m.ActorName, new Vector2(-430f, 40f), Color.white);
            Portrait(inner, "Target", m.TargetArchetype, m.TargetRace, m.TargetJob, EmotionIds.Sorrow, m.TargetName, new Vector2(430f, 40f), new Color(0.55f, 0.5f, 0.5f, 1f));

            var intro = UiKit.Text(inner, "Intro", 26, UiTheme.Ink, TextAnchor.MiddleCenter);
            intro.text = m.Intro;
            intro.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(980f, 44f));
            yield return new WaitForSecondsRealtime(IntroSeconds);

            // 주사위
            var diceBox = UiKit.Image(inner, "Dice", null, UiTheme.Navy, false);
            diceBox.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 70f), new Vector2(150f, 150f));
            var diceLabel = UiKit.Text(diceBox.transform, "Label", 18, UiTheme.GoldLight, TextAnchor.UpperCenter);
            diceLabel.text = m.RollLabel + " d" + m.Dice;
            diceLabel.rectTransform.Fill(0, 0, 0, 8);
            var face = UiKit.Text(diceBox.transform, "Face", 76, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            face.rectTransform.Fill();
            int frames = Mathf.Max(1, Mathf.RoundToInt(SpinSeconds / SpinFrame));
            for (int i = 0; i < frames; i++)
            {
                face.text = (((i * 7 + 3) % m.Dice) + 1).ToString(); // 연출용 고정 순서
                diceBox.rectTransform.localRotation = Quaternion.Euler(0, 0, (i % 2 == 0 ? 8f : -8f) * (1f - (float)i / frames));
                yield return new WaitForSecondsRealtime(SpinFrame);
            }
            diceBox.rectTransform.localRotation = Quaternion.identity;
            face.text = m.Roll.ToString();
            if (m.Critical) face.color = m.Success ? UiTheme.GoldLight : UiTheme.Bad;
            yield return Pulse(diceBox.rectTransform, 1.25f);

            // 보정치가 하나씩 붙는다
            float y = -40f;
            foreach (var mod in m.Modifiers)
            {
                var row = UiKit.Text(inner, "Mod", 24, mod.Value >= 0 ? UiTheme.Good : UiTheme.Bad, TextAnchor.MiddleLeft, FontStyle.Bold);
                row.text = mod.ValueText + "   " + mod.Label;
                row.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(40f, y), new Vector2(520f, 32f));
                yield return Pulse(row.rectTransform, 1.15f);
                y -= 34f;
                yield return new WaitForSecondsRealtime(ModifierSeconds);
            }

            var total = UiKit.Text(inner, "Total", 30, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            total.text = m.TotalText;
            total.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(700f, 40f));
            yield return new WaitForSecondsRealtime(ResultSeconds);

            var result = UiKit.Text(inner, "Result", 52, m.Success ? UiTheme.Good : UiTheme.Bad, TextAnchor.MiddleCenter, FontStyle.Bold);
            result.text = m.ResultText;
            result.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0f, 100f), new Vector2(700f, 64f));
            yield return Pulse(result.rectTransform, 1.3f);
            if (left != null) left.sprite = PlaceholderPortrait.Get(_art, m.ActorArchetype, m.ActorRace, m.ActorJob, m.Success ? EmotionIds.Anger : EmotionIds.Fear);

            var line = UiKit.Text(inner, "Line", 28, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Italic);
            line.text = m.ActorName + ": " + m.Line;
            line.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0f, 56f), new Vector2(980f, 40f));

            _continue = false;
            var button = UiKit.Button(inner, "Continue", () => _continue = true, out var label, 20);
            label.text = m.ContinueLabel;
            ((RectTransform)button.transform).Place(new Vector2(0.5f, 0f), new Vector2(0f, 18f), new Vector2(200f, 40f));
            while (!_continue) yield return null;

            UiKit.Clear(root);
            _canvas.gameObject.SetActive(false);
            _runner.Paused = wasPaused;
            _playing = false;
        }

        Image Portrait(Transform parent, string name, string archetype, string race, string job, string emotion, string caption, Vector2 pos, Color tint)
        {
            var frame = UiKit.Image(parent, name, null, UiTheme.Border, false);
            frame.rectTransform.Place(new Vector2(0.5f, 0.5f), pos, new Vector2(PlaceholderPortrait.W * 1.4f + 12f, PlaceholderPortrait.H * 1.4f + 12f));
            var face = UiKit.Image(frame.transform, "Face", PlaceholderPortrait.Get(_art, archetype, race, job, emotion), tint, false);
            face.rectTransform.Fill(6, 6, 6, 6);
            face.preserveAspect = true;
            var text = UiKit.Text(frame.transform, "Name", 26, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            text.text = caption;
            text.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0f, -24f), new Vector2(260f, 36f));
            return face;
        }

        static IEnumerator Pulse(RectTransform r, float peak)
        {
            const float half = 0.09f;
            for (float t = 0f; t < half * 2f; t += Time.unscaledDeltaTime)
            {
                float k = t < half ? t / half : 2f - t / half;
                r.localScale = Vector3.one * Mathf.Lerp(1f, peak, k);
                yield return null;
            }
            r.localScale = Vector3.one;
        }
    }
}
