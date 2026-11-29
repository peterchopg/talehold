using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.View.Main3D;
using Talehold.View.Ui;
using Talehold.View.World3D;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 방법 B "4방향 쿼터뷰 웨이브 방어" 프로토타입 화면 (F10). Talehold 요새 맵(쿼터뷰)을 그대로 무대로 쓴다.
    /// 배치·업그레이드 → 웨이브 시작 → 4방면 자동전투(성벽·성문·성채 체력, 방향 경고, 대사, 판정 카드) → 정산 → 다음 웨이브.
    /// 규칙은 SiegeSim(샌드박스)이 정하고, 이 화면은 읽어 그리기만 한다. 열려 있는 동안 Talehold 시간은 멈추고 주민 인물은 숨긴다.
    /// 수치: StreamingAssets/Proto/siege.json (직업·특성·날씨·재앙·대사는 trial.json).
    /// </summary>
    public sealed partial class SiegeScreen : MonoBehaviour
    {
        static readonly Color AllyBar = new Color(0.45f, 0.8f, 0.4f), EnemyBar = new Color(0.9f, 0.32f, 0.28f);
        static readonly Color WallBar = new Color(0.85f, 0.7f, 0.4f), KeepBar = new Color(0.55f, 0.65f, 0.95f), BarricadeBar = new Color(0.7f, 0.5f, 0.3f), WarnBar = new Color(1f, 0.55f, 0.2f);
        static readonly Color SkeletonTint = new Color(0.85f, 0.85f, 0.8f);
        static readonly string[] PostNames = { "wall", "front", "air", "ambush" };

        SimRunner _runner;
        GameData _data;
        BattleFigures _figures;
        Canvas _hudCanvas;
        Main3DCamera _cam;
        Main3DResidents _residents;
        TrialConfig _cfg;
        SiegeConfig _scfg;
        TrialState _state;
        SiegeSim _sim;

        Canvas _canvas;
        RectTransform _root, _panel, _result, _cards, _bubbles;
        Text _topText, _logText;
        Image _flash, _fog;
        readonly List<RectTransform> _rain = new List<RectTransform>();
        Transform _units, _fxRoot;
        BattleOverlay _overlay;
        bool _wasPaused, _hudWasOn, _residentsWereOn;
        float _accumulator, _flashUntil;
        int _speed = 1, _cardCount = -1;
        bool _paused;
        Vector3 _camBefore;
        readonly Dictionary<int, BattleFigure> _figs = new Dictionary<int, BattleFigure>();
        readonly Dictionary<TrialSpeech, RectTransform> _bubbleViews = new Dictionary<TrialSpeech, RectTransform>();
        readonly HashSet<TrialFx> _fxSeen = new HashSet<TrialFx>();
        readonly HashSet<TrialPopup> _popSeen = new HashSet<TrialPopup>();
        readonly List<(Transform t, float born, float life, Vector3 from, Vector3 to, float grow)> _fxObjects = new List<(Transform, float, float, Vector3, Vector3, float)>();
        Material _matBoom, _matHeal, _matDark, _matRoots, _matBolt, _matArrow, _matSummon, _matTrap, _matFizzle, _matChip;

        public bool Open { get; private set; }
        public bool InWave => _sim != null && !_sim.Over;

        public void Build(SimRunner runner, BattleFigures figures, Main3DCamera cam, Main3DResidents residents, Canvas hudCanvas, TrialConfig sharedConfig, int rendererIndex = -1)
        {
            _rendererIndex = rendererIndex;
            _runner = runner;
            _data = runner.Data;
            _figures = figures;
            _cam = cam;
            _residents = residents;
            _hudCanvas = hudCanvas;
            _cfg = sharedConfig ?? TrialConfig.CreateDefault();
            _scfg = LoadSiegeConfig();

            _units = new GameObject("Siege Units").transform;
            _units.SetParent(transform, false);
            _fxRoot = new GameObject("Siege Fx").transform;
            _fxRoot.SetParent(transform, false);

            _overlay = new GameObject("Siege Overlay").AddComponent<BattleOverlay>();
            _overlay.transform.SetParent(transform, false);
            _overlay.Build(32300);
            _overlay.Camera = cam.Camera;
            _overlay.Visible = false;

            var go = new GameObject("Siege Canvas", typeof(RectTransform));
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
            _matChip = figures.Solid(new Color(0.55f, 0.5f, 0.45f));
        }

        static SiegeConfig LoadSiegeConfig()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Proto", "siege.json");
            try
            {
                if (File.Exists(path)) return JsonData.LoadFile<SiegeConfig>(path);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Siege] 설정을 읽지 못해 기본값을 씁니다: " + e.Message);
            }
            return new SiegeConfig();
        }

        // ───────────────────────── 열기·닫기 ─────────────────────────

        public void Toggle()
        {
            if (Open) { if (!InWave) Close(); }
            else Show();
        }

        void Show()
        {
            var world = _runner.World;
            if (world == null) return;
            if (_state == null)
            {
                _state = TrialState.FromWorld(world, _cfg);
                _state.SCfg = _scfg;
                _state.AutoAssignSiege();
            }
            Open = true;
            _wasPaused = _runner.Paused;
            _runner.Paused = true;
            _hudWasOn = _hudCanvas != null && _hudCanvas.enabled;
            if (_hudCanvas != null) _hudCanvas.enabled = false;
            _residentsWereOn = _residents != null && _residents.gameObject.activeSelf;
            if (_residents != null) _residents.gameObject.SetActive(false);
            _camBefore = _cam.Target;
            _canvas.enabled = true;
            _overlay.Visible = true;
            FocusKeep(0.8f);
            ShowSetup();
        }

        void Close()
        {
            EndWave();
            Open = false;
            _canvas.enabled = false;
            UiKit.Clear(_root);
            _overlay.Clear();
            _overlay.Visible = false;
            _runner.Paused = _wasPaused;
            if (_hudCanvas != null) _hudCanvas.enabled = _hudWasOn;
            if (_residents != null) _residents.gameObject.SetActive(_residentsWereOn);
            _cam.Target = _camBefore;
        }

        void FocusKeep(float zoom)
        {
            var map = _runner.World.Map.Def;
            var c = BattleFronts.KeepCenter(map);
            _cam.Target = World3dPlan.ToWorld(c.X, c.Y);
            _cam.SetZoom01(zoom);
        }

        void Focus(SiegeSector s)
        {
            _cam.Target = World3dPlan.ToWorld(s.WallX + s.OutX * 3f, s.WallZ + s.OutZ * 3f);
            _cam.SetZoom01(0.3f);
        }

        // ───────────────────────── 배치·업그레이드 ─────────────────────────

        string SectorName(int i)
        {
            if (i < 0) return "대기";
            var fronts = BattleFronts.Build(_runner.World.Map.Def);
            if (i >= fronts.Count) return "?";
            var f = fronts[i];
            string dir = f.Approach == "north" ? "북" : f.Approach == "south" ? "남" : f.Approach == "west" ? "서" : f.Approach == "east" ? "동" : f.Approach;
            var zone = _runner.World.Map.Def.Zones.Find(z => z.Id == f.Zone);
            return dir + (zone != null && zone.Kind == ZoneKinds.Gate ? "쪽 성문" : "벽");
        }

        static string PostName(string post) => post switch { "wall" => "성벽 위", "front" => "전열", "air" => "공중", "ambush" => "매복", _ => post };

        void ShowSetup()
        {
            UiKit.Clear(_root);
            _overlay.Clear();
            var s = _state;
            _panel = UiKit.Panel(_root, "Setup");
            _panel.Place(new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(820f, 1020f));
            var inner = UiKit.Inner(_panel);
            float x = 24f, y = -30f;
            Label(inner, "Title", 30, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(560, 44), $"4방향 방어 — 웨이브 {s.Wave}");
            Btn(inner, "Close", "닫기 (F10)", new Vector2(1, 1), new Vector2(-20, y), new Vector2(150, 40), Close, 16);
            y -= 46f;
            float keep = s.KeepHp <= 0f ? _scfg.KeepHp : s.KeepHp;
            Label(inner, "Status", 19, UiTheme.InkMuted, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(780, 30),
                $"금화 {s.Gold}   ·   성채 {Mathf.RoundToInt(keep)}/{Mathf.RoundToInt(_scfg.KeepHp)}   ·   성벽 Lv {s.WallLevel} (체력 {Mathf.RoundToInt(_scfg.WallHpBase + _scfg.WallHpPerLevel * (s.WallLevel - 1))})");
            y -= 42f;
            Btn(inner, "Wall", s.WallLevel < _scfg.MaxWallLevel ? $"성벽 강화 ({s.WallCost})" : "성벽 최대", new Vector2(0, 1), new Vector2(x, y), new Vector2(240, 40), () => { if (s.UpgradeWall()) ShowSetup(); }, 16);
            Btn(inner, "Keep", $"성채 수리 ({_scfg.KeepRepairCost})", new Vector2(0, 1), new Vector2(x + 250, y), new Vector2(240, 40), () => { if (s.RepairKeep()) ShowSetup(); }, 16);
            Btn(inner, "Auto", "자동 배치", new Vector2(0, 1), new Vector2(x + 500, y), new Vector2(240, 40), () => { s.AutoAssignSiege(); ShowSetup(); }, 16);
            y -= 54f;

            Label(inner, "SecTitle", 20, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(780, 30), "방면별 방어시설 (누르면 설치)");
            y -= 36f;
            for (int i = 0; i < 4; i++)
            {
                int k = i;
                int n = s.Members.Count(m => m.Sector == i);
                Label(inner, "Sec" + i, 17, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(170, 36), $"{SectorName(i)} ({n}명)");
                Toggle(inner, "Tower" + i, $"망루 {_scfg.TowerCost}", s.Towers[i], new Vector2(x + 175, y), () => { if (s.Buy(s.Towers, k, _scfg.TowerCost)) ShowSetup(); });
                Toggle(inner, "Barr" + i, $"바리케이드 {_scfg.BarricadeCost}", s.Barricades[i], new Vector2(x + 375, y), () => { if (s.Buy(s.Barricades, k, _scfg.BarricadeCost)) ShowSetup(); });
                Toggle(inner, "Trap" + i, $"함정 {_scfg.TrapCost}", s.TrapsOwned[i], new Vector2(x + 575, y), () => { if (s.Buy(s.TrapsOwned, k, _scfg.TrapCost)) ShowSetup(); });
                y -= 42f;
            }
            y -= 10f;
            Label(inner, "MemTitle", 20, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(780, 30), "배치 — 이름: 방면 바꾸기 · [자리]: 성벽 위/전열/공중/매복 · [직업]");
            y -= 36f;
            foreach (var m in s.Members.OrderBy(m => m.Sector < 0 ? 9 : m.Sector).ThenBy(m => m.Key).Take(14))
            {
                var mm = m;
                var cls = _cfg.Class(m.ClassId);
                string variant = m.Variant == "mage" ? "마법사" : m.Variant == "archer" ? "궁수" : m.Variant == "dragon" ? "드래곤 나이트" : m.Variant == "lance" ? "창기병" : cls.Name;
                string traits = m.Traits.Count == 0 ? "" : "  · " + string.Join(", ", m.Traits.Select(_cfg.TraitName));
                Btn(inner, "M" + m.Key, $"[{SectorName(m.Sector)}{(m.Sector >= 0 ? " · " + PostName(m.Post ?? s.DefaultPost(m)) : "")}]  {m.Name} · {variant} Lv{m.Level}{traits}",
                    new Vector2(0, 1), new Vector2(x, y), new Vector2(600, 34), () => { s.CycleSector(mm); ShowSetup(); }, 14);
                Btn(inner, "P" + m.Key, "자리", new Vector2(0, 1), new Vector2(x + 606, y), new Vector2(76, 34), () => { s.CyclePost(mm); ShowSetup(); }, 14);
                Btn(inner, "C" + m.Key, "직업", new Vector2(0, 1), new Vector2(x + 688, y), new Vector2(76, 34), () => { s.CycleClass(mm); mm.Post = s.DefaultPost(mm); ShowSetup(); }, 14);
                y -= 38f;
            }
            y -= 6f;
            Label(inner, "RecTitle", 17, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, y), new Vector2(780, 26), $"의용병 모집 ({_cfg.RecruitCost})");
            y -= 30f;
            for (int i = 0; i < _cfg.Classes.Count; i++)
            {
                var c = _cfg.Classes[i];
                Btn(inner, "R" + c.Id, c.Name, new Vector2(0, 1), new Vector2(x + (i % 6) * 128f, y - (i / 6) * 34f), new Vector2(124, 30),
                    () => { var r = s.Recruit(c.Id); if (r != null) { r.Sector = s.Members.Count % 4; r.Post = s.DefaultPost(r); ShowSetup(); } }, 13);
            }
            bool any = s.Members.Any(m => m.Sector >= 0);
            var go = Btn(inner, "Go", any ? $"웨이브 {s.Wave} 시작  ▶" : "방면에 한 명 이상 배치", new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(360, 56), () => { if (any) StartWave(); }, 21);
            if (any) { var img = go.GetComponent<Image>(); if (img != null) img.color = UiTheme.GoldLight; }
        }

        void Toggle(Transform parent, string name, string text, bool on, Vector2 pos, System.Action click)
        {
            var b = Btn(parent, name, (on ? "● " : "○ ") + text, new Vector2(0, 1), pos, new Vector2(194, 36), on ? null : click, 14);
            var img = b.GetComponent<Image>();
            if (img != null && on) img.color = UiTheme.GoldLight;
        }

        /// <summary>배치 화면: 방면마다 배치 인원과 시설을 맵 위에 표시한다.</summary>
        void DrawSetupMarkers()
        {
            var map = _runner.World.Map.Def;
            var fronts = BattleFronts.Build(map);
            _overlay.BeginFrame();
            for (int i = 0; i < fronts.Count; i++)
            {
                var f = fronts[i];
                var members = _state.Members.Where(m => m.Sector == i).ToList();
                string posts = string.Join(" · ", PostNames.Select(p => (p, members.Count(m => (m.Post ?? _state.DefaultPost(m)) == p))).Where(t => t.Item2 > 0).Select(t => PostName(t.p) + " " + t.Item2));
                string build = (_state.Towers[i] ? " 망루" : "") + (_state.Barricades[i] ? " 바리케이드" : "") + (_state.TrapsOwned[i] ? " 함정" : "");
                _overlay.Bar("sec" + i, World3dPlan.ToWorld(f.Wall.X, f.Wall.Y, 3f), members.Count / 4f, AllyBar, $"{SectorName(i)}: {members.Count}명 {posts}{build}");
            }
            _overlay.EndFrame();
        }

        // ───────────────────────── 웨이브 ─────────────────────────

        void StartWave()
        {
            UiKit.Clear(_root);
            _overlay.Clear();
            _sim = _state.CreateSiege(_runner.World.Map.Def);
            _accumulator = 0f;
            _speed = 1;
            _paused = false;
            _cardCount = -1;
            ClearFigures();
            BuildWaveUi();
            FocusKeep(0.75f);
        }

        void EndWave()
        {
            EndFronts();
            _sim = null;
            ClearFigures();
            foreach (var f in _fxObjects) if (f.t != null) Destroy(f.t.gameObject);
            _fxObjects.Clear();
            _fxSeen.Clear();
            _popSeen.Clear();
            _rain.Clear();
            _result = null;
        }

        void BuildWaveUi()
        {
            var layer = UiKit.Rect("Weather", _root);
            layer.Fill();
            _fog = UiKit.Image(layer, "Fog", null, new Color(0.85f, 0.86f, 0.88f, 0f), false);
            _fog.rectTransform.Fill();
            for (int i = 0; i < 70; i++)
            {
                var r = UiKit.Image(layer, "Rain", null, new Color(0.8f, 0.85f, 0.95f, 0.5f), false).rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
                r.sizeDelta = new Vector2(2f, 34f);
                r.gameObject.SetActive(false);
                _rain.Add(r);
            }
            _flash = UiKit.Image(layer, "Flash", null, new Color(1f, 1f, 1f, 0f), false);
            _flash.rectTransform.Fill();
            _bubbles = UiKit.Rect("Bubbles", _root);
            _bubbles.Fill();

            var top = UiKit.Panel(_root, "Top");
            top.Place(new Vector2(0.5f, 1f), new Vector2(-200f, -20f), new Vector2(1180f, 56f));
            _topText = UiKit.Text(UiKit.Inner(top), "Text", 20, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _topText.rectTransform.Fill(10, 2, 10, 2);
            float bx = 410f;
            foreach (var sp in new[] { 1, 2, 4 })
            {
                int v = sp;
                Btn(_root, "Speed" + v, v + "×", new Vector2(0.5f, 1f), new Vector2(bx, -20f), new Vector2(60f, 44f), () => { _speed = v; _paused = false; }, 17);
                bx += 66f;
            }
            Btn(_root, "Pause", "Ⅱ", new Vector2(0.5f, 1f), new Vector2(bx, -20f), new Vector2(52f, 44f), () => _paused = !_paused, 17);

            Btn(_root, "ForceWeather", "날씨 바꾸기", new Vector2(0f, 1f), new Vector2(20f, -90f), new Vector2(170f, 40f), () => _sim?.RollWeather(true), 15);
            Btn(_root, "ForceEvent", "재앙 일으키기", new Vector2(0f, 1f), new Vector2(20f, -136f), new Vector2(170f, 40f), () => _sim?.RollEvent(_cfg.Events[Mathf.FloorToInt(Time.unscaledTime * 7f) % _cfg.Events.Count].Id), 15);
            float fy = -190f;
            for (int i = 0; i < _sim.Sectors.Count; i++)
            {
                var sec = _sim.Sectors[i];
                int k = i;
                Btn(_root, "Focus" + i, $"{i + 1} {sec.Name} 자세히", new Vector2(0f, 1f), new Vector2(20f, fy), new Vector2(190f, 38f), () => OpenDetail(k), 15);
                fy -= 44f;
            }
            Btn(_root, "FocusKeep", "전황판 · 성채 보기", new Vector2(0f, 1f), new Vector2(20f, fy), new Vector2(190f, 38f), () => { CloseDetail(); FocusKeep(0.6f); }, 15);

            var cardsPanel = UiKit.Panel(_root, "Cards");
            cardsPanel.Place(new Vector2(1f, 1f), new Vector2(-20f, -90f), new Vector2(460f, 560f));
            _cardsPanel = cardsPanel;
            var ci = UiKit.Inner(cardsPanel);
            var ct = UiKit.Text(ci, "Title", 19, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            ct.text = "판정 기록 — 날씨 + 특성 + 확률";
            ct.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(430f, 30f));
            _cards = UiKit.Rect("List", ci);
            _cards.Fill(10, 10, 10, 44);

            var logPanel = UiKit.Panel(_root, "Log");
            logPanel.Place(new Vector2(0f, 0f), new Vector2(20f, 20f), new Vector2(520f, 318f));
            _logPanel = logPanel;
            _logText = UiKit.Text(UiKit.Inner(logPanel), "Text", 15, UiTheme.Ink, TextAnchor.LowerLeft);
            _logText.rectTransform.Fill(14, 10, 14, 10);
            BuildFronts();
        }

        void Update()
        {
            if (!Open) return;
            _runner.Paused = true; // Talehold 시간 단축키(스페이스)가 눌려도 샌드박스 중에는 멈춰 둔다
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && _sim == null) Close();
            if (_sim == null)
            {
                DrawSetupMarkers();
                return;
            }
            if (!_sim.Over && !_paused)
            {
                _accumulator += Time.unscaledDeltaTime * _speed;
                int steps = 0;
                while (_accumulator >= _cfg.StepSeconds && steps++ < 40)
                {
                    _sim.Step();
                    _accumulator -= _cfg.StepSeconds;
                    if (_sim.Over) break;
                }
            }
            float alpha = _paused || _sim.Over ? 1f : Mathf.Clamp01(_accumulator / _cfg.StepSeconds);
            DrawUnits(alpha);
            DrawFx();
            DrawWeather();
            DrawBubbles();
            DrawCards();
            DrawTop();
            UpdateFronts();
            if (_sim.Over && _result == null) StartCoroutine(ShowResult());
        }

        Vector3 WorldOf(TrialUnit u, float alpha) => World3dPlan.ToWorld(Mathf.Lerp(u.PrevX, u.X, alpha), Mathf.Lerp(u.PrevZ, u.Z, alpha), u.Y);
        static Vector3 W(float x, float z, float y = 0f) => World3dPlan.ToWorld(x, z, y);

        void DrawUnits(float alpha)
        {
            float t = _sim.Time;
            foreach (var u in _sim.Units)
            {
                if (!_figs.TryGetValue(u.Id, out var f))
                {
                    if (u.Fled) continue;
                    var member = _state.MemberOf(u);
                    string model = u.Model;
                    float height = 1.7f;
                    if (member != null && member.ArchetypeId != null) { model = _figures.ResidentModel(member.ArchetypeId, member.RaceId); height = _figures.HeightOf(member.ArchetypeId); }
                    if (u.Summoned) height = 1.35f;
                    f = _figures.CreateModel(_units, "Siege_" + u.Id, model, height, u.Side == 1 && !u.Summoned, u.Summoned ? SkeletonTint : (Color?)null);
                    _figs[u.Id] = f;
                }
                if (u.Fled) { if (f.Root.gameObject.activeSelf) f.Root.gameObject.SetActive(false); continue; }
                var p = WorldOf(u, alpha);
                f.Root.position = p;
                float dx = u.X - u.PrevX, dz = u.Z - u.PrevZ;
                bool walking = dx * dx + dz * dz > 1e-7f && !u.Down;
                Vector3 facing = Vector3.zero;
                if (u.Target != null && u.Target.Alive && !walking) facing = W(u.Target.X, u.Target.Z) - W(u.X, u.Z);
                else if (walking) facing = W(u.X, u.Z) - W(u.PrevX, u.PrevZ);
                else if (u.SiegeTarget != null && u.Sector >= 0) { var sec = _sim.Sectors[u.Sector]; facing = W(sec.WallX, sec.WallZ) - W(u.X, u.Z); }
                else if (u.Side == 0 && u.Sector >= 0) { var sec = _sim.Sectors[u.Sector]; facing = W(sec.WallX + sec.OutX, sec.WallZ + sec.OutZ) - W(sec.WallX, sec.WallZ); }
                facing.y = 0f;
                if (facing.sqrMagnitude > 1e-6f)
                    f.Root.rotation = Quaternion.Slerp(f.Root.rotation, Quaternion.LookRotation(facing.normalized, Vector3.up), 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
                string motion = u.Down ? "fall"
                    : t < u.StunUntil ? "hurt"
                    : t - u.LastAttackTime < 0.4f ? "attack"
                    : u.Fleeing ? "run"
                    : walking ? (u.Dashing ? "run" : "walk")
                    : t < u.ConfuseUntil ? "fidget"
                    : u.Raging || t < u.FrenzyUntil ? "shout"
                    : "guard";
                _figures.Play(f, motion);
            }

            foreach (var pop in _sim.Popups)
            {
                if (!_popSeen.Add(pop) || pop.Unit == null || !_figs.TryGetValue(pop.Unit.Id, out var pf)) continue;
                var head = pf.Root.position + Vector3.up * (pf.Height + 0.4f);
                Color c = pop.Kind == "heal" ? new Color(0.5f, 1f, 0.5f) : pop.Kind == "miss" ? new Color(0.8f, 0.8f, 0.8f) : pop.Kind == "crit" ? new Color(1f, 0.85f, 0.2f)
                    : pop.Kind == "info" ? new Color(0.7f, 0.85f, 1f) : pop.Unit.Side == 0 ? new Color(1f, 0.45f, 0.4f) : Color.white;
                _overlay.Popup(head, pop.Text, c, pop.Kind == "crit" || pop.Kind == "info" ? 24 : 20);
            }
            _popSeen.RemoveWhere(p => !_sim.Popups.Contains(p));

            _overlay.BeginFrame();
            foreach (var u in _sim.Units)
            {
                if (!u.Alive || !_figs.TryGetValue(u.Id, out var f)) continue;
                string tag = u.Raging ? " [광폭]" : u.Fleeing ? " [도주]" : _sim.Time < u.ConfuseUntil ? " [혼란]" : _sim.Time < u.ChargedUntil ? " [충전]" : _sim.Time < u.RootUntil ? " [묶임]" : u.Stealth ? " [은신]" : _sim.Time < u.FrenzyUntil ? " [광기]" : "";
                string label = u.Summoned ? null : u.Side == 0 ? u.Name + tag : (tag.Length > 0 ? u.Name + tag : null);
                _overlay.Bar("u" + u.Id, f.Root.position + Vector3.up * (f.Height + 0.15f), u.HpRatio, u.Side == 0 ? AllyBar : EnemyBar, label);
            }
            foreach (var s in _sim.Sectors)
            {
                _overlay.Bar("wall" + s.Index, W(s.WallX, s.WallZ, 3.2f), s.WallHp / Mathf.Max(1f, s.WallMax), s.Breached ? EnemyBar : WallBar,
                    s.Breached ? $"{s.Name} 붕괴!" : $"{s.Name} {Mathf.RoundToInt(s.WallHp)}/{Mathf.RoundToInt(s.WallMax)}");
                if (s.Barricade) { var (bx, bz) = s.At(2.5f, 0f); _overlay.Bar("barr" + s.Index, W(bx, bz, 1.5f), s.BarricadeHp / Mathf.Max(1f, _scfg.BarricadeHp), BarricadeBar, "바리케이드"); }
                int incoming = _sim.Units.Count(u => u.Side == 1 && u.Alive && u.Sector == s.Index && !u.Summoned);
                int remaining = s.Planned - s.Spawned;
                if (incoming + remaining > 0)
                    _overlay.Bar("warn" + s.Index, W(s.SpawnX - s.OutX * 2f, s.SpawnZ - s.OutZ * 2f, 2f), Mathf.Clamp01((incoming + remaining) / 8f), WarnBar,
                        $"▶ {s.Name} 침공 {incoming}" + (remaining > 0 ? $" (+{remaining} 대기)" : ""));
            }
            _overlay.Bar("keep", W(_sim.KeepX, _sim.KeepZ, 7f), _sim.KeepHp / Mathf.Max(1f, _sim.KeepMax), KeepBar, $"성채 {Mathf.RoundToInt(_sim.KeepHp)}/{Mathf.RoundToInt(_sim.KeepMax)}");
            _overlay.EndFrame();
        }

        void DrawFx()
        {
            float now = Time.unscaledTime;
            foreach (var fx in _sim.Fx)
            {
                if (!_fxSeen.Add(fx)) continue;
                var at = W(fx.X, fx.Z);
                switch (fx.Kind)
                {
                    case "bolt": SpawnFx(PrimitiveType.Cube, _matBolt, at + Vector3.up * 6f, new Vector3(0.25f, 12f, 0.25f), 0.3f, null, 0f); _flashUntil = now + 0.25f; break;
                    case "flash": _flashUntil = now + 0.35f; break;
                    case "boom": SpawnFx(PrimitiveType.Sphere, _matBoom, at + Vector3.up * 0.6f, Vector3.one * 0.3f, 0.45f, null, Mathf.Max(1f, fx.Radius * 2f)); break;
                    case "fizzle": SpawnFx(PrimitiveType.Sphere, _matFizzle, at + Vector3.up * 0.6f, Vector3.one * 0.3f, 0.5f, null, 0.8f); break;
                    case "heal": SpawnFx(PrimitiveType.Cylinder, _matHeal, at + Vector3.up * 0.05f, new Vector3(Mathf.Max(0.8f, fx.Radius * 0.6f), 0.02f, Mathf.Max(0.8f, fx.Radius * 0.6f)), 0.6f, null, 0f); break;
                    case "hole": SpawnFx(PrimitiveType.Cylinder, _matDark, at + Vector3.up * 0.03f, new Vector3(fx.Radius * 2f, 0.02f, fx.Radius * 2f), 3.5f, null, 0f); break;
                    case "roots": SpawnFx(PrimitiveType.Cylinder, _matRoots, at + Vector3.up * 0.03f, new Vector3(fx.Radius * 2f, 0.05f, fx.Radius * 2f), 2.5f, null, 0f); break;
                    case "trap": SpawnFx(PrimitiveType.Cube, _matTrap, at + Vector3.up * 0.1f, new Vector3(0.5f, 0.15f, 0.5f), 1.2f, null, 0f); break;
                    case "summon": SpawnFx(PrimitiveType.Sphere, _matSummon, at + Vector3.up * 0.6f, Vector3.one * 0.4f, 0.6f, null, 1.6f); break;
                    case "chip": SpawnFx(PrimitiveType.Cube, _matChip, at + Vector3.up * 1.2f, Vector3.one * 0.18f, 0.35f, at + Vector3.up * 0.2f + new Vector3(0.4f, 0f, 0.3f), 0f); break;
                    case "arrow": SpawnFx(PrimitiveType.Cube, _matArrow, at + Vector3.up * 1.4f, new Vector3(0.05f, 0.05f, 0.6f), 0.3f, W(fx.X2, fx.Z2, 1.1f), 0f); break;
                    case "breath":
                        var to = W(fx.X2, fx.Z2, 1f);
                        var go = SpawnFx(PrimitiveType.Cube, _matBoom, (at + Vector3.up + to) * 0.5f, new Vector3(1.4f, 0.6f, Vector3.Distance(at, to)), 0.5f, null, 0f);
                        if ((to - at).sqrMagnitude > 1e-4f) go.rotation = Quaternion.LookRotation((to - at).normalized, Vector3.up);
                        break;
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
                    var p = Vector3.Lerp(o.from, o.to, k) + Vector3.up * (1.5f * 4f * k * (1f - k));
                    var dir = o.to - o.from;
                    o.t.position = p;
                    if (dir.sqrMagnitude > 1e-6f) o.t.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                }
                if (o.grow > 0f) o.t.localScale = Vector3.one * Mathf.Lerp(0.3f, o.grow, Mathf.Sqrt(k));
            }
        }

        Transform SpawnFx(PrimitiveType type, Material mat, Vector3 at, Vector3 scale, float life, Vector3? to, float grow)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_fxRoot, false);
            go.transform.position = at;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            _fxObjects.Add((go.transform, Time.unscaledTime, life, at, to ?? at, grow));
            return go.transform;
        }

        void DrawWeather()
        {
            string w = _sim.Weather;
            var fc = _fog.color;
            fc.a = Mathf.Lerp(fc.a, w == "fog" ? 0.38f : w == "rain" ? 0.12f : 0f, 1f - Mathf.Exp(-2f * Time.unscaledDeltaTime));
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
                if (wind) { float wx = ((tt * speed + seed * 41f) % 2200f) - 1100f; r.anchoredPosition = new Vector2(wx, (seed * 7.3f % 900f) - 450f); r.sizeDelta = new Vector2(60f, 2f); r.localRotation = Quaternion.identity; }
                else
                {
                    float px = ((seed * 13.7f) % 1920f) - 960f;
                    float py = 560f - ((tt * speed + seed * 41f) % 1120f);
                    r.anchoredPosition = new Vector2(px + py * 0.18f, py);
                    r.sizeDelta = new Vector2(2f, 34f);
                    r.localRotation = Quaternion.Euler(0f, 0f, 10f);
                }
            }
            _flash.color = new Color(1f, 1f, 1f, Mathf.Clamp01((_flashUntil - Time.unscaledTime) / 0.3f) * 0.7f);
        }

        void DrawBubbles()
        {
            foreach (var sp in _sim.Speeches)
            {
                if (_bubbleViews.ContainsKey(sp) || sp.Unit == null || !_figs.ContainsKey(sp.Unit.Id)) continue;
                var panel = UiKit.Panel(_bubbles, "Bubble");
                var text = UiKit.Text(UiKit.Inner(panel), "Text", 16, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                text.text = sp.Unit.Name + ": " + sp.Text;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.rectTransform.Fill(8, 2, 8, 2);
                panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
                panel.sizeDelta = new Vector2(Mathf.Min(460f, text.preferredWidth + 28f), 32f);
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
                var screen = ActiveCamera.WorldToScreenPoint(f.Root.position + Vector3.up * (f.Height + 1.0f));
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
                float h = 34f + Mathf.Min(j.Lines.Count, 8) * 19f + (j.HasRoll ? 26f : j.Result != null ? 20f : 0f);
                var card = UiKit.Image(_cards, "Card", UiTheme.Panel, j.Kind == "event" ? new Color(1f, 0.9f, 0.85f) : j.Kind == "trait" ? new Color(0.92f, 0.92f, 1f) : new Color(0.9f, 0.96f, 1f));
                card.rectTransform.anchorMin = new Vector2(0f, 1f);
                card.rectTransform.anchorMax = new Vector2(1f, 1f);
                card.rectTransform.pivot = new Vector2(0.5f, 1f);
                card.rectTransform.sizeDelta = new Vector2(0f, h);
                card.rectTransform.anchoredPosition = new Vector2(0f, -y);
                var title = UiKit.Text(card.transform, "T", 16, UiTheme.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
                title.text = $"{(int)j.Time / 60}:{(int)j.Time % 60:00}  {j.Title}";
                title.rectTransform.Fill(10, 0, 10, 6);
                var body = UiKit.Text(card.transform, "B", 14, UiTheme.InkMuted, TextAnchor.UpperLeft);
                body.text = string.Join("\n", j.Lines.Take(8).Select(l => l.label + ": " + l.value));
                body.rectTransform.Fill(18, 0, 10, 30);
                if (j.HasRoll)
                {
                    var bar = UiKit.Bar(card.transform, "Roll", out var fill, out var fillImg);
                    bar.anchorMin = bar.anchorMax = new Vector2(0f, 0f);
                    bar.pivot = new Vector2(0f, 0f);
                    bar.sizeDelta = new Vector2(220f, 12f);
                    bar.anchoredPosition = new Vector2(12f, 9f);
                    UiKit.SetBar(fill, j.Need / 100f);
                    fillImg.color = new Color(0.55f, 0.75f, 0.45f, 0.8f);
                    var mark = UiKit.Image(bar, "Mark", null, UiTheme.Ink, false);
                    mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(j.Roll / 100f), 0.5f);
                    mark.rectTransform.sizeDelta = new Vector2(4f, 20f);
                    var res = UiKit.Text(card.transform, "R", 15, j.Ok ? new Color(0.2f, 0.5f, 0.2f) : new Color(0.6f, 0.2f, 0.15f), TextAnchor.LowerLeft, FontStyle.Bold);
                    res.text = $"d100 {j.Roll} ≤ {j.Need}?  →  {j.Result}";
                    res.rectTransform.Fill(240, 4, 8, 0);
                    res.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
                else if (j.Result != null)
                {
                    var res = UiKit.Text(card.transform, "R", 15, UiTheme.Ink, TextAnchor.LowerLeft, FontStyle.Bold);
                    res.text = "→ " + j.Result;
                    res.rectTransform.Fill(12, 4, 8, 0);
                }
                y += h + 8f;
                if (y > 620f) break;
            }
        }

        void DrawTop()
        {
            int enemies = _sim.Units.Count(u => u.Side == 1 && u.Alive && !u.Summoned) + _sim.PendingCount;
            int allies = _sim.Units.Count(u => u.Side == 0 && u.Alive && !u.Summoned);
            var w = _cfg.Weather(_sim.Weather);
            _topText.text = $"웨이브 {_sim.Wave}   ·   날씨 {w?.Name ?? _sim.Weather}   ·   {(int)_sim.Time / 60}:{(int)_sim.Time % 60:00}   ·   남은 적 {enemies}/{_sim.TotalPlanned}   ·   아군 {allies}   ·   성채 {Mathf.RoundToInt(_sim.KeepHp)}"
                            + (_paused ? "   ·   일시정지" : _speed > 1 ? $"   ·   {_speed}×" : "");
            _logText.text = string.Join("\n", _sim.Log.Skip(System.Math.Max(0, _sim.Log.Count - 10)));
        }

        // ───────────────────────── 정산 ─────────────────────────

        IEnumerator ShowResult()
        {
            _result = UiKit.Rect("ResultHolder", _root);
            yield return new WaitForSecondsRealtime(1.5f);
            CloseDetail();
            if (_overview != null) _overview.gameObject.SetActive(false);
            foreach (var v in _fronts) if (v.Cam != null) v.Cam.enabled = false;
            var sim = _sim;
            int wave = sim.Wave;
            var walls = string.Join(" · ", sim.Sectors.Select(s => s.Breached ? s.Name + " 붕괴" : $"{s.Name} {Mathf.RoundToInt(s.WallHp)}"));
            var report = _state.SettleSiege(sim);
            Destroy(_result.gameObject);
            _result = UiKit.Panel(_root, "Result");
            _result.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 720f));
            var inner = UiKit.Inner(_result);
            Label(inner, "Title", 44, report.Win ? new Color(0.25f, 0.5f, 0.2f) : new Color(0.6f, 0.2f, 0.15f), FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0, -24), new Vector2(1000, 60),
                report.Win ? $"웨이브 {wave} 방어 성공!" : $"웨이브 {wave} — 성채 함락");
            Label(inner, "Sub", 19, UiTheme.InkMuted, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0, -88), new Vector2(1040, 30),
                $"{report.Reason} · {Mathf.RoundToInt(report.Duration)}초 · 처치 {sim.Kills} · 재앙 {report.Events}번 · 금화 +{report.Gold} (보유 {_state.Gold})");
            Label(inner, "Walls", 17, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0, -120), new Vector2(1040, 26),
                $"성벽: {walls} · 성채 {Mathf.RoundToInt(sim.KeepHp)}/{Mathf.RoundToInt(sim.KeepMax)}" + (report.Win ? "" : " · 성채를 다시 세우고 같은 웨이브에 다시 도전"));
            float y = -160f;
            foreach (var l in report.Lines.Take(16))
            {
                string row = $"{l.Name} ({l.ClassName})   처치 {l.Kills}   경험치 +{l.Xp}   Lv{l.Level}{(l.LevelUp ? "  ▲ 레벨 업" : "")}{(l.Survived ? "" : "   쓰러짐")}{(l.Note.Length > 0 ? "   · " + l.Note : "")}";
                Label(inner, "Row", 16, l.LevelUp ? new Color(0.25f, 0.45f, 0.15f) : UiTheme.Ink, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(50, y), new Vector2(1000, 26), row);
                y -= 28f;
            }
            Btn(inner, "Next", report.Win ? $"웨이브 {_state.Wave} 준비 ▶" : "재정비 ▶", new Vector2(0.5f, 0f), new Vector2(0, 40), new Vector2(320, 54), () =>
            {
                EndWave();
                FocusKeep(0.8f);
                ShowSetup();
            }, 20);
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
