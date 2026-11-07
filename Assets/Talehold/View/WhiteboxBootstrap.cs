using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.View.Characters;
using Talehold.View.Map;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.View
{
    /// <summary>
    /// 화이트박스 화면(W2): 맵과 캐릭터를 그리고, 카메라·속도·디버그 이동을 다룬다.
    /// 정식 UI(07)가 들어오면 역할별로 나눈다.
    ///
    /// 조작: 좌클릭 주민 선택 · 우클릭 선택한 주민을 그 칸으로 이동(DebugMove) · WASD/방향키 카메라 이동 · 휠 확대
    ///       Space 일시정지 · 1/2/3 속도 · Tab 자동 배회 켜고 끄기
    /// </summary>
    [RequireComponent(typeof(SimRunner))]
    public sealed class WhiteboxBootstrap : MonoBehaviour
    {
        [Tooltip("AI(W3) 전까지 주민이 작업장을 돌아다니게 한다. 이동은 DebugMove Command로 보낸다.")]
        [SerializeField] bool autoWander = true;
        [SerializeField] int wanderDwellMinutes = 45;
        [SerializeField] float panSpeed = 12f;
        [SerializeField] float minZoom = 3f;
        [SerializeField] float maxZoom = 16f;

        SimRunner _runner;
        WhiteboxMapView _map;
        CharacterMarkers _markers;
        Camera _camera;
        MovementSystem _speed;
        bool _built;

        // 자동 배회 상태 (View 쪽 개발용. Sim에는 Command만 보낸다)
        List<string> _workplaceKeys;
        readonly Dictionary<CharacterId, int> _visits = new Dictionary<CharacterId, int>();
        readonly Dictionary<CharacterId, long> _nextAt = new Dictionary<CharacterId, long>();
        long _lastDriveTick = -1;

        public Camera Camera => _camera;
        public CharacterMarkers Markers => _markers;

        void Start() => Build();

        /// <summary>Sim이 준비된 뒤 화면을 만든다. 에디터 도구도 직접 부른다.</summary>
        public bool Build()
        {
            if (_built) return true;
            _runner = GetComponent<SimRunner>();
            if (!_runner.Begin()) return false;
            var world = _runner.World;

            _map = new GameObject("Map").AddComponent<WhiteboxMapView>();
            _map.transform.SetParent(transform, false);
            _map.Build(world.Map.Def);

            _markers = new GameObject("Characters").AddComponent<CharacterMarkers>();
            _markers.transform.SetParent(transform, false);
            _markers.Build(world, _map.Grid);

            _speed = new MovementSystem(_runner.Data); // 표시용 속도 계산만 쓴다
            _workplaceKeys = world.Map.Def.Workplaces.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

            _camera = Camera.main;
            if (_camera != null)
            {
                _camera.orthographic = true;
                var grid = world.Map.Grid;
                var center = IsoMapping.ToWorld(_map.Grid, (grid.Width - 1) / 2f, (grid.Height - 1) / 2f);
                _camera.transform.position = new Vector3(center.x, center.y, -10f);
                _camera.orthographicSize = Mathf.Clamp((grid.Width + grid.Height) * 0.25f / 2f + 1f, minZoom, maxZoom);
                _camera.backgroundColor = new Color(0.12f, 0.13f, 0.15f);
                _camera.clearFlags = CameraClearFlags.SolidColor;
            }

            _built = true;
            Refresh();
            return true;
        }

        void Update()
        {
            if (!_built) return;
            HandleInput();
            if (autoWander) Wander();
            Refresh();
        }

        /// <summary>그리기만. 에디터 도구가 틱을 직접 돌린 뒤 부른다.</summary>
        public void Refresh() => _markers.Refresh(_runner.World, _runner.Paused ? 1f : _runner.TickAlpha);

        /// <summary>
        /// 쉬고 있는 주민에게 다음 작업장을 정해 DebugMove를 보낸다. 작업장은 이름 순으로 돌고, 주민마다 시작점이 다르다.
        /// </summary>
        public void Wander()
        {
            var world = _runner.World;
            if (world.Run.Phase != RunPhase.Life || _workplaceKeys.Count == 0) return;
            long tick = world.Clock.Tick;
            if (tick == _lastDriveTick) return;
            _lastDriveTick = tick;

            foreach (var c in world.Characters.Present())
            {
                if (c.Move.Moving) continue;
                if (_nextAt.TryGetValue(c.Id, out var at) && tick < at) continue;

                _visits.TryGetValue(c.Id, out var visits);
                var key = _workplaceKeys[(c.Id.Value + visits) % _workplaceKeys.Count];
                var points = world.Map.Def.Workplaces[key];
                var target = Tile.From(points[(c.Id.Value + visits) % points.Count]);
                world.Enqueue(new DebugMoveCommand(c.Id, target));
                _visits[c.Id] = visits + 1;
                _nextAt[c.Id] = tick + wanderDwellMinutes + c.Id.Value * 5;
            }
        }

        void HandleInput()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            if (keyboard != null)
            {
                if (keyboard.spaceKey.wasPressedThisFrame) _runner.Paused = !_runner.Paused;
                if (keyboard.digit1Key.wasPressedThisFrame) _runner.SpeedIndex = 0;
                if (keyboard.digit2Key.wasPressedThisFrame) _runner.SpeedIndex = 1;
                if (keyboard.digit3Key.wasPressedThisFrame) _runner.SpeedIndex = 2;
                if (keyboard.tabKey.wasPressedThisFrame) autoWander = !autoWander;

                if (_camera != null)
                {
                    var move = Vector2.zero;
                    if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1;
                    if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1;
                    if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1;
                    if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1;
                    _camera.transform.position += (Vector3)(move * panSpeed * _camera.orthographicSize / 10f * Time.unscaledDeltaTime);
                }
            }

            if (mouse == null || _camera == null) return;

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize * (scroll > 0 ? 0.9f : 1.1f), minZoom, maxZoom);

            var world = _camera.ScreenToWorldPoint(mouse.position.ReadValue());
            if (mouse.leftButton.wasPressedThisFrame)
                _markers.Selected = _markers.Pick(world);

            if (mouse.rightButton.wasPressedThisFrame && _markers.Selected.HasValue)
            {
                var id = _markers.Selected.Value;
                _runner.World.Enqueue(new DebugMoveCommand(id, IsoMapping.WorldToTile(_map.Grid, world)));
                // 직접 보낸 주민은 한동안 자동 배회에서 뺀다.
                _nextAt[id] = _runner.World.Clock.Tick + wanderDwellMinutes * 4;
            }
        }

        void OnGUI()
        {
            if (!_built) return;
            var world = _runner.World;
            GUI.skin.font = WhiteboxSprites.Font;

            string speed = _runner.Paused ? "일시정지" : $"×{_runner.SpeedMultiplier}";
            string text = $"{world.Clock} · {world.Run.Phase} · {speed} · 자동 배회 {(autoWander ? "켬" : "끔")}";

            if (_markers.Selected.HasValue)
            {
                var c = world.Characters.Get(_markers.Selected.Value);
                if (c != null)
                    text += $"\n{c.Name} · {c.Position} → {(c.Move.Destination?.ToString() ?? "-")} · 속도 {_speed.SpeedOf(c):0.0}타일/분";
            }

            foreach (var r in world.Commands.LastRejections) text += $"\n거절: {r.Result.ErrorKey}";
            text += "\n좌클릭 선택 · 우클릭 이동 · WASD 카메라 · 휠 확대 · Space 정지 · 1/2/3 속도 · Tab 배회";

            GUI.Label(new Rect(12, 8, 900, 120), text);
        }
    }
}
