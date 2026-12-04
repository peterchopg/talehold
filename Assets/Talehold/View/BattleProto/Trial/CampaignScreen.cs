using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.View.Main3D;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using Talehold.View.World3D;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 부대 지도전 프로토타입 (F5, 유니콘 오버로드식). 요새 지도 위에 주요 인물이 이끄는 부대가 말처럼 서고 움직인다.
    /// 아군·적 부대가 붙으면 그 자리에 "⚔ 교전 중"이 뜨고, 모든 교전이 동시에 자동으로 진행된다.
    /// 새 교전이 벌어지면 시험의 장처럼 별개의 횡스크롤 전투 화면으로 바로 넘어가고, 끝나면 다음 교전으로 이어진다(Tab으로 지도).
    /// 규칙은 CampaignMapSim(지도)·TrialSim(교전)이 정하고, 이 화면은 그리기만 한다. 수치: StreamingAssets/Proto/campaign.json.
    /// </summary>
    public sealed class CampaignScreen : MonoBehaviour
    {
        static readonly Color AllyBar = new Color(0.45f, 0.8f, 0.4f), EnemyBar = new Color(0.9f, 0.32f, 0.28f), FightBar = new Color(1f, 0.6f, 0.2f);
        static readonly Color AllyCloth = new Color(0.25f, 0.42f, 0.78f), EnemyCloth = new Color(0.75f, 0.2f, 0.16f);
        static readonly string[] Orders = { "hold", "intercept", "reserve" };

        sealed class Token
        {
            public Transform Root, Ring, Flag;
            public BattleFigure Leader;
            public readonly List<BattleFigure> Followers = new List<BattleFigure>();
            public Vector3 Facing = Vector3.forward;
        }

        SimRunner _runner;
        BattleFigures _figures;
        Main3DCamera _cam;
        Main3DResidents _residents;
        Canvas _hudCanvas;
        TrialScreen _trial;
        BattleBoard _bb;
        bool _transition;
        TrialConfig _cfg;
        CampaignConfig _ccfg;
        TrialState _state;
        CampaignMapSim _sim;
        int _level = 1;
        bool _started;

        Canvas _canvas;
        RectTransform _root, _list;
        Text _top, _log;
        BattleOverlay _overlay;
        SquadBadges _badges;
        Transform _tokens;
        readonly Dictionary<int, Token> _tokenOf = new Dictionary<int, Token>();
        readonly Dictionary<int, Transform> _markers = new Dictionary<int, Transform>();
        Material _matAlly, _matEnemy, _matPole, _matFight;
        float _accumulator, _listNext;
        int _speed = 1, _listSig = -1;
        bool _paused, _autoFollow = true, _wasPaused, _hudWasOn, _residentsWereOn, _resultShown;
        MapEngagement _watching;
        /// <summary>이미 전투 화면으로 보여 준(또는 지도로 나오며 넘긴) 교전. 새 교전만 자동으로 연다.</summary>
        readonly HashSet<int> _shown = new HashSet<int>();

        public bool Open { get; private set; }

        public void Build(SimRunner runner, BattleFigures figures, Main3DCamera cam, Main3DResidents residents, Canvas hudCanvas, TrialScreen trial, BattleBoard board)
        {
            _bb = board;
            _runner = runner;
            _figures = figures;
            _cam = cam;
            _residents = residents;
            _hudCanvas = hudCanvas;
            _trial = trial;
            _cfg = trial.Config;
            _ccfg = LoadConfig();

            _tokens = new GameObject("Campaign Tokens").transform;
            _tokens.SetParent(board.Root, false);
            _overlay = new GameObject("Campaign Overlay").AddComponent<BattleOverlay>();
            _overlay.transform.SetParent(transform, false);
            _overlay.Build(32300);
            _overlay.Camera = board.Camera;
            _overlay.Visible = false;
            _badges = new GameObject("Campaign Badges").AddComponent<SquadBadges>();
            _badges.transform.SetParent(transform, false);
            _badges.Build(32305);
            _badges.Camera = board.Camera;
            _badges.Visible = false;

            var go = new GameObject("Campaign Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32310;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)go.transform;
            _canvas.enabled = false;

            _matAlly = figures.Solid(AllyCloth);
            _matEnemy = figures.Solid(EnemyCloth);
            _matPole = figures.Solid(new Color(0.35f, 0.28f, 0.2f));
            _matFight = figures.Solid(new Color(1f, 0.55f, 0.15f));
        }

        static CampaignConfig LoadConfig()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Proto", "campaign.json");
            try
            {
                if (File.Exists(path)) return JsonData.LoadFile<CampaignConfig>(path);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Campaign] 설정을 읽지 못해 기본값을 씁니다: " + e.Message);
            }
            return new CampaignConfig();
        }

        // ───────────────────────── 열기·닫기 ─────────────────────────

        public void Toggle()
        {
            if (_trial.Watching) return;
            if (Open) { if (!(_started && !_sim.Over)) Close(); }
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
            _residentsWereOn = _residents != null && _residents.gameObject.activeSelf;
            if (_residents != null) _residents.gameObject.SetActive(false);
            _canvas.enabled = true;
            _overlay.Visible = true;
            _badges.Visible = true;
            _bb.Enter(world.Map.Def, _cam.Camera);
            _tokens.gameObject.SetActive(true);
            NewMap();
            ShowSetup();
            StartCoroutine(OpenTransition());
        }

        void Close()
        {
            if (_trial.Watching) _trial.StopWatching();
            ClearTokens();
            _sim = null;
            _started = false;
            Open = false;
            _canvas.enabled = false;
            UiKit.Clear(_root);
            _overlay.Clear();
            _overlay.Visible = false;
            _badges.Clear();
            _badges.Visible = false;
            _runner.Paused = _wasPaused;
            if (_hudCanvas != null) _hudCanvas.enabled = _hudWasOn;
            if (_residents != null) _residents.gameObject.SetActive(_residentsWereOn);
            _tokens.gameObject.SetActive(false);
            _bb.Leave(_cam.Camera);
        }

        void NewMap()
        {
            ClearTokens();
            var world = _runner.World;
            string main = world.Waves.FirstOrDefault(w => !w.Fought)?.MainApproach; // 다음 실제 웨이브의 주 공격 방향을 따른다
            ulong seed = (ulong)(world.Clock.Tick + 1) * 2654435761UL + (ulong)_level;
            _sim = new CampaignMapSim(_cfg, _ccfg, world.Map.Def, seed, _level, main);
            _sim.AddAllies(_state.Members);
            _started = false;
            _resultShown = false;
            _shown.Clear();
            _bb.Focus(W(_sim.KeepX, _sim.KeepZ), 0.55f);
        }

        // ───────────────────────── 편성 화면 ─────────────────────────

        static string OrderName(string o) => o == "hold" ? "사수" : o == "intercept" ? "요격" : o == "reserve" ? "예비대" : o;

        void ShowSetup()
        {
            UiKit.Clear(_root);
            var panel = UiKit.Panel(_root, "Setup");
            panel.Place(new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(860f, 940f));
            var inner = UiKit.Inner(panel);
            float x = 24f, y = -30f;
            Label(inner, "Title", 28, UiTheme.Ink, FontStyle.Bold, new Vector2(x, y), new Vector2(620, 40), "부대 지도전 — 편성");
            Btn(inner, "Close", "닫기 (F5)", new Vector2(1, 1), new Vector2(-20, y), new Vector2(150, 40), Close, 16);
            y -= 44f;
            Label(inner, "Desc", 15, UiTheme.InkMuted, FontStyle.Normal, new Vector2(x, y), new Vector2(800, 44),
                "주요 인물이 부대를 이끈다. 부대끼리 붙으면 교전이 열리고, 교전은 동시에 자동으로 진행된다.\n지도에서 ⚔ 표시나 오른쪽 목록을 누르거나, 카메라를 바짝 당기면 그 교전을 횡스크롤로 본다.").horizontalOverflow = HorizontalWrapMode.Wrap;
            y -= 56f;
            Label(inner, "LevelL", 18, UiTheme.Ink, FontStyle.Bold, new Vector2(x, y), new Vector2(140, 36), "적 강도");
            for (int l = 1; l <= 5; l++)
            {
                int lv = l;
                var b = Btn(inner, "L" + l, l.ToString(), new Vector2(0, 1), new Vector2(x + 130 + (l - 1) * 58, y), new Vector2(52, 36), () => { _level = lv; NewMap(); ShowSetup(); }, 16);
                if (l == _level) { var img = b.GetComponent<Image>(); if (img != null) img.color = UiTheme.GoldLight; }
            }
            Label(inner, "Gold", 17, UiTheme.InkMuted, FontStyle.Bold, new Vector2(x + 450, y), new Vector2(330, 36), $"금화 {_state.Gold} · 주 공격 {_sim.Sectors[_sim.MainSector].Name}");
            y -= 52f;

            Label(inner, "SqTitle", 20, UiTheme.Ink, FontStyle.Bold, new Vector2(x, y), new Vector2(800, 30), "아군 부대 — [방면] [명령] 을 눌러 바꾼다");
            y -= 36f;
            foreach (var q in _sim.Squads.Where(q => q.Side == 0))
            {
                var sq = q;
                string members = string.Join(", ", q.Members.Select(m => $"{m.Name}({m.Class?.Name} Lv{m.Level})"));
                var t = Label(inner, "Sq" + q.Id, 15, UiTheme.Ink, FontStyle.Bold, new Vector2(x, y), new Vector2(520, 44), $"{q.Name}\n<size=13><color=#6b5a45>{members}</color></size>");
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                Btn(inner, "Sec" + q.Id, _sim.Sectors[q.Sector].Name + " ▸", new Vector2(0, 1), new Vector2(x + 530, y), new Vector2(140, 40), () => { _sim.SetSector(sq, sq.Sector + 1); ShowSetup(); }, 14);
                Btn(inner, "Ord" + q.Id, OrderName(q.Order) + " ▸", new Vector2(0, 1), new Vector2(x + 676, y), new Vector2(110, 40), () =>
                {
                    int k = System.Array.IndexOf(Orders, sq.Order);
                    _sim.SetOrder(sq, Orders[(k + 1) % Orders.Length]);
                    ShowSetup();
                }, 14);
                y -= 52f;
            }
            Label(inner, "OrdHelp", 14, UiTheme.InkMuted, FontStyle.Normal, new Vector2(x, y), new Vector2(800, 40),
                "사수: 성벽 앞 자리를 지키고 가까운 적만 막는다 · 요격: 멀리까지 나가 먼저 친다 · 예비대: 성채 곁에서 뚫린 곳으로 간다\n자기 자리에 올 적이 없으면, 성벽을 치는 적에게 가장 가까운 부대가 도우러 간다.").horizontalOverflow = HorizontalWrapMode.Wrap;
            y -= 56f;
            Label(inner, "RecTitle", 17, UiTheme.Ink, FontStyle.Bold, new Vector2(x, y), new Vector2(800, 26), $"의용병 모집 ({_cfg.RecruitCost}) — 부대가 다시 짜인다");
            y -= 30f;
            for (int i = 0; i < _cfg.Classes.Count; i++)
            {
                var c = _cfg.Classes[i];
                Btn(inner, "R" + c.Id, c.Name, new Vector2(0, 1), new Vector2(x + (i % 6) * 132f, y - (i / 6) * 34f), new Vector2(128, 30),
                    () => { if (_state.Recruit(c.Id) != null) { NewMap(); ShowSetup(); } }, 13);
            }
            var go = Btn(inner, "Go", "웨이브 시작 ▶", new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(340, 58), StartBattle, 22);
            var gi = go.GetComponent<Image>();
            if (gi != null) gi.color = UiTheme.GoldLight;
        }

        // ───────────────────────── 지도전 ─────────────────────────

        void StartBattle()
        {
            _sim.PlanEnemies();
            if (_sim.Omen == null) { BeginMap(); return; }
            UiKit.Clear(_root); // 운명 판정(카드 + 주사위) → 지도전. 결과는 이번 웨이브의 모든 교전 시작에 걸린다
            OmenView.Open(_root, _sim.Omen, $"방어 {_sim.Level}단계 · 정해진 운명은 이번 웨이브의 모든 교전이 시작될 때 걸린다", () => { _sim.SealOmen(); BeginMap(); });
        }

        void BeginMap()
        {
            _started = true;
            _accumulator = 0f;
            _speed = 1;
            _paused = false;
            UiKit.Clear(_root);

            var top = UiKit.Panel(_root, "Top");
            top.Place(new Vector2(0.5f, 1f), new Vector2(-160f, -20f), new Vector2(1240f, 56f));
            _top = UiKit.Text(UiKit.Inner(top), "Text", 19, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _top.rectTransform.Fill(10, 2, 10, 2);
            float bx = 500f;
            foreach (var sp in new[] { 1, 2, 4 })
            {
                int v = sp;
                Btn(_root, "Speed" + v, v + "×", new Vector2(0.5f, 1f), new Vector2(bx, -20f), new Vector2(58f, 44f), () => { _speed = v; _paused = false; }, 17);
                bx += 64f;
            }
            Btn(_root, "Pause", "Ⅱ", new Vector2(0.5f, 1f), new Vector2(bx, -20f), new Vector2(52f, 44f), () => _paused = !_paused, 17);
            Btn(_root, "AutoFollow", "교전 자동 전환: 켬", new Vector2(0f, 1f), new Vector2(20f, -90f), new Vector2(250f, 40f), ToggleAutoFollow, 14);
            Btn(_root, "Keep", "성채 보기", new Vector2(0f, 1f), new Vector2(20f, -136f), new Vector2(250f, 40f), () => _bb.Focus(W(_sim.KeepX, _sim.KeepZ), 0.6f), 14);

            var panel = UiKit.Panel(_root, "Engagements");
            panel.Place(new Vector2(1f, 1f), new Vector2(-20f, -90f), new Vector2(470f, 600f)); // 아래는 미니맵
            var inner = UiKit.Inner(panel);
            Label(inner, "Title", 20, UiTheme.Ink, FontStyle.Bold, new Vector2(16f, -22f), new Vector2(440f, 30f), "교전 현황 — 누르면 횡스크롤로 본다");
            _list = UiKit.Rect("List", inner);
            _list.Fill(10, 10, 10, 46);

            var logPanel = UiKit.Panel(_root, "Log");
            logPanel.Place(new Vector2(0f, 0f), new Vector2(20f, 20f), new Vector2(720f, 230f));
            _log = UiKit.Text(UiKit.Inner(logPanel), "Text", 15, UiTheme.Ink, TextAnchor.LowerLeft);
            _log.rectTransform.Fill(14, 10, 14, 10);
            Label(_root, "Hint", 15, UiTheme.InkMuted, FontStyle.Bold, new Vector2(20f, -186f), new Vector2(600f, 24f), "⚔ 표시를 클릭 · 마우스 휠로 바짝 당기기 · WASD·끌기로 지도 이동");
            if (_sim.Omen != null && _sim.Omen.Resolved)
            {
                var om = _sim.Omen;
                var chip = Label(_root, "Omen", 16, om.Effects.Any(OmenDraw.IsBadForUs) && !om.Effects.Any(e => !OmenDraw.IsBadForUs(e)) ? new Color(0.75f, 0.3f, 0.22f) : UiTheme.GoldLight, FontStyle.Bold,
                    new Vector2(290f, -90f), new Vector2(700f, 40f), $"운명: {om.Card?.Name} · 주사위 {string.Join("+", om.Dice)} = {om.Total} {om.Band?.Name}");
                chip.horizontalOverflow = HorizontalWrapMode.Overflow;
                chip.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.7f);
            }
            // 돌발 사건 판정 소식: 교전마다 난 룰렛·슬롯을 작은 카드로 돌려 보여 준다 (전투는 계속)
            _ticker = IncidentTicker.Create(_root, new Vector2(0f, 1f), new Vector2(20f, -222f), 4);
            _incSeen.Clear();
            // 오른쪽 아래 미니맵 + 화면 밖 주변 적 화살표
            _minimap = BoardMinimap.Create(_root, _bb, new Vector2(-20f, 20f), 280f);
            _minimap.Clicked = w => _bb.Focus(w, _bb.Zoom);
            _arrows = new OffscreenArrows(_root);
            _trial.MinimapBoard = _bb;
            _trial.MinimapFill = mm => FillMinimap(mm, null);
            _trial.MinimapClick = w =>
            {
                var near = _sim.Active.OrderBy(e => (W(e.X, e.Z) - w).sqrMagnitude).FirstOrDefault();
                if (near != null && (W(near.X, near.Z) - w).sqrMagnitude < 36f && near != _watching) StartCoroutine(EnterEngagement(near));
            };
        }

        BoardMinimap _minimap;
        OffscreenArrows _arrows;

        /// <summary>미니맵에 부대·교전을 찍는다. arrows가 있으면 화면 밖 적 부대 화살표도.</summary>
        void FillMinimap(BoardMinimap mm, OffscreenArrows arrows)
        {
            var cam = _bb.Camera;
            var from = cam != null ? cam.transform.position : W(_sim.KeepX, _sim.KeepZ);
            arrows?.Begin();
            int allies = 0, enemies = 0;
            foreach (var q in _sim.Squads.OrderBy(q => q.Side).ThenBy(q => q.Id))
            {
                if (!q.Alive) continue;
                var p = W(q.X, q.Z);
                bool enemy = q.Side == 1;
                if (enemy) enemies++; else allies++;
                mm.Mark(p, enemy ? BoardMinimap.Enemy : BoardMinimap.Ally, q == _watching?.Ally || q == _watching?.Enemy ? 13f : 9f);
                if (enemy) arrows?.Enemy(p, q.Name, from);
            }
            foreach (var e in _sim.Active) mm.Glyph(W(e.X, e.Z), "⚔", e == _watching ? Color.white : BoardMinimap.Fight, e == _watching ? 18 : 15);
            mm.EndFrame(_trial.Watching ? null : cam, allies, enemies);
            arrows?.End(cam);
        }

        IncidentTicker _ticker;
        readonly Dictionary<int, int> _incSeen = new Dictionary<int, int>();

        /// <summary>교전 시뮬마다 새로 판정이 끝난 돌발 사건을 찾아 소식판에 올린다. 보고 있는 교전은 자기 창이 있으니 뺀다.</summary>
        void ScanIncidents()
        {
            var watched = _trial.WatchedSim;
            foreach (var e in _sim.Engagements)
            {
                var hist = e.Sim.IncidentHistory;
                _incSeen.TryGetValue(e.Id, out int seen);
                while (seen < hist.Count)
                {
                    var inc = hist[seen];
                    if (inc == e.Sim.PendingIncident || inc.Result < 0) break; // 아직 판정 전
                    seen++;
                    if (e.Sim == watched) continue;
                    var ee = e;
                    string where = $"{e.Ally.Name.Replace(" 부대", "")} · {e.Where}";
                    System.Action open = () => { if (!ee.Over) StartCoroutine(EnterEngagement(ee)); };
                    if (watched != null) _trial.PushOtherIncident(inc, where, open);
                    else _ticker?.Push(inc, where, open);
                }
                _incSeen[e.Id] = seen;
            }
        }

        void ToggleAutoFollow()
        {
            _autoFollow = !_autoFollow;
            var b = _root.Find("AutoFollow");
            var t = b != null ? b.GetComponentInChildren<Text>() : null;
            if (t != null) t.text = "교전 자동 전환: " + (_autoFollow ? "켬" : "끔");
        }

        void Update()
        {
            if (!Open || _sim == null) return;
            _runner.Paused = true;
            var kb = Keyboard.current;
            if (!_started)
            {
                if (kb != null && kb.escapeKey.wasPressedThisFrame) Close();
                _bb.UpdateCamera();
                DrawTokens(1f);
                return;
            }
            if (!_sim.Over && !_paused)
            {
                _accumulator += Time.unscaledDeltaTime * _speed * (_trial.Watching && _trial.CutInActive ? _trial.CutInSlowMo : 1f); // 스킬 컷인 동안 느리게
                int steps = 0;
                while (_accumulator >= _cfg.StepSeconds && steps++ < 60)
                {
                    _sim.Step();
                    _accumulator -= _cfg.StepSeconds;
                    if (_sim.Over) break;
                }
            }
            float alpha = _paused || _sim.Over ? 1f : Mathf.Clamp01(_accumulator / _cfg.StepSeconds);
            _trial.ExternalAlpha = alpha;
            ScanIncidents();
            bool watching = _trial.Watching;
            if (_canvas.enabled == watching) _canvas.enabled = !watching;
            _overlay.Visible = !watching;
            _badges.Visible = !watching;
            if (_bb.Visible == watching) _bb.Visible = !watching; // 교전 화면을 보는 동안 작전판은 그리지 않는다
            DrawTokens(alpha);
            if (watching) return;
            _bb.UpdateCamera();

            DrawPanels();
            HandlePointer();
            if (_minimap != null) { _minimap.BeginFrame(); FillMinimap(_minimap, _arrows); }
            // 새 교전이 벌어지면 시험의 장처럼 전투 화면으로 바로 넘어간다 (지도는 교전 사이의 전황판일 뿐)
            if (_autoFollow && !_transition && !_sim.Over)
            {
                var fresh = _sim.Active.FirstOrDefault(e => !_shown.Contains(e.Id));
                if (fresh != null) StartCoroutine(EnterEngagement(fresh));
            }
            if (kb != null && kb.spaceKey.wasPressedThisFrame) _paused = !_paused;
            if (_sim.Over && !_resultShown) StartCoroutine(ShowResult());
        }

        Vector3 W(float x, float z, float y = 0f) => _bb.W(x, z, y);

        // ───────────────────────── 말(토큰) ─────────────────────────

        Token MakeToken(MapSquad q)
        {
            var t = new Token();
            t.Root = new GameObject("Squad " + q.Name).transform;
            t.Root.SetParent(_tokens, false);
            t.Root.localScale = Vector3.one * BattleBoard.PieceScale; // 요새보다 인물이 돋보이게
            bool enemy = q.Side == 1;
            var lead = q.Leader;
            string model = lead.Class?.Model;
            float h = 1.5f;
            if (lead.Source != null && lead.Source.ArchetypeId != null) { model = _figures.ResidentModel(lead.Source.ArchetypeId, lead.Source.RaceId); h = _figures.HeightOf(lead.Source.ArchetypeId) * 0.9f; }
            t.Leader = _figures.CreateModel(t.Root, "Leader", model, h, enemy);
            for (int i = 1; i < q.Members.Count && i < 3; i++)
            {
                var m = q.Members[i];
                string fm = m.Class?.Model;
                float fh = 1.1f;
                if (m.Source != null && m.Source.ArchetypeId != null) { fm = _figures.ResidentModel(m.Source.ArchetypeId, m.Source.RaceId); fh = _figures.HeightOf(m.Source.ArchetypeId) * 0.65f; }
                var f = _figures.CreateModel(t.Root, "Follower" + i, fm, fh, enemy);
                f.Root.localPosition = new Vector3(i == 1 ? -0.55f : 0.55f, 0f, -0.6f);
                t.Followers.Add(f);
            }
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var col = ring.GetComponent<Collider>();
            if (col != null) Destroy(col);
            ring.transform.SetParent(t.Root, false);
            ring.transform.localPosition = new Vector3(0f, 0.02f, -0.2f);
            ring.transform.localScale = new Vector3(1.9f, 0.015f, 1.9f);
            ring.GetComponent<Renderer>().sharedMaterial = enemy ? _matEnemy : _matAlly;
            t.Ring = ring.transform;
            var pole = _figures.Block(t.Root, "Pole", Vector3.zero, new Vector3(0.06f, 2.6f, 0.06f), _matPole);
            pole.transform.localPosition = new Vector3(-0.35f, 1.3f, -0.15f);
            var flag = _figures.Block(t.Root, "Flag", Vector3.zero, new Vector3(0.05f, 0.45f, 0.7f), enemy ? _matEnemy : _matAlly);
            flag.transform.localPosition = new Vector3(-0.35f, 2.35f, -0.5f);
            t.Flag = flag.transform;
            return t;
        }

        void DrawTokens(float alpha)
        {
            float now = Time.unscaledTime;
            _overlay.BeginFrame();
            _badges.BeginFrame();
            foreach (var q in _sim.Squads)
            {
                bool show = (q.Arrived || q.Side == 0) && !q.Destroyed && q.Alive;
                _tokenOf.TryGetValue(q.Id, out var t);
                if (!show)
                {
                    if (t != null && t.Root.gameObject.activeSelf) t.Root.gameObject.SetActive(false);
                    continue;
                }
                if (t == null) { t = MakeToken(q); _tokenOf[q.Id] = t; }
                if (!t.Root.gameObject.activeSelf) t.Root.gameObject.SetActive(true);
                var p = W(Mathf.Lerp(q.PrevX, q.X, alpha), Mathf.Lerp(q.PrevZ, q.Z, alpha));
                var move = p - t.Root.position;
                move.y = 0f;
                bool walking = move.sqrMagnitude > 1e-6f;
                t.Root.position = p;
                if (q.Engagement != null)
                {
                    var other = q.Engagement.Ally == q ? q.Engagement.Enemy : q.Engagement.Ally;
                    t.Facing = W(other.X, other.Z) - W(q.X, q.Z);
                }
                else if (walking) t.Facing = move;
                t.Facing.y = 0f;
                if (t.Facing.sqrMagnitude > 1e-6f)
                    t.Root.rotation = Quaternion.Slerp(t.Root.rotation, Quaternion.LookRotation(t.Facing.normalized, Vector3.up), 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
                string motion = q.Engagement != null ? ((int)(now * 1.6f + q.Id) % 2 == 0 ? "attack" : "guard")
                    : q.Routed ? "run" : walking ? "walk" : "guard";
                _figures.Play(t.Leader, motion);
                for (int i = 0; i < t.Followers.Count; i++)
                {
                    bool up = i + 1 < q.Members.Count && !q.Members[i + 1].Out;
                    if (t.Followers[i].Root.gameObject.activeSelf != up) t.Followers[i].Root.gameObject.SetActive(up);
                    _figures.Play(t.Followers[i], motion);
                }
                float wave = Mathf.Sin(now * 5f + q.Id) * 8f;
                t.Flag.localRotation = Quaternion.Euler(0f, wave, 0f);
                var rest = q.Members.Skip(1).Take(3).ToList();
                _badges.Badge("q" + q.Id, p + Vector3.up * (2.4f * BattleBoard.PieceScale), new BadgeInfo
                {
                    Enemy = q.Side == 1, Name = q.Name, Leader = PortraitOf(q.Leader), Hp = q.HpRatio, Up = q.Up, Total = q.Members.Count, Fighting = q.Engagement != null,
                    Members = rest.Select(PortraitOf).ToArray(), MembersDown = rest.Select(m => m.Out).ToArray(), Doing = q.Doing,
                });
            }

            // 교전 표시: 바닥의 고리(맥동) + 머리 위 "⚔ 교전 중"
            var live = new HashSet<int>();
            foreach (var e in _sim.Active)
            {
                live.Add(e.Id);
                if (!_markers.TryGetValue(e.Id, out var m))
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    var col = go.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    go.name = "Engagement " + e.Id;
                    go.transform.SetParent(_tokens, false);
                    go.GetComponent<Renderer>().sharedMaterial = _matFight;
                    m = go.transform;
                    _markers[e.Id] = m;
                }
                float pulse = (2.4f + Mathf.Sin(now * 6f) * 0.35f) * BattleBoard.PieceScale;
                m.position = W(e.X, e.Z, 0.03f);
                m.localScale = new Vector3(pulse, 0.01f, pulse);
                bool roulette = e.Sim.PendingIncident != null && !e.Sim.AutoResolveIncidents;
                _overlay.Bar("e" + e.Id, W(e.X, e.Z, 3.4f * BattleBoard.PieceScale), e.AllyShare, FightBar, roulette ? "⚔ 돌발 사건! (클릭)" : $"⚔ 교전 중 — {e.Ally.Name.Replace(" 부대", "")} vs {e.Enemy.Name.Replace(" 부대", "")}");
            }
            foreach (var id in _markers.Keys.ToList())
            {
                if (live.Contains(id)) continue;
                if (_markers[id] != null) Destroy(_markers[id].gameObject);
                _markers.Remove(id);
            }
            foreach (var s in _sim.Sectors)
                _overlay.Bar("wall" + s.Index, W(s.WallX, s.WallZ, 1.6f), s.WallHp / Mathf.Max(1f, s.WallMax), s.Breached ? EnemyBar : new Color(0.85f, 0.7f, 0.4f),
                    s.Breached ? $"{s.Name} 붕괴" : $"{s.Name} {Mathf.RoundToInt(s.WallHp)}");
            _overlay.Bar("keep", W(_sim.KeepX, _sim.KeepZ, 3.6f), _sim.KeepHp / Mathf.Max(1f, _sim.KeepMax), new Color(0.55f, 0.65f, 0.95f), $"성채 {Mathf.RoundToInt(_sim.KeepHp)}");
            _overlay.EndFrame();
            _badges.EndFrame();
        }

        /// <summary>주민 일러스트(초상화). 등록된 그림이 없으면 코드가 그린 얼굴, 적은 없음.</summary>
        Sprite PortraitOf(MapMember m)
        {
            var src = m?.Source;
            if (src == null || src.ArchetypeId == null) return null;
            return Art.ArtRegistry.Current?.Portrait(src.ArchetypeId, EmotionIds.Calm)
                   ?? PlaceholderPortrait.Get(_runner.Data.Balance.PlaceholderArt, src.ArchetypeId, src.RaceId, null, EmotionIds.Calm);
        }

        void ClearTokens()
        {
            foreach (var t in _tokenOf.Values) if (t.Root != null) Destroy(t.Root.gameObject);
            _tokenOf.Clear();
            foreach (var m in _markers.Values) if (m != null) Destroy(m.gameObject);
            _markers.Clear();
            if (_badges != null) _badges.Clear();
        }

        // ───────────────────────── 교전 열기 ─────────────────────────

        void HandlePointer()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (_transition) return;
            if (mouse.leftButton.wasReleasedThisFrame && !overUi && !_bb.Dragging && (mouse.position.ReadValue() - _bb.PressAt).sqrMagnitude < 64f)
            {
                var e = EngagementAt(mouse.position.ReadValue(), 90f);
                if (e != null) { StartCoroutine(EnterEngagement(e)); return; }
            }
        }

        MapEngagement EngagementAt(Vector2 screen, float radius)
        {
            MapEngagement best = null;
            float bd = radius * radius;
            foreach (var e in _sim.Active)
            {
                foreach (var h in new[] { 0.3f, 2.2f, 4.7f }) // 바닥 고리 · 인물 · 머리 위 표시
                {
                    var sp = _bb.Camera.WorldToScreenPoint(W(e.X, e.Z, h));
                    if (sp.z <= 0f) continue;
                    float d = ((Vector2)sp - screen).sqrMagnitude;
                    if (d < bd) { bd = d; best = e; }
                }
            }
            return best;
        }

        void OpenEngagement(MapEngagement e)
        {
            if (e == null || e.Over) return;
            _watching = e;
            _shown.Add(e.Id);
            var target = W(e.X, e.Z);
            bool ok = _trial.Watch(e.Sim, $"{e.Ally.Name} vs {e.Enemy.Name} — {e.Where}",
                u => e.ByUnit.TryGetValue(u.Id, out var m) ? m.Source : null,
                OtherEngagements, () => OnWatchEnd(target), sp => { _speed = sp; _paused = false; }, MapStatus);
            if (!ok) _watching = null;
        }

        IReadOnlyList<WatchTarget> OtherEngagements()
        {
            var list = new List<WatchTarget>();
            foreach (var e in _sim.Active)
            {
                var ee = e;
                list.Add(new WatchTarget
                {
                    Label = $"{(e.Sim.PendingIncident != null && !e.Sim.AutoResolveIncidents ? "! " : "")}{e.Ally.Name.Replace(" 부대", "")} vs {e.Enemy.Name.Replace(" 부대", "")} · {e.Where} · {Mathf.RoundToInt(e.AllyShare * 100)}%",
                    Current = e == _watching,
                    Open = () => StartCoroutine(EnterEngagement(ee)),
                });
            }
            return list;
        }

        string MapStatus() => $"지도 {_sim.Stamp} · 교전 {_sim.Active.Count()} · 적 부대 {_sim.EnemiesLeft} · 성채 {Mathf.RoundToInt(_sim.KeepHp / Mathf.Max(1f, _sim.KeepMax) * 100)}%";

        void OnWatchEnd(Vector3 at)
        {
            bool ended = _watching == null || _watching.Over;
            _watching = null;
            if (!Open) return;
            if (!ended)
            {
                // 스스로 지도로 나왔다: 지금 벌어진 교전은 다시 끌고 가지 않는다(새 교전만 자동으로)
                foreach (var e in _sim.Active) _shown.Add(e.Id);
            }
            else if (_autoFollow && !_sim.Over)
            {
                // 교전이 끝났다: 아직 벌어지고 있는 다른 교전이 있으면 그 전투 화면으로 바로 넘어간다
                var next = _sim.Active.OrderBy(e => _shown.Contains(e.Id) ? 1 : 0).ThenBy(e => e.StartTime).FirstOrDefault();
                if (next != null)
                {
                    _transition = false;
                    StartCoroutine(EnterEngagement(next));
                    return;
                }
            }
            _bb.Focus(at, Mathf.Max(_bb.Zoom, 0.3f));
            _bb.Visible = true;
            _listSig = -1;
            StartCoroutine(ExitTransition());
        }

        // ───────────────────────── 오른쪽 목록·위 줄·기록 ─────────────────────────

        void DrawPanels()
        {
            var w = _cfg.Weather(_sim.Weather);
            int pending = _sim.PendingEnemies;
            _top.text = $"부대 지도전 · 적 강도 {_sim.Level}   ·   {_sim.Stamp}   ·   날씨 {w?.Name ?? _sim.Weather}   ·   교전 {_sim.Active.Count()}   ·   적 부대 {_sim.EnemiesLeft}" + (pending > 0 ? $" (+{pending} 접근 중)" : "")
                        + $"   ·   성채 {Mathf.RoundToInt(_sim.KeepHp)}/{Mathf.RoundToInt(_sim.KeepMax)}" + (_paused ? "   ·   일시정지" : _speed > 1 ? $"   ·   {_speed}×" : "");
            _log.text = string.Join("\n", _sim.Log.Skip(System.Math.Max(0, _sim.Log.Count - 10)));
            if (Time.unscaledTime < _listNext) return;
            _listNext = Time.unscaledTime + 0.3f;

            var active = _sim.Active.ToList();
            var recent = _sim.Engagements.Where(e => e.Over).OrderByDescending(e => e.EndTime).Take(4).ToList();
            var squads = _sim.Squads.Where(q => q.Side == 0).ToList();
            int sig = active.Count * 10000 + recent.Count * 100 + squads.Count;
            bool rebuild = sig != _listSig;
            _listSig = sig;
            if (rebuild) UiKit.Clear(_list);
            float y = 0f;
            int i = 0;
            foreach (var e in active)
            {
                var ee = e;
                bool roulette = e.Sim.PendingIncident != null && !e.Sim.AutoResolveIncidents;
                string text = $"{(roulette ? "! " : "⚔ ")}{e.Ally.Name} vs {e.Enemy.Name}\n<size=13>{e.Where} · {e.Sim.Time:0}초 · 아군 {Mathf.RoundToInt(e.AllyShare * 100)}% ▶ 보기</size>";
                if (rebuild)
                {
                    var b = Btn(_list, "E" + i, text, new Vector2(0f, 1f), new Vector2(0f, y), new Vector2(446f, 56f), () => StartCoroutine(EnterEngagement(ee)), 15);
                    var img = b.GetComponent<Image>();
                    if (img != null) img.color = new Color(1f, 0.86f, 0.7f);
                }
                else
                {
                    var b = _list.Find("E" + i);
                    var t = b != null ? b.GetComponentInChildren<Text>() : null;
                    if (t != null) t.text = text;
                }
                y -= 60f;
                i++;
            }
            if (active.Count == 0 && rebuild) Label(_list, "Quiet", 15, UiTheme.InkMuted, FontStyle.Normal, new Vector2(4f, -12f), new Vector2(440f, 24f), "지금 벌어지는 교전이 없다");
            if (active.Count == 0) y -= 30f;
            y -= 8f;
            if (rebuild) Label(_list, "RecentT", 16, UiTheme.Ink, FontStyle.Bold, new Vector2(4f, y - 12f), new Vector2(440f, 24f), "끝난 교전");
            y -= 30f;
            int r = 0;
            foreach (var e in recent)
            {
                string text = $"{(e.Winner == 0 ? "승" : "패")} · {e.Ally.Name} vs {e.Enemy.Name} · {e.Where}";
                if (rebuild) Label(_list, "R" + r, 14, e.Winner == 0 ? new Color(0.25f, 0.45f, 0.2f) : new Color(0.6f, 0.22f, 0.15f), FontStyle.Normal, new Vector2(4f, y - 10f), new Vector2(440f, 22f), text);
                else { var t = _list.Find("R" + r)?.GetComponent<Text>(); if (t != null) t.text = text; }
                y -= 24f;
                r++;
            }
            y -= 10f;
            if (rebuild) Label(_list, "SqT", 16, UiTheme.Ink, FontStyle.Bold, new Vector2(4f, y - 12f), new Vector2(440f, 24f), "아군 부대");
            y -= 30f;
            int k = 0;
            foreach (var q in squads)
            {
                string text = $"{q.Name} {q.Up}/{q.Members.Count} · 체력 {Mathf.RoundToInt(q.HpRatio * 100)}% · {_sim.Sectors[q.Sector].Name} {OrderName(q.Order)} · {q.Doing}" + (q.Wins + q.Losses > 0 ? $" · {q.Wins}승 {q.Losses}패" : "");
                if (rebuild) Label(_list, "S" + k, 14, q.Alive ? UiTheme.Ink : UiTheme.InkMuted, FontStyle.Normal, new Vector2(4f, y - 10f), new Vector2(440f, 22f), text);
                else { var t = _list.Find("S" + k)?.GetComponent<Text>(); if (t != null) { t.text = text; t.color = q.Alive ? UiTheme.Ink : UiTheme.InkMuted; } }
                y -= 24f;
                k++;
            }
        }

        // ───────────────────────── 결과 ─────────────────────────

        IEnumerator ShowResult()
        {
            _resultShown = true;
            yield return new WaitForSecondsRealtime(1.2f);
            if (_trial.Watching) _trial.StopWatching();
            var panel = UiKit.Panel(_root, "Result");
            panel.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 640f));
            var inner = UiKit.Inner(panel);
            bool win = _sim.Winner == 0;
            var title = Label(inner, "Title", 44, win ? new Color(0.25f, 0.5f, 0.2f) : new Color(0.6f, 0.2f, 0.15f), FontStyle.Bold, new Vector2(0f, -30f), new Vector2(1000f, 60f), win ? "방어 성공!" : "방어 실패");
            title.alignment = TextAnchor.MiddleCenter;
            var sub = Label(inner, "Sub", 19, UiTheme.InkMuted, FontStyle.Bold, new Vector2(0f, -92f), new Vector2(1000f, 30f),
                $"{_sim.EndReason} · {_sim.Stamp} · 교전 {_sim.Engagements.Count}번 · 성채 {Mathf.RoundToInt(_sim.KeepHp)}/{Mathf.RoundToInt(_sim.KeepMax)}");
            sub.alignment = TextAnchor.MiddleCenter;
            float y = -140f;
            foreach (var q in _sim.Squads.Where(q => q.Side == 0))
            {
                int kills = q.Members.Sum(m => m.Kills);
                string fallen = string.Join(", ", q.Members.Where(m => m.Out).Select(m => m.Name));
                Label(inner, "Row", 17, q.Alive ? UiTheme.Ink : UiTheme.InkMuted, FontStyle.Normal, new Vector2(60f, y), new Vector2(880f, 28f),
                    $"{q.Name}   {q.Wins}승 {q.Losses}패   처치 {kills}   남은 인원 {q.Up}/{q.Members.Count}" + (fallen.Length > 0 ? $"   쓰러짐: {fallen}" : ""));
                y -= 32f;
            }
            Btn(inner, "Again", "다시 편성 ▶", new Vector2(0.5f, 0f), new Vector2(-150f, 36f), new Vector2(260f, 54f), () => { NewMap(); ShowSetup(); }, 20);
            Btn(inner, "Close", "닫기", new Vector2(0.5f, 0f), new Vector2(150f, 36f), new Vector2(200f, 54f), Close, 20);
        }

        // ───────────────────────── 도우미 ─────────────────────────

        static Text Label(Transform parent, string name, int size, Color color, FontStyle style, Vector2 pos, Vector2 box, string text)
        {
            var t = UiKit.Text(parent, name, size, color, TextAnchor.MiddleLeft, style);
            t.rectTransform.Place(new Vector2(0, 1), pos, box);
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
    
        // ───────────────────────── 화면 전환 ─────────────────────────

        IEnumerator OpenTransition()
        {
            _transition = true;
            _bb.Card("부대 지도전", "작전판으로");
            _bb.SetFade(1f);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return _bb.FadeTo(0f, 0.6f);
            _transition = false;
        }

        /// <summary>교전 들어가기: 암전 → 대진 카드 → 별개의 횡스크롤 전투 화면.</summary>
        IEnumerator EnterEngagement(MapEngagement e)
        {
            if (_transition || e == null || e.Over) yield break;
            _transition = true;
            yield return _bb.Transition($"{e.Ally.Name}  vs  {e.Enemy.Name}", $"⚔ 교전 — {e.Where}", () => { if (!e.Over) OpenEngagement(e); });
            _transition = false;
        }

        IEnumerator ExitTransition()
        {
            _bb.Card("", "작전판으로");
            _bb.SetFade(1f);
            yield return new WaitForSecondsRealtime(0.15f);
            yield return _bb.FadeTo(0f, 0.45f);
        }
    }
}
