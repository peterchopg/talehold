using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>
    /// 전투 프로토타입 1: 4방면 전선 + 드래곤 포스식 교전 화면.
    /// 웨이브가 오면 접근로마다 전선이 생기고, 어느 전선에서 적과 아군이 붙으면 그 전선의 횡스크롤 교전 화면으로 넘어간다.
    /// 교전 화면은 맵에서 멀리 떨어진 무대에 그 전선 유닛만 세우고, 위치는 Sim 좌표를 전선 축(성벽 → 바깥)으로 투영해 쓴다.
    /// Sim은 계속 실시간으로 돈다(다른 전선도). 아래 탭으로 전선을 바꾸고, Tab/[지도]로 맵으로 돌아간다.
    /// View는 Sim을 읽기만 한다.
    /// </summary>
    public sealed class FrontStage : MonoBehaviour
    {
        static readonly Vector3 StageOrigin = new Vector3(-4000f, 0f, 0f);
        const float AlongScale = 1f, SideScale = 1f;
        /// <summary>성벽: 높이, 두께(전선 방향), 길이(옆 방향 반쪽). 성벽 칸 위의 주민은 성벽 위에 선다.</summary>
        const float WallHeight = 1.8f, WallThick = 1.4f, WallHalfLength = 18f;
        /// <summary>조감도: 비스듬히 위에서(피치·요) 내려다본다.</summary>
        const float CamDistance = 26f, CamPitch = 48f, CamYaw = 22f, CamFov = 32f, CamFollow = 3f;
        const float AttackShow = 0.45f, SplashSeconds = 1.4f;
        static readonly Color AllyBar = new Color(0.45f, 0.8f, 0.4f), EnemyBar = new Color(0.9f, 0.32f, 0.28f);
        static readonly Color Sky = new Color(0.62f, 0.7f, 0.78f);

        SimRunner _runner;
        GameData _data;
        BattleFigures _figures;
        Canvas _hudCanvas;
        Camera _camera;
        Transform _stage, _units;
        BattleOverlay _overlay;
        RectTransform _banner, _tabs, _splash;
        Text _bannerText, _splashText;
        readonly List<(Button button, Text label, Image image, FrontDef front)> _tabViews = new List<(Button, Text, Image, FrontDef)>();

        List<FrontDef> _fronts = new List<FrontDef>();
        Vec2 _center;
        BattleSim _battle;
        readonly HashSet<string> _engagedSeen = new HashSet<string>();
        readonly Dictionary<UnitKey, BattleFigure> _figs = new Dictionary<UnitKey, BattleFigure>();
        long _lastStep = long.MinValue;
        float _camX;
        float _splashUntil;
        bool _wantExit;

        public bool Enabled { get; set; } = true;
        public bool Active { get; private set; }
        /// <summary>전선 전투 화면의 UI 바탕(미니맵 등을 얹는다).</summary>
        public RectTransform UiRoot => _overlay != null ? _overlay.Root : null;
        public FrontDef Current { get; private set; }

        public void Build(SimRunner runner, BattleFigures figures, int rendererIndex, Canvas hudCanvas)
        {
            _runner = runner;
            _data = runner.Data;
            _figures = figures;
            _hudCanvas = hudCanvas;

            _stage = new GameObject("FrontStage").transform;
            _stage.SetParent(transform, false);
            _stage.position = StageOrigin;
            BuildScenery();
            _units = new GameObject("Units").transform;
            _units.SetParent(_stage, false);

            var camGo = new GameObject("FrontStage Camera");
            camGo.transform.SetParent(transform, false);
            _camera = camGo.AddComponent<Camera>();
            _camera.fieldOfView = CamFov;
            _camera.nearClipPlane = 0.3f;
            _camera.farClipPlane = 250f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Sky;
            _camera.depth = 10f; // 맵 카메라 위에 덮어 그린다
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            if (rendererIndex >= 0) data.SetRenderer(rendererIndex);
            _camera.enabled = false;

            _overlay = new GameObject("FrontStage Overlay").AddComponent<BattleOverlay>();
            _overlay.transform.SetParent(transform, false);
            _overlay.Build(32100);
            _overlay.Camera = _camera;
            BuildUi(_overlay.Root);
            _overlay.Visible = false;
        }

        Transform _wall;
        Material _stone, _gateWood, _plaza;

        void BuildScenery()
        {
            var ground = _figures.Solid(new Color(0.42f, 0.55f, 0.32f));
            _stone = _figures.Solid(new Color(0.6f, 0.59f, 0.56f));
            _gateWood = _figures.Solid(new Color(0.45f, 0.32f, 0.2f));
            _plaza = _figures.Solid(new Color(0.66f, 0.62f, 0.52f));
            var o = StageOrigin;
            // 평지 하나: 성 바깥은 풀밭, 성 안쪽(왼쪽)은 마당
            _figures.Block(_stage, "Ground", o + new Vector3(20f, -0.1f, 0f), new Vector3(240f, 0.2f, 80f), ground);
            _figures.Block(_stage, "Yard", o + new Vector3(-30f, -0.05f, 0f), new Vector3(60f, 0.1f, 80f), _plaza);
        }

        /// <summary>그 전선의 성벽을 세운다: 전선 방향(x)에 직각으로 길게, 성문 전선이면 가운데가 성문. 위쪽 바깥 가장자리에 총안, 양끝에 탑.</summary>
        void BuildWall(FrontDef front)
        {
            if (_wall != null) Destroy(_wall.gameObject);
            _wall = new GameObject("Wall").transform;
            _wall.SetParent(_stage, false);
            var o = StageOrigin;
            bool gate = front.Zone != null && _battle != null && _battle.Map.Def.Zones.Find(z => z.Id == front.Zone)?.Kind == ZoneKinds.Gate;
            float gateHalf = gate ? 2f : 0f;
            // 성벽 몸체(성문 자리는 비우고 양쪽으로)
            foreach (var sign in new[] { -1f, 1f })
            {
                float from = gateHalf, to = WallHalfLength;
                float mid = (from + to) * 0.5f * sign;
                // 세계 화면과 같은 wall·tower 모델(제 길이 토막으로 이음). 모델이 없으면 돌 상자 + 총안
                if (_figures.PropRun(_wall, "wall", o + new Vector3(0f, 0f, from * sign), o + new Vector3(0f, 0f, to * sign), WallHeight, WallThick) == 0)
                {
                    _figures.Block(_wall, "Rampart", o + new Vector3(0f, WallHeight * 0.5f, mid), new Vector3(WallThick, WallHeight, to - from), _stone);
                    for (float z = from + 0.6f; z < to - 0.3f; z += 1.3f)
                        _figures.Block(_wall, "Merlon", o + new Vector3(WallThick * 0.5f - 0.2f, WallHeight + 0.25f, z * sign), new Vector3(0.4f, 0.5f, 0.6f), _stone);
                }
                var towerAt = o + new Vector3(0f, 0f, (WallHalfLength + 1.2f) * sign);
                if (_figures.Prop(_wall, "tower", towerAt, 0f, WallHeight * 1.7f) == null)
                    _figures.Block(_wall, "Tower", towerAt + new Vector3(0f, WallHeight * 0.85f, 0f), new Vector3(2.6f, WallHeight * 1.7f, 2.6f), _stone);
                if (gate) _figures.Prop(_wall, "tower", o + new Vector3(0f, 0f, (gateHalf + 0.9f) * sign), 0f, WallHeight * 1.45f); // 문루
            }
            if (gate)
            {
                _figures.Block(_wall, "Gate", o + new Vector3(0.1f, WallHeight * 0.45f, 0f), new Vector3(WallThick * 0.8f, WallHeight * 0.9f, gateHalf * 2f), _gateWood);
                _figures.Block(_wall, "Lintel", o + new Vector3(0f, WallHeight + 0.2f, 0f), new Vector3(WallThick, 0.4f, gateHalf * 2f + 0.6f), _stone);
            }
        }

        void BuildUi(RectTransform root)
        {
            _banner = UiKit.Panel(root, "Banner");
            _banner.Place(new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(760f, 64f));
            _bannerText = UiKit.Text(UiKit.Inner(_banner), "Text", 26, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _bannerText.rectTransform.Fill(12, 4, 12, 4);

            _tabs = UiKit.Rect("Tabs", root);
            _tabs.Place(new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(1000f, 56f));

            var back = UiKit.Button(root, "ToMap", () => _wantExit = true, out var backLabel, 18);
            backLabel.text = "지도로 (Tab)";
            ((RectTransform)back.transform).Place(new Vector2(1f, 0f), new Vector2(-110f, 40f), new Vector2(180f, 44f));

            _splash = UiKit.Rect("Splash", root);
            _splash.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1400f, 120f));
            _splashText = UiKit.Text(_splash, "Text", 64, UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            _splashText.rectTransform.Fill();
            _splashText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = _splashText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(3f, -3f);
            _splash.gameObject.SetActive(false);
        }

        void RebuildTabs()
        {
            UiKit.Clear(_tabs);
            _tabViews.Clear();
            float w = 230f, gap = 12f;
            float x0 = -(_fronts.Count - 1) * (w + gap) * 0.5f;
            for (int i = 0; i < _fronts.Count; i++)
            {
                var f = _fronts[i];
                var b = UiKit.Button(_tabs, "Tab " + f.Approach, () => Switch(f), out var label, 17);
                var r = (RectTransform)b.transform;
                r.Place(new Vector2(0.5f, 0.5f), new Vector2(x0 + i * (w + gap), 0f), new Vector2(w, 48f));
                _tabViews.Add((b, label, b.GetComponent<Image>(), f));
            }
        }

        public string FrontName(FrontDef f)
        {
            var s = _data.Strings;
            string dir = s.Get("approach." + f.Approach);
            return f.Zone == null ? dir : dir + " · " + s.Get("place." + f.Zone);
        }

        /// <summary>매 프레임 (컨트롤러가 부른다).</summary>
        public void Tick(World world, float alpha)
        {
            var battle = world != null && world.Run.Phase == RunPhase.Battle ? world.Battle : null;
            if (battle != _battle) ResetFor(world, battle);
            if (battle == null) { if (Active) Exit(); return; }

            var status = BattleFronts.Status(battle, _fronts, _center);
            foreach (var s in status)
            {
                if (!s.Engaged || _engagedSeen.Contains(s.Front.Approach)) continue;
                _engagedSeen.Add(s.Front.Approach);
                if (Enabled && !Active) Enter(s.Front, true);
                else if (Active && s.Front != Current) Splash(FrontName(s.Front) + " 교전 시작!");
            }

            if (_wantExit) { _wantExit = false; if (Active) Exit(); }
            if (!Active) return;

            UpdateUi(status);
            UpdateUnits(battle, alpha);
            UpdateCamera();
            if (_splash.gameObject.activeSelf && Time.unscaledTime >= _splashUntil) _splash.gameObject.SetActive(false);
        }

        /// <summary>교전 화면 토글 (Tab). 맵에 있으면 가장 붐비는 교전 전선으로 들어간다.</summary>
        public void Toggle(World world)
        {
            if (Active) { Exit(); return; }
            var battle = world?.Battle;
            if (battle == null || _fronts.Count == 0) return;
            var status = BattleFronts.Status(battle, _fronts, _center);
            var pick = status.Where(s => s.Engaged).OrderByDescending(s => s.EnemiesUp + s.AlliesUp).FirstOrDefault()
                       ?? status.OrderByDescending(s => s.EnemiesUp).First();
            Enter(pick.Front, false);
        }

        void ResetFor(World world, BattleSim battle)
        {
            if (Active) Exit();
            _battle = battle;
            _engagedSeen.Clear();
            ClearFigures();
            _lastStep = long.MinValue;
            if (battle != null)
            {
                _fronts = BattleFronts.Build(world.Map.Def);
                _center = BattleFronts.KeepCenter(world.Map.Def);
                RebuildTabs();
            }
        }

        void Enter(FrontDef front, bool announce)
        {
            Current = front;
            ClearFigures();
            _lastStep = long.MinValue;
            Active = true;
            _camera.enabled = true;
            _overlay.Visible = true;
            if (_hudCanvas != null) _hudCanvas.enabled = false;
            _camX = StageOrigin.x + 4f;
            BuildWall(front);
            Splash(FrontName(front) + (announce ? " 교전!" : ""));
        }

        /// <summary>그 접근로 전선의 교전 화면을 바깥(실제 웨이브 전황판)에서 연다. 그 전선이 아직 없으면 거짓.</summary>
        public bool ShowApproach(string approach, bool announce)
        {
            var front = _fronts.Find(f => f.Approach == approach);
            if (front == null || _battle == null) return false;
            if (!(Active && front == Current)) Enter(front, announce);
            return true;
        }

        void Switch(FrontDef front)
        {
            if (front == Current) return;
            Enter(front, false);
        }

        public void Exit()
        {
            Active = false;
            Current = null;
            _camera.enabled = false;
            _overlay.Visible = false;
            _overlay.Clear();
            if (_hudCanvas != null) _hudCanvas.enabled = true;
            ClearFigures();
        }

        void Splash(string text)
        {
            _splashText.text = text;
            _splash.gameObject.SetActive(true);
            _splashUntil = Time.unscaledTime + SplashSeconds;
        }

        void UpdateUi(List<FrontStatus> status)
        {
            var cur = status.FirstOrDefault(s => s.Front == Current);
            if (cur != null)
                _bannerText.text = FrontName(Current) + "   아군 " + cur.AlliesUp + "/" + cur.Allies + "  ·  적 " + cur.EnemiesUp + "/" + cur.Enemies
                                   + (_battle != null ? "   ·   " + Mathf.FloorToInt(_battle.Time) + "초" : "");
            foreach (var t in _tabViews)
            {
                var s = status.FirstOrDefault(x => x.Front == t.front);
                if (s == null) continue;
                string mark = s.Engaged ? "● " : "";
                t.label.text = mark + FrontName(t.front) + "  " + s.AlliesUp + " : " + s.EnemiesUp;
                if (t.image != null)
                    t.image.color = t.front == Current ? UiTheme.GoldLight : s.Engaged ? new Color(1f, 0.78f, 0.7f) : Color.white;
            }
        }

        void UpdateUnits(BattleSim battle, float alpha)
        {
            bool newStep = battle.StepCount != _lastStep;
            bool first = _lastStep == long.MinValue;
            _lastStep = battle.StepCount;
            float now = Time.unscaledTime;

            var present = new HashSet<UnitKey>();
            foreach (var u in battle.Units)
            {
                if (u.Escaped) continue;
                if (u.Key.Side == BattleSide.Resident && u.Zone == null) continue;
                if (BattleFronts.FrontOf(_fronts, _center, u) != Current) continue;
                present.Add(u.Key);
                if (!_figs.TryGetValue(u.Key, out var f))
                {
                    f = _figures.Create(_units, u);
                    _figs[u.Key] = f;
                    first = true;
                }
                var (along, side) = BattleFronts.Project(Current, u.Position);
                bool onWall = u.Key.Side == BattleSide.Resident && Mathf.Abs(along) <= WallThick * 0.5f + 0.1f && !u.Down;
                var target = StageOrigin + new Vector3(along * AlongScale, onWall ? WallHeight : 0f, side * SideScale);
                if (newStep || !f.Placed)
                {
                    f.From = f.Placed && !first ? f.To : target;
                    f.To = target;
                    f.Placed = true;
                }
                var p = Vector3.Lerp(f.From, f.To, alpha);
                f.Root.position = p;
                var move = f.To - f.From;
                bool walking = move.sqrMagnitude > 1e-6f && !u.Down;
                Vector3 facing = walking ? new Vector3(move.x, 0f, move.z) : (u.Key.Side == BattleSide.Resident ? Vector3.right : Vector3.left);
                if (u.Target.HasValue && _figs.TryGetValue(u.Target.Value, out var tf) && !walking)
                {
                    var d = tf.Root.position - f.Root.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 1e-4f) facing = d;
                }
                if (facing.sqrMagnitude > 1e-6f)
                    f.Root.rotation = Quaternion.Slerp(f.Root.rotation, Quaternion.LookRotation(facing.normalized, Vector3.up), 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                _figures.Play(f, BattleMotion.Choose(battle, u, walking, now < f.AttackUntil));
            }

            foreach (var key in _figs.Keys.Where(k => !present.Contains(k)).ToList())
            {
                if (_figs[key].Root != null) Destroy(_figs[key].Root.gameObject);
                _figs.Remove(key);
            }

            if (newStep)
                foreach (var a in battle.LastAttacks)
                {
                    if (_figs.TryGetValue(a.Attacker, out var af)) af.AttackUntil = now + AttackShow;
                    if (!_figs.TryGetValue(a.Target, out var tf)) continue;
                    var head = tf.Root.position + Vector3.up * (tf.Height + 0.3f);
                    if (a.Hit) _overlay.Popup(head, Mathf.CeilToInt(a.Damage).ToString(), a.Target.Side == BattleSide.Resident ? new Color(1f, 0.45f, 0.4f) : Color.white);
                    else _overlay.Popup(head, "빗나감", new Color(0.8f, 0.8f, 0.8f), 18);
                }

            _overlay.BeginFrame();
            foreach (var u in battle.Units)
            {
                if (!_figs.TryGetValue(u.Key, out var f) || u.Down) continue;
                string name = u.Character != null ? u.Character.Name : null;
                _overlay.Bar(u.Key.ToString(), f.Root.position + Vector3.up * (f.Height + 0.15f), u.HpRatio,
                    u.Key.Side == BattleSide.Resident ? AllyBar : EnemyBar, name);
            }
            _overlay.EndFrame();
        }

        void UpdateCamera()
        {
            float allyFront = float.MinValue, enemyNear = float.MaxValue;
            foreach (var f in _figs.Values)
            {
                if (f.Root == null) continue;
                float x = f.Root.position.x;
                if (f.Key.Side == BattleSide.Resident) allyFront = Mathf.Max(allyFront, x);
                else enemyNear = Mathf.Min(enemyNear, x);
            }
            float goal;
            if (allyFront > float.MinValue && enemyNear < float.MaxValue) goal = (allyFront + Mathf.Min(enemyNear, allyFront + 14f)) * 0.5f;
            else if (allyFront > float.MinValue) goal = allyFront + 3f;
            else if (enemyNear < float.MaxValue) goal = enemyNear - 3f;
            else goal = StageOrigin.x + 4f;
            _camX = Mathf.Lerp(_camX, goal, 1f - Mathf.Exp(-CamFollow * Time.unscaledDeltaTime));
            var rot = Quaternion.Euler(CamPitch, CamYaw, 0f);
            var look = new Vector3(_camX, 0.6f, StageOrigin.z);
            _camera.transform.SetPositionAndRotation(look - rot * Vector3.forward * CamDistance, rot);
        }

        void ClearFigures()
        {
            foreach (var f in _figs.Values) if (f.Root != null) Destroy(f.Root.gameObject);
            _figs.Clear();
        }
    }
}
