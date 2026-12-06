using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.View.Battle;
using Talehold.View.Bubbles;
using Talehold.View.Characters;
using Talehold.View.Events;
using Talehold.View.Feed;
using Talehold.View.Info;
using Talehold.View.Map;
using Talehold.View.Portraits;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// Main3D 장면(09 9.0.12): 실제 Sim·HUD·패널은 Main과 같고, 세계 화면만 칠한 디오라마로 바꾼다.
    /// 2D 화이트박스 맵·표식은 선택 상태와 패널이 쓰는 격자 때문에 만들되 숨긴다.
    ///
    /// 조작: 좌클릭 주민 선택 · 우클릭 선택 주민 이동 · 왼쪽 끌기/WASD 이동 · 휠 확대 · Q/E·가운데 끌기 회전
    ///       Space 일시정지 · 1/2/3 속도 · F 따라가기
    /// </summary>
    [RequireComponent(typeof(SimRunner))]
    public sealed class Main3DBootstrap : MonoBehaviour
    {
        public Main3DArt Art;
        /// <summary>에디터 도구가 구운 지형(맵 ID와 함께). 다른 맵이면 실행 중에 만든다.</summary>
        public Terrain BakedTerrain;
        public string BakedMapId;
        [Tooltip("시작 화면(타이틀·메인 메뉴, 22)을 먼저 보인다. 끄면 예전처럼 바로 이어하기·새 판.")]
        [SerializeField] bool frontEnd = true;
        [Tooltip("메뉴 배경 카메라가 도는 빠르기(도/초).")]
        [SerializeField] float backdropDegreesPerSecond = 3f;
        /// <summary>플레이 중이고 시작 화면을 켰으면 SimRunner가 세계를 미룬다 (22.3 구현 규칙).</summary>
        public bool WantsFrontEnd => frontEnd && Application.isPlaying;
        Front.FrontMenu _front;
        Front.PrologueDirector _prologue;
        Front.ChapterPanel _chapters;
        int _prologueEndFrame = -10;
        Front.PausePanel _pause;
        bool _escBusyLastFrame;
        float _startYaw;

        SimRunner _runner;
        Main3DConfig _cfg;
        WhiteboxMapView _map2d;
        CharacterMarkers _markers;
        SpeechBubbles _bubbles;
        FeedPanel _feed;
        PortraitPanel _portraits;
        InfoPanel _info;
        PhasePanel _phase;
        BattleStagePanel _stage;
        BattleProto.BattleProtoController _battleProto;
        DeploymentPanel _deploy;
        DecisionPanel _decisions;
        Jobs.JobBoardPanel _jobs;
        Fortress.FacilityBoardPanel _facilities;
        Lord.LordStripPanel _lord;
        Ui.GameHud _hud;
        Main3DCamera _cam;
        Main3DMap _map;
        Main3DPlacementMode _placement;
        Main3DResidents _residents;
        Main3DOverlay _overlay;
        CharacterId? _following;
        /// <summary>이미 본 공사 주문 사실 (07 7.3 공사 주문 뒤 부지로). 새로 생긴 공사로만 카메라를 옮긴다.</summary>
        readonly HashSet<long> _seenOrders = new HashSet<long>();
        World _ordersOf;
        MeshFilter _facilityFrame, _hoverFrame;
        Transform _hoverRing;
        RectInt? _hoverArea;
        readonly HashSet<string> _open = new HashSet<string>();
        readonly OpenBuildingsModel _openModel = new OpenBuildingsModel();
        /// <summary>자동 캡처용: 이 화면 점에 마우스가 있는 것처럼 강조한다(null이면 실제 마우스).</summary>
        public Vector2? HoverOverride;
        bool _mapDirty, _built;

        public Main3DCamera CameraRig => _cam;
        public Main3DResidents Residents => _residents;
        public CharacterMarkers Markers => _markers;
        public SimRunner Runner => _runner;
        /// <summary>맵 보기(건물 열기 등 확인 캡처용).</summary>
        public Main3DMap MapView => _map;
        public Ui.GameHud Hud => _hud;
        /// <summary>주민 정보창 (07 7.8). 도구의 스냅샷이 연다.</summary>
        public InfoPanel Info => _info;
        /// <summary>직무 보드 (확인 캡처용).</summary>
        public Jobs.JobBoardPanel JobsBoard => _jobs;
        /// <summary>성주의 하루 띠와 손님 고르기판 (07 7.17, 확인 캡처용).</summary>
        public Lord.LordStripPanel LordPanel => _lord;

        void Start()
        {
            _runner = GetComponent<SimRunner>();
            if (_runner.DeferStart && _runner.World == null) ShowFront();
            else Build();
        }

        /// <summary>시작 화면 (22.3): 디오라마 배경 위 타이틀·메인 메뉴. 세계는 메뉴가 고른 뒤에 만든다.</summary>
        void ShowFront()
        {
            if (!_runner.LoadData() || Art == null) return;
            UseLook();
            var mapDef = _runner.Data.Map(_runner.StartMapId);
            if (mapDef != null) BuildStage(mapDef);
            if (_cam != null) _cam.ApplyHour(18.5f); // 해 질 녘
            _front = Make<Front.FrontMenu>("Front");
            _front.Build(_runner, Enter);
        }

        /// <summary>메뉴가 세계를 만든 뒤 게임 화면으로 들어간다.</summary>
        void Enter()
        {
            if (_front != null) Destroy(_front.gameObject);
            _front = null;
            if (!Build()) return;
            if (_runner.World.Run.Phase == Talehold.Sim.Run.RunPhase.Prologue) // 부임 장면 (22.7)
            {
                _prologue = Make<Front.PrologueDirector>("Prologue");
                _prologue.Run(this, _cfg.camera, () => { _prologue = null; _prologueEndFrame = Time.frameCount; });
            }
            else if (_runner.Resumed) _pause.ShowResume(); // 이어하기 직후 (22.9)
        }

        void UseLook()
        {
            _cfg ??= Main3DConfig.Load();
            Ui.UiTheme.Use(_cfg.uiTheme.Select(p => (p.key, p.value)), // 패널을 짓기 전에 팔레트·양식부터
                _cfg.uiStyle == "estate" ? Ui.UiTheme.HudStyle.Estate : Ui.UiTheme.HudStyle.Parchment, _cfg.uiTitleFonts);
        }

        /// <summary>카메라와 디오라마(맵 데이터만으로 지을 수 있는 것). 메뉴 배경과 게임 화면이 같이 쓴다.</summary>
        void BuildStage(Talehold.Data.MapDef mapDef, World world = null)
        {
            var data = _runner.Data;
            int w = mapDef.Size != null && mapDef.Size.Length >= 2 ? mapDef.Size[0] : 64;
            int h = mapDef.Size != null && mapDef.Size.Length >= 2 ? mapDef.Size[1] : 64;
            _cam = new GameObject("Main3D Camera").AddComponent<Main3DCamera>();
            _cam.transform.SetParent(transform, false);
            _cam.tag = "MainCamera";
            _cam.Build(_cfg.camera, new RectInt(0, 0, w, h), Art.post, Art.rendererIndex);
            _startYaw = _cam.Yaw;
            var start = mapDef.Spawn ?? new[] { w / 2, h / 2 };
            _cam.Target = World3D.World3dPlan.ToWorld(start[0], start[1]);
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (c != _cam.Camera) c.gameObject.SetActive(false); // 장면의 기본 카메라는 끈다

            _map = new GameObject("Diorama").AddComponent<Main3DMap>();
            _map.transform.SetParent(transform, false);
            var baked = BakedTerrain != null && BakedMapId == mapDef.Id ? BakedTerrain : null;
            if (BakedTerrain != null && baked == null) BakedTerrain.gameObject.SetActive(false);
            _map.FurnitureDefs = data.Furniture;
            _map.Build(mapDef, data.Balance.PlaceholderArt, data.Balance.World3d, Art, _cfg, _cam, baked, world);
            if (mapDef.Terrain != null) SetRegionalOpeningFrame();
        }

        void SetRegionalOpeningFrame()
        {
            _cam.GroundHeight = _map.SurfaceY;
            var local = _map.RegionalSite;
            var from = _cam.Target;
            _cam.Target = Vector3.Lerp(from, local, 0.57f);
            var view = _map.RegionalViewDirection;
            if (view.sqrMagnitude > 0.01f)
                _cam.Yaw = Mathf.Atan2(view.x, view.z) * Mathf.Rad2Deg + 24f;
            float span = Vector3.Distance(from, local);
            _cam.SetZoom01(Mathf.Clamp(_cam.DefaultZoom01 + span * 0.015f, 0.34f, 0.69f));
        }

        void OnDestroy() => Ui.UiTheme.ResetPalette(); // 다른 장면(Main)은 양피지 그대로

        /// <summary>Sim이 준비된 뒤 화면을 만든다. 에디터 스냅샷 도구도 직접 부른다.</summary>
        public bool Build()
        {
            if (_built) return true;
            _runner = GetComponent<SimRunner>();
            if (!_runner.Begin() || Art == null) return false;
            var world = _runner.World;
            var data = _runner.Data;
            UseLook();

            // 숨긴 2D: 선택 상태(CharacterMarkers)와 격자를 쓰는 패널을 위해
            _map2d = new GameObject("Map 2D (hidden)").AddComponent<WhiteboxMapView>();
            _map2d.transform.SetParent(transform, false);
            _map2d.Build(world.Map.Def, data.Strings, data.Balance.PlaceholderArt);
            _markers = new GameObject("Characters 2D (hidden)").AddComponent<CharacterMarkers>();
            _markers.transform.SetParent(transform, false);
            _markers.Build(world, _map2d.Grid, data.Balance.PlaceholderArt);

            if (_cam == null || _map == null) BuildStage(world.Map.Def, world); // 메뉴 배경이 있으면 그대로 이어 쓴다 (22.3)
            else
            {
                _cam.Yaw = _startYaw; // 메뉴 동안 돈 각도를 되돌린다
                _cam.SetMapBounds(new RectInt(0, 0, world.Map.Grid.Width, world.Map.Grid.Height));
                var spawn = world.Map.Def.Spawn ?? new[] { world.Map.Grid.Width / 2, world.Map.Grid.Height / 2 };
                _cam.Target = World3D.World3dPlan.ToWorld(spawn[0], spawn[1]);
                _map.Rebuild(world.Map.Def, data.Balance.PlaceholderArt, data.Balance.World3d, world: world);
                if (world.Map.Def.Terrain != null) SetRegionalOpeningFrame();
                else _cam.GroundHeight = null;
            }

            // 게임 화면 안 배치 편집(09 9.0.12, 에디터 Play 전용, F2)
            _placement = gameObject.AddComponent<Main3DPlacementMode>();
            _placement.Init(_map, _cam, _runner);

            _residents = new GameObject("Residents 3D").AddComponent<Main3DResidents>();
            _residents.transform.SetParent(transform, false);
            _residents.Landscape = _map;
            _residents.Build(world, data, Art, _cfg, _cam);
            _markers.Focused = id => { var at = _residents.PositionOf(id); if (at.HasValue) _cam.Target = at.Value; };

            _bubbles = new GameObject("Bubbles (data)").AddComponent<SpeechBubbles>();
            _bubbles.transform.SetParent(transform, false);
            _bubbles.Build(world, data, _markers, _cam.Camera, _map2d);
            _residents.Speaking = id => _bubbles.Board.Active.Any(b => b.Spoken && b.Speaker == id);
            _markers.HasBubble = id => _bubbles.Board.Active.Any(b => b.Speaker == id);
            _overlay = new GameObject("Overlay 3D").AddComponent<Main3DOverlay>();
            _overlay.transform.SetParent(transform, false);
            _overlay.Build(world, _residents, _bubbles.Board, _cfg);
            _overlay.PriceBoardAt = () => _map.PriceBoardAnchor; // 가격판 글자판 (13.6 장터 단계 16)

            _feed = Make<FeedPanel>("Feed"); _feed.Build(world, data, _markers, _cam.Camera);
            _portraits = Make<PortraitPanel>("Portraits"); _portraits.Build(world, data, _markers, _cam.Camera);
            _info = Make<InfoPanel>("Info"); _info.Build(_runner);
            _portraits.OpenInfo = _info.Show;
            _overlay.Warned = () => _portraits.Rows.Where(r => r.Warnings != Portraits.PortraitWarnings.None).Select(r => r.Id);
            _phase = Make<PhasePanel>("Phase"); _phase.Build(_runner);
            _decisions = Make<DecisionPanel>("Decisions"); _decisions.Build(_runner);
            _jobs = Make<Jobs.JobBoardPanel>("Jobs"); _jobs.Build(_runner);
            _facilities = Make<Fortress.FacilityBoardPanel>("Facilities"); _facilities.Build(_runner);
            _facilities.PlacementCenter = () => World3D.World3dPlan.ToTile(_cam.Target);
            _facilities.FocusPlacement = tile => { _following = null; _cam.Target = World3D.World3dPlan.ToWorld(tile.X, tile.Y); };
            var ghost = new GameObject("PlacementGhost").AddComponent<PlacementGhost3D>(); // 3D 자리 고르기 윤곽 (23.3 화면)
            ghost.gameObject.SetActive(false);
            _facilities.PlacementPreview = ghost.Show;
            world.Events.Subscribe(OnSimEvents);

            _lord = Make<Lord.LordStripPanel>("Lord"); _lord.Build(_runner); // 성주의 하루 띠 (07 7.17)
            _lord.OnFocus = FocusOccasion;
            _hud = Make<Ui.GameHud>("HUD");
            _hud.Build(_runner, _markers, null, _feed, _portraits, _info, _decisions, _jobs, _facilities, _lord); // 화면 오버레이
            _hud.OnToggleFollow = ToggleFollow;
            _hud.FacilityArea = place => _map.AreaOf(place);
            _hud.OnFacilitySelection = place => ShowFrame(place == null ? null : _map.AreaOf(place));
            _hud.OnScenerySelection = t => ShowFrame(t.HasValue ? new RectInt(t.Value.X, t.Value.Y, 1, 1) : (RectInt?)null); // 자원 칸도 같은 테
            var frameGo = new GameObject("FacilityFrame", typeof(MeshFilter), typeof(MeshRenderer));
            frameGo.transform.SetParent(transform, false);
            frameGo.GetComponent<MeshRenderer>().sharedMaterial = Art.selection;
            frameGo.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            frameGo.SetActive(false);
            _facilityFrame = frameGo.GetComponent<MeshFilter>();
            // 마우스 올림 강조(07 7.3): 옅은 상아색 테·고리
            var hoverMat = new Material(Art.selection);
            if (ColorUtility.TryParseHtmlString("#" + _cfg.hoverColor, out var hc)) hoverMat.SetColor("_BaseColor", hc);
            _hoverFrame = MakeFlat("HoverFrame", hoverMat).GetComponent<MeshFilter>();
            _hoverRing = MakeFlat("HoverRing", hoverMat).transform;
            _hoverRing.GetComponent<MeshFilter>().sharedMesh = Main3DPlan.RingMesh(_cfg.ringOuter + 0.02f, _cfg.ringOuter + 0.07f, 40);
            _hud.IsFollowing = id => _following == id;
            _deploy = Make<DeploymentPanel>("Deployment"); _deploy.Build(_runner);
            _deploy.Mount((RectTransform)_hud.Canvas.transform);
            _hud.OnWar = _deploy.Toggle;
            _phase.Mount((RectTransform)_hud.Canvas.transform);
            _chapters = Make<Front.ChapterPanel>("Chapters"); // 장 카드·캠페인 띠 (22.8)
            _chapters.Build(_runner, (RectTransform)_hud.Canvas.transform);
            _hud.OnDateClicked = _chapters.ToggleStrip;
            _pause = Make<Front.PausePanel>("Pause"); // 지난 이야기 카드·일시정지 메뉴 (22.9)
            _pause.Build(_runner, (RectTransform)_hud.Canvas.transform);
            _phase.ShowEndWindows = false; // 결말 카드·연대기·세 단추는 EndingPanel (22.10)
            Make<Front.EndingPanel>("Ending").Build(_runner, (RectTransform)_hud.Canvas.transform);
            _stage = Make<BattleStagePanel>("BattleStage"); _stage.Build(_runner); // 교전 씬 (06 6.15)
            _battleProto = Make<BattleProto.BattleProtoController>("BattleProto"); // 전투 화면 프로토타입 (F6)
            _battleProto.Build(_runner, Art, _cfg, _cam, _residents, _hud.Canvas);
            _bubbles.Blockers = _hud.Blockers;

            foreach (var go in new[] { _map2d.gameObject, _markers.gameObject, _bubbles.gameObject }) go.SetActive(false);
            _built = true;
            Front.GameSettings.Current.Apply(); // 글자 크기·음량 (07 7.14)
            Refresh(true);
            return true;
        }

        T Make<T>(string name) where T : Component
        {
            var t = new GameObject(name).AddComponent<T>();
            t.transform.SetParent(transform, false);
            return t;
        }

        void OnSimEvents(System.Collections.Generic.IReadOnlyList<SimEvent> batch)
        {
            foreach (var e in batch)
                if (e is FacilitiesChanged || e is SceneryCleared) _mapDirty = true;
        }

        void Update()
        {
            if (!_built)
            {
                if (_cam != null) { _cam.Yaw += backdropDegreesPerSecond * Time.unscaledDeltaTime; _cam.Apply(); } // 메뉴 배경이 천천히 돈다
                return;
            }
            if (_mapDirty)
            {
                _mapDirty = false;
                _open.Clear(); // 다시 그린 맵은 모두 닫힌 채로 시작한다
                _map.Rebuild(_runner.World.Map.Def, _runner.Data.Balance.PlaceholderArt, _runner.Data.Balance.World3d, world: _runner.World);
            }
            _map.UpdateConstruction(_runner.World); // 공사 단계가 바뀔 때만 다시 짓는다(09 9.0.6 공사)
            FocusNewConstruction(_runner.World);
            _map.UpdateRacks(_runner.World); // 걸이에 남은 도구(20.3 1b단계)
            _map.UpdateStalls(_runner.World); // 좌판 위 물건(13.6 장터 단계 16)
            _map.UpdatePiles(_runner.World); // 수확 더미(20.4 2단계)
            _map.UpdateFarm(_runner.World); // 밭 칸 모양(21.5 묶음 2)
            _map.UpdateStock(_runner.World); // 재고 그릇(21.5 묶음 3)
            HandleInput();
            Refresh(false);
        }

        /// <summary>그리기만. 에디터 도구가 틱을 직접 돌린 뒤 부른다.</summary>
        public void Refresh(bool everything)
        {
            float alpha = _runner.Stopped ? 1f : _runner.TickAlpha;
            _map.UpdateOldGrowth(_runner.World);
            _map.UpdateRegionalScenery(_runner.World, alpha);
            _markers.Refresh(_runner.World, alpha); // 숨김: 선택·이름 상태만 갱신
            _residents.Refresh(_runner.World, alpha, _markers.Selected);
            if (_following.HasValue)
            {
                var at = _markers.Selected == _following ? _residents.PositionOf(_following.Value) : null;
                if (at.HasValue) _cam.Target = at.Value; else _following = null;
            }
            _cam.ApplyHour(_runner.World.Clock.MinuteOfDay / 60f);
            _cam.Apply();
            if (!Application.isPlaying) _overlay.Refresh(_cam, _markers.Selected); // 실행 중엔 LateUpdate에서(카메라가 다 움직인 뒤)
            if (everything) _hud?.Refresh();
            _deploy?.Refresh();
            _phase?.Refresh();
        }

        /// <summary>코루틴·입력이 카메라를 옮긴 뒤 이름표·말풍선을 투영한다(07 7.3 Main3D 1층).</summary>
        void LateUpdate()
        {
            if (!_built) return;
            UpdateOpenBuildings();
            _map.UpdateDoors(_residents.AnyNear, Time.unscaledDeltaTime * (_runner.Stopped ? 0f : 1f)); // 문 여닫기 (09 9.0.6)
            _cam.Apply();
            _overlay.Refresh(_cam, _markers.Selected);
            _escBusyLastFrame = _info.Open.HasValue || _jobs.IsOpen || _facilities.IsOpen || _deploy.IsOpen
                || _hud.SelectedFacility != null || _pause.CardOpen || _lord.PickerOpen;
        }

        /// <summary>
        /// 열린 건물(15.2 3D 보기 규칙): 판정은 <see cref="OpenBuildingsModel"/>이 한다(배치 편집 · 고른 시설 · 시점 고정한 주민의 건물 ·
        /// 고른 주민의 건물과 나간 뒤 여유 · 가까이에서 화면 가운데 칸의 건물). 여기서는 입력을 모으고 상태가 바뀐 건물만 전환한다.
        /// </summary>
        void UpdateOpenBuildings()
        {
            bool editing = _placement != null && _placement.Active;
            var input = new OpenBuildingsInput
            {
                Editing = editing,
                AllPlaces = editing ? _map.InteriorPlaces : null,
                SelectedFacility = _hud.SelectedFacility,
                FollowedPlace = _following.HasValue ? PlaceOf(_following.Value) : null,
                Selected = _markers.Selected,
                SelectedPlace = _markers.Selected.HasValue ? PlaceOf(_markers.Selected.Value) : null,
                Zoom01 = _cam.Zoom01,
                InteriorZoom = _cfg.interiorZoom,
                CenterPlace = _map.PlaceAt(World3D.World3dPlan.ToTile(_cam.Target)),
                DeltaSeconds = Time.unscaledDeltaTime,
                LingerSeconds = _cfg.openLingerSeconds,
            };
            var want = _openModel.Update(input);
            foreach (var p in _open) if (!want.Contains(p)) _map.SetOpen(p, false);
            foreach (var p in want) if (!_open.Contains(p)) _map.SetOpen(p, true);
            _open.Clear();
            _open.UnionWith(want);
        }

        /// <summary>그 주민이 든 건물(칸 기준, 15.2). 없으면 null.</summary>
        string PlaceOf(CharacterId id)
        {
            var c = _runner.World.Characters.Get(id);
            return c != null ? _map.PlaceAt(c.Position) : null;
        }

        /// <summary>자동 캡처용: 실제 클릭과 같은 길로 주민을 고른다(시설·자원 선택은 풀고, 시점 고정은 하지 않는다).</summary>
        public void SelectForShot(CharacterId? id)
        {
            _markers.Selected = id;
            _hud.SelectFacility(null);
            _hud.SelectScenery(null);
        }

        /// <summary>
        /// 띠의 자리를 눌렀다 (07 7.17): 카메라가 그 자리의 장소 시설 가운데로 가고 첫 손님을 고른다.
        /// 고른 주민이 건물 안이면 열린 건물 규칙(15.2)이 지붕을 연다.
        /// </summary>
        void FocusOccasion(string place, CharacterId? guest)
        {
            _following = null;
            var center = place == null ? null : FacilityCenter(place);
            if (center.HasValue) _cam.Target = center.Value;
            if (guest.HasValue) SelectForShot(guest);
        }

        /// <summary>자동 캡처 기록용: 그 주민이 든 건물과 지금 열린 건물인지.</summary>
        public (string place, bool open) PlaceAndOpenOf(CharacterId id)
        {
            var p = PlaceOf(id);
            return (p, p != null && _open.Contains(p));
        }

        GameObject MakeFlat(string name, Material mat)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return go;
        }

        /// <summary>
        /// 마우스 올림 강조(07 7.3 Main3D 마우스 올림): 누르면 고를 대상(주민 → 건물 → 자원)을 옅게 보인다.
        /// 고른 대상은 빼고, 테 메시는 대상 칸이 바뀔 때만 다시 만든다.
        /// </summary>
        void UpdateHover(Vector2? screen)
        {
            CharacterId? who = null;
            RectInt? area = null;
            if (screen.HasValue && !_facilities.InPlacement)
            {
                who = _residents.Pick(screen.Value);
                if (who == _markers.Selected) who = null;
                if (!who.HasValue && _residents.Pick(screen.Value) == null)
                {
                    var tile = _cam.TileUnder(screen.Value);
                    if (tile.HasValue)
                    {
                        string place = _map.PlaceAt(tile.Value);
                        if (place != null && _runner.World.Map.Facilities.Find(place) != null)
                        {
                            if (place != _hud.SelectedFacility) area = _map.AreaOf(place);
                        }
                        else if (_runner.World.Map.ResourceAt(tile.Value) != null)
                            area = new RectInt(tile.Value.X, tile.Value.Y, 1, 1);
                    }
                }
            }
            _overlay.Hovered = who;
            var feet = who.HasValue ? _residents.PositionOf(who.Value) : null;
            _hoverRing.gameObject.SetActive(feet.HasValue);
            if (feet.HasValue) _hoverRing.localPosition = feet.Value + new Vector3(0, 0.025f, 0);
            if (!area.Equals(_hoverArea))
            {
                _hoverArea = area;
                if (_hoverFrame.sharedMesh != null) Destroy(_hoverFrame.sharedMesh);
                _hoverFrame.sharedMesh = area.HasValue ? Main3DPlan.FrameMesh(area.Value, area.Value.width * area.Value.height <= 1 ? _cfg.frameWidth * 0.4f : _cfg.frameWidth * 0.6f) : null;
                _hoverFrame.transform.localPosition = new Vector3(0, 0.035f, 0);
            }
            _hoverFrame.gameObject.SetActive(area.HasValue);
        }

        /// <summary>
        /// 공사 주문 뒤 부지로 (07 7.3): 대기열에 새 공사가 생기면 카메라를 그 대상 칸 가운데로 옮기고 시설을 고른다.
        /// 세계가 바뀌면(불러오기) 그때 있던 공사는 본 것으로 친다.
        /// </summary>
        void FocusNewConstruction(World world)
        {
            var queue = world?.Map?.Facilities?.Queue;
            if (queue == null) return;
            bool fresh = _ordersOf != world;
            if (fresh) { _ordersOf = world; _seenOrders.Clear(); }
            foreach (var site in queue)
            {
                if (!_seenOrders.Add(site.OrderFact.Value) || fresh) continue;
                var entry = world.Map.Facilities.Find(site.Def.Id);
                var rect = entry == null ? null : Talehold.Sim.Fortress.ConstructionSite.TargetRect(site, entry);
                if (rect == null || rect.Length < 4) continue;
                _following = null;
                _cam.Target = World3D.World3dPlan.ToWorld(rect[0] + rect[2] / 2, rect[1] + rect[3] / 2);
                _hud.SelectFacility(site.Def.Id);
            }
        }

        string ConstructionAt(Talehold.Data.Tile tile)
        {
            var facilities = _runner.World.Map.Facilities;
            foreach (var site in facilities.Queue)
            {
                var entry = facilities.Find(site.Def.Id);
                var rect = ConstructionSite.TargetRect(site, entry);
                if (rect != null && tile.X >= rect[0] && tile.X < rect[0] + rect[2] &&
                    tile.Y >= rect[1] && tile.Y < rect[1] + rect[3])
                    return site.Def.Id;
            }
            return null;
        }

        /// <summary>시설 건물 바닥 가운데(월드). 자동 캡처가 카메라를 옮길 때 쓴다.</summary>
        public Vector3? FacilityCenter(string place)
        {
            var area = _map.AreaOf(place);
            return area.HasValue ? Main3DPlan.CenterOf(area.Value) : (Vector3?)null;
        }

        /// <summary>고른 시설·자원 바닥 둘레의 놋쇠 테(07 7.3 Main3D 2층). 시설과 자원 선택은 서로 배타라 하나를 같이 쓴다.</summary>
        void ShowFrame(RectInt? area)
        {
            _facilityFrame.gameObject.SetActive(area.HasValue);
            if (!area.HasValue) return;
            if (_facilityFrame.sharedMesh != null) Destroy(_facilityFrame.sharedMesh);
            _facilityFrame.sharedMesh = Main3DPlan.FrameMesh(area.Value, area.Value.width * area.Value.height <= 1 ? _cfg.frameWidth * 0.6f : _cfg.frameWidth);
            _facilityFrame.transform.localPosition = new Vector3(0, 0.04f, 0);
        }

        /// <summary>자동 캡처용: 주민을 골라 시점 고정(null이면 풀기).</summary>
        public void FollowForShot(CharacterId? id)
        {
            _markers.Selected = id;
            _following = id;
            _hud?.Refresh(true);
        }

        void ToggleFollow(CharacterId id)
        {
            if (_following == id) _following = null;
            else if (_markers.Selected == id) _following = id;
            _hud?.Refresh();
        }

        void HandleInput()
        {
            if (_prologue != null || Time.frameCount <= _prologueEndFrame + 1) return; // 부임 장면 동안 카메라는 연출이 잡는다, [첫날을 시작한다] 클릭이 맵으로 새지 않게 (22.7)
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            bool overUi = Ui.GameHud.PointerOverUi();
            // 배치 편집 모드(09 9.0.12): 켜져 있으면 카메라만 움직이고 나머지 입력은 편집이 받는다
            if (keyboard != null && keyboard.f2Key.wasPressedThisFrame) _placement.Toggle();
            if (_placement.Active)
            {
                bool captured = _placement.HandleInput();
                _cam.HandleInput(overUi || captured);
                return;
            }
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    // 직전 프레임에 닫을 것이 없었으면 일시정지 메뉴 (22.9). 있으면 지금처럼 그것을 닫는다
                    if (!_escBusyLastFrame) _pause.ToggleMenu();
                    _hud.SelectScenery(null); _hud.SelectFacility(null);
                }
                if (!_deploy.IsOpen) // 관리 창이 붙든 동안에도 시간 조작은 듣는다 (07 창이 붙드는 멈춤). 배치 창은 전투 쪽 규칙
                {
                    if (keyboard.spaceKey.wasPressedThisFrame) _runner.Paused = !_runner.Paused;
                    if (keyboard.digit1Key.wasPressedThisFrame) _runner.SpeedIndex = 0;
                    if (keyboard.digit2Key.wasPressedThisFrame) _runner.SpeedIndex = 1;
                    if (keyboard.digit3Key.wasPressedThisFrame) _runner.SpeedIndex = 2;
                    if (keyboard.fKey.wasPressedThisFrame && _markers.Selected.HasValue) ToggleFollow(_markers.Selected.Value);
                }
            }
            if (_cam.HandleInput(overUi)) _following = null;
            UpdateHover(HoverOverride ?? (mouse == null || overUi ? (Vector2?)null : mouse.position.ReadValue()));
            if (mouse == null || overUi) return;
            var screen = mouse.position.ReadValue();
            var tile = _cam.TileUnder(screen);
            if (_facilities.InPlacement)
            {
                if (tile.HasValue) _facilities.PointPlacement(tile.Value, mouse.delta.ReadValue().sqrMagnitude > 0f, mouse.leftButton.wasReleasedThisFrame && !_cam.WasDrag);
                return;
            }
            if (mouse.leftButton.wasReleasedThisFrame && !_cam.WasDrag)
            {
                _markers.Selected = _residents.Pick(screen);
                // 주민이 아니면 건물(07 7.3 Main3D 2층 시설), 그것도 아니면 자원
                var farm = _runner.World.Farm;
                Tile? plot = null;
                string place = null;
                if (!_markers.Selected.HasValue && tile is Tile clicked)
                {
                    place = ConstructionAt(clicked);
                    if (place == null && farm?.PlotAt(_runner.World, clicked) != null)
                    {
                        place = farm.Place;
                        plot = clicked;
                    }
                    place ??= _map.PlaceAt(clicked);
                }
                bool facility = place != null && _runner.World.Map.Facilities.Find(place) != null;
                _hud.SelectFacility(facility ? place : null, plot);
                bool scenery = !_markers.Selected.HasValue && !facility && tile.HasValue && _runner.World.Map.ResourceAt(tile.Value) != null;
                _hud.SelectScenery(scenery ? tile : null);
            }
            if (tile.HasValue && mouse.rightButton.wasPressedThisFrame && _markers.Selected.HasValue)
                _runner.World.Enqueue(new DebugMoveCommand(_markers.Selected.Value, tile.Value));
        }
    }
}
