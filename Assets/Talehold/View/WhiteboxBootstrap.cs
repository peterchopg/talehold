using System.Linq;
using Talehold.Sim.AI;
using Talehold.Sim.Fortress;
using Talehold.View.Bubbles;
using Talehold.View.Characters;
using Talehold.View.Feed;
using Talehold.View.Map;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.View
{
    /// <summary>
    /// 화이트박스 화면(W2~W3): 맵과 캐릭터를 그리고, 카메라·속도·디버그 이동을 다룬다.
    /// 주민은 Utility AI(04)가 움직인다. 정식 UI(07)가 들어오면 역할별로 나눈다.
    ///
    /// 조작: 좌클릭 주민 선택 · 우클릭 선택한 주민을 그 칸으로 이동(DebugMove, 다음 결정 때 AI가 다시 고른다)
    ///       WASD/방향키 카메라 이동 · 휠 확대 · Space 일시정지 · 1/2/3 속도
    /// </summary>
    [RequireComponent(typeof(SimRunner))]
    public sealed class WhiteboxBootstrap : MonoBehaviour
    {
        [SerializeField] float panSpeed = 12f;
        [SerializeField] float minZoom = 3f;
        [SerializeField] float maxZoom = 16f;
        [Tooltip("상태 표시줄에 보여줄 결정 요인 수")]
        [SerializeField] int factorsShown = 3;

        SimRunner _runner;
        WhiteboxMapView _map;
        CharacterMarkers _markers;
        SpeechBubbles _bubbles;
        FeedPanel _feed;
        Camera _camera;
        MovementSystem _speed;
        bool _built;

        public Camera Camera => _camera;
        public CharacterMarkers Markers => _markers;
        public FeedPanel FeedPanel => _feed;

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

            _bubbles = new GameObject("Bubbles").AddComponent<SpeechBubbles>();
            _bubbles.transform.SetParent(transform, false);
            _bubbles.Build(world, _runner.Data, _markers, _camera);

            _feed = new GameObject("Feed").AddComponent<FeedPanel>();
            _feed.transform.SetParent(transform, false);
            _feed.Build(world, _runner.Data, _markers, _camera);

            _built = true;
            Refresh();
            return true;
        }

        void Update()
        {
            if (!_built) return;
            HandleInput();
            Refresh();
        }

        /// <summary>그리기만. 에디터 도구가 틱을 직접 돌린 뒤 부른다.</summary>
        public void Refresh()
        {
            _markers.Refresh(_runner.World, _runner.Paused ? 1f : _runner.TickAlpha);
            _bubbles.Refresh();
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
                _runner.World.Enqueue(new DebugMoveCommand(_markers.Selected.Value, IsoMapping.WorldToTile(_map.Grid, world)));
        }

        void OnGUI()
        {
            if (!_built) return;
            var world = _runner.World;
            GUI.skin.font = WhiteboxSprites.Font;

            string speed = _runner.Paused ? "일시정지" : $"×{_runner.SpeedMultiplier}";
            string text = $"{world.Clock} · {world.Run.Phase} · {speed}";

            if (_markers.Selected.HasValue)
            {
                var c = world.Characters.Get(_markers.Selected.Value);
                if (c != null)
                {
                    string action = c.Action == null ? "-" : c.Action.Def.Id + (c.Action.Performing ? "" : " (이동 중)");
                    text += $"\n{c.Name} · {action} · {c.Position} → {(c.Move.Destination?.ToString() ?? "-")} · 속도 {_speed.SpeedOf(c):0.0}타일/분";
                    var t = c.Traces?.Latest;
                    if (t != null)
                    {
                        var top = t.Chosen.Factors.OrderByDescending(f => System.Math.Abs(f.Delta)).Take(factorsShown);
                        text += $"\n왜? {t.Chosen} (2위 {t.RunnerUp?.ToString() ?? "-"}) · {string.Join(" · ", top)}";
                    }
                }
            }

            foreach (var r in world.Commands.LastRejections) text += $"\n거절: {r.Result.ErrorKey}";
            text += "\n좌클릭 선택 · 우클릭 이동 · WASD 카메라 · 휠 확대 · Space 정지 · 1/2/3 속도";

            GUI.Label(new Rect(12, 8, 1000, 140), text);
        }
    }
}
