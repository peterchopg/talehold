using System.Collections.Generic;
using System.Linq;
using Talehold.View.Ui;
using Talehold.View.World3D;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 4방향 방어 전황판: 방면마다 실시간 미리보기·체력바·전황 요약 카드를 한눈에 보여 주고,
    /// 카드(또는 1~4 키)를 누르면 그 교전을 옆에서 가까이 비추는 전투 화면으로 들어간다(Tab·Esc로 전황판, ◀▶로 다른 방면).
    /// 규칙은 건드리지 않고 SiegeSim을 읽기만 한다.
    /// </summary>
    public sealed partial class SiegeScreen
    {
        const int PreviewW = 384, PreviewH = 216;
        static readonly Color Good = new Color(0.3f, 0.6f, 0.28f), Even = new Color(0.75f, 0.6f, 0.2f), Bad = new Color(0.82f, 0.42f, 0.2f), Danger = new Color(0.75f, 0.18f, 0.14f), Quiet = new Color(0.45f, 0.45f, 0.45f);

        sealed class FrontView
        {
            public int Index;
            public RectTransform Card;
            public Text Title, Status, Units, Feed;
            public RectTransform WallFill, AllyFill, EnemyFill;
            public Text WallText, AllyText, EnemyText;
            public Camera Cam;
            public RenderTexture Rt;
            public RawImage Preview;
            public Vector3 Look;
            public readonly List<string> Events = new List<string>();
            public bool WasBreached;
            public int SeenSpawned;
            public readonly HashSet<int> SeenDown = new HashSet<int>();
            public readonly HashSet<TrialSpeech> SeenSpeech = new HashSet<TrialSpeech>();
            // 자세히 보기 중 왼쪽 줄의 작은 카드 (다른 방면도 동시에)
            public RectTransform Mini;
            public Image MiniFrame;
            public Text MiniTitle, MiniStatus, MiniForce;
            public RectTransform MiniWall;
            public int Danger;
            public string StatusText;
            public Color StatusColor;
        }

        int _rendererIndex = -1;
        readonly List<FrontView> _fronts = new List<FrontView>();
        RectTransform _overview, _detail, _detailRoster, _logPanel, _cardsPanel;
        Text _detailTitle, _detailStatus, _detailFeed, _detailRosterText;
        Camera _detailCam;
        int _detailIndex = -1;
        bool _overviewHidden, _previews = true;
        Vector3 _detailLook;
        RectTransform _summary;
        Text _summaryHead, _summarySectors, _summaryAlerts;
        RectTransform _tugAlly;
        int _dangerIndex = -1;
        float _summaryNext;
        static readonly string[] SideButtons = { "Focus0", "Focus1", "Focus2", "Focus3", "FocusKeep", "ForceWeather", "ForceEvent" };

        Camera ActiveCamera => _detailIndex >= 0 && _detailCam != null ? _detailCam : _cam.Camera;

        // ───────────────────────── 만들기·정리 ─────────────────────────

        Camera MakeBattleCamera(string name, RenderTexture target)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 220f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.22f, 0.27f, 0.18f);
            cam.depth = 15f;
            cam.targetTexture = target;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            if (_rendererIndex >= 0) data.SetRenderer(_rendererIndex);
            return cam;
        }

        void BuildFronts()
        {
            EndFronts();
            _overview = UiKit.Rect("Overview", _root);
            _overview.Fill();
            float w = 330f, gap = 10f;
            int n = _sim.Sectors.Count;
            // 화면 아래 오른쪽에 방면 카드를 북·서·동·남 순이 아니라 시뮬 순서대로 한 줄로
            for (int i = 0; i < n; i++)
            {
                var s = _sim.Sectors[i];
                var v = new FrontView { Index = i };
                var card = UiKit.Panel(_overview, "Front " + i);
                card.Place(new Vector2(1f, 0f), new Vector2(-20f - (n - 1 - i) * (w + gap), 20f), new Vector2(w, 318f));
                var img = card.GetComponent<Image>();
                if (img != null) img.raycastTarget = true;
                int k = i;
                var btn = card.gameObject.AddComponent<Button>();
                btn.onClick.AddListener(() => OpenDetail(k));
                var inner = UiKit.Inner(card);
                v.Card = card;

                v.Rt = new RenderTexture(PreviewW, PreviewH, 16) { name = "FrontPreview" + i };
                v.Cam = MakeBattleCamera("Front Preview " + i, v.Rt);
                v.Cam.fieldOfView = 44f;
                var raw = new GameObject("Preview", typeof(RectTransform)).AddComponent<RawImage>();
                raw.transform.SetParent(inner, false);
                raw.texture = v.Rt;
                raw.raycastTarget = false;
                raw.rectTransform.anchorMin = raw.rectTransform.anchorMax = raw.rectTransform.pivot = new Vector2(0.5f, 1f);
                raw.rectTransform.sizeDelta = new Vector2(w - 20f, (w - 20f) * PreviewH / PreviewW);
                raw.rectTransform.anchoredPosition = new Vector2(0f, -8f);
                v.Preview = raw;

                v.Title = Label(inner, "T", 17, Color.white, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(18, -14), new Vector2(w - 40, 24), $"{i + 1}  {s.Name}");
                v.Title.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
                v.Status = Label(inner, "S", 17, Color.white, FontStyle.Bold, TextAnchor.UpperRight, new Vector2(1, 1), new Vector2(-18, -14), new Vector2(160, 24), "");
                v.Status.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
                v.Feed = Label(inner, "F", 13, Color.white, FontStyle.Normal, TextAnchor.LowerLeft, new Vector2(0, 1), new Vector2(18, -60), new Vector2(w - 40, 120), "");
                v.Feed.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);

                float y = -(8f + (w - 20f) * PreviewH / PreviewW) - 8f;
                v.WallFill = MiniBar(inner, "Wall", y, WallBar, out v.WallText); y -= 22f;
                v.AllyFill = MiniBar(inner, "Ally", y, AllyBar, out v.AllyText); y -= 22f;
                v.EnemyFill = MiniBar(inner, "Enemy", y, EnemyBar, out v.EnemyText); y -= 20f;
                v.Units = Label(inner, "U", 13, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(14, y), new Vector2(w - 30, 18), "");
                _fronts.Add(v);
            }
            var hint = Label(_overview, "Hint", 15, UiTheme.InkMuted, FontStyle.Bold, TextAnchor.MiddleRight, new Vector2(1f, 0f), new Vector2(-24f, 344f), new Vector2(1100f, 24f),
                "카드를 누르거나 1~4: 그 교전 자세히 보기   ·   H: 전황판 숨기기   ·   P: 미리보기 켜기/끄기");
            hint.gameObject.AddComponent<Outline>().effectColor = new Color(1f, 1f, 1f, 0.6f);
            BuildSummary();
            _detailCam = MakeBattleCamera("Front Detail Camera", null);
            _detailCam.depth = 20f;
            _detailCam.fieldOfView = 34f;
            _detailCam.enabled = false;
            ApplyPreviewSetting();
        }

        RectTransform MiniBar(Transform parent, string name, float y, Color color, out Text label)
        {
            var bar = UiKit.Bar(parent, name, out var fill, out var fillImg);
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0f, 1f);
            bar.sizeDelta = new Vector2(150f, 12f);
            bar.anchoredPosition = new Vector2(14f, y - 4f);
            fillImg.color = color;
            label = Label(parent, name + "Text", 13, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(172f, y), new Vector2(150f, 20f), "");
            return fill;
        }

        void EndFronts()
        {
            CloseDetail();
            foreach (var v in _fronts)
            {
                if (v.Cam != null) { v.Cam.targetTexture = null; Destroy(v.Cam.gameObject); }
                if (v.Rt != null) { v.Rt.Release(); Destroy(v.Rt); }
            }
            _fronts.Clear();
            if (_detailCam != null) Destroy(_detailCam.gameObject);
            _detailCam = null;
            if (_overview != null) Destroy(_overview.gameObject);
            _overview = null;
            if (_summary != null) Destroy(_summary.gameObject);
            _summary = null;
            _dangerIndex = -1;
        }

        void ApplyPreviewSetting()
        {
            foreach (var v in _fronts)
            {
                bool on = _previews && (_detailIndex >= 0 || !_overviewHidden);
                if (v.Cam != null) v.Cam.enabled = on;
                if (v.Preview != null) v.Preview.color = _previews ? Color.white : new Color(0.15f, 0.17f, 0.13f);
            }
            if (_overview != null) _overview.gameObject.SetActive(!_overviewHidden && _detailIndex < 0);
            if (_summary != null) _summary.gameObject.SetActive(!_overviewHidden || _detailIndex >= 0);
            foreach (var n in SideButtons)
            {
                var b = _root.Find(n);
                if (b != null) b.gameObject.SetActive(_detailIndex < 0);
            }
        }

        // ───────────────────────── 매 프레임 ─────────────────────────

        void UpdateFronts()
        {
            if (_sim == null || _fronts.Count == 0) return;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) OpenDetail(0);
                if (kb.digit2Key.wasPressedThisFrame) OpenDetail(1);
                if (kb.digit3Key.wasPressedThisFrame) OpenDetail(2);
                if (kb.digit4Key.wasPressedThisFrame) OpenDetail(3);
                if ((kb.tabKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame) && _detailIndex >= 0) CloseDetail();
                if (kb.hKey.wasPressedThisFrame && _detailIndex < 0) { _overviewHidden = !_overviewHidden; ApplyPreviewSetting(); }
                if (kb.pKey.wasPressedThisFrame) { _previews = !_previews; ApplyPreviewSetting(); }
                if (kb.gKey.wasPressedThisFrame && _dangerIndex >= 0) OpenDetail(_dangerIndex);
                if (_detailIndex >= 0 && (kb.leftBracketKey.wasPressedThisFrame || kb.commaKey.wasPressedThisFrame)) OpenDetail((_detailIndex + _fronts.Count - 1) % _fronts.Count);
                if (_detailIndex >= 0 && (kb.rightBracketKey.wasPressedThisFrame || kb.periodKey.wasPressedThisFrame)) OpenDetail((_detailIndex + 1) % _fronts.Count);
            }
            foreach (var v in _fronts)
            {
                CollectEvents(v);
                var s = _sim.Sectors[v.Index];
                var (allies, enemies) = Sides(v.Index);
                float allyHp = allies.Sum(u => u.Hp), allyMax = allies.Sum(u => u.MaxHp);
                float enemyHp = enemies.Where(u => u.Alive).Sum(u => u.Hp), enemyMax = Mathf.Max(1f, enemies.Sum(u => u.MaxHp));
                int waiting = s.Planned - s.Spawned;
                var (status, color) = StatusOf(s, allies, enemies, waiting);
                v.Status.text = status;
                v.Status.color = color;
                v.StatusText = status;
                v.StatusColor = color;
                v.Danger = DangerOf(s, allies, enemies);
                if (v.Mini != null)
                {
                    v.MiniStatus.text = status;
                    v.MiniStatus.color = color;
                    UiKit.SetBar(v.MiniWall, s.WallHp / Mathf.Max(1f, s.WallMax));
                    v.MiniForce.text = $"아군 {allies.Count(u => u.Alive)} vs 적 {enemies.Count(u => u.Alive)}" + (waiting > 0 ? $" (+{waiting})" : "");
                    bool cur = v.Index == _detailIndex;
                    v.MiniFrame.color = cur ? UiTheme.GoldLight : v.Danger >= 80 ? new Color(0.85f, 0.3f, 0.25f) : new Color(0.2f, 0.15f, 0.1f, 0.9f);
                }
                UiKit.SetBar(v.WallFill, s.WallHp / Mathf.Max(1f, s.WallMax));
                v.WallText.text = s.Breached ? "성벽 붕괴" : $"성벽 {Mathf.RoundToInt(s.WallHp)}/{Mathf.RoundToInt(s.WallMax)}";
                UiKit.SetBar(v.AllyFill, allyMax <= 0f ? 0f : allyHp / allyMax);
                v.AllyText.text = $"아군 {allies.Count(u => u.Alive)}/{allies.Count}";
                UiKit.SetBar(v.EnemyFill, enemyHp / enemyMax);
                v.EnemyText.text = $"적 {enemies.Count(u => u.Alive)}" + (waiting > 0 ? $" (+{waiting} 대기)" : "");
                int kills = enemies.Count(u => u.Down);
                v.Units.text = $"처치 {kills}" + (s.Tower ? " · 망루" : "") + (s.Barricade ? $" · 바리케이드 {Mathf.RoundToInt(s.BarricadeHp)}" : "");
                v.Feed.text = string.Join("\n", v.Events.Skip(System.Math.Max(0, v.Events.Count - 4)));
                v.Look = Vector3.Lerp(v.Look == Vector3.zero ? FocusPoint(v.Index) : v.Look, FocusPoint(v.Index), 1f - Mathf.Exp(-2f * Time.unscaledDeltaTime));
                if (v.Cam != null && v.Cam.enabled) PlaceSideCamera(v.Cam, v.Index, v.Look, 9.5f, 3.4f);
            }
            if (_detailIndex >= 0) UpdateDetail();
            UpdateSummary();
        }

        (List<TrialUnit> allies, List<TrialUnit> enemies) Sides(int sector)
        {
            var allies = _sim.Units.Where(u => u.Side == 0 && u.Sector == sector && !u.Summoned && !u.Fled).ToList();
            var enemies = _sim.Units.Where(u => u.Side == 1 && u.Sector == sector && !u.Summoned).ToList();
            return (allies, enemies);
        }

        static (string, Color) StatusOf(SiegeSector s, List<TrialUnit> allies, List<TrialUnit> enemies, int waiting)
        {
            int foes = enemies.Count(u => u.Alive);
            if (s.Breached) return ("붕괴 — 성채 앞", Danger);
            if (foes == 0) return waiting > 0 ? ($"대기 · 적 +{waiting}", Quiet) : ("정리됨", Good);
            if (s.WallHp < s.WallMax * 0.3f) return ("위험! 성벽", Danger);
            float a = allies.Where(u => u.Alive).Sum(u => u.Hp), e = enemies.Where(u => u.Alive).Sum(u => u.Hp);
            float r = a / Mathf.Max(1f, a + e);
            if (allies.Count(u => u.Alive) == 0) return ("무방비!", Danger);
            return r > 0.62f ? ("⚔ 우세", Good) : r > 0.4f ? ("⚔ 팽팽", Even) : ("⚔ 열세", Bad);
        }

        /// <summary>방면별 사건 줄: 쓰러짐·적 도착·성벽 붕괴·그 방면 사람의 대사.</summary>
        void CollectEvents(FrontView v)
        {
            var s = _sim.Sectors[v.Index];
            string t = $"{(int)_sim.Time / 60}:{(int)_sim.Time % 60:00}";
            if (s.Spawned > v.SeenSpawned) { v.Events.Add($"{t} 적 {s.Spawned - v.SeenSpawned} 도착"); v.SeenSpawned = s.Spawned; }
            if (s.Breached && !v.WasBreached) { v.Events.Add($"{t} ▼ 성벽이 무너졌다!"); v.WasBreached = true; }
            foreach (var u in _sim.Units)
            {
                if (u.Sector != v.Index || !u.Down || u.Summoned || !v.SeenDown.Add(u.Id)) continue;
                v.Events.Add(u.Side == 0 ? $"{t} ✕ {u.Name} 쓰러짐" : $"{t} {u.Name} 격파");
            }
            foreach (var sp in _sim.Speeches)
            {
                if (sp.Unit == null || sp.Unit.Sector != v.Index || !v.SeenSpeech.Add(sp)) continue;
                v.Events.Add($"{t} {sp.Unit.Name}: {sp.Text}");
            }
            v.SeenSpeech.RemoveWhere(sp => !_sim.Speeches.Contains(sp));
            if (v.Events.Count > 40) v.Events.RemoveRange(0, v.Events.Count - 40);
        }

        /// <summary>그 방면 교전의 중심(살아 있는 유닛 평균, 없으면 성벽 바깥).</summary>
        Vector3 FocusPoint(int sector)
        {
            var s = _sim.Sectors[sector];
            float sx = 0f, sz = 0f;
            int n = 0;
            foreach (var u in _sim.Units)
            {
                if (u.Sector != sector || !u.Alive) continue;
                sx += u.X; sz += u.Z; n++;
            }
            var (wx, wz) = s.At(2f, 0f);
            if (n == 0) return W(wx, wz);
            // 성벽 쪽으로 조금 당겨 성벽·성문이 함께 보이게
            return Vector3.Lerp(W(sx / n, sz / n), W(wx, wz), 0.25f);
        }

        /// <summary>옆에서 보는 전투 카메라: 화면 오른쪽이 성 바깥(적이 오는 쪽), 왼쪽이 성 안.</summary>
        void PlaceSideCamera(Camera cam, int sector, Vector3 look, float distance, float height)
        {
            var s = _sim.Sectors[sector];
            var outward = new Vector3(s.OutX, 0f, -s.OutZ);
            if (outward.sqrMagnitude < 1e-4f) outward = Vector3.right;
            outward.Normalize();
            var forward = Vector3.Cross(outward, Vector3.up);
            var pos = look - forward * distance + Vector3.up * height;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look + Vector3.up * 0.9f - pos, Vector3.up));
        }

        // ───────────────────────── 자세히 보기 ─────────────────────────

        void OpenDetail(int index)
        {
            if (_sim == null || index < 0 || index >= _fronts.Count) return;
            bool first = _detailIndex < 0;
            _detailIndex = index;
            _detailLook = FocusPoint(index);
            if (_detailCam != null) _detailCam.enabled = true;
            _overlay.Camera = _detailCam;
            if (_cardsPanel != null) _cardsPanel.gameObject.SetActive(false);
            if (_logPanel != null) _logPanel.gameObject.SetActive(false);
            if (first || _detail == null) BuildDetail();
            ApplyPreviewSetting();
            UpdateDetail();
        }

        void CloseDetail()
        {
            if (_detailIndex < 0) return;
            _detailIndex = -1;
            if (_detailCam != null) _detailCam.enabled = false;
            if (_overlay != null && _cam != null) _overlay.Camera = _cam.Camera;
            if (_detail != null) Destroy(_detail.gameObject);
            _detail = null;
            foreach (var v in _fronts) v.Mini = null;
            if (_cardsPanel != null) _cardsPanel.gameObject.SetActive(true);
            if (_logPanel != null) _logPanel.gameObject.SetActive(true);
            ApplyPreviewSetting();
        }

        void BuildDetail()
        {
            if (_detail != null) Destroy(_detail.gameObject);
            _detail = UiKit.Rect("Detail", _root);
            _detail.Fill();
            foreach (var top in new[] { false }) // 아래 띠만(위는 상단 정보 줄이 보이게)
            {
                var bar = UiKit.Image(_detail, "Letterbox", null, new Color(0f, 0f, 0f, 0.55f), false).rectTransform;
                bar.anchorMin = new Vector2(0f, top ? 1f : 0f);
                bar.anchorMax = new Vector2(1f, top ? 1f : 0f);
                bar.pivot = new Vector2(0.5f, top ? 1f : 0f);
                bar.sizeDelta = new Vector2(0f, top ? 80f : 70f);
                bar.anchoredPosition = Vector2.zero;
            }
            _detailTitle = Label(_detail, "Title", 34, UiTheme.GoldLight, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(330f, -214f), new Vector2(900f, 48f), "");
            _detailTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            _detailStatus = Label(_detail, "Status", 22, Color.white, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(330f, -256f), new Vector2(900f, 32f), "");
            _detailStatus.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);

            var roster = UiKit.Panel(_detail, "Roster");
            roster.Place(new Vector2(1f, 1f), new Vector2(-20f, -90f), new Vector2(470f, 900f));
            _detailRoster = UiKit.Rect("List", UiKit.Inner(roster));
            _detailRoster.Fill(14, 10, 14, 10);

            var feedPanel = UiKit.Panel(_detail, "Feed");
            feedPanel.Place(new Vector2(0f, 0f), new Vector2(320f, 86f), new Vector2(640f, 210f));
            _detailFeed = UiKit.Text(UiKit.Inner(feedPanel), "Text", 15, UiTheme.Ink, TextAnchor.LowerLeft);
            _detailFeed.rectTransform.Fill(14, 10, 14, 10);

            Btn(_detail, "Prev", "◀ 이전 방면", new Vector2(0.5f, 0f), new Vector2(-330f, 12f), new Vector2(200f, 46f), () => OpenDetail((_detailIndex + _fronts.Count - 1) % _fronts.Count), 17);
            Btn(_detail, "Back", "전황판으로 (Tab)", new Vector2(0.5f, 0f), new Vector2(-100f, 12f), new Vector2(240f, 46f), CloseDetail, 17);
            Btn(_detail, "Next", "다음 방면 ▶", new Vector2(0.5f, 0f), new Vector2(150f, 12f), new Vector2(200f, 46f), () => OpenDetail((_detailIndex + 1) % _fronts.Count), 17);
            BuildMiniStrip();
            for (int i = 0; i < _fronts.Count; i++)
            {
                int k = i;
                Btn(_detail, "Jump" + i, $"{i + 1} {_sim.Sectors[i].Name}", new Vector2(0.5f, 0f), new Vector2(380f + i * 150f, 12f), new Vector2(144f, 46f), () => OpenDetail(k), 14);
            }
        }

        void UpdateDetail()
        {
            if (_detail == null || _detailIndex < 0) return;
            var v = _fronts[_detailIndex];
            var s = _sim.Sectors[_detailIndex];
            var (allies, enemies) = Sides(_detailIndex);
            int waiting = s.Planned - s.Spawned;
            var (status, color) = StatusOf(s, allies, enemies, waiting);
            _detailTitle.text = $"{_detailIndex + 1}  {s.Name} 교전";
            _detailStatus.text = $"{status}   ·   {(s.Breached ? "성벽 붕괴" : $"성벽 {Mathf.RoundToInt(s.WallHp)}/{Mathf.RoundToInt(s.WallMax)}")}   ·   아군 {allies.Count(u => u.Alive)}  vs  적 {enemies.Count(u => u.Alive)}" + (waiting > 0 ? $" (+{waiting})" : "");
            _detailStatus.color = color;
            _detailFeed.text = string.Join("\n", v.Events.Skip(System.Math.Max(0, v.Events.Count - 10)));

            _detailLook = Vector3.Lerp(_detailLook, FocusPoint(_detailIndex), 1f - Mathf.Exp(-2.5f * Time.unscaledDeltaTime));
            if (_detailCam != null) PlaceSideCamera(_detailCam, _detailIndex, _detailLook, 11f, 3f);

            DrawRoster(allies, enemies);
        }

        int _rosterSig = -1;

        void DrawRoster(List<TrialUnit> allies, List<TrialUnit> enemies)
        {
            int sig = _detailIndex * 100000 + allies.Count * 1000 + enemies.Count;
            if (sig != _rosterSig)
            {
                _rosterSig = sig;
                UiKit.Clear(_detailRoster);
                float y = 0f;
                RowHeader("아군", AllyBar, ref y);
                foreach (var u in allies) Row(u, ref y);
                y -= 10f;
                RowHeader("적", EnemyBar, ref y);
                foreach (var u in enemies.OrderBy(u => u.Down ? 1 : 0).ThenBy(u => u.Id).Take(22)) Row(u, ref y);
            }
            foreach (Transform row in _detailRoster)
            {
                if (!row.name.StartsWith("Row ")) continue;
                int id = int.Parse(row.name.Substring(4));
                var u = _sim.Units.FirstOrDefault(x => x.Id == id);
                if (u == null) continue;
                var fill = row.Find("Hp/Fill") as RectTransform;
                if (fill != null) UiKit.SetBar(fill, u.Alive ? u.HpRatio : 0f);
                var txt = row.Find("Info")?.GetComponent<Text>();
                if (txt != null) txt.text = RowInfo(u);
            }
        }

        void RowHeader(string text, Color color, ref float y)
        {
            var t = Label(_detailRoster, "Header", 18, color * 0.8f, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(4f, y - 14f), new Vector2(420f, 26f), text);
            y -= 30f;
        }

        void Row(TrialUnit u, ref float y)
        {
            var row = UiKit.Rect("Row " + u.Id, _detailRoster);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.sizeDelta = new Vector2(0f, 34f);
            row.anchoredPosition = new Vector2(0f, y);
            Label(row, "Name", 15, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(4f, -9f), new Vector2(200f, 18f),
                u.Side == 0 ? $"{u.Name} · {u.ClassName}" : u.Name);
            var bar = UiKit.Bar(row, "Hp", out var fill, out var fillImg);
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0f, 1f);
            bar.sizeDelta = new Vector2(190f, 9f);
            bar.anchoredPosition = new Vector2(4f, -22f);
            fillImg.color = u.Side == 0 ? AllyBar : EnemyBar;
            fill.name = "Fill";
            UiKit.SetBar(fill, u.HpRatio);
            Label(row, "Info", 13, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(210f, -16f), new Vector2(230f, 30f), RowInfo(u));
            y -= 36f;
        }

        string RowInfo(TrialUnit u)
        {
            if (u.Fled) return "이탈";
            if (u.Down) return "쓰러짐";
            float t = _sim.Time;
            string state = u.Raging ? "광폭화" : u.Fleeing ? "도주 중" : t < u.StunUntil ? "기절" : t < u.ConfuseUntil ? "혼란" : t < u.RootUntil ? "묶임" : u.Stealth ? "은신" : t < u.FrenzyUntil ? "광기" : "";
            string doing = u.Target != null && u.Target.Alive ? "→ " + u.Target.Name : u.SiegeTarget != null ? "→ " + (u.SiegeTarget == "keep" ? "성채" : u.SiegeTarget == "barricade" ? "바리케이드" : "성벽") : u.Side == 0 ? PostName(u.Post ?? "") : "";
            return $"{Mathf.CeilToInt(u.Hp)}/{Mathf.CeilToInt(u.MaxHp)}  {doing}" + (state.Length > 0 ? $"  [{state}]" : "");
        }
    
        // ───────────────────────── 다른 방면 동시에 보기 ─────────────────────────

        /// <summary>자세히 보기 왼쪽: 네 방면의 작은 실시간 화면. 지금 보는 방면은 금색 테두리, 위험한 방면은 빨간 테두리. 누르면 바로 전환.</summary>
        void BuildMiniStrip()
        {
            float w = 280f, previewH = w * PreviewH / PreviewW, h = previewH + 50f;
            for (int i = 0; i < _fronts.Count; i++)
            {
                var v = _fronts[i];
                int k = i;
                var frame = UiKit.Image(_detail, "Mini " + i, null, new Color(0.2f, 0.15f, 0.1f, 0.9f), false);
                frame.raycastTarget = true;
                var r = frame.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
                r.sizeDelta = new Vector2(w + 8f, h + 8f);
                r.anchoredPosition = new Vector2(16f, -88f - i * (h + 14f));
                frame.gameObject.AddComponent<Button>().onClick.AddListener(() => OpenDetail(k));
                var raw = new GameObject("Preview", typeof(RectTransform)).AddComponent<RawImage>();
                raw.transform.SetParent(r, false);
                raw.texture = v.Rt;
                raw.raycastTarget = false;
                raw.color = _previews ? Color.white : new Color(0.15f, 0.17f, 0.13f);
                raw.rectTransform.anchorMin = raw.rectTransform.anchorMax = raw.rectTransform.pivot = new Vector2(0.5f, 1f);
                raw.rectTransform.sizeDelta = new Vector2(w, previewH);
                raw.rectTransform.anchoredPosition = new Vector2(0f, -4f);
                var info = UiKit.Image(r, "Info", null, new Color(0.95f, 0.91f, 0.82f), false).rectTransform;
                info.anchorMin = info.anchorMax = info.pivot = new Vector2(0.5f, 0f);
                info.sizeDelta = new Vector2(w, 46f);
                info.anchoredPosition = new Vector2(0f, 4f);
                v.MiniTitle = Label(r, "T", 15, Color.white, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(10, -10), new Vector2(w - 20, 22), $"{i + 1}  {_sim.Sectors[i].Name}");
                v.MiniTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
                v.MiniStatus = Label(r, "S", 15, Color.white, FontStyle.Bold, TextAnchor.UpperRight, new Vector2(1, 1), new Vector2(-10, -10), new Vector2(150, 22), "");
                v.MiniStatus.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
                var bar = UiKit.Bar(info, "Wall", out var fill, out var fillImg);
                bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0f, 1f);
                bar.sizeDelta = new Vector2(100f, 10f);
                bar.anchoredPosition = new Vector2(8f, -10f);
                fillImg.color = WallBar;
                v.MiniWall = fill;
                Label(info, "WallL", 12, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(8f, -32f), new Vector2(100f, 18f), "성벽");
                v.MiniForce = Label(info, "Force", 14, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(116f, -23f), new Vector2(w - 120f, 30f), "");
                v.MiniFrame = frame;
                v.Mini = r;
            }
        }

        // ───────────────────────── 전황 요약 ─────────────────────────

        static int DangerOf(SiegeSector s, List<TrialUnit> allies, List<TrialUnit> enemies)
        {
            int foes = enemies.Count(u => u.Alive);
            if (foes == 0) return s.Breached ? 30 : 0;
            if (s.Breached) return 100;
            if (allies.Count(u => u.Alive) == 0) return 95;
            float wall = s.WallHp / Mathf.Max(1f, s.WallMax);
            if (wall < 0.3f) return 85;
            float a = allies.Where(u => u.Alive).Sum(u => u.Hp), e = enemies.Where(u => u.Alive).Sum(u => u.Hp);
            float r = a / Mathf.Max(1f, a + e);
            return r < 0.4f ? 70 : r < 0.62f ? 45 : wall < 0.6f ? 35 : 20;
        }

        static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        /// <summary>화면 위 가운데: 전체 우열(줄다리기 막대), 방면별 한 줄 요약, 경고, 가장 위험한 방면으로 가기.</summary>
        void BuildSummary()
        {
            _summary = UiKit.Panel(_root, "Summary");
            _summary.Place(new Vector2(0.5f, 1f), new Vector2(-40f, -84f), new Vector2(900f, 118f));
            var inner = UiKit.Inner(_summary);
            _summaryHead = Label(inner, "Head", 18, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(16f, -16f), new Vector2(300f, 26f), "");
            var tug = UiKit.Bar(inner, "Tug", out var fill, out var fillImg);
            tug.anchorMin = tug.anchorMax = tug.pivot = new Vector2(0f, 1f);
            tug.sizeDelta = new Vector2(330f, 14f);
            tug.anchoredPosition = new Vector2(320f, -10f);
            tug.GetComponent<Image>().color = EnemyBar;
            fillImg.color = AllyBar;
            _tugAlly = fill;
            _summarySectors = Label(inner, "Sectors", 16, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(16f, -46f), new Vector2(860f, 26f), "");
            _summaryAlerts = Label(inner, "Alerts", 15, Danger, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(16f, -78f), new Vector2(640f, 26f), "");
            Btn(inner, "GoDanger", "위험 방면 보기 (G)", new Vector2(1, 1), new Vector2(-12f, -64f), new Vector2(200f, 40f), () => { if (_dangerIndex >= 0) OpenDetail(_dangerIndex); }, 15);
        }

        void UpdateSummary()
        {
            if (_summary == null || Time.unscaledTime < _summaryNext) return;
            _summaryNext = Time.unscaledTime + 0.25f;
            float a = 0f, e = 0f;
            foreach (var u in _sim.Units)
            {
                if (!u.Alive || u.Summoned) continue;
                if (u.Side == 0) a += u.Hp; else e += u.Hp;
            }
            e += _sim.PendingCount * 60f; // 아직 오지 않은 적도 대략 반영
            float r = a / Mathf.Max(1f, a + e);
            string overall = r > 0.6f ? $"<color={Hex(Good)}>우세</color>" : r > 0.42f ? $"<color={Hex(Even)}>팽팽</color>" : $"<color={Hex(Danger)}>열세</color>";
            _summaryHead.text = $"전체 전황: {overall}   성채 {Mathf.RoundToInt(_sim.KeepHp / Mathf.Max(1f, _sim.KeepMax) * 100f)}%";
            UiKit.SetBar(_tugAlly, r);

            var parts = new List<string>();
            foreach (var v in _fronts)
            {
                string dir = _sim.Sectors[v.Index].Name.Replace("쪽 성문", "문").Replace("벽", "");
                string mark = v.Index == _detailIndex ? "▶" : "";
                parts.Add($"{mark}{v.Index + 1} {dir} <color={Hex(v.StatusColor)}>{v.StatusText}</color>");
            }
            _summarySectors.text = string.Join("   ·   ", parts);

            var alerts = new List<string>();
            var ranked = _fronts.OrderByDescending(v => v.Danger).ThenBy(v => v.Index).ToList();
            _dangerIndex = ranked.Count > 0 && ranked[0].Danger >= 40 ? ranked[0].Index : -1;
            foreach (var v in ranked.Where(v => v.Danger >= 40).Take(2))
            {
                var s = _sim.Sectors[v.Index];
                var (allies, enemies) = Sides(v.Index);
                string why = s.Breached ? "성벽 붕괴, 적이 성채로" : allies.Count(u => u.Alive) == 0 ? "지키는 아군이 없다" :
                    s.WallHp < s.WallMax * 0.3f ? $"성벽 {Mathf.RoundToInt(s.WallHp / Mathf.Max(1f, s.WallMax) * 100f)}%, 무너지기 직전" :
                    $"아군 {allies.Count(u => u.Alive)} vs 적 {enemies.Count(u => u.Alive)}, 밀리는 중";
                alerts.Add($"⚠ {s.Name}: {why}");
            }
            if (_sim.KeepHp < _sim.KeepMax * 0.5f) alerts.Add($"⚠ 성채 체력 {Mathf.RoundToInt(_sim.KeepHp / Mathf.Max(1f, _sim.KeepMax) * 100f)}%");
            if (alerts.Count == 0)
            {
                var next = _sim.Sectors.Where(s => s.Planned > s.Spawned).OrderByDescending(s => s.Planned - s.Spawned).FirstOrDefault();
                alerts.Add(next != null ? $"다음 침공: {next.Name} +{next.Planned - next.Spawned}" : "모든 방면 안정");
                _summaryAlerts.color = UiTheme.InkMuted;
            }
            else _summaryAlerts.color = Danger;
            _summaryAlerts.text = string.Join("    ", alerts.Take(2));
        }
    }
}
