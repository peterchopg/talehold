using System.Linq;
using Talehold.Sim.AI;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.View.Battle;
using Talehold.View.Bubbles;
using Talehold.View.Events;
using Talehold.View.Characters;
using Talehold.View.Feed;
using Talehold.View.Hud;
using Talehold.View.Info;
using Talehold.View.Map;
using Talehold.View.Portraits;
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
        [SerializeField] World3D.SettlementArt settlementArt;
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
        PortraitPanel _portraits;
        InfoPanel _info;
        EnemyMarkers _enemies;
        PhasePanel _phase;
        DeploymentPanel _deploy;
        DecisionPanel _decisions;
        Jobs.JobBoardPanel _jobs;
        Fortress.FacilityBoardPanel _facilities;
        bool _mapDirty;
        readonly System.Collections.Generic.Dictionary<string, int> _levels = new System.Collections.Generic.Dictionary<string, int>();
        Ui.GameHud _hud;
        float _referenceZoom = 10f;
        Camera _camera;
        MovementSystem _speed;
        World3D.PixelCamera _pixel;
        World3D.MapView3D _map3d;
        World3D.MapView2D _map2d;
        World3D.ResidentSprites3D _residents3d;
        World3D.WorldOverlay3D _overlay3d;
        CharacterId? _following;

        /// <summary>도트 3D 화면을 데이터와 상관없이 켠다 (에디터 스냅샷 도구, 09 9.17).</summary>
        public static bool ForceWorld3d;
        /// <summary>등각 도트 2D 화면을 데이터와 상관없이 켠다 (에디터 스냅샷 도구, 09 9.19).</summary>
        public static bool ForcePixel2d;

        /// <summary>도트 3D 화면 (09 9.17). 꺼져 있으면 null.</summary>
        public World3D.PixelCamera Pixel => _pixel;
        public World3D.MapView3D Map3D => _map3d;
        public World3D.ResidentSprites3D Residents3D => _residents3d;
        public World3D.WorldOverlay3D Overlay3D => _overlay3d;
        bool _built;

        /// <summary>IMGUI 창이 피할 위쪽 높이(화면 픽셀). HUD 상단 바(07 7.3 W6 UI 2차) 아래.</summary>
        public const float TopBarHeight = 80f;

        public Camera Camera => _camera;
        public CharacterMarkers Markers => _markers;
        public FeedPanel FeedPanel => _feed;
        public PortraitPanel PortraitPanel => _portraits;
        public InfoPanel InfoPanel => _info;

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
            _map.Build(world.Map.Def, _runner.Data.Strings, _runner.Data.Balance.PlaceholderArt);

            _markers = new GameObject("Characters").AddComponent<CharacterMarkers>();
            _markers.transform.SetParent(transform, false);
            _markers.Build(world, _map.Grid, _runner.Data.Balance.PlaceholderArt);

            _speed = new MovementSystem(_runner.Data); // 표시용 속도 계산만 쓴다

            _camera = Camera.main;
            if (_camera != null)
            {
                _camera.orthographic = true;
                var grid = world.Map.Grid;
                var center = IsoMapping.ToWorld(_map.Grid, (grid.Width - 1) / 2f, (grid.Height - 1) / 2f);
                _camera.transform.position = new Vector3(center.x, center.y, -10f);
                _referenceZoom = Mathf.Clamp((grid.Width + grid.Height) * 0.25f / 2f + 1f, minZoom, maxZoom); // 맵 전체가 보이는 크기에서 글자가 기본 크기
                var art = _runner.Data.Balance.PlaceholderArt;
                _camera.orthographicSize = Mathf.Clamp(art.CameraStartZoom, minZoom, maxZoom); // 광장 중심 가까이 (09 9.8 W6 일상 표현)
                var spawn = world.Map.Def.Spawn;
                if (spawn != null)
                {
                    var plaza = IsoMapping.ToWorld(_map.Grid, spawn[0], spawn[1]);
                    _camera.transform.position = new Vector3(plaza.x, plaza.y, -10f);
                }
                _camera.backgroundColor = new Color(0.12f, 0.13f, 0.15f);
                _camera.clearFlags = CameraClearFlags.SolidColor;
            }

            // 도트 화면: 기본은 등각 2D(9.19), 비교용 3D는 강제 선택으로 연다(9.17).
            var w3 = _runner.Data.Balance.World3d;
            var art3d = ForcePixel2d || ForceWorld3d ? null : settlementArt;
            bool pixel2d = ForcePixel2d || (art3d == null && w3.Pixel2d.Enabled && !ForceWorld3d);
            if (w3.Enabled || ForceWorld3d || pixel2d)
            {
                _pixel = new GameObject("Pixel Camera").AddComponent<World3D.PixelCamera>();
                _pixel.transform.SetParent(transform, false);
                _pixel.Build(w3, pixel2d, art3d != null);
                var start = world.Map.Def.Spawn ?? new[] { world.Map.Grid.Width / 2, world.Map.Grid.Height / 2 };
                if (pixel2d) // 등각 도트 2D 비교 시험 (09 9.19)
                {
                    _map2d = new GameObject("Map 2D Pixel").AddComponent<World3D.MapView2D>();
                    _map2d.transform.SetParent(transform, false);
                    _map2d.Build(world.Map.Def, w3, _runner.Data.Balance.PlaceholderArt, _runner.Data.Furniture, World3D.SiteMarks.From(world, w3.Pixel2d.Construction, w3.Pixel2d.SiteFloors));
                    RememberLevels();
                    _pixel.Target = World3D.World2dPlan.ToWorld(start[0], start[1]);
                }
                else
                {
                    _map3d = new GameObject("Map 3D").AddComponent<World3D.MapView3D>();
                    _map3d.transform.SetParent(transform, false);
                    _map3d.Art = art3d;
                    _map3d.Build(world.Map.Def, w3, _runner.Data.Balance.PlaceholderArt, _runner.Data.Furniture);
                    _pixel.Target = World3D.World3dPlan.ToWorld(start[0], start[1]);
                }
                _residents3d = new GameObject("Residents 3D").AddComponent<World3D.ResidentSprites3D>();
                _residents3d.transform.SetParent(transform, false);
                _residents3d.Build(world, _pixel, w3, _runner.Data, art3d);
                _markers.Focused = id => { var at = _residents3d.PositionOf(id); if (at.HasValue) _pixel.Target = at.Value; };
                if (_camera != null) _camera.cullingMask = 0; // 도트 화면 뒤의 빈 배경만 렌더해 Game View 경고를 막는다
            }

            _bubbles = new GameObject("Bubbles").AddComponent<SpeechBubbles>();
            _bubbles.transform.SetParent(transform, false);
            _bubbles.Build(world, _runner.Data, _markers, _camera, _map);
            _markers.HasBubble = id => _bubbles.Board.Active.Any(b => b.Speaker == id); // 말풍선이 있으면 머리 위 아이콘을 숨긴다(이름은 말풍선 안에)
            if (_pixel != null) // 말풍선·머리 위 아이콘·이름표 (09 9.17 3단계): 2D 말풍선 목록을 화면 오버레이로 그린다
            {
                _overlay3d = new GameObject("Overlay 3D").AddComponent<World3D.WorldOverlay3D>();
                _overlay3d.transform.SetParent(transform, false);
                _overlay3d.Build(world, _runner.Data, _runner.Data.Balance.World3d, _pixel, _residents3d, _bubbles.Board);
            }

            _feed = new GameObject("Feed").AddComponent<FeedPanel>();
            _feed.transform.SetParent(transform, false);
            _feed.Build(world, _runner.Data, _markers, _camera);

            _portraits = new GameObject("Portraits").AddComponent<PortraitPanel>();
            _portraits.transform.SetParent(transform, false);
            _portraits.Build(world, _runner.Data, _markers, _camera);

            _info = new GameObject("Info").AddComponent<InfoPanel>();
            _info.transform.SetParent(transform, false);
            _info.Build(_runner);
            _portraits.OpenInfo = _info.Show;

            _enemies = new GameObject("Enemies").AddComponent<EnemyMarkers>();
            _enemies.transform.SetParent(transform, false);
            _enemies.Build(_map.Grid, _runner.Data, _pixel != null && _pixel.Flat, art3d);

            _phase = new GameObject("Phase").AddComponent<PhasePanel>();
            _phase.transform.SetParent(transform, false);
            _phase.Build(_runner);

            _decisions = new GameObject("Decisions").AddComponent<DecisionPanel>();
            _decisions.transform.SetParent(transform, false);
            _decisions.Build(_runner);

            _jobs = new GameObject("Jobs").AddComponent<Jobs.JobBoardPanel>(); // 직무 보드 (07 7.5)
            _jobs.transform.SetParent(transform, false);
            _jobs.Build(_runner);

            _facilities = new GameObject("Facilities").AddComponent<Fortress.FacilityBoardPanel>(); // 시설 보드 (16.11 단계 9a)
            _facilities.transform.SetParent(transform, false);
            _facilities.Build(_runner);
            if (_map2d != null)
            {
                _facilities.PlacementPreview = _map2d.ShowPlacement;
                _facilities.PlacementCenter = () => World3D.World2dPlan.ToTile(_pixel.Target);
                _facilities.FocusPlacement = tile =>
                {
                    _following = null;
                    _pixel.Target = World3D.World2dPlan.ToWorld(tile.X, tile.Y);
                };
            }
            if (_map3d != null && art3d != null)
            {
                _facilities.PlacementPreview = _map3d.ShowPlacement;
                _facilities.PlacementCenter = () => World3D.World3dPlan.ToTile(_pixel.Target);
                _facilities.FocusPlacement = tile => { _following = null; _pixel.Target = World3D.World3dPlan.ToWorld(tile.X, tile.Y); };
            }
            world.Events.Subscribe(OnSimEvents); // 시설이 바뀌면 맵을 다시 그린다

            _hud = new GameObject("HUD").AddComponent<Ui.GameHud>(); // 게임 화면 HUD (07 7.3 W6 UI 2차)
            _hud.transform.SetParent(transform, false);
            _hud.Build(_runner, _markers, _pixel != null ? null : _camera, _feed, _portraits, _info, _decisions, _jobs, _facilities); // 3D: HUD는 화면 오버레이
            _hud.OnToggleFollow = ToggleFollow;
            if (_map2d != null) _hud.OnScenerySelection = _map2d.SelectScenery;
            _hud.IsFollowing = IsFollowing;
            _deploy = new GameObject("Deployment").AddComponent<DeploymentPanel>(); // 배치 화면 (07 7.9 W6 배치 화면 1차)
            _deploy.transform.SetParent(transform, false);
            _deploy.Build(_runner);
            _deploy.Mount((RectTransform)_hud.Canvas.transform);
            _hud.OnWar = _deploy.Toggle;
            _phase.Mount((RectTransform)_hud.Canvas.transform); // 경보·전투 줄·결과 창도 HUD 판 (07 7.9 W6 UI 3차)
            _bubbles.Blockers = _hud.Blockers; // 말풍선이 HUD 패널 밑에 숨지 않게 (05 5.9 W6)
            if (_overlay3d != null) _overlay3d.Blockers = _hud.ScreenBlockers; // 3D: 말풍선 자리는 화면 픽셀

            if (_pixel != null)
            {
                foreach (var go in new[] { _map.gameObject, _markers.gameObject, _bubbles.gameObject }) go.SetActive(false);
                if (!_pixel.Flat && art3d == null) _enemies.gameObject.SetActive(false);
            }

            _built = true;
            Refresh();
            return true;
        }

        void OnSimEvents(System.Collections.Generic.IReadOnlyList<Talehold.Sim.Core.SimEvent> batch)
        {
            foreach (var e in batch)
            {
                if (e is FacilitiesChanged) _mapDirty = true;
                if (e is FarmWorked farmWork) _map2d?.FarmWorkEffect(farmWork);
                if (e is SceneryCleared cleared)
                {
                    if (_map2d != null)
                    {
                        _map2d.RemoveScenery(cleared.Tile);
                        _map2d.Dust(new[] { cleared.Tile });
                    }
                    else if (_map3d != null) _mapDirty = true;
                    else _map.RemoveScenery(cleared.Tile);
                }
            }
        }

        /// <summary>완공·수요 성장 뒤 도트 맵을 다시 그린다 (16.11 단계 9a). 화이트박스 2D 맵은 그대로 둔다(도트 화면에서는 숨어 있다).</summary>
        void RebuildMap()
        {
            _mapDirty = false;
            var map = _runner.World.Map.Def;
            var w3 = _runner.Data.Balance.World3d;
            var world = _runner.World;
            if (_map2d != null)
            {
                _map2d.Rebuild(map, w3, _runner.Data.Balance.PlaceholderArt, _runner.Data.Furniture, World3D.SiteMarks.From(world, w3.Pixel2d.Construction, w3.Pixel2d.SiteFloors));
                // 레벨이 바뀐 시설에 먼지 (16.11 커지는 순간)
                foreach (var e in world.Map.Facilities.All)
                {
                    if (_levels.TryGetValue(e.Def.Id, out int before) && before != e.Level)
                        _map2d.Dust(World3D.SiteMarks.DustTiles(e.Def, e.Level, e.Offset));
                }
            }
            RememberLevels();
            if (_map3d != null) _map3d.Rebuild(map, w3, _runner.Data.Balance.PlaceholderArt, _runner.Data.Furniture);
        }

        void RememberLevels()
        {
            _levels.Clear();
            foreach (var e in _runner.World.Map.Facilities.All) _levels[e.Def.Id] = e.Level;
        }

        void Update()
        {
            if (!_built) return;
            if (_mapDirty) RebuildMap();
            HandleInput();
            Refresh(false); // HUD는 자기 Update에서 0.2초마다 갱신한다
        }

        /// <summary>그리기만. 에디터 도구가 틱을 직접 돌린 뒤 부른다.</summary>
        public void Refresh() => Refresh(true);

        /// <summary>그리기. everything이 거짓이면(매 프레임) 스스로 갱신 주기를 가진 HUD는 건너뛴다.</summary>
        public void Refresh(bool everything)
        {
            if (_camera != null) LabelScale.Set(_camera.orthographicSize, _referenceZoom); // 맵 위 글자 배율 (09 9.8 W6)
            if (_pixel == null) _map.ScaleLabels(); // 3D에서는 2D 맵이 숨어 있다
            _markers.Refresh(_runner.World, _runner.Paused ? 1f : _runner.TickAlpha);
            _map2d?.RefreshFarm(_runner.World, _runner.Paused ? 0f : Time.unscaledDeltaTime);
            _residents3d?.Refresh(_runner.World, _runner.Paused ? 1f : _runner.TickAlpha, _markers.Selected, _map2d, _runner.Paused, _runner.SpeedMultiplier);
            FollowCharacter();
            if (_map3d != null && _pixel.Native) _map3d.RefreshSettlement(_pixel.Target, _pixel.Forward, _runner.World);
            if (_map2d != null && _pixel != null) _map2d.SetCutawayTarget(_pixel.Target);
            if (_pixel == null || _pixel.Flat || _pixel.Native) _enemies.Refresh(_runner.World, _runner.Paused ? 1f : _runner.TickAlpha, _runner.Paused ? 0f : _runner.SpeedMultiplier);
            if (_overlay3d != null) _overlay3d.Refresh(_markers.Selected);
            else _bubbles.Refresh();
            if (everything) _hud?.Refresh();
            _deploy?.Refresh();
            _phase?.Refresh();
        }

        public Ui.GameHud Hud => _hud;
        public DecisionPanel Decisions => _decisions;
        public Jobs.JobBoardPanel Jobs => _jobs;
        public Fortress.FacilityBoardPanel Facilities => _facilities;
        public DeploymentPanel Deployment => _deploy;

        bool IsFollowing(CharacterId id) => _following == id;

        void ToggleFollow(CharacterId id)
        {
            if (_following == id) _following = null;
            else if (_markers.Selected == id) _following = id;
            FollowCharacter();
            _hud?.Refresh();
        }

        void FollowCharacter()
        {
            if (!_following.HasValue) return;
            if (_markers.Selected != _following) { _following = null; return; }
            var at = _pixel != null ? _residents3d.PositionOf(_following.Value) : _markers.PositionOf(_following.Value);
            if (!at.HasValue) { _following = null; return; }
            if (_pixel != null) _pixel.Target = at.Value;
            else if (_camera != null) _camera.transform.position = new Vector3(at.Value.x, at.Value.y, _camera.transform.position.z);
        }

        void HandleInput()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) _hud.SelectScenery(null);
                if (!_info.Open.HasValue && !_jobs.IsOpen && !_facilities.IsOpen && !_deploy.IsOpen) // 정보창·직무 보드·배치 화면이 열려 있으면 시간을 멈춰 둔다 (07 7.8, 7.5, 7.9)
                {
                    if (keyboard.spaceKey.wasPressedThisFrame) _runner.Paused = !_runner.Paused;
                    if (keyboard.digit1Key.wasPressedThisFrame) _runner.SpeedIndex = 0;
                    if (keyboard.digit2Key.wasPressedThisFrame) _runner.SpeedIndex = 1;
                    if (keyboard.digit3Key.wasPressedThisFrame) _runner.SpeedIndex = 2;
                    if (keyboard.fKey.wasPressedThisFrame && _markers.Selected.HasValue) ToggleFollow(_markers.Selected.Value);
                }

                if (_pixel != null)
                {
                    if (_pixel.Native) _pixel.Orbit((keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0));
                    var move3 = Vector2.zero;
                    if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move3.y += 1;
                    if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move3.y -= 1;
                    if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move3.x -= 1;
                    if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move3.x += 1;
                    if (move3.sqrMagnitude > 0f)
                    {
                        _following = null;
                        _pixel.Pan(move3, Time.unscaledDeltaTime);
                    }
                }
                else if (_camera != null)
                {
                    var move = Vector2.zero;
                    if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1;
                    if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1;
                    if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1;
                    if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1;
                    if (move.sqrMagnitude > 0f)
                    {
                        _following = null;
                        _camera.transform.position += (Vector3)(move * panSpeed * _camera.orthographicSize / 10f * Time.unscaledDeltaTime);
                    }
                }
            }

            if (mouse != null && _pixel != null)
            {
                // 도트 3D: 휠은 배율 단계, 좌클릭은 주민 선택, 우클릭은 선택한 주민을 그 칸으로 (09 9.17 2단계)
                float s3 = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(s3) > 0.01f) _pixel.StepScale(s3 > 0 ? 1 : -1);
                if (Ui.GameHud.PointerOverUi()) return;
                var tile = _pixel.TileUnder(mouse.position.ReadValue());
                if (_facilities.InPlacement)
                {
                    if (tile.HasValue)
                        _facilities.PointPlacement(tile.Value, mouse.delta.ReadValue().sqrMagnitude > 0f,
                            mouse.leftButton.wasPressedThisFrame);
                    return;
                }
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    _markers.Selected = _residents3d.Pick(mouse.position.ReadValue());
                    var scenery = _map2d != null ? _map2d.PickScenery(_pixel.FlatPointUnder(mouse.position.ReadValue())) : tile;
                    SelectMapScenery(scenery);
                }
                if (tile.HasValue && mouse.rightButton.wasPressedThisFrame && _markers.Selected.HasValue)
                    _runner.World.Enqueue(new DebugMoveCommand(_markers.Selected.Value, tile.Value));
                return;
            }
            if (mouse == null || _camera == null) return;

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
                _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize * (scroll > 0 ? 0.9f : 1.1f), minZoom, maxZoom);

            if (Ui.GameHud.PointerOverUi()) return; // HUD 위 클릭은 맵으로 보내지 않는다
            var world = _camera.ScreenToWorldPoint(mouse.position.ReadValue());
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _markers.Selected = _markers.Pick(world);
                SelectMapScenery(IsoMapping.WorldToTile(_map.Grid, world));
            }

            if (mouse.rightButton.wasPressedThisFrame && _markers.Selected.HasValue)
                _runner.World.Enqueue(new DebugMoveCommand(_markers.Selected.Value, IsoMapping.WorldToTile(_map.Grid, world)));
        }

        void SelectMapScenery(Talehold.Data.Tile? tile)
        {
            bool valid = !_markers.Selected.HasValue && tile.HasValue &&
                _runner.World.Map.ResourceAt(tile.Value) != null;
            _hud.SelectScenery(valid ? tile : null);
        }


    }
}
