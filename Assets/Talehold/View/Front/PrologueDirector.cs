using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Sim.Run;
using Talehold.View.Main3D;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 부임 장면 연출 (22.7). Sim은 Prologue에서 시계가 멈춰 있고, 여기서는 카메라와 아래 띠만 움직인다.
    /// 마지막 쪽지의 [첫날을 시작한다]가 Acknowledge를 보낸다. [건너뛰기]는 언제나 마지막 쪽지로.
    /// </summary>
    public sealed class PrologueDirector : MonoBehaviour
    {
        Main3DBootstrap _boot;
        Main3DCamera _cam;
        Main3DConfig.CameraConfig _c;
        SimRunner _runner;
        Action _done;
        List<PrologueModel.Shot> _shots;
        readonly List<Canvas> _hidden = new List<Canvas>();

        RectTransform _root, _band, _final;
        Text _caption;
        GameObject _skip;
        int _index = -1;
        float _shotStart;
        Vector3 _from, _to;
        float _zoomFrom, _zoomTo, _yawFrom, _yawTo;
        float _startYaw;

        public bool Finished { get; private set; }

        public void Run(Main3DBootstrap boot, Main3DConfig.CameraConfig camera, Action done)
        {
            _boot = boot;
            _cam = boot.CameraRig;
            _c = camera;
            _runner = boot.Runner;
            _done = done;
            _startYaw = _cam.Yaw;
            _shots = PrologueModel.Shots(_runner.World, _runner.Data, _runner.FirstRun);

            // 장면 동안 다른 화면 덮개는 숨긴다 (22.7 구현 규칙)
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.enabled) { c.enabled = false; _hidden.Add(c); }
            BuildUi();
            Next();
        }

        void BuildUi()
        {
            var s = _runner.Data.Strings;
            var canvasGo = new GameObject("Prologue Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)canvasGo.transform;

            // 위아래 검은 띠(영화 화면), 아래 띠에 자막
            var top = UiKit.Image(_root, "Top Bar", null, new Color(0, 0, 0, 0.85f)).rectTransform;
            top.anchorMin = new Vector2(0, 1); top.anchorMax = new Vector2(1, 1); top.pivot = new Vector2(0.5f, 1);
            top.sizeDelta = new Vector2(0, 110); top.anchoredPosition = Vector2.zero;
            _band = UiKit.Image(_root, "Bottom Bar", null, new Color(0, 0, 0, 0.85f)).rectTransform;
            _band.anchorMin = new Vector2(0, 0); _band.anchorMax = new Vector2(1, 0); _band.pivot = new Vector2(0.5f, 0);
            _band.sizeDelta = new Vector2(0, 150); _band.anchoredPosition = Vector2.zero;
            _caption = UiKit.Text(_band, "Caption", 34, UiTheme.GoldLight, TextAnchor.MiddleCenter);
            _caption.font = UiTheme.TitleFont;
            _caption.rectTransform.Fill(160, 10, 160, 10);

            var skip = UiKit.Button(_root, "Skip", ShowFinal, out var skipLabel, 20);
            skipLabel.text = s.Get("front.prologue.skip");
            ((RectTransform)skip.transform).Place(new Vector2(1, 1), new Vector2(-30, -30), new Vector2(160, 48));
            _skip = skip.gameObject;
        }

        void Next()
        {
            _index++;
            if (_index >= _shots.Count) { ShowFinal(); return; }
            var shot = _shots[_index];
            _caption.text = shot.Caption;
            _shotStart = Time.unscaledTime;
            _from = _cam.Target;
            _zoomFrom = _cam.Zoom01;
            _yawFrom = _cam.Yaw;
            _yawTo = shot.Kind == PrologueModel.ShotKind.Arrive ? _startYaw : _startYaw + _c.prologueIntroYaw;
            _boot.Markers.Selected = shot.Actors.Count > 0 ? shot.Actors[0] : (Talehold.Sim.Core.CharacterId?)null; // 누구를 소개하는지 고리로 (22.7)
            switch (shot.Kind)
            {
                case PrologueModel.ShotKind.Arrive:
                {
                    var (gate, plaza) = GateAndPlaza();
                    var outward = (gate - plaza).normalized;
                    _from = gate + outward * _c.prologueGateTiles;
                    _to = plaza;
                    _zoomFrom = _zoomTo = _c.prologueZoomWide;
                    break;
                }
                default:
                {
                    var spots = shot.Actors.Select(id => _boot.Residents.PositionOf(id)).Where(p => p.HasValue).Select(p => p.Value).ToList();
                    _to = spots.Count == 0 ? _from : spots.Aggregate(Vector3.zero, (a, b) => a + b) / spots.Count;
                    _zoomTo = _c.prologueZoomClose;
                    break;
                }
            }
        }

        (Vector3 gate, Vector3 plaza) GateAndPlaza()
        {
            var map = _runner.World.Map.Def;
            var spawn = map.Spawn ?? new[] { _runner.World.Map.Grid.Width / 2, _runner.World.Map.Grid.Height / 2 };
            var plaza = World3D.World3dPlan.ToWorld(spawn[0], spawn[1]);
            if (map.GatePassage == null || map.GatePassage.Count == 0) return (plaza, plaza);
            float gx = (float)map.GatePassage.Average(t => t[0]), gy = (float)map.GatePassage.Average(t => t[1]);
            return (World3D.World3dPlan.ToWorld(gx, gy), plaza);
        }

        void Update()
        {
            if (Finished || _index < 0 || _index >= _shots.Count) return;
            var shot = _shots[_index];
            float t = Time.unscaledTime - _shotStart;
            float move = shot.Kind == PrologueModel.ShotKind.Arrive ? shot.Seconds : Mathf.Min(_c.prologueMoveSeconds, shot.Seconds);
            float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / Mathf.Max(0.01f, move)));
            _cam.Target = Vector3.Lerp(_from, _to, k);
            _cam.Yaw = Mathf.LerpAngle(_yawFrom, _yawTo, k);
            _cam.SetZoom01(Mathf.Lerp(_zoomFrom, _zoomTo, k));
            if (t >= shot.Seconds) Next();
        }

        void ShowFinal()
        {
            if (_final != null) return;
            _index = _shots.Count;
            var s = _runner.Data.Strings;
            var (_, plaza) = GateAndPlaza();
            _cam.Target = plaza;
            _cam.Yaw = _startYaw;
            _boot.Markers.Selected = null;
            _cam.SetZoom01(_cam.DefaultZoom01);
            _caption.text = "";
            _skip.SetActive(false);

            _final = UiKit.Panel(_root, "Ready").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(720, 280));
            var inner = UiKit.Inner(_final);
            var line = UiKit.Text(inner, "Line", 24, UiTheme.Ink, TextAnchor.MiddleCenter);
            line.text = s.Get("front.prologue.ready");
            line.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(640, 110));
            var start = UiKit.Button(inner, "Start", Finish, out var label, 26);
            label.text = s.Get("front.prologue.start");
            ((RectTransform)start.transform).Place(new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(360, 60));
        }

        void Finish()
        {
            if (Finished) return;
            Finished = true;
            var world = _runner.World;
            if (world.Run.Phase == RunPhase.Prologue) world.Enqueue(new AcknowledgeCommand()); // 프롤로그 → 생활 (22.7)
            _runner.Paused = false;
            foreach (var c in _hidden) if (c != null) c.enabled = true;
            _done?.Invoke();
            Destroy(gameObject);
        }
    }
}
