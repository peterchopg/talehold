using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Characters;
using Talehold.View.Portraits;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 게임 화면 HUD (07 7.3 구현 규칙 W6 UI 2차): 상단 바 · 최근 소식 · 주민 · 명령 · 선택한 주민 카드 · 시간.
    /// uGUI 캔버스(Screen Space - Camera)에 코드로 짓는다. Sim 상태는 읽기만 하고, 바꾸는 일은 기존 패널(Command)에 맡긴다.
    /// </summary>
    public sealed partial class GameHud : MonoBehaviour
    {
        const float RefreshSeconds = 0.2f;
        const int MaxResidentRows = 16;

        SimRunner _runner;
        GameData _data;
        CharacterMarkers _markers;
        Camera _camera;
        Feed.FeedPanel _feed;
        PortraitPanel _portraits;
        Info.InfoPanel _info;
        Events.DecisionPanel _decisions;
        Jobs.JobBoardPanel _jobs;
        Fortress.FacilityBoardPanel _facilities;
        Lord.LordStripPanel _lord;

        Canvas _canvas;
        float _nextRefresh;
        CharacterId? _cardFor;
        int _cardTraitsHash;

        readonly DailyChange _foodChange = new DailyChange(), _materialChange = new DailyChange(), _silverChange = new DailyChange();

        // 상단 바
        Text _food, _foodDelta, _material, _materialDelta, _silver, _silverDelta, _people, _mood, _date, _wave;
        Image _waveBack;
        RectTransform _topBar, _waveSlip;
        // 최근 소식
        Text _feedCount;
        RectTransform _feedBody;
        bool _feedCollapsed;
        Text _feedToggle;
        readonly List<(Button button, Image icon, Text glyph, Text text, Button why)> _feedRows = new List<(Button, Image, Text, Text, Button)>();
        readonly List<Feed.FeedItem> _feedItems = new List<Feed.FeedItem>();
        // 주민
        readonly List<(Button button, Image back, Image dot, Text name, Text job, Text warn)> _residentRows = new List<(Button, Image, Image, Text, Text, Text)>();
        readonly List<CharacterId> _residentIds = new List<CharacterId>();
        RectTransform _residentsPanel;
        // 명령
        Text _inboxBadge, _warBadge;
        Button _infoButton, _warButton;
        // 카드
        RectTransform _card;
        Image _portrait;
        readonly List<Image> _residentFaces = new List<Image>();
        Text _portraitInitial, _cardName, _cardSub, _cardJob, _cardAction, _moodLabel, _stressLabel, _loyaltyLabel;
        Button _followButton;
        Text _followLabel;
        RectTransform _traitsRow, _moodFill, _stressFill, _loyaltyFill;
        Image _moodFillImage, _stressFillImage, _loyaltyFillImage;
        readonly List<(Text label, RectTransform fill, Image image)> _needRows = new List<(Text, RectTransform, Image)>();
        readonly List<(Text name, Text label, Text hearts)> _relationRows = new List<(Text, Text, Text)>();
        Text _noRelations;
        // 시간
        readonly List<(Button button, Image image, int index)> _speedButtons = new List<(Button, Image, int)>();
        Text _waveCardTitle, _waveCardBody;
        // 알림
        Text _toast;
        float _toastUntil;
        Tile? _sceneryTile, _sceneryPending;
        RectTransform _sceneryPanel;
        Text _sceneryLabel, _sceneryRemoveLabel;
        Button _sceneryRemove, _sceneryContract;
        public System.Action<Tile?> OnScenerySelection;

        public Canvas Canvas => _canvas;

        /// <summary>[전투 준비]를 누르면 부른다 (배치 화면). 없으면 경보 중에 기본 배치로 확정한다.</summary>
        public System.Action OnWar;
        public System.Action<CharacterId> OnToggleFollow;
        public System.Func<CharacterId, bool> IsFollowing;

        public void Build(SimRunner runner, CharacterMarkers markers, Camera camera, Feed.FeedPanel feed, PortraitPanel portraits,
            Info.InfoPanel info, Events.DecisionPanel decisions, Jobs.JobBoardPanel jobs, Fortress.FacilityBoardPanel facilities = null,
            Lord.LordStripPanel lord = null)
        {
            _lord = lord;
            _runner = runner;
            _data = runner.Data;
            _markers = markers;
            _camera = camera;
            _feed = feed;
            _portraits = portraits;
            _info = info;
            _decisions = decisions;
            _jobs = jobs;
            _facilities = facilities;

            var canvasGo = new GameObject("HUD Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = camera != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            _canvas.worldCamera = camera;
            _canvas.planeDistance = 1f;
            _canvas.sortingOrder = 32000; // 맵 스프라이트(건물·성벽·이름표·말풍선)보다 항상 위
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
                es.transform.SetParent(transform, false);
                es.AddComponent<InputSystemUIInputModule>();
            }

            var root = (RectTransform)canvasGo.transform;
            BuildTopBar(root);
            BuildFeed(root);
            if (Estate) BuildFaces(root); else BuildResidents(root); // 장원 1층: 주민 표 대신 얼굴 열(07 7.3 Main3D 1층)
            BuildCommands(root);
            _lord?.MountStrip(root); // 성주의 하루 띠: 아래 가운데, 관리 창보다 먼저(아래에) 그린다 (07 7.17)
            if (Estate) { BuildEstateCard(root); BuildFacilityCard(root); } else BuildCard(root); // 장원 2층: 오른쪽 아래 선택 카드(07 7.3 Main3D 2층)
            if (Estate) BuildResourceCard(root); else BuildSceneryPanel(root); // 장원 2층: 자원도 같은 틀의 카드(07 7.3)
            BuildTime(root);
            BuildToast(root);
            if (Estate) { BuildAlerts(root); AttachTopBarTips(); BuildFoodPanel(root); BuildGuide(root); } // 식량 판(07 7.3 Main3D, 3층), 부관·식량 쪽지(07 7.13)
            _info?.Mount(root); // 정보창도 HUD 판 (07 7.8 W6 UI 3차)
            _jobs?.Mount(root); // 직무 보드도 HUD 판 (07 7.5 W6 UI 3차)
            _lord?.MountPicker(root); // 식탁 손님 고르기판 (07 7.17)
            _facilities?.Mount(root); // 시설 보드 (16.11 단계 9a)
            _decisions?.Mount(root); // 결정 창·알림함도 HUD 판 (07 7.6 W6 UI 3차), 다른 패널 위에
            HudTooltip.Create(root); // 툴팁은 맨 위
            Refresh(true);
        }

        /// <summary>지금 보이는 HUD 패널들의 월드 영역 (05 5.9 W6 말풍선 HUD 피하기). 캔버스 바로 아래 패널만 본다.</summary>
        public IReadOnlyList<Rect> Blockers()
        {
            var rects = new List<Rect>();
            if (_canvas == null) return rects;
            var corners = new Vector3[4];
            foreach (Transform child in _canvas.transform)
            {
                if (!child.gameObject.activeInHierarchy || !(child is RectTransform rt)) continue;
                rt.GetWorldCorners(corners);
                rects.Add(Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y));
            }
            return rects;
        }

        /// <summary>보이는 HUD 패널의 화면 영역(픽셀). 캔버스 모드와 상관없다 (도트 3D 말풍선, 09 9.17 3단계).</summary>
        public IReadOnlyList<Rect> ScreenBlockers()
        {
            var rects = new List<Rect>();
            if (_canvas == null) return rects;
            var cam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            var corners = new Vector3[4];
            foreach (Transform child in _canvas.transform)
            {
                if (!child.gameObject.activeInHierarchy || !(child is RectTransform rt)) continue;
                rt.GetWorldCorners(corners);
                var a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                var c = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                rects.Add(Rect.MinMaxRect(a.x, a.y, c.x, c.y));
            }
            return rects;
        }

        /// <summary>HUD 위에 마우스가 있는가 (맵 클릭을 막는다).</summary>
        public static bool PointerOverUi() => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        void Update()
        {
            if (_runner == null || _runner.World == null) return;
            bool selectionChanged = _markers.Selected != _cardFor;
            if (selectionChanged || Time.unscaledTime >= _nextRefresh) Refresh(selectionChanged);
        }

        /// <summary>그리기만. 에디터 스냅샷 도구도 부른다.</summary>
        public void Refresh(bool force = false)
        {
            if (_runner?.World == null) return;
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            var world = _runner.World;
            RefreshTopBar(world);
            RefreshFoodPanel(world);
            RefreshFeed();
            if (Estate) RefreshGuide(world);
            if (Estate) { RefreshFaces(world); RefreshAlerts(world); } else RefreshResidents(world);
            RefreshCommands(world);
            if (Estate) { RefreshEstateCard(world); RefreshFacilityCard(world); } else RefreshCard(world, force);
            RefreshSceneryPanel(world);
            RefreshTime(world);
            RefreshToast(world);
            _info?.Draw();
            _jobs?.Refresh();
            _lord?.Refresh();
            _facilities?.Refresh();
            _decisions?.Refresh();
        }

        public void SelectScenery(Tile? tile)
        {
            if (_sceneryTile == tile) return;
            _sceneryTile = tile;
            if (tile.HasValue && _facility != null) { _facility = null; _farmTile = null; OnFacilitySelection?.Invoke(null); } // 자원을 고르면 시설 선택은 풀린다
            OnScenerySelection?.Invoke(tile);
            RefreshSceneryPanel(_runner.World);
        }

        void BuildSceneryPanel(RectTransform root)
        {
            _sceneryPanel = UiKit.Panel(root, "Scenery selection").Place(
                new Vector2(0.5f, 0), new Vector2(0, 18), new Vector2(560, 76));
            var inner = UiKit.Inner(_sceneryPanel);
            _sceneryLabel = UiKit.Text(inner, "Resource", 20, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            _sceneryLabel.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(205, 42));
            _sceneryRemove = UiKit.Button(inner, "Remove scenery", RemoveScenery, out _sceneryRemoveLabel, 16);
            _sceneryRemove.GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-12, 0), new Vector2(136, 36));
            _sceneryContract = UiKit.Button(inner, "Timber contract", OpenSceneryContract, out var contractLabel, 16);
            _sceneryContract.GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-156, 0), new Vector2(136, 36));
            contractLabel.text = _data.Strings.Get("contract.title");
            _sceneryPanel.gameObject.SetActive(false);
        }

        void RefreshSceneryPanel(World world)
        {
            if (Estate) { RefreshResourceCard(world); return; }
            if (_sceneryPending is Tile pending &&
                (world.Map?.ResourceAt(pending) == null || world.Run.Phase != RunPhase.Life)) _sceneryPending = null;
            string kind = _sceneryTile is Tile tile ? world.Map?.ResourceAt(tile) : null;
            if (kind == null || world.Run.Phase != RunPhase.Life || _markers.Selected.HasValue || _facilities?.IsOpen == true)
            {
                if (_sceneryTile.HasValue) SelectScenery(null);
                _sceneryPanel.gameObject.SetActive(false);
                return;
            }
            bool waiting = _sceneryPending == _sceneryTile;
            _sceneryLabel.text = _data.Strings.Get("scenery.selection", _data.Strings.Get("scenery." + kind),
                _data.Economy.ClearingMaterial(kind).ToString());
            var outdoor = world.Outdoor;
            bool outside = outdoor != null && Talehold.Sim.Economy.OutdoorGathering.IsExterior(world.Map, _sceneryTile.Value);
            _sceneryRemoveLabel.text = _data.Strings.Get(outside ? "scenery.outdoor_" + kind : waiting ? "scenery.queued" : "scenery.remove");
            _sceneryRemove.interactable = outside ? outdoor.Check(world, _sceneryTile.Value) == null : !waiting;
            _sceneryContract.gameObject.SetActive(outside && _facilities != null && outdoor.ContractAreaFor(world, _sceneryTile.Value) != null);
            _sceneryPanel.gameObject.SetActive(true);
        }

        void OpenSceneryContract()
        {
            var world = _runner.World;
            if (_sceneryTile is Tile tile && world.Outdoor?.ContractAreaFor(world, tile) is string area)
                _facilities?.OpenContract(world, area);
        }

        void RemoveScenery()
        {
            if (!(_sceneryTile is Tile tile) || _sceneryPending == tile) return;
            var world = _runner.World;
            if (world.Outdoor != null && Talehold.Sim.Economy.OutdoorGathering.IsExterior(world.Map, tile))
            {
                world.Enqueue(new Talehold.Sim.Economy.OrderOutdoorGatherCommand(tile));
                return;
            }
            _sceneryPending = tile;
            world.Enqueue(new ClearSceneryCommand(tile));
            RefreshSceneryPanel(_runner.World);
        }

        // ---------- 상단 바 ----------

        void BuildTopBar(RectTransform root)
        {
            var s = _data.Strings;
            bool estate = UiTheme.Estate; // 장원 양식(Main3D): 화면 위 끝까지 붙은 얇은 남색 띠
            var bar = UiKit.Image(root, "Top Bar", estate ? UiTheme.Band : UiTheme.Panel, Color.white).rectTransform;
            _topBar = bar;
            bar.GetComponent<Image>().raycastTarget = true;
            bar.anchorMin = new Vector2(0, 1);
            bar.anchorMax = new Vector2(1, 1);
            bar.pivot = new Vector2(0.5f, 1);
            bar.offsetMin = estate ? new Vector2(0, -TopBarHeight) : new Vector2(6, -74);
            bar.offsetMax = estate ? Vector2.zero : new Vector2(-6, -6);
            if (estate) { BuildEstateTopBar(bar); return; }

            // 문장 + 요새 이름
            var crest = UiKit.Image(bar, "Crest", UiTheme.PanelPlain, UiTheme.Border).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(56, 56));
            var crestIn = UiKit.Image(crest, "Crest In", UiTheme.PanelPlain, UiTheme.Gold).rectTransform.Fill(4, 4, 4, 4);
            var crestT = UiKit.Text(crestIn, "Glyph", 30, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            crestT.rectTransform.Fill();
            crestT.text = s.Get("hud.fortress").Substring(0, 1);
            var title = UiKit.Text(bar, "Fortress", 26, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(74, 0), new Vector2(200, 56));
            title.text = FortressTitle(s); // 영주 이름이 있으면 "{이름} 스트롱홀드" (22.6)
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 14; title.resizeTextMaxSize = title.fontSize;

            float x = 250f;
            Resource(bar, ref x, "hud_food", s.Get("hud.icon.food"), UiTheme.IconFood, s.Get("hud.res.food"), out _food, out _foodDelta);
            Resource(bar, ref x, "hud_material", s.Get("hud.icon.material"), UiTheme.IconMaterial, s.Get("hud.res.material") + " · " + s.Get("place.storehouse"), out _material, out _materialDelta);
            Resource(bar, ref x, "hud_silver", s.Get("hud.icon.silver"), UiTheme.IconSilver, s.Get("hud.res.silver"), out _silver, out _silverDelta);
            Resource(bar, ref x, "hud_people", s.Get("hud.icon.people"), UiTheme.IconPeople, s.Get("hud.res.people"), out _people, out _);
            Resource(bar, ref x, "hud_mood", s.Get("hud.icon.mood"), UiTheme.IconMood, s.Get("hud.res.mood"), out _mood, out _);

            // 오른쪽: 웨이브, 날짜
            _waveBack = UiKit.Image(bar, "Wave", UiTheme.Pill, UiTheme.ParchmentDark);
            _waveBack.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(-12, 0), new Vector2(250, 44));
            var waveIcon = UiKit.Icon(_waveBack.transform, s.Get("hud.icon.wave"), UiTheme.IconWave, 34, "hud_wave");
            waveIcon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(34, 34));
            _wave = UiKit.Text(_waveBack.transform, "Text", 19, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            _wave.rectTransform.Fill(48, 0, 8, 0);

            _date = UiKit.Text(bar, "Date", 21, UiTheme.Ink, TextAnchor.MiddleRight, FontStyle.Bold);
            _date.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(-276, 0), new Vector2(300, 56));
            MakeDateClickable();
        }

        /// <summary>장원 양식 상단 띠 높이(기준 해상도 픽셀). 아래 판들이 이 아래에서 시작한다.</summary>
        const float TopBarHeight = 54f;

        /// <summary>
        /// 장원 양식 상단 띠(Anno류): 왼쪽 문장 메달 + 요새 이름(명조), 자원은 작은 메달 + 수치만(이름은 위에 작게),
        /// 오른쪽 날짜 · 시간 조작 · 웨이브. 시간 판(오른쪽 아래)은 없애고 여기로 올린다.
        /// </summary>
        void BuildEstateTopBar(RectTransform bar)
        {
            var s = _data.Strings;
            var crest = UiKit.Image(bar, "Crest", UiTheme.Medal, Color.white, false).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(12, 2), new Vector2(42, 42));
            var crestT = UiKit.Text(crest, "Glyph", 19, UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            crestT.rectTransform.Fill();
            crestT.text = s.Get("hud.fortress").Substring(0, 1);
            var title = UiKit.Text(bar, "Fortress", 22, UiTheme.BarInk, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(62, 2), new Vector2(200, 40));
            title.text = FortressTitle(s); // 영주 이름이 있으면 "{이름} 스트롱홀드" (22.6)
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 14; title.resizeTextMaxSize = title.fontSize;
            float x = 226f;
            Resource(bar, ref x, "hud_food", s.Get("hud.icon.food"), UiTheme.IconFood, s.Get("hud.res.food"), out _food, out _foodDelta);
            Resource(bar, ref x, "hud_material", s.Get("hud.icon.material"), UiTheme.IconMaterial, s.Get("hud.res.material") + " · " + s.Get("place.storehouse"), out _material, out _materialDelta);
            Resource(bar, ref x, "hud_silver", s.Get("hud.icon.silver"), UiTheme.IconSilver, s.Get("hud.res.silver"), out _silver, out _silverDelta);
            Resource(bar, ref x, "hud_people", s.Get("hud.icon.people"), UiTheme.IconPeople, s.Get("hud.res.people"), out _people, out _);
            Resource(bar, ref x, "hud_mood", s.Get("hud.icon.mood"), UiTheme.IconMood, s.Get("hud.res.mood"), out _mood, out _);

            _waveBack = UiKit.Image(bar, "Wave", UiTheme.Pill, UiTheme.Navy);
            _waveBack.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(-12, 2), new Vector2(206, 36));
            var waveIcon = UiKit.Icon(_waveBack.transform, s.Get("hud.icon.wave"), UiTheme.IconWave, 30, "hud_wave");
            waveIcon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(3, 0), new Vector2(30, 30));
            _wave = UiKit.Text(_waveBack.transform, "Text", 17, UiTheme.BarInk, TextAnchor.MiddleLeft, FontStyle.Bold);
            _wave.rectTransform.Fill(40, 0, 10, 0);
            _wave.font = UiTheme.TitleFont;
            _wave.resizeTextForBestFit = true; // "적 접근! 배치를 확정하세요"처럼 긴 경보도 한 줄로
            _wave.resizeTextMinSize = 11;
            _wave.resizeTextMaxSize = 17;

            _date = UiKit.Text(bar, "Date", 18, UiTheme.BarInk, TextAnchor.MiddleRight, FontStyle.Bold);
            _date.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(-404, 2), new Vector2(240, 40));
            MakeDateClickable();
            _date.font = UiTheme.TitleFont;
        }

        void Resource(RectTransform bar, ref float x, string iconId, string glyph, Color color, string name, out Text value, out Text delta)
        {
            if (UiTheme.Estate) { EstateResource(bar, ref x, iconId, glyph, color, name, out value, out delta); return; }
            var cell = UiKit.Rect("Res " + name, bar).Place(new Vector2(0, 0.5f), new Vector2(x, 0), new Vector2(178, 56));
            var icon = UiKit.Icon(cell, glyph, color, 40, iconId);
            icon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(40, 40));
            var label = UiKit.Text(cell, "Name", 14, UiTheme.InkMuted);
            label.rectTransform.Place(new Vector2(0, 1), new Vector2(48, -2), new Vector2(130, 20));
            label.text = name;
            value = UiKit.Text(cell, "Value", 22, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            value.rectTransform.Place(new Vector2(0, 0), new Vector2(48, 2), new Vector2(130, 30));
            value.horizontalOverflow = HorizontalWrapMode.Overflow;
            delta = UiKit.Text(cell, "Delta", 14, UiTheme.Good, TextAnchor.MiddleRight);
            delta.rectTransform.Place(new Vector2(0, 1), new Vector2(64, -2), new Vector2(110, 20));
            var sep = UiKit.Image(bar, "Sep", UiTheme.Bar, UiTheme.BorderLight);
            sep.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(x + 184, 0), new Vector2(2, 40));
            x += 196f;
        }

        void EstateResource(RectTransform bar, ref float x, string iconId, string glyph, Color color, string name, out Text value, out Text delta)
        {
            var cell = UiKit.Rect("Res " + name, bar).Place(new Vector2(0, 0.5f), new Vector2(x, 2), new Vector2(150, 44));
            var icon = UiKit.Icon(cell, glyph, color, 32, iconId);
            icon.rectTransform.Place(new Vector2(0, 0.5f), Vector2.zero, new Vector2(32, 32));
            var label = UiKit.Text(cell, "Name", 12, new Color(UiTheme.BarInk.r, UiTheme.BarInk.g, UiTheme.BarInk.b, 0.62f));
            label.rectTransform.Place(new Vector2(0, 1), new Vector2(40, 0), new Vector2(110, 16));
            label.text = name;
            value = UiKit.Text(cell, "Value", 19, UiTheme.BarInk, TextAnchor.MiddleLeft, FontStyle.Bold);
            value.rectTransform.Place(new Vector2(0, 0), new Vector2(40, 0), new Vector2(110, 28));
            value.horizontalOverflow = HorizontalWrapMode.Overflow;
            delta = UiKit.Text(cell, "Delta", 12, UiTheme.Good, TextAnchor.MiddleRight);
            delta.rectTransform.Place(new Vector2(0, 1), new Vector2(46, 0), new Vector2(100, 16));
            var sep = UiKit.Image(bar, "Sep", UiTheme.Bar, new Color(UiTheme.BorderLight.r, UiTheme.BorderLight.g, UiTheme.BorderLight.b, 0.45f));
            sep.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(x + 152, 2), new Vector2(1, 30));
            x += 162f;
        }

        string FortressTitle(Talehold.Data.Text.Strings s)
        {
            string lord = _runner?.World?.Setup?.LordName;
            return string.IsNullOrEmpty(lord) ? s.Get("hud.fortress") : Front.RunSetupModel.FortressName(_runner.Data, lord);
        }

        /// <summary>날짜를 누르면 (22.8 캠페인 띠). Main3D가 정한다.</summary>
        public System.Action OnDateClicked;

        void MakeDateClickable()
        {
            _date.raycastTarget = true;
            _date.resizeTextForBestFit = true; _date.resizeTextMinSize = 12; _date.resizeTextMaxSize = _date.fontSize;
            var button = _date.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => OnDateClicked?.Invoke());
        }

        void RefreshTopBar(World world)
        {
            var s = _data.Strings;
            var eco = world.Economy;
            int day = world.Clock.Day;
            if (eco != null)
            {
                int food = eco.Stockpile.Food + eco.Market.Stock(ItemIds.Food);
                var (warehouse, market) = Fortress.FacilityBoardModel.MaterialStock(world);
                _foodDay = _foodRolling.Update(world.Clock.Tick, food); // 쪽지는 최근 24시간 (07 7.3)
                _materialNow = warehouse + market; // 채집 인력 부족 안내는 지역 전체 재고를 본다.
                SetValue(_food, _foodDelta, food, _foodChange.Update(day, food));
                SetValue(_material, _materialDelta, warehouse, _materialChange.Update(day, warehouse),
                    $"  <size=14>{s.Get("place.market")} {market:N0}</size>");
                SetValue(_silver, _silverDelta, eco.Treasury.Balance, _silverChange.Update(day, eco.Treasury.Balance));
            }
            int present = world.Characters.Present().Count();
            int away = world.Characters.Present().Count(c => c.Status == Talehold.Sim.Characters.CharacterStatus.Away);
            _people.text = away > 0 ? s.Get("hud.people.away", present.ToString(), away.ToString()) : s.Get("hud.people.value", present.ToString());
            _mood.text = Bands.MoodLabel(_data, world.Metrics.Mood);

            var clock = world.Clock;
            _date.text = s.Get("hud.date", day.ToString(), $"{clock.Hour:00}:{clock.Minute:00}", s.Get(Hud.TopBar.SeasonKey(_data, day)));
            var campaign = string.IsNullOrEmpty(world.Setup?.Campaign) ? null : _data.Campaign(world.Setup.Campaign);
            int chapter = Talehold.Sim.Run.Chapters.Index(world, campaign);
            if (chapter >= 0) _date.text = s.Get("hud.date.chapter", (chapter + 1).ToString(), _date.text); // "2장 · 9일 …" (22.8)

            var phase = world.Run.Phase;
            var next = world.Run.NextWaveTick;
            bool urgent = phase == RunPhase.WaveAlert || phase == RunPhase.Muster || phase == RunPhase.Battle;
            if (phase == RunPhase.Battle) _wave.text = s.Get("hud.wave.battle");
            else if (phase == RunPhase.WaveAlert) _wave.text = s.Get("hud.wave.alert");
            else if (phase == RunPhase.Muster) // 배치를 확정했으니 "확정하세요"가 아니라 집결과 전투 시각 (2026-12-01 플레이 점검)
            {
                var coming = world.Waves.Where(w => !w.Fought).OrderBy(w => w.Tick).FirstOrDefault();
                _wave.text = coming == null ? s.Get("hud.wave.battle")
                    : s.Get("hud.wave.muster", $"{coming.Tick / SimClock.MinutesPerHour % 24:00}:{coming.Tick % SimClock.MinutesPerHour:00}");
            }
            else if (phase == RunPhase.BattleResult) { _wave.text = s.Get("hud.wave.result"); urgent = false; } // 보고서 동안 "남은 웨이브 없음"으로 보이던 것
            else if (next.HasValue)
            {
                long d = next.Value / SimClock.MinutesPerDay + 1 - day;
                _wave.text = s.Get("hud.wave.short", d.ToString());
                urgent = d <= 1;
            }
            else _wave.text = s.Get("hud.wave.none");
            _waveBack.color = UiTheme.Estate ? (urgent ? UiTheme.Bad : UiTheme.NavyLight) : urgent ? UiTheme.Urgent : UiTheme.ParchmentDark;
        }

        static void SetValue(Text value, Text delta, long v, long change, string detail = null)
        {
            value.text = v.ToString("N0") + detail;
            delta.text = change == 0 ? "" : DailyChange.Format(change);
            delta.color = change >= 0 ? UiTheme.Good : UiTheme.Bad;
            if (UiTheme.Estate) delta.color = Color.Lerp(delta.color, Color.white, 0.45f); // 남색 띠 위라 밝게
        }

        // ---------- 최근 소식 ----------

        void BuildFeed(RectTransform root)
        {
            var s = _data.Strings;
            int rows = _data.Balance.Hud.FeedShown;
            var panel = UiKit.Panel(root, "Feed").Place(new Vector2(0, 1), Estate ? new Vector2(70, -TopBarHeight - 10) : new Vector2(10, -84), new Vector2(Estate ? 420 : 440, 64 + rows * FeedRow));
            _feedPanel = panel; // 장원 1층: 알림 열의 소식을 눌러 펼 때만 보인다
            var inner = UiKit.Inner(panel);
            var head = Header(inner, s.Get("hud.feed.title"), "!", "hud_news");
            _feedCount = UiKit.Text(head, "Count", 18, UiTheme.InkMuted);
            _feedCount.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(154, 0), new Vector2(80, 30));
            UiKit.Button(head, "Collapse", () => { _feedCollapsed = !_feedCollapsed; Refresh(); }, out _feedToggle, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(34, 28));

            _feedBody = UiKit.Rect("Body", inner);
            _feedBody.anchorMin = new Vector2(0, 0);
            _feedBody.anchorMax = new Vector2(1, 1);
            _feedBody.offsetMin = new Vector2(10, 8);
            _feedBody.offsetMax = new Vector2(-10, -52);
            for (int i = 0; i < rows; i++)
            {
                int index = i;
                var b = UiKit.Button(_feedBody, "Row " + i, () => FeedClicked(index), out var text, 15);
                var r = b.GetComponent<RectTransform>();
                r.anchorMin = new Vector2(0, 1);
                r.anchorMax = new Vector2(1, 1);
                r.pivot = new Vector2(0.5f, 1);
                r.offsetMin = new Vector2(0, -(i + 1) * FeedRow + 4);
                r.offsetMax = new Vector2(0, -i * FeedRow);
                b.GetComponent<Image>().color = UiTheme.Parchment;
                FlatRow(b);
                text.alignment = TextAnchor.MiddleLeft;
                text.fontStyle = FontStyle.Normal;
                text.rectTransform.Fill(50, 2, 62, 2);
                float iconSize = Estate ? 28 : 34;
                var icon = UiKit.Icon(b.transform, "", UiTheme.IconFood, iconSize);
                icon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(Estate ? 6 : 8, 0), new Vector2(iconSize, iconSize));
                if (Estate) text.rectTransform.Fill(42, 2, 56, 2);
                var why = UiKit.Button(b.transform, "Why " + i, () => FeedWhyClicked(index), out var whyText, 14);
                why.GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-4, 0), Estate ? new Vector2(46, 28) : new Vector2(50, 34));
                whyText.text = s.Get("info.why");
                _feedRows.Add((b, icon, icon.GetComponentInChildren<Text>(), text, why));
            }
        }

        static RectTransform Header(Transform parent, string title, string glyph, string iconId = null) => UiKit.Header(parent, title, glyph, iconId);

        static bool Estate => UiTheme.Estate;

        /// <summary>줄 바탕: 장원 양식은 테 없이 옅게(강조만 금빛), 양피지는 그대로.</summary>
        static Color RowColor(bool highlight)
        {
            if (!Estate) return highlight ? UiTheme.GoldLight : UiTheme.Parchment;
            var c = highlight ? UiTheme.GoldLight : UiTheme.ParchmentDark;
            c.a = highlight ? 0.8f : 0.45f;
            return c;
        }

        /// <summary>장원 양식: 줄 버튼은 테 없는 판(놋쇠 테가 줄마다 있으면 어지럽다).</summary>
        static void FlatRow(Button b)
        {
            if (Estate) b.GetComponent<Image>().sprite = UiTheme.PanelPlain;
        }
        /// <summary>소식 한 줄 높이. 장원 양식은 촘촘하게.</summary>
        static float FeedRow => UiTheme.Estate ? 42f : 52f;
        static float ResidentRow => UiTheme.Estate ? 32f : 36f;

        void RefreshFeed()
        {
            var s = _data.Strings;
            var items = _feed.Feed.Items;
            _feedCount.text = s.Get("hud.feed.count", items.Count.ToString());
            _feedToggle.text = _feedCollapsed ? "▼" : "▲";
            _feedBody.gameObject.SetActive(!_feedCollapsed);
            var panel = (RectTransform)_feedBody.parent.parent;
            panel.sizeDelta = new Vector2(panel.sizeDelta.x, _feedCollapsed ? 58 : 64 + _feedRows.Count * FeedRow);

            _feedItems.Clear();
            _feedItems.AddRange(items.Take(_feedRows.Count));
            for (int i = 0; i < _feedRows.Count; i++)
            {
                var row = _feedRows[i];
                bool has = i < _feedItems.Count;
                row.button.gameObject.SetActive(has || i == 0);
                if (!has)
                {
                    row.text.text = i == 0 ? s.Get("hud.feed.empty") : "";
                    row.icon.gameObject.SetActive(false);
                    row.why.gameObject.SetActive(false);
                    continue;
                }
                var item = _feedItems[i];
                var cat = FeedCategories.Of(item.Type);
                row.icon.gameObject.SetActive(true);
                row.icon.color = UiTheme.IconTint(CategoryColor(cat));
                UiKit.SetIcon(row.icon, UiIcons.Feed(cat), s.Get(FeedCategories.GlyphKey(cat)));
                row.text.text = item.Label(s);
                row.text.color = UiTheme.Ink;
                row.button.GetComponent<Image>().color = RowColor(item.Highlight);
                row.why.gameObject.SetActive(CanExplain(item));
            }
        }

        static Color CategoryColor(FeedCategory c)
        {
            switch (c)
            {
                case FeedCategory.Relation: return UiTheme.Heart;
                case FeedCategory.Event: return UiTheme.Hex("7E62A8");
                case FeedCategory.Battle: return UiTheme.IconWave;
                case FeedCategory.Economy: return UiTheme.IconSilver;
                case FeedCategory.Hero: return UiTheme.Gold;
                default: return UiTheme.Hex("6F8796");
            }
        }

        void FeedClicked(int index)
        {
            if (index < _feedItems.Count) _feed.Focus(_feedItems[index]);
        }

        bool CanExplain(Feed.FeedItem item)
        {
            if (!item.Highlight || item.Actors.Count == 0 || item.LastFactId <= 0 || item.LastFactId > int.MaxValue) return false;
            var fact = _runner.World.Log.Get(new EntryId((int)item.LastFactId));
            return fact != null && fact.Tier == Tier.Permanent;
        }

        void FeedWhyClicked(int index)
        {
            if (index >= _feedItems.Count || _info == null) return;
            var item = _feedItems[index];
            if (!CanExplain(item)) return;
            _feed.Focus(item);
            _info.ShowFact(item.Actors[0], item.LastFactId);
        }

        // ---------- 주민 ----------

        void BuildResidents(RectTransform root)
        {
            _residentsPanel = UiKit.Panel(root, "Residents").Place(new Vector2(1, 1), Estate ? new Vector2(-10, -TopBarHeight - 8) : new Vector2(-10, -84), new Vector2(Estate ? 290 : 330, 120));
            var inner = UiKit.Inner(_residentsPanel);
            Header(inner, _data.Strings.Get("hud.residents.title"), _data.Strings.Get("hud.icon.people"), "hud_people");
            for (int i = 0; i < MaxResidentRows; i++)
            {
                int index = i;
                var b = UiKit.Button(inner, "Resident " + i, () => ResidentClicked(index), out var name, 17);
                var r = b.GetComponent<RectTransform>();
                r.anchorMin = new Vector2(0, 1);
                r.anchorMax = new Vector2(1, 1);
                r.pivot = new Vector2(0.5f, 1);
                r.offsetMin = new Vector2(10, -52 - (i + 1) * ResidentRow + 3);
                r.offsetMax = new Vector2(-10, -52 - i * ResidentRow);
                FlatRow(b);
                var back = b.GetComponent<Image>();
                name.alignment = TextAnchor.MiddleLeft;
                name.rectTransform.Fill(42, 0, 120, 0);
                var dot = UiKit.Image(b.transform, "Emotion", UiTheme.Circle, UiTheme.Good, false);
                dot.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(4, 0), new Vector2(30, 30)); // 감정 색 테두리
                var face = UiKit.Image(dot.transform, "Face", null, Color.white, false);
                face.rectTransform.Fill(2, 2, 2, 2);
                face.preserveAspect = true;
                _residentFaces.Add(face);
                var job = UiKit.Text(b.transform, "Job", 15, UiTheme.InkMuted, TextAnchor.MiddleRight, FontStyle.Bold);
                job.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(-34, 0), new Vector2(110, 30));
                var warn = UiKit.Text(b.transform, "Warn", 17, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                var warnBack = UiKit.Image(b.transform, "WarnBack", UiTheme.Circle, UiTheme.Alert, false);
                warnBack.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(-6, 0), new Vector2(22, 22));
                warn.transform.SetParent(warnBack.transform, false);
                warn.rectTransform.Fill();
                warn.text = "!";
                _residentRows.Add((b, back, dot, name, job, warn));
            }
        }

        void RefreshResidents(World world)
        {
            var rows = _portraits.Rows;
            _residentIds.Clear();
            int shown = Mathf.Min(rows.Count, _residentRows.Count);
            for (int i = 0; i < _residentRows.Count; i++)
            {
                var r = _residentRows[i];
                bool has = i < shown;
                r.button.gameObject.SetActive(has);
                if (!has) continue;
                var row = rows[i];
                _residentIds.Add(row.Id);
                var c = world.Characters.Get(row.Id);
                r.name.text = row.Name;
                r.job.text = c?.JobId == null ? _data.Strings.Get("info.no_job") : _data.Job(c.JobId)?.Name ?? c.JobId;
                r.dot.color = EmotionColor(row.Emotion);
                var face = _residentFaces[i];
                face.sprite = c == null ? null : Art.ArtRegistry.Current.Portrait(c.ArchetypeId, row.Emotion)
                    ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, row.Emotion);
                face.enabled = face.sprite != null;
                r.warn.transform.parent.gameObject.SetActive(row.Warnings != PortraitWarnings.None);
                r.back.color = Estate ? RowColor(_markers.Selected == row.Id) : _markers.Selected == row.Id ? UiTheme.GoldLight : UiTheme.Parchment;
            }
            _residentsPanel.sizeDelta = new Vector2(_residentsPanel.sizeDelta.x, 66 + shown * ResidentRow);
            if (_waveSlip != null) // 장원 양식: 웨이브 쪽지가 보이면 주민 판을 그 아래로
                _residentsPanel.anchoredPosition = new Vector2(-10, -TopBarHeight - 8 - (_waveSlip.gameObject.activeSelf ? _waveSlip.sizeDelta.y + 8 : 0));
        }

        static Color EmotionColor(string emotion)
        {
            switch (emotion)
            {
                case EmotionIds.Joy: return UiTheme.Hex("E2B33C");
                case EmotionIds.Anger: return UiTheme.Hex("C8463D");
                case EmotionIds.Sorrow: return UiTheme.Hex("5B7DB1");
                case EmotionIds.Anxiety: return UiTheme.Hex("8E5EA8");
                case EmotionIds.Fear: return UiTheme.Hex("4B4B4B");
                default: return UiTheme.Hex("7FA650");
            }
        }

        void ResidentClicked(int index)
        {
            if (index < _residentIds.Count) _portraits.Click(_residentIds[index]);
        }

        // ---------- 명령 ----------

        void BuildCommands(RectTransform root)
        {
            var s = _data.Strings;
            RectTransform panel;
            if (Estate) // 장원 양식: 왼쪽 아래 메달 버튼 한 줄(Anno류 건설 막대). 설명은 버튼 아래 이름 한 줄
                panel = UiKit.Panel(root, "Commands").Place(new Vector2(0, 0), new Vector2(10, 10), new Vector2(24 + (_facilities != null ? 5 : 4) * CmdWidth, 112));
            else
                panel = UiKit.Panel(root, "Commands").Place(new Vector2(0, 0), new Vector2(10, 10), new Vector2(330, _facilities != null ? 434 : 360));
            var inner = UiKit.Inner(panel);
            if (!Estate) Header(inner, s.Get("hud.commands.title"), "명", "hud_commands");
            Command(inner, 0, "hud_people", s.Get("hud.icon.people"), UiTheme.IconPeople, s.Get("hud.cmd.jobs"), s.Get("hud.cmd.jobs.sub"), () => _jobs.Toggle(), out _, out _);
            Command(inner, 1, "hud_inbox", "!", UiTheme.Hex("7E62A8"), s.Get("hud.cmd.inbox"), s.Get("hud.cmd.inbox.sub"), () => _decisions.ToggleInbox(), out _, out _inboxBadge);
            Command(inner, 2, "hud_info", "i", UiTheme.Hex("4F8C8C"), s.Get("hud.cmd.info"), s.Get("hud.cmd.info.sub"), () =>
            {
                if (_markers.Selected.HasValue) _info.Show(_markers.Selected.Value);
            }, out _infoButton, out _);
            Command(inner, 3, "hud_wave", s.Get("hud.icon.wave"), UiTheme.IconWave, s.Get("hud.cmd.war"), s.Get("hud.cmd.war.sub"), () =>
            {
                if (OnWar != null) OnWar(); // 배치 화면 (07 7.9 W6 배치 화면 1차)
                else if (_runner.World.Run.Phase == RunPhase.WaveAlert)
                {
                    _runner.World.Enqueue(new ConfirmDeploymentCommand());
                    _runner.Paused = false;
                }
            }, out _warButton, out _warBadge);
            if (_facilities != null)
                Command(inner, 4, "hud_material", s.Get("facilities.icon"), UiTheme.Hex("8C6B45"), s.Get("hud.cmd.facilities"), s.Get("hud.cmd.facilities.sub"), () => _facilities.Toggle(), out _, out _);
        }

        void Command(Transform parent, int i, string iconId, string glyph, Color color, string title, string sub, System.Action onClick, out Button button, out Text badge)
        {
            if (Estate) { EstateCommand(parent, i, iconId, glyph, color, title, onClick, out button, out badge); HudTip.On(button.targetGraphic, () => sub); return; }
            button = UiKit.Button(parent, "Cmd " + title, onClick, out var label, 20);
            var r = button.GetComponent<RectTransform>();
            r.anchorMin = new Vector2(0, 1);
            r.anchorMax = new Vector2(1, 1);
            r.pivot = new Vector2(0.5f, 1);
            r.offsetMin = new Vector2(10, -56 - (i + 1) * 74 + 6);
            r.offsetMax = new Vector2(-10, -56 - i * 74);
            var icon = UiKit.Icon(button.transform, glyph, color, 44, iconId);
            icon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(44, 44));
            label.alignment = TextAnchor.UpperLeft;
            label.rectTransform.Fill(66, 22, 10, 8);
            label.text = title;
            var subText = UiKit.Text(button.transform, "Sub", 14, UiTheme.InkMuted);
            subText.rectTransform.Fill(66, 6, 10, 36);
            subText.text = sub;
            badge = UiKit.Badge(button.transform, new Vector2(-8, -8));
            UiKit.SetBadge(badge, null);
        }

        const float CmdWidth = 84f;

        void EstateCommand(Transform parent, int i, string iconId, string glyph, Color color, string title, System.Action onClick, out Button button, out Text badge)
        {
            button = UiKit.Button(parent, "Cmd " + title, onClick, out var label, 14);
            var r = button.GetComponent<RectTransform>().Place(new Vector2(0, 0.5f), new Vector2(12 + i * CmdWidth, 0), new Vector2(CmdWidth - 4, 96));
            var face = button.GetComponent<Image>();
            face.color = new Color(1, 1, 1, 0); // 바탕 없이 메달만, 누르는 영역은 그대로
            var icon = UiKit.Icon(r, glyph, color, 56, iconId);
            icon.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(56, 56));
            button.targetGraphic = icon; // 마우스를 올리면 메달이 밝아진다
            label.alignment = TextAnchor.LowerCenter;
            label.rectTransform.Fill(0, 4, 0, 0);
            label.fontStyle = FontStyle.Bold;
            label.font = UiTheme.TitleFont;
            label.text = title;
            badge = UiKit.Badge(icon.transform, new Vector2(4, 4));
            UiKit.SetBadge(badge, null);
        }

        void RefreshCommands(World world)
        {
            int inbox = world.Decisions.Items.Count;
            UiKit.SetBadge(_inboxBadge, inbox > 0 ? inbox.ToString() : null);
            _infoButton.interactable = _markers.Selected.HasValue;
            bool alert = world.Run.Phase == RunPhase.WaveAlert;
            _warButton.interactable = alert || (OnWar != null && world.Run.Phase == RunPhase.Life);
            UiKit.SetBadge(_warBadge, alert ? "!" : null);
        }

        // ---------- 선택한 주민 카드 ----------

        void BuildCard(RectTransform root)
        {
            var s = _data.Strings;
            _card = UiKit.Panel(root, "Resident Card").Place(new Vector2(0.5f, 0), Estate ? new Vector2(200, 10) : new Vector2(-10, 10), new Vector2(1060, 236));
            var inner = UiKit.Inner(_card);

            // 초상화
            var frame = UiKit.Image(inner, "Portrait Frame", UiTheme.PanelPlain, UiTheme.Border).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(176, 200));
            var back = UiKit.Image(frame, "Portrait Back", UiTheme.PanelPlain, UiTheme.ParchmentDark).rectTransform.Fill(4, 4, 4, 4);
            _portraitInitial = UiKit.Text(back, "Initial", 84, UiTheme.BorderLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            _portraitInitial.rectTransform.Fill();
            _portrait = UiKit.Image(back, "Portrait", null, Color.white, false);
            _portrait.rectTransform.Fill();
            _portrait.preserveAspect = true;

            // 이름 칸
            _cardName = UiKit.Text(inner, "Name", 32, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            _cardName.rectTransform.Place(new Vector2(0, 1), new Vector2(204, -10), new Vector2(230, 44));
            _cardSub = UiKit.Text(inner, "Sub", 17, UiTheme.InkMuted);
            _cardSub.rectTransform.Place(new Vector2(0, 1), new Vector2(206, -56), new Vector2(230, 26));
            _cardJob = UiKit.Text(inner, "Job", 18, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            _cardJob.rectTransform.Place(new Vector2(0, 1), new Vector2(206, -84), new Vector2(230, 26));

            // 상태 막대
            StateBar(inner, s.Get("hud.card.mood"), 0, out _moodLabel, out _moodFill, out _moodFillImage);
            StateBar(inner, s.Get("hud.card.stress"), 1, out _stressLabel, out _stressFill, out _stressFillImage);
            StateBar(inner, s.Get("hud.card.loyalty"), 2, out _loyaltyLabel, out _loyaltyFill, out _loyaltyFillImage);

            Divider(inner, 444);

            // 특성 + 지금 하는 일
            Section(inner, s.Get("hud.card.traits"), new Vector2(458, -12));
            _traitsRow = UiKit.Rect("Traits", inner).Place(new Vector2(0, 1), new Vector2(458, -46), new Vector2(300, 64));
            var grid = _traitsRow.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(96, 28);
            grid.spacing = new Vector2(6, 6);
            Section(inner, s.Get("hud.card.now"), new Vector2(458, -118));
            _cardAction = UiKit.Text(inner, "Action", 18, UiTheme.Ink);
            _cardAction.rectTransform.Place(new Vector2(0, 1), new Vector2(460, -150), new Vector2(220, 30));
            UiKit.Button(inner, "Why", () => { if (_markers.Selected.HasValue) _info.Show(_markers.Selected.Value, Info.InfoPanel.Tab.Overview); }, out var why, 16)
                .GetComponent<RectTransform>().Place(new Vector2(0, 1), new Vector2(688, -150), new Vector2(70, 30));
            why.text = s.Get("hud.card.why");
            for (int i = 0; i < 4; i++)
            {
                var label = UiKit.Text(inner, "Need " + i, 13, UiTheme.InkMuted);
                label.rectTransform.Place(new Vector2(0, 1), new Vector2(460 + i * 76, -188), new Vector2(72, 18));
                var bar = UiKit.Bar(inner, "NeedBar " + i, out var fill, out var img);
                bar.Place(new Vector2(0, 1), new Vector2(460 + i * 76, -208), new Vector2(68, 10));
                _needRows.Add((label, fill, img));
            }

            Divider(inner, 776);

            // 관계
            Section(inner, s.Get("hud.card.relations"), new Vector2(790, -12));
            _followButton = UiKit.Button(inner, "Follow", () => { if (_markers.Selected.HasValue) OnToggleFollow?.Invoke(_markers.Selected.Value); }, out _followLabel, 14);
            _followButton.GetComponent<RectTransform>().Place(new Vector2(0, 1), new Vector2(940, -12), new Vector2(92, 28));
            for (int i = 0; i < _data.Balance.Hud.CardRelations; i++)
            {
                var name = UiKit.Text(inner, "Rel " + i, 17, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                name.rectTransform.Place(new Vector2(0, 1), new Vector2(792, -48 - i * 54), new Vector2(120, 26));
                var label = UiKit.Text(inner, "RelLabel " + i, 14, UiTheme.InkMuted);
                label.rectTransform.Place(new Vector2(0, 1), new Vector2(792, -72 - i * 54), new Vector2(120, 22));
                var hearts = UiKit.Text(inner, "Hearts " + i, 20, UiTheme.Heart, TextAnchor.MiddleRight);
                hearts.rectTransform.Place(new Vector2(0, 1), new Vector2(912, -54 - i * 54), new Vector2(120, 30));
                _relationRows.Add((name, label, hearts));
            }
            _noRelations = UiKit.Text(inner, "No Relations", 15, UiTheme.InkMuted);
            _noRelations.rectTransform.Place(new Vector2(0, 1), new Vector2(792, -48), new Vector2(240, 30));
            _noRelations.text = s.Get("hud.card.no_relations");
        }

        void StateBar(Transform parent, string name, int i, out Text label, out RectTransform fill, out Image image)
        {
            var title = UiKit.Text(parent, name, 15, UiTheme.InkMuted);
            title.rectTransform.Place(new Vector2(0, 1), new Vector2(206, -124 - i * 34), new Vector2(72, 22));
            title.text = name;
            UiKit.Bar(parent, name + " Bar", out fill, out image).Place(new Vector2(0, 1), new Vector2(280, -130 - i * 34), new Vector2(92, 12));
            label = UiKit.Text(parent, name + " Label", 15, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.Place(new Vector2(0, 1), new Vector2(378, -124 - i * 34), new Vector2(64, 22));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        static void Divider(Transform parent, float x)
        {
            var d = UiKit.Image(parent, "Divider", UiTheme.Bar, UiTheme.BorderLight);
            d.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(x, 0), new Vector2(2, 190));
        }

        static void Section(Transform parent, string title, Vector2 pos)
        {
            var t = UiKit.Text(parent, "Section " + title, 17, UiTheme.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Place(new Vector2(0, 1), pos, new Vector2(240, 26));
            t.text = "◆ " + title;
        }

        void RefreshCard(World world, bool force)
        {
            var id = _markers.Selected;
            _cardFor = id;
            var card = id.HasValue ? ResidentCard.Build(world, _data, id.Value) : null;
            _card.gameObject.SetActive(card != null);
            if (card == null) return;

            var art = Art.ArtRegistry.Current.Portrait(card.ArchetypeId, card.Emotion);
            var who = world.Characters.Get(id.Value);
            if (art == null && who != null) // 그림이 없으면 도형 초상화 (09 9.8 W6 도형 초상화)
                art = PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, who.ArchetypeId, who.RaceId, who.JobId, card.Emotion);
            _portrait.sprite = art;
            _portrait.enabled = art != null;
            _portraitInitial.text = art == null ? card.Name.Substring(0, 1) : "";

            _cardName.text = card.Name;
            _cardSub.text = card.Subtitle;
            _cardJob.text = card.Job + "  ·  " + card.Fame + (card.Hero ? "  ·  " + _data.Strings.Get("hud.card.hero") : "");
            _cardAction.text = card.Action;
            bool following = IsFollowing?.Invoke(id.Value) == true;
            _followLabel.text = _data.Strings.Get(following ? "hud.card.unfollow" : "hud.card.follow");
            _followButton.image.color = following ? UiTheme.GoldLight : UiTheme.ParchmentDark;

            SetState(_moodLabel, _moodFill, _moodFillImage, (card.Mood + 100f) / 200f, card.MoodLabel, card.Mood >= 0 ? UiTheme.Good : UiTheme.Bad);
            SetState(_stressLabel, _stressFill, _stressFillImage, card.Stress / 100f, card.Stress.ToString("0"), card.Stress >= 60 ? UiTheme.Bad : UiTheme.IconMood);
            SetState(_loyaltyLabel, _loyaltyFill, _loyaltyFillImage, card.Loyalty / 100f, card.Loyalty.ToString("0"), card.Loyalty < 30 ? UiTheme.Bad : UiTheme.IconPeople);

            float low = _data.Balance.Hud.NeedLow;
            for (int i = 0; i < _needRows.Count && i < card.Needs.Count; i++)
            {
                var (label, value) = card.Needs[i];
                _needRows[i].label.text = label;
                UiKit.SetBar(_needRows[i].fill, value / 100f);
                _needRows[i].image.color = value < low ? UiTheme.Bad : UiTheme.Good;
            }

            int traitsHash = string.Join("|", card.Traits.Select(t => t.Name)).GetHashCode() ^ card.Id.Value;
            if (force || traitsHash != _cardTraitsHash) // 특성이 바뀔 때만 칩을 다시 만든다
            {
                _cardTraitsHash = traitsHash;
                UiKit.Clear(_traitsRow);
                foreach (var t in card.Traits)
                {
                    var chip = UiKit.Chip(_traitsRow, t.Name, UiTheme.Hex(t.ColorHex), Color.white, t.Earned ? UiTheme.Gold : (Color?)null, 14);
                    chip.sizeDelta = new Vector2(96, 28);
                }
            }

            for (int i = 0; i < _relationRows.Count; i++)
            {
                var row = _relationRows[i];
                bool has = i < card.Relations.Count;
                row.name.gameObject.SetActive(has);
                row.label.gameObject.SetActive(has);
                row.hearts.gameObject.SetActive(has);
                if (!has) continue;
                var r = card.Relations[i];
                row.name.text = r.Name;
                row.label.text = r.Label;
                row.hearts.text = r.Hostile ? "✕" : new string('♥', r.Hearts) + new string('♡', 4 - r.Hearts);
                row.hearts.color = r.Hostile ? UiTheme.Bad : UiTheme.Heart;
            }
            _noRelations.gameObject.SetActive(card.Relations.Count == 0);
        }

        static void SetState(Text label, RectTransform fill, Image image, float ratio, string text, Color color)
        {
            UiKit.SetBar(fill, ratio);
            image.color = color;
            label.text = text;
        }

        // ---------- 시간 ----------

        void BuildTime(RectTransform root)
        {
            var s = _data.Strings;
            if (Estate) { BuildEstateTime(root); return; }
            var panel = UiKit.Panel(root, "Time").Place(new Vector2(1, 0), new Vector2(-10, 10), new Vector2(340, 236));
            var inner = UiKit.Inner(panel);
            Header(inner, s.Get("hud.time.title"), "시", "hud_time");
            var multipliers = _data.Balance.SpeedMultipliers;
            int count = multipliers.Length + 1;
            float w = (320f - 8f * (count - 1)) / count;
            for (int i = -1; i < multipliers.Length; i++)
            {
                int index = i;
                var b = UiKit.Button(inner, "Speed " + i, () =>
                {
                    if (index < 0) _runner.Paused = !_runner.Paused; // 창이 붙든 동안에도 고른다 (07 창이 붙드는 멈춤)
                    else { _runner.SpeedIndex = index; _runner.Paused = false; }
                    Refresh();
                }, out var label, 22);
                b.GetComponent<RectTransform>().Place(new Vector2(0, 1), new Vector2(8 + (i + 1) * (w + 8), -56), new Vector2(w, 48));
                label.text = index < 0 ? "Ⅱ" : s.Get("hud.speed", multipliers[index].ToString());
                _speedButtons.Add((b, b.GetComponent<Image>(), index));
            }
            var waveCard = UiKit.Image(inner, "Wave Card", UiTheme.PanelPlain, UiTheme.ParchmentDark).rectTransform;
            waveCard.anchorMin = new Vector2(0, 0);
            waveCard.anchorMax = new Vector2(1, 0);
            waveCard.pivot = new Vector2(0.5f, 0);
            waveCard.offsetMin = new Vector2(8, 10);
            waveCard.offsetMax = new Vector2(-8, 110);
            var icon = UiKit.Icon(waveCard, s.Get("hud.icon.wave"), UiTheme.IconWave, 40, "hud_wave");
            icon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(40, 40));
            _waveCardTitle = UiKit.Text(waveCard, "Title", 19, UiTheme.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
            _waveCardTitle.rectTransform.Fill(58, 56, 8, 8);
            _waveCardBody = UiKit.Text(waveCard, "Body", 14, UiTheme.InkMuted, TextAnchor.UpperLeft);
            _waveCardBody.rectTransform.Fill(58, 4, 8, 38);
        }

        /// <summary>장원 양식: 일시정지·배속은 상단 띠 오른쪽 작은 버튼, 웨이브 정찰 보고는 그 아래 쪽지(내용이 있을 때만).</summary>
        void BuildEstateTime(RectTransform root)
        {
            var s = _data.Strings;
            var multipliers = _data.Balance.SpeedMultipliers;
            const float w = 40f, gap = 4f;
            for (int i = -1; i < multipliers.Length; i++)
            {
                int index = i;
                var b = UiKit.Button(_topBar, "Speed " + i, () => SpeedClicked(index), out var label, 15);
                float right = 230f + (multipliers.Length - 1 - i) * (w + gap);
                b.GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-right, 2), new Vector2(w, 30));
                label.text = index < 0 ? "Ⅱ" : s.Get("hud.speed", multipliers[index].ToString());
                string tip = index < 0 ? s.Get("hud.speed.pause_tip") : s.Get("hud.speed.tip", multipliers[index].ToString(), (index + 1).ToString());
                HudTip.On(b, () => index < 0 && _runner.Held && !_runner.Paused ? s.Get("hud.speed.held_tip", _runner.SpeedMultiplier.ToString()) : tip);
                _speedButtons.Add((b, b.GetComponent<Image>(), index));
            }
            _waveSlip = UiKit.Panel(root, "Wave Slip").Place(new Vector2(1, 1), new Vector2(-10, -TopBarHeight - 8), new Vector2(290, 84));
            var inner = UiKit.Inner(_waveSlip);
            _waveCardTitle = UiKit.Text(inner, "Title", 16, UiTheme.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
            _waveCardTitle.rectTransform.Fill(16, 40, 14, 12);
            _waveCardBody = UiKit.Text(inner, "Body", 13, UiTheme.InkMuted, TextAnchor.UpperLeft);
            _waveCardBody.rectTransform.Fill(16, 10, 14, 36);
        }

        void SpeedClicked(int index)
        {
            if (index < 0) _runner.Paused = !_runner.Paused;
            else { _runner.SpeedIndex = index; _runner.Paused = false; }
            Refresh();
        }

        void RefreshTime(World world)
        {
            foreach (var (button, image, index) in _speedButtons)
            {
                bool current = index < 0 ? _runner.Paused : !_runner.Paused && _runner.SpeedIndex == index;
                bool held = index < 0 && !_runner.Paused && _runner.Held; // 창이 붙든 멈춤은 옅게
                image.color = current ? UiTheme.Gold : held ? UiTheme.GoldLight : Estate ? UiTheme.NavyLight : UiTheme.ParchmentDark;
                if (Estate) button.GetComponentInChildren<Text>().color = current || held ? UiTheme.Ink : UiTheme.BarInk;
            }
            var s = _data.Strings;
            var phase = world.Run.Phase;
            _waveCardTitle.text = _wave.text;
            var next = world.Run.NextWaveTick;
            var plan = next.HasValue ? world.Waves.FirstOrDefault(w => !w.Fought && w.Tick == next.Value) : null;
            _waveCardBody.text = plan != null ? Battle.PhasePanel.ReportText(world, _data, plan) : phase == RunPhase.Battle ? Battle.PhasePanel.BattleText(world, _data) : "";
            if (_waveSlip != null) _waveSlip.gameObject.SetActive(!string.IsNullOrEmpty(_waveCardBody.text));
        }

        // ---------- 알림 (거절 사유) ----------

        void BuildToast(RectTransform root)
        {
            var back = UiKit.Image(root, "Toast", UiTheme.Pill, new Color(0.23f, 0.17f, 0.12f, 0.9f));
            back.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(560, 40));
            _toast = UiKit.Text(back.transform, "Text", 18, Color.white, TextAnchor.MiddleCenter);
            _toast.rectTransform.Fill(12, 0, 12, 0);
            back.gameObject.SetActive(false);
        }

        void RefreshToast(World world)
        {
            var rejections = world.Commands.LastRejections;
            if (rejections.Count > 0)
            {
                _toast.text = _data.Strings.Get("hud.rejected", _data.Strings.Get(rejections[rejections.Count - 1].Result.ErrorKey));
                _toastUntil = Time.unscaledTime + 3f;
            }
            _toast.transform.parent.gameObject.SetActive(Time.unscaledTime < _toastUntil);
        }
    }
}
