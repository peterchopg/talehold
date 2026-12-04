using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 방법 A "시험의 장" 프로토타입 화면 (F8). 요새 세팅 → 시험의 장 전환 → 자동전투(대사·판정 카드·날씨) → 정산 → 세팅.
    /// 규칙은 TrialSim(샌드박스)이 정하고, 이 화면은 읽어 그리기만 한다. 열려 있는 동안 Talehold 시간은 멈춘다.
    /// 수치는 StreamingAssets/Proto/trial.json (없으면 기본값).
    /// </summary>
    public sealed partial class TrialScreen : MonoBehaviour
    {
        static readonly Vector3 StageOrigin = new Vector3(-8000f, 0f, 0f);
        /// <summary>조감도: 비스듬히 위에서(피치·요) 내려다본다. 대화 중에는 낮게 다가간다.</summary>
        const float CamDistance = 28f, CamPitch = 46f, CamYaw = 22f, CamFov = 30f, TalkPitch = 28f;
        static readonly Color AllyBar = new Color(0.45f, 0.8f, 0.4f), EnemyBar = new Color(0.9f, 0.32f, 0.28f);
        static readonly Color SkyClear = new Color(0.6f, 0.72f, 0.82f), SkyRain = new Color(0.36f, 0.42f, 0.5f), SkyFog = new Color(0.68f, 0.7f, 0.72f), SkyWind = new Color(0.55f, 0.62f, 0.68f);
        static readonly Color SkeletonTint = new Color(0.85f, 0.85f, 0.8f);

        SimRunner _runner;
        GameData _data;
        BattleFigures _figures;
        Canvas _hudCanvas;
        TrialConfig _cfg;
        TrialState _state;
        TrialSim _sim;

        Canvas _canvas;
        RectTransform _root, _setup, _battleUi, _result, _fade;
        Text _fadeText;
        Camera _camera;
        Transform _stage, _units, _fxRoot;
        BattleOverlay _overlay;
        bool _wasPaused, _hudWasOn;
        float _accumulator, _camX, _camDist, _camPitch;
        Transform _watchWall;
        int _speed = 1;
        bool _paused;

        // 전투 화면
        Text _topText, _logText;
        RectTransform _cards, _bubbles, _weatherLayer;
        Image _flash, _fog;
        readonly List<RectTransform> _rain = new List<RectTransform>();
        readonly Dictionary<int, BattleFigure> _figs = new Dictionary<int, BattleFigure>();
        readonly Dictionary<TrialSpeech, RectTransform> _bubbleViews = new Dictionary<TrialSpeech, RectTransform>();
        readonly HashSet<TrialFx> _fxSeen = new HashSet<TrialFx>();
        readonly HashSet<TrialPopup> _popSeen = new HashSet<TrialPopup>();
        readonly List<(Transform t, float born, float life, Vector3 from, Vector3 to, float grow)> _fxObjects = new List<(Transform, float, float, Vector3, Vector3, float)>();
        int _cardCount = -1;
        float _flashUntil;
        Material _matBoom, _matHeal, _matDark, _matRoots, _matBolt, _matArrow, _matSummon, _matTrap, _matFizzle;

        public bool Open { get; private set; }
        public TrialConfig Config => _cfg;
        public bool InBattle => _sim != null && !_sim.Over;

        public void Build(SimRunner runner, BattleFigures figures, int rendererIndex, Canvas hudCanvas)
        {
            _runner = runner;
            _data = runner.Data;
            _figures = figures;
            _hudCanvas = hudCanvas;
            _cfg = LoadConfig();

            _stage = new GameObject("TrialStage").transform;
            _stage.SetParent(transform, false);
            _stage.position = StageOrigin;
            BuildScenery();
            _units = new GameObject("Units").transform;
            _units.SetParent(_stage, false);
            _fxRoot = new GameObject("Fx").transform;
            _fxRoot.SetParent(_stage, false);
            _stage.gameObject.SetActive(false);

            var camGo = new GameObject("TrialStage Camera");
            camGo.transform.SetParent(transform, false);
            _camera = camGo.AddComponent<Camera>();
            _camera.fieldOfView = CamFov;
            _camera.nearClipPlane = 0.3f;
            _camera.farClipPlane = 300f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = SkyClear;
            _camera.depth = 20f;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            if (rendererIndex >= 0) data.SetRenderer(rendererIndex);
            _camera.enabled = false;

            _overlay = new GameObject("TrialStage Overlay").AddComponent<BattleOverlay>();
            _overlay.transform.SetParent(transform, false);
            _overlay.Build(32300);
            _overlay.Camera = _camera;
            _overlay.Visible = false;

            var go = new GameObject("Trial Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32320;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)go.transform;
            _canvas.enabled = false;

            _matBoom = figures.Solid(new Color(1f, 0.55f, 0.15f));
            _matHeal = figures.Solid(new Color(0.45f, 0.95f, 0.5f));
            _matDark = figures.Solid(new Color(0.12f, 0.1f, 0.08f));
            _matRoots = figures.Solid(new Color(0.3f, 0.55f, 0.2f));
            _matBolt = figures.Solid(new Color(0.95f, 0.95f, 1f));
            _matArrow = figures.Solid(new Color(0.3f, 0.2f, 0.12f));
            _matSummon = figures.Solid(new Color(0.55f, 0.35f, 0.75f));
            _matTrap = figures.Solid(new Color(0.45f, 0.32f, 0.2f));
            _matFizzle = figures.Solid(new Color(0.6f, 0.6f, 0.62f));
        }

        static TrialConfig LoadConfig()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Proto", "trial.json");
            try
            {
                if (File.Exists(path)) return JsonData.LoadFile<TrialConfig>(path).EnsureDefaults();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Trial] 설정을 읽지 못해 기본값을 씁니다: " + e.Message);
            }
            return TrialConfig.CreateDefault();
        }

        // ───────────────────────── 열기·닫기 ─────────────────────────

        public void Toggle()
        {
            if (Watching) return;
            if (Open) { if (!InBattle) Close(); }
            else Show();
        }

        void Show()
        {
            var world = _runner.World;
            if (world == null) return;
            if (_state == null) _state = TrialState.FromWorld(world, _cfg);
            Open = true;
            _wasPaused = _runner.Paused;
            _runner.Paused = true;
            _hudWasOn = _hudCanvas != null && _hudCanvas.enabled;
            if (_hudCanvas != null) _hudCanvas.enabled = false;
            _canvas.enabled = true;
            ShowSetup();
        }

        void Close()
        {
            EndBattleView();
            Open = false;
            _canvas.enabled = false;
            UiKit.Clear(_root);
            _runner.Paused = _wasPaused;
            if (_hudCanvas != null) _hudCanvas.enabled = _hudWasOn;
        }

        // ───────────────────────── 세팅 화면 ─────────────────────────

        void ShowSetup()
        {
            UiKit.Clear(_root);
            _setup = UiKit.Panel(_root, "Setup");
            _setup.Fill(60, 50, 60, 50);
            var inner = UiKit.Inner(_setup);
            var s = _state;

            Label(inner, "Title", 34, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(40, -44), new Vector2(900, 50),
                "시험의 장 — 요새 세팅");
            Label(inner, "Status", 22, UiTheme.InkMuted, FontStyle.Bold, TextAnchor.MiddleRight, new Vector2(1, 1), new Vector2(-260, -44), new Vector2(700, 40),
                $"시험 {s.TrialLevel}단계   ·   금화 {s.Gold}   ·   전투 {s.Battles}회");
            Btn(inner, "Close", "닫기 (F8)", new Vector2(1, 1), new Vector2(-90, -44), new Vector2(140, 42), Close);

            // 왼쪽: 요새와 방어시설
            float x = 40f, y = -110f;
            Label(inner, "FortTitle", 24, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(440, 34),
                $"요새 Lv {s.FortressLevel}  (분대 {s.MaxSquads} · 시설 칸 {s.DefenseSlots} · 아군 체력 +{Mathf.RoundToInt(_cfg.FortressHpPerLevel * (s.FortressLevel - 1) * 100)}%)");
            y -= 44f;
            bool canUp = s.FortressLevel < _cfg.MaxFortressLevel;
            Btn(inner, "Upgrade", canUp ? $"요새 강화 ({s.FortressCost} 금화)" : "최대 레벨", new Vector2(0, 1), new Vector2(x, y), new Vector2(320, 40),
                () => { if (s.UpgradeFortress()) ShowSetup(); });
            y -= 60f;
            Label(inner, "DefTitle", 22, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(420, 30),
                $"방어시설 ({s.Defenses.Count}/{s.DefenseSlots})  — 누르면 설치/철거");
            y -= 40f;
            foreach (var d in _cfg.Defenses)
            {
                var def = d;
                bool owned = s.Defenses.Contains(def.Id);
                var b = Btn(inner, "Def " + def.Id, (owned ? "● " : "○ ") + def.Name + $" ({def.Cost})  {def.Description}", new Vector2(0, 1), new Vector2(x, y), new Vector2(420, 40),
                    () => { if (s.ToggleDefense(def.Id)) ShowSetup(); }, 15);
                var img = b.GetComponent<Image>();
                if (img != null && owned) img.color = UiTheme.GoldLight;
                y -= 46f;
            }

            y -= 16f;
            Label(inner, "RecruitTitle", 22, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(420, 30),
                $"의용병 모집 ({_cfg.RecruitCost} 금화)");
            y -= 38f;
            for (int i = 0; i < _cfg.Classes.Count; i++)
            {
                var c = _cfg.Classes[i];
                float bx = x + (i % 2) * 210, by = y - (i / 2) * 40f;
                Btn(inner, "Recruit " + c.Id, c.Name, new Vector2(0, 1), new Vector2(bx, by), new Vector2(204, 36), () => { if (s.Recruit(c.Id) != null) ShowSetup(); }, 15);
            }

            // 가운데·오른쪽: 분대
            float sx = 500f;
            Label(inner, "SquadTitle", 24, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(sx, -110), new Vector2(900, 34),
                $"분대 편성 (분대당 {_cfg.SquadSize}명)  — 이름을 누르면 분대 이동, [직업]은 직업 바꾸기");
            Btn(inner, "Auto", "자동 편성", new Vector2(1, 1), new Vector2(-120, -110), new Vector2(180, 36), () => { s.AutoAssign(); ShowSetup(); }, 16);
            int cols = s.MaxSquads + 1;
            float colW = 1220f / cols;
            for (int q = -1; q < s.MaxSquads; q++)
            {
                int col = q + 1;
                float cx = sx + col * colW;
                var members = s.Members.Where(m => m.Squad == q).ToList();
                Label(inner, "Col " + q, 20, q < 0 ? UiTheme.InkMuted : UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(cx, -156), new Vector2(colW - 10, 30),
                    q < 0 ? $"대기 ({members.Count})" : $"{q + 1}분대 ({members.Count}/{_cfg.SquadSize})" + (members.Count == 0 ? "" : "  " + Bond(members)));
                float my = -194f;
                foreach (var m in members.Take(13))
                {
                    var mm = m;
                    var cls = _cfg.Class(m.ClassId);
                    string variant = m.Variant == "mage" ? "마법사" : m.Variant == "archer" ? "궁수" : m.Variant == "dragon" ? "드래곤 나이트" : m.Variant == "lance" ? "창기병" : cls.Name;
                    string traits = m.Traits.Count == 0 ? "" : "\n" + string.Join(", ", m.Traits.Select(_cfg.TraitName));
                    var b = Btn(inner, "M " + m.Key, $"{m.Name} · {variant} Lv{m.Level}{traits}", new Vector2(0, 1), new Vector2(cx, my), new Vector2(colW - 76, 52),
                        () => { s.CycleSquad(mm); ShowSetup(); }, 14);
                    Btn(inner, "C " + m.Key, "직업", new Vector2(0, 1), new Vector2(cx + colW - 72, my), new Vector2(60, 52), () => { s.CycleClass(mm); ShowSetup(); }, 13);
                    my -= 58f;
                }
            }

            Label(inner, "Hint", 15, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0, 0), new Vector2(560, 40), new Vector2(1000, 50),
                "직업은 Talehold 주민의 능력치·기술·직무·특성으로 자동 배정했다. 특성: 피뢰침 체질·겁쟁이·광폭화·과적재 도박·용맹·폭풍 친화·행운아.\n같은 분대의 친구는 사기를 올린다. 수치는 StreamingAssets/Proto/trial.json에서 고친다.");
            bool any = s.Members.Any(m => m.Squad >= 0);
            var go = Btn(inner, "Go", any ? "시험의 장으로  ▶" : "분대에 한 명 이상 넣어 주세요", new Vector2(1, 0), new Vector2(-200, 50), new Vector2(340, 60), () => { if (any) StartCoroutine(EnterBattle()); }, 22);
            var goImg = go.GetComponent<Image>();
            if (goImg != null && any) goImg.color = UiTheme.GoldLight;
        }

        string Bond(List<TrialMember> members)
        {
            int pairs = 0;
            foreach (var a in members) foreach (var b in members) if (a != b && b.ResidentId != 0 && a.Friends.Contains(b.ResidentId)) pairs++;
            return pairs > 0 ? $"· 우정 {pairs}" : "";
        }

        // ───────────────────────── 전환 ─────────────────────────

        IEnumerator EnterBattle()
        {
            yield return Fade(true, "시험의 장");
            UiKit.Clear(_root);
            _sim = _state.CreateBattle();
            BeginBattleView();
            StartTactics();
            yield return Fade(false, null);
        }

        IEnumerator Fade(bool toBlack, string title)
        {
            if (_fade == null || !_fade.gameObject.activeSelf || toBlack)
            {
                if (_fade != null) Destroy(_fade.gameObject);
                var img = UiKit.Image(_root, "Fade", null, new Color(0.05f, 0.04f, 0.04f, 0f), false);
                img.raycastTarget = true;
                _fade = img.rectTransform;
                _fade.Fill();
                _fadeText = UiKit.Text(_fade, "Title", 72, UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
                _fadeText.rectTransform.Fill();
                _fadeText.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            _fade.SetAsLastSibling();
            var image = _fade.GetComponent<Image>();
            if (title != null) _fadeText.text = title;
            float from = toBlack ? 0f : 1f, to = toBlack ? 1f : 0f;
            for (float t = 0f; t < 0.7f; t += Time.unscaledDeltaTime)
            {
                float a = Mathf.Lerp(from, to, t / 0.7f);
                image.color = new Color(0.05f, 0.04f, 0.04f, a);
                _fadeText.color = new Color(UiTheme.GoldLight.r, UiTheme.GoldLight.g, UiTheme.GoldLight.b, a);
                yield return null;
            }
            image.color = new Color(0.05f, 0.04f, 0.04f, to);
            if (toBlack) yield return new WaitForSecondsRealtime(0.5f);
            else { Destroy(_fade.gameObject); _fade = null; }
        }

        // ───────────────────────── 전투 화면 ─────────────────────────

        void BuildScenery()
        {
            var o = StageOrigin;
            var grass = _figures.Solid(new Color(0.45f, 0.5f, 0.32f));
            var sand = _figures.Solid(new Color(0.62f, 0.55f, 0.4f));
            var stone = _figures.Solid(new Color(0.58f, 0.55f, 0.5f));
            var blue = _figures.Solid(new Color(0.25f, 0.42f, 0.72f));
            var red = _figures.Solid(new Color(0.72f, 0.22f, 0.18f));
            _figures.Block(_stage, "Ground", o + new Vector3(20f, -0.1f, 0f), new Vector3(140f, 0.2f, 60f), grass);
            _figures.Block(_stage, "Arena", o + new Vector3(20f, -0.04f, 0f), new Vector3(44f, 0.1f, 8f), sand);
            for (int i = 0; i < 12; i++) // 관중석 같은 뒷벽
                _figures.Block(_stage, "Stand", o + new Vector3(-2f + i * 4f, 1.2f, 6f), new Vector3(3.6f, 2.4f + (i % 2) * 0.6f, 1f), stone);
            // 성벽: 부대 지도전 교전을 볼 때만 보인다(아군 뒤, 전선에 직각)
            _watchWall = new GameObject("Watch Wall").transform;
            _watchWall.SetParent(_stage, false);
            foreach (var sign in new[] { -1f, 1f })
            {
                // 세계 화면과 같은 wall·tower 모델. 모델이 없으면 돌 상자 + 총안
                if (_figures.PropRun(_watchWall, "wall", o + new Vector3(1.2f, 0f, sign * 2f), o + new Vector3(1.2f, 0f, sign * 11f), 1.8f, 1.4f) == 0)
                {
                    _figures.Block(_watchWall, "Rampart", o + new Vector3(1.2f, 0.9f, sign * 6.5f), new Vector3(1.4f, 1.8f, 9f), stone);
                    for (float z = 2.6f; z < 11f; z += 1.3f)
                        _figures.Block(_watchWall, "Merlon", o + new Vector3(1.7f, 2.05f, sign * z), new Vector3(0.4f, 0.5f, 0.6f), stone);
                }
                if (_figures.Prop(_watchWall, "tower", o + new Vector3(1.2f, 0f, sign * 11.8f), 0f, 3.2f) == null)
                    _figures.Block(_watchWall, "Tower", o + new Vector3(1.2f, 1.6f, sign * 11.8f), new Vector3(2.6f, 3.2f, 2.6f), stone);
                _figures.Prop(_watchWall, "tower", o + new Vector3(1.2f, 0f, sign * 2.9f), 0f, 2.6f); // 문루
            }
            _figures.Block(_watchWall, "Gate", o + new Vector3(1.0f, 0.8f, 0f), new Vector3(1.1f, 1.6f, 4f), _figures.Solid(new Color(0.45f, 0.32f, 0.2f)));
            _watchWall.gameObject.SetActive(false);
            foreach (var (x, mat) in new[] { (-1.5f, blue), (41.5f, red) }) // 양 진영 깃발
            {
                _figures.Block(_stage, "Pole", o + new Vector3(x, 2.5f, -3.8f), new Vector3(0.15f, 5f, 0.15f), stone);
                _figures.Block(_stage, "Flag", o + new Vector3(x + (x < 20 ? 0.7f : -0.7f), 4.4f, -3.8f), new Vector3(1.3f, 0.9f, 0.05f), mat);
                _figures.Block(_stage, "Pole", o + new Vector3(x, 2.5f, 3.8f), new Vector3(0.15f, 5f, 0.15f), stone);
                _figures.Block(_stage, "Flag", o + new Vector3(x + (x < 20 ? 0.7f : -0.7f), 4.4f, 3.8f), new Vector3(1.3f, 0.9f, 0.05f), mat);
            }
        }

        void BeginBattleView()
        {
            _stage.gameObject.SetActive(true);
            _camera.enabled = true;
            _overlay.Visible = true;
            _accumulator = 0f;
            _speed = 1;
            _paused = false;
            _camX = StageOrigin.x + 20f;
            _cardCount = -1;
            ClearFigures();
            BuildBattleUi();
        }

        void EndBattleView()
        {
            EndTactics();
            _sim = null;
            ClearFigures();
            foreach (var f in _fxObjects) if (f.t != null) Destroy(f.t.gameObject);
            _fxObjects.Clear();
            _fxSeen.Clear();
            _popSeen.Clear();
            _bubbleViews.Clear();
            _rain.Clear();
            if (_stage != null) _stage.gameObject.SetActive(false);
            if (_camera != null) _camera.enabled = false;
            if (_overlay != null) { _overlay.Clear(); _overlay.Visible = false; }
        }

        void BuildBattleUi()
        {
            _battleUi = UiKit.Rect("Battle", _root);
            _battleUi.Fill();

            _weatherLayer = UiKit.Rect("Weather", _battleUi);
            _weatherLayer.Fill();
            _fog = UiKit.Image(_weatherLayer, "Fog", null, new Color(0.85f, 0.86f, 0.88f, 0f), false);
            _fog.rectTransform.Fill();
            for (int i = 0; i < 70; i++)
            {
                var r = UiKit.Image(_weatherLayer, "Rain", null, new Color(0.8f, 0.85f, 0.95f, 0.55f), false).rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
                r.sizeDelta = new Vector2(2f, 34f);
                r.gameObject.SetActive(false);
                _rain.Add(r);
            }
            _flash = UiKit.Image(_weatherLayer, "Flash", null, new Color(1f, 1f, 1f, 0f), false);
            _flash.rectTransform.Fill();

            _bubbles = UiKit.Rect("Bubbles", _battleUi);
            _bubbles.Fill();

            var top = UiKit.Panel(_battleUi, "Top");
            top.Place(new Vector2(0.5f, 1f), new Vector2(-160f, -40f), new Vector2(1100f, 56f));
            _topText = UiKit.Text(UiKit.Inner(top), "Text", 22, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _topText.rectTransform.Fill(12, 2, 12, 2);
            float bx = 590f;
            foreach (var sp in new[] { 1, 2, 4 })
            {
                int v = sp;
                Btn(_battleUi, "Speed" + v, v + "×", new Vector2(0.5f, 1f), new Vector2(bx, -40f), new Vector2(64f, 44f), () => { _speed = v; _paused = false; }, 18);
                bx += 70f;
            }
            Btn(_battleUi, "Pause", "Ⅱ", new Vector2(0.5f, 1f), new Vector2(bx, -40f), new Vector2(56f, 44f), () => _paused = !_paused, 18);
            Btn(_battleUi, "ForceWeather", "날씨 바꾸기", new Vector2(0f, 1f), new Vector2(20f, -40f), new Vector2(180f, 44f), () => _sim?.RollWeather(true), 16);
            Btn(_battleUi, "ForceIncident", "돌발 사건", new Vector2(0f, 1f), new Vector2(20f, -144f), new Vector2(180f, 44f), () => _sim?.StartIncident(null), 16);
            Btn(_battleUi, "ForceEvent", "재앙 일으키기", new Vector2(0f, 1f), new Vector2(20f, -92f), new Vector2(180f, 44f), () => _sim?.RollEvent(_cfg.Events[Mathf.FloorToInt(Time.unscaledTime * 7f) % _cfg.Events.Count].Id), 16);

            var cardsPanel = UiKit.Panel(_battleUi, "Cards");
            cardsPanel.Place(new Vector2(1f, 1f), new Vector2(-20f, -110f), new Vector2(460f, 700f));
            var ci = UiKit.Inner(cardsPanel);
            var ct = UiKit.Text(ci, "Title", 20, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            ct.text = "판정 기록 — 날씨 + 특성 + 확률";
            ct.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(430f, 30f));
            _cards = UiKit.Rect("List", ci);
            _cards.Fill(10, 10, 10, 44);

            var logPanel = UiKit.Panel(_battleUi, "Log");
            logPanel.Place(new Vector2(0f, 0f), new Vector2(20f, 20f), new Vector2(720f, 240f));
            _logText = UiKit.Text(UiKit.Inner(logPanel), "Text", 15, UiTheme.Ink, TextAnchor.LowerLeft);
            _logText.rectTransform.Fill(14, 10, 14, 10);
        }

        void Update()
        {
            if (!Open) return;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && _sim == null && _result == null) Close();
            if (kb != null && kb.escapeKey.wasPressedThisFrame && _phase == Phase.Prelude) EndPrelude();
            if (_sim == null) return;

            if (Watching) // 부대 지도전의 교전을 보는 중: 진행은 바깥이 한다
            {
                UpdateWatch();
                if (!Watching || _sim == null) return;
                DrawUnits(Mathf.Clamp01(ExternalAlpha));
                DrawFx();
                DrawWeather();
                DrawBubbles();
                DrawCards();
                DrawTop();
                _topText.text = WatchTop();
                UpdateCamera();
                return;
            }

            UpdateCutIns();
            bool hold = UpdateTactics();
            if (hold) _accumulator = 0f;
            else if (!_sim.Over && !_paused)
            {
                _accumulator += Time.unscaledDeltaTime * _speed * (CutInActive ? _cfg.CutInSlowMo : 1f);
                int steps = 0;
                while (_accumulator >= _cfg.StepSeconds && steps++ < 40)
                {
                    _sim.Step();
                    _accumulator -= _cfg.StepSeconds;
                    if (_sim.Over || (_cfg.IncidentPausesBattle && _sim.PendingIncident != null)) break;
                }
            }
            float alpha = _paused || _sim.Over || hold ? 1f : Mathf.Clamp01(_accumulator / _cfg.StepSeconds);
            DrawUnits(alpha);
            DrawFx();
            DrawWeather();
            DrawBubbles();
            DrawCards();
            DrawTop();
            UpdateCamera();
            if (_sim.Over && _result == null) StartCoroutine(ShowResult());
        }

        Vector3 WorldOf(TrialUnit u, float alpha) =>
            StageOrigin + new Vector3(Mathf.Lerp(u.PrevX, u.X, alpha), u.Y, Mathf.Lerp(u.PrevZ, u.Z, alpha));

        void DrawUnits(float alpha)
        {
            float t = _sim.Time;
            foreach (var u in _sim.Units)
            {
                if (!_figs.TryGetValue(u.Id, out var f))
                {
                    if (u.Fled) continue;
                    var member = _watchMember != null ? _watchMember(u) : _state?.MemberOf(u);
                    string model = u.Model;
                    float height = 1.7f;
                    if (member != null && member.ArchetypeId != null) { model = _figures.ResidentModel(member.ArchetypeId, member.RaceId); height = _figures.HeightOf(member.ArchetypeId); }
                    if (u.Summoned) height = 1.35f;
                    f = _figures.CreateModel(_units, "Trial_" + u.Id, model, height, u.Side == 1 && !u.Summoned, u.Summoned ? SkeletonTint : (Color?)null);
                    _figs[u.Id] = f;
                }
                if (u.Fled) { if (f.Root.gameObject.activeSelf) f.Root.gameObject.SetActive(false); continue; }
                var p = WorldOf(u, alpha);
                f.Root.position = p;
                float dx = u.X - u.PrevX, dz = u.Z - u.PrevZ;
                bool walking = dx * dx + dz * dz > 1e-7f && !u.Down;
                Vector3 facing = u.Side == 0 ? Vector3.right : Vector3.left;
                if (u.Target != null && u.Target.Alive && !walking) facing = new Vector3(u.Target.X - u.X, 0f, u.Target.Z - u.Z);
                else if (walking) facing = new Vector3(dx, 0f, dz);
                if (facing.sqrMagnitude > 1e-6f)
                    f.Root.rotation = Quaternion.Slerp(f.Root.rotation, Quaternion.LookRotation(facing.normalized, Vector3.up), 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                string motion = u.Id == _talkingId ? "shout"
                    : Cinematic ? "guard"
                    : u.Down ? "fall"
                    : t < u.StunUntil ? "hurt"
                    : t - u.LastAttackTime < 0.4f ? "attack"
                    : u.Fleeing ? "run"
                    : walking ? (u.Dashing ? "run" : "walk")
                    : t < u.ConfuseUntil ? "fidget"
                    : u.Raging ? "shout"
                    : "guard";
                _figures.Play(f, motion);
            }

            foreach (var pop in _sim.Popups)
            {
                if (!_popSeen.Add(pop) || pop.Unit == null || !_figs.TryGetValue(pop.Unit.Id, out var pf)) continue;
                var head = pf.Root.position + Vector3.up * (pf.Height + 0.4f);
                Color c = pop.Kind == "heal" ? new Color(0.5f, 1f, 0.5f) : pop.Kind == "miss" ? new Color(0.8f, 0.8f, 0.8f) : pop.Kind == "crit" ? new Color(1f, 0.85f, 0.2f)
                    : pop.Kind == "info" ? new Color(0.7f, 0.85f, 1f) : pop.Unit.Side == 0 ? new Color(1f, 0.45f, 0.4f) : Color.white;
                _overlay.Popup(head, pop.Text, c, pop.Kind == "crit" || pop.Kind == "info" ? 26 : 22);
            }
            _popSeen.RemoveWhere(p => !_sim.Popups.Contains(p));

            _overlay.BeginFrame();
            foreach (var u in _sim.Units)
            {
                if (!u.Alive || !_figs.TryGetValue(u.Id, out var f)) continue;
                string tag = u.Raging ? " [광폭]" : u.Fleeing ? " [도주]" : _sim.Time < u.ConfuseUntil ? " [혼란]" : _sim.Time < u.ChargedUntil ? " [충전]" : _sim.Time < u.RootUntil ? " [묶임]" : u.Stealth ? " [은신]" : "";
                string label = u.Summoned ? null : (u.Side == 0 ? u.Name + " · " + u.ClassName : u.Name) + tag;
                _overlay.Bar("u" + u.Id, f.Root.position + Vector3.up * (f.Height + 0.15f), u.HpRatio, u.Side == 0 ? AllyBar : EnemyBar, label);
            }
            _overlay.EndFrame();
        }

        void DrawFx()
        {
            float now = Time.unscaledTime;
            foreach (var fx in _sim.Fx)
            {
                if (!_fxSeen.Add(fx)) continue;
                var at = StageOrigin + new Vector3(fx.X, 0f, fx.Z);
                switch (fx.Kind)
                {
                    case "bolt":
                        SpawnFx(PrimitiveType.Cube, _matBolt, at + Vector3.up * 6f, new Vector3(0.25f, 12f, 0.25f), 0.3f, null, 0f);
                        _flashUntil = now + 0.25f;
                        break;
                    case "flash": _flashUntil = now + 0.35f; break;
                    case "boom": SpawnFx(PrimitiveType.Sphere, _matBoom, at + Vector3.up * 0.6f, Vector3.one * 0.3f, 0.45f, null, Mathf.Max(1f, fx.Radius * 2f)); break;
                    case "fizzle": SpawnFx(PrimitiveType.Sphere, _matFizzle, at + Vector3.up * 0.6f, Vector3.one * 0.3f, 0.5f, null, 0.8f); break;
                    case "heal": SpawnFx(PrimitiveType.Cylinder, _matHeal, at + Vector3.up * 0.05f, new Vector3(Mathf.Max(0.8f, fx.Radius * 0.6f), 0.02f, Mathf.Max(0.8f, fx.Radius * 0.6f)), 0.6f, null, 0f); break;
                    case "hole": SpawnFx(PrimitiveType.Cylinder, _matDark, at + Vector3.up * 0.02f, new Vector3(fx.Radius * 2f, 0.02f, fx.Radius * 2f), 3.5f, null, 0f); break;
                    case "roots": SpawnFx(PrimitiveType.Cylinder, _matRoots, at + Vector3.up * 0.03f, new Vector3(fx.Radius * 2f, 0.05f, fx.Radius * 2f), 2.5f, null, 0f); break;
                    case "trap": SpawnFx(PrimitiveType.Cube, _matTrap, at + Vector3.up * 0.1f, new Vector3(0.5f, 0.15f, 0.5f), 1.2f, null, 0f); break;
                    case "summon": SpawnFx(PrimitiveType.Sphere, _matSummon, at + Vector3.up * 0.6f, Vector3.one * 0.4f, 0.6f, null, 1.6f); break;
                    case "arrow":
                    {
                        var from = at + Vector3.up * 1.3f;
                        var to = StageOrigin + new Vector3(fx.X2, 1.1f, fx.Z2);
                        SpawnFx(PrimitiveType.Cube, _matArrow, from, new Vector3(0.05f, 0.05f, 0.6f), 0.3f, to, 0f);
                        break;
                    }
                    case "breath":
                    {
                        var to = StageOrigin + new Vector3(fx.X2, 1f, fx.Z2);
                        SpawnFx(PrimitiveType.Cube, _matBoom, (at + Vector3.up + to) * 0.5f, new Vector3(Mathf.Abs(fx.X2 - fx.X), 0.6f, 1.6f), 0.5f, null, 0f);
                        break;
                    }
                }
            }
            _fxSeen.RemoveWhere(f => !_sim.Fx.Contains(f));

            for (int i = _fxObjects.Count - 1; i >= 0; i--)
            {
                var o = _fxObjects[i];
                float k = (now - o.born) / o.life;
                if (k >= 1f || o.t == null)
                {
                    if (o.t != null) Destroy(o.t.gameObject);
                    _fxObjects.RemoveAt(i);
                    continue;
                }
                if (o.to != o.from)
                {
                    var p = Vector3.Lerp(o.from, o.to, k) + Vector3.up * (1.2f * 4f * k * (1f - k));
                    var dir = o.to - o.from;
                    o.t.position = p;
                    if (dir.sqrMagnitude > 1e-6f) o.t.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                }
                if (o.grow > 0f) o.t.localScale = Vector3.one * Mathf.Lerp(0.3f, o.grow, Mathf.Sqrt(k));
            }
        }

        void SpawnFx(PrimitiveType type, Material mat, Vector3 at, Vector3 scale, float life, Vector3? to, float grow)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_fxRoot, false);
            go.transform.position = at;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            _fxObjects.Add((go.transform, Time.unscaledTime, life, at, to ?? at, grow));
        }

        void DrawWeather()
        {
            string w = _sim.Weather;
            _camera.backgroundColor = Color.Lerp(_camera.backgroundColor, w == "rain" ? SkyRain : w == "fog" ? SkyFog : w == "wind" ? SkyWind : SkyClear, 1f - Mathf.Exp(-2f * Time.unscaledDeltaTime));
            var fc = _fog.color;
            fc.a = Mathf.Lerp(fc.a, w == "fog" ? 0.42f : 0f, 1f - Mathf.Exp(-2f * Time.unscaledDeltaTime));
            _fog.color = fc;
            bool rain = w == "rain", wind = w == "wind";
            float tt = Time.unscaledTime;
            for (int i = 0; i < _rain.Count; i++)
            {
                var r = _rain[i];
                bool on = rain || (wind && i < 24);
                if (r.gameObject.activeSelf != on) r.gameObject.SetActive(on);
                if (!on) continue;
                float seed = i * 97.31f;
                float speed = rain ? 900f : 1300f;
                float px = ((seed * 13.7f) % 1920f) - 960f;
                float py = 560f - ((tt * speed + seed * 41f) % 1120f);
                if (wind) { float wx = ((tt * speed + seed * 41f) % 2200f) - 1100f; r.anchoredPosition = new Vector2(wx, (seed * 7.3f % 900f) - 450f); r.sizeDelta = new Vector2(60f, 2f); r.localRotation = Quaternion.identity; }
                else { r.anchoredPosition = new Vector2(px + py * 0.18f, py); r.sizeDelta = new Vector2(2f, 34f); r.localRotation = Quaternion.Euler(0f, 0f, 10f); }
            }
            float fa = Mathf.Clamp01((_flashUntil - Time.unscaledTime) / 0.3f) * 0.75f;
            _flash.color = new Color(1f, 1f, 1f, fa);
        }

        void DrawBubbles()
        {
            foreach (var sp in _sim.Speeches)
            {
                if (_bubbleViews.ContainsKey(sp) || sp.Unit == null || !_figs.ContainsKey(sp.Unit.Id)) continue;
                var panel = UiKit.Panel(_bubbles, "Bubble");
                var text = UiKit.Text(UiKit.Inner(panel), "Text", 17, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                text.text = sp.Text;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.rectTransform.Fill(8, 2, 8, 2);
                panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
                panel.sizeDelta = new Vector2(Mathf.Min(420f, text.preferredWidth + 28f), 34f);
                _bubbleViews[sp] = panel;
            }
            foreach (var kv in _bubbleViews.ToList())
            {
                if (!_sim.Speeches.Contains(kv.Key) || kv.Value == null)
                {
                    if (kv.Value != null) Destroy(kv.Value.gameObject);
                    _bubbleViews.Remove(kv.Key);
                    continue;
                }
                if (!_figs.TryGetValue(kv.Key.Unit.Id, out var f)) continue;
                var screen = _camera.WorldToScreenPoint(f.Root.position + Vector3.up * (f.Height + 1.0f));
                bool inside = RectTransformUtility.ScreenPointToLocalPointInRectangle(_bubbles, new Vector2(screen.x, screen.y), null, out var local);
                kv.Value.gameObject.SetActive(inside && screen.z > 0f);
                kv.Value.anchoredPosition = local + new Vector2(0f, 22f);
            }
        }

        void DrawCards()
        {
            if (_sim.Judgments.Count == _cardCount) return;
            _cardCount = _sim.Judgments.Count;
            UiKit.Clear(_cards);
            var shown = _sim.Judgments.AsEnumerable().Reverse().Where(j => !(j.HasRoll && !j.Ok && (j.Kind == "weather" || j.Kind == "event") && j.Lines.Count <= 1)).Take(5).ToList();
            float y = 0f;
            foreach (var j in shown)
            {
                float h = 34f + j.Lines.Count * 19f + (j.HasRoll ? 26f : j.Result != null ? 20f : 0f);
                var card = UiKit.Image(_cards, "Card", UiTheme.Panel, j.Kind == "event" ? new Color(1f, 0.9f, 0.85f) : j.Kind == "trait" ? new Color(0.92f, 0.92f, 1f) : new Color(0.9f, 0.96f, 1f));
                card.rectTransform.anchorMin = new Vector2(0f, 1f);
                card.rectTransform.anchorMax = new Vector2(1f, 1f);
                card.rectTransform.pivot = new Vector2(0.5f, 1f);
                card.rectTransform.sizeDelta = new Vector2(0f, h);
                card.rectTransform.anchoredPosition = new Vector2(0f, -y);
                var title = UiKit.Text(card.transform, "T", 17, UiTheme.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
                title.text = $"{(int)j.Time / 60}:{(int)j.Time % 60:00}  {j.Title}";
                title.rectTransform.Fill(10, 0, 10, 6);
                var body = UiKit.Text(card.transform, "B", 15, UiTheme.InkMuted, TextAnchor.UpperLeft);
                body.text = string.Join("\n", j.Lines.Select(l => l.label + ": " + l.value));
                body.rectTransform.Fill(18, 0, 10, 30);
                if (j.HasRoll)
                {
                    var bar = UiKit.Bar(card.transform, "Roll", out var fill, out var fillImg);
                    bar.anchorMin = bar.anchorMax = new Vector2(0f, 0f);
                    bar.pivot = new Vector2(0f, 0f);
                    bar.sizeDelta = new Vector2(240f, 12f);
                    bar.anchoredPosition = new Vector2(12f, 9f);
                    UiKit.SetBar(fill, j.Need / 100f);
                    fillImg.color = new Color(0.55f, 0.75f, 0.45f, 0.8f);
                    var mark = UiKit.Image(bar, "Mark", null, UiTheme.Ink, false);
                    mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(j.Roll / 100f), 0.5f);
                    mark.rectTransform.sizeDelta = new Vector2(4f, 20f);
                    var res = UiKit.Text(card.transform, "R", 16, j.Ok ? new Color(0.2f, 0.5f, 0.2f) : new Color(0.6f, 0.2f, 0.15f), TextAnchor.LowerLeft, FontStyle.Bold);
                    res.text = $"d100 {j.Roll} ≤ {j.Need}?  →  {j.Result}";
                    res.rectTransform.Fill(262, 4, 8, 0);
                    res.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
                else if (j.Result != null)
                {
                    var res = UiKit.Text(card.transform, "R", 16, UiTheme.Ink, TextAnchor.LowerLeft, FontStyle.Bold);
                    res.text = "→ " + j.Result;
                    res.rectTransform.Fill(12, 4, 8, 0);
                }
                y += h + 8f;
                if (y > 620f) break;
            }
            _logText.text = string.Join("\n", _sim.Log.Skip(System.Math.Max(0, _sim.Log.Count - 11)));
        }

        void DrawTop()
        {
            int a = _sim.Units.Count(u => u.Side == 0 && u.Alive && !u.Summoned), e = _sim.Units.Count(u => u.Side == 1 && u.Alive && !u.Summoned);
            var w = _cfg.Weather(_sim.Weather);
            _topText.text = $"시험 {_sim.TrialLevel}단계   ·   날씨 {w?.Name ?? _sim.Weather}   ·   {(int)_sim.Time / 60}:{(int)_sim.Time % 60:00} / {(int)_cfg.TimeLimit / 60}:{(int)_cfg.TimeLimit % 60:00}   ·   아군 {a}  vs  적 {e}"
                            + (_paused ? "   ·   일시정지" : _speed > 1 ? $"   ·   {_speed}×" : "");
            if (_logText != null && _cardCount == _sim.Judgments.Count)
                _logText.text = string.Join("\n", _sim.Log.Skip(System.Math.Max(0, _sim.Log.Count - 11)));
        }

        const float UltCamDistance = 7.5f, UltCamPitch = 14f;

        void UpdateCamera()
        {
            float sum = 0f;
            int n = 0;
            foreach (var u in _sim.Units) if (u.Alive) { sum += u.X; n++; }
            float goal = StageOrigin.x + (n > 0 ? sum / n : 20f);
            if (_focusX.HasValue) goal = _focusX.Value; // 대화 중에는 말하는 사람을 비춘다
            var ult = UltimateFocus();
            if (ult.HasValue) // 필살기 컷신: 시전자에게 바짝 당긴다
            {
                float k = 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime);
                _camX = Mathf.Lerp(_camX, ult.Value.x, k);
                _camDist = Mathf.Lerp(_camDist <= 0f ? CamDistance : _camDist, UltCamDistance, k);
                _camPitch = Mathf.Lerp(_camPitch <= 0f ? CamPitch : _camPitch, UltCamPitch, k);
                var r = Quaternion.Euler(_camPitch, CamYaw - 8f, 0f);
                var at = new Vector3(_camX, ult.Value.y + 1.1f, ult.Value.z);
                _camera.transform.SetPositionAndRotation(at - r * Vector3.forward * _camDist, r);
                return;
            }
            goal = Mathf.Clamp(goal, StageOrigin.x + 7f, StageOrigin.x + 33f);
            float dist = _focusX.HasValue ? 15f : _phase == Phase.Strategy ? 32f : CamDistance;
            _camX = Mathf.Lerp(_camX, goal, 1f - Mathf.Exp(-(_focusX.HasValue ? 4f : 1.5f) * Time.unscaledDeltaTime));
            _camDist = Mathf.Lerp(_camDist <= 0f ? CamDistance : _camDist, dist, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime));
            _camPitch = Mathf.Lerp(_camPitch <= 0f ? CamPitch : _camPitch, _focusX.HasValue ? TalkPitch : CamPitch, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime));
            var rot = Quaternion.Euler(_camPitch, CamYaw, 0f);
            var look = new Vector3(_camX, _focusX.HasValue ? 1.2f : 0.6f, StageOrigin.z);
            _camera.transform.SetPositionAndRotation(look - rot * Vector3.forward * _camDist, rot);
        }

        // ───────────────────────── 정산 ─────────────────────────

        IEnumerator ShowResult()
        {
            _result = UiKit.Rect("ResultHolder", _root);
            yield return new WaitForSecondsRealtime(1.5f);
            var report = _state.Settle(_sim);
            Destroy(_result.gameObject);
            _result = UiKit.Panel(_root, "Result");
            _result.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 720f));
            var inner = UiKit.Inner(_result);
            Label(inner, "Title", 46, report.Win ? new Color(0.25f, 0.5f, 0.2f) : new Color(0.6f, 0.2f, 0.15f), FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0, -50), new Vector2(1000, 60),
                report.Win ? "시험 통과!" : "시험 실패");
            Label(inner, "Sub", 20, UiTheme.InkMuted, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0, -98), new Vector2(1000, 30),
                $"{report.Reason} · {Mathf.RoundToInt(report.Duration)}초 · 재앙 {report.Events}번 · 금화 +{report.Gold} (보유 {_state.Gold}) · 다음 시험 {report.NextTrialLevel}단계");
            float y = -150f;
            foreach (var l in report.Lines.Take(16))
            {
                string row = $"{l.Name} ({l.ClassName})   처치 {l.Kills}   경험치 +{l.Xp}   Lv{l.Level}{(l.LevelUp ? "  ▲ 레벨 업" : "")}{(l.Survived ? "" : "   쓰러짐")}{(l.Note.Length > 0 ? "   · " + l.Note : "")}";
                Label(inner, "Row", 17, l.LevelUp ? new Color(0.25f, 0.45f, 0.15f) : UiTheme.Ink, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(50, y), new Vector2(1000, 28), row);
                y -= 30f;
            }
            Btn(inner, "Back", "세팅으로 돌아가기", new Vector2(0.5f, 0f), new Vector2(-140, 46), new Vector2(260, 52), () => StartCoroutine(BackToSetup()), 20);
            Btn(inner, "Again", "같은 편성으로 다음 시험 ▶", new Vector2(0.5f, 0f), new Vector2(160, 46), new Vector2(300, 52), () => StartCoroutine(Rematch()), 20);
        }

        IEnumerator BackToSetup()
        {
            yield return Fade(true, "요새로");
            EndBattleView();
            _result = null;
            ShowSetup();
            yield return Fade(false, null);
        }

        IEnumerator Rematch()
        {
            yield return Fade(true, "시험의 장");
            EndBattleView();
            _result = null;
            UiKit.Clear(_root);
            _sim = _state.CreateBattle();
            BeginBattleView();
            StartTactics();
            yield return Fade(false, null);
        }

        // ───────────────────────── 도우미 ─────────────────────────

        void ClearFigures()
        {
            foreach (var f in _figs.Values) if (f.Root != null) Destroy(f.Root.gameObject);
            _figs.Clear();
            foreach (var b in _bubbleViews.Values) if (b != null) Destroy(b.gameObject);
            _bubbleViews.Clear();
        }

        static Text Label(Transform parent, string name, int size, Color color, FontStyle style, TextAnchor anchor, Vector2 at, Vector2 pos, Vector2 box, string text)
        {
            var t = UiKit.Text(parent, name, size, color, anchor, style);
            t.rectTransform.Place(at, pos, box);
            t.text = text;
            return t;
        }

        static Button Btn(Transform parent, string name, string text, Vector2 at, Vector2 pos, Vector2 box, System.Action onClick, int fontSize = 18)
        {
            var b = UiKit.Button(parent, name, onClick, out var label, fontSize);
            label.text = text;
            ((RectTransform)b.transform).Place(at, pos, box);
            return b;
        }
    }
}
