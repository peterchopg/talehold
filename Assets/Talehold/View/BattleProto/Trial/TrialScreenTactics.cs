using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 시험의 장 전술 화면: 전투 전 작전 회의(분대 전선마다 전략) → 선전포고·대화 컷신 → 전투 중 돌발 사건 창과 방어 룰렛.
    /// 규칙은 TrialSim(TrialTactics.cs)이 정하고, 여기서는 고르기·보여 주기만 한다.
    /// </summary>
    public sealed partial class TrialScreen
    {
        enum Phase { Strategy, Omen, Prelude, Fight }

        static readonly Color AllyName = new Color(0.25f, 0.42f, 0.72f), EnemyName = new Color(0.7f, 0.2f, 0.16f), Narrator = new Color(0.55f, 0.42f, 0.15f);
        internal static readonly Dictionary<string, Color> SlotColors = new Dictionary<string, Color>
        {
            { "great", new Color(0.95f, 0.78f, 0.25f) }, { "success", new Color(0.45f, 0.72f, 0.4f) }, { "partial", new Color(0.85f, 0.8f, 0.45f) },
            { "fail", new Color(0.88f, 0.48f, 0.3f) }, { "disaster", new Color(0.55f, 0.16f, 0.14f) },
        };
        static Sprite _disc;

        Phase _phase = Phase.Fight;
        RectTransform _tactics, _incidentView;
        int _preludeIndex;
        float _typeStart;
        Text _dialogText, _dialogName;
        float? _focusX;
        int _talkingId = -1;
        bool _autoWheel;
        bool _wheelBusy;
        TrialIncident _shownIncident;
        Text _incidentTimer;
        System.Action _incidentSpin;
        bool _incidentAutoSpun;

        bool Cinematic => _sim != null && _phase != Phase.Fight;
        bool IncidentOpen => _incidentView != null;

        /// <summary>BeginBattleView 다음에: 룰렛은 화면이 돌리고, 작전 회의부터 연다.</summary>
        void StartTactics()
        {
            _sim.AutoResolveIncidents = false;
            _phase = Phase.Strategy;
            _preludeIndex = 0;
            _focusX = null;
            _talkingId = -1;
            _shownIncident = null;
            if (_battleUi != null) _battleUi.gameObject.SetActive(false);
            ShowStrategy();
        }

        // ───────────────────────── 작전 회의 ─────────────────────────

        void ShowStrategy()
        {
            if (_tactics != null) Destroy(_tactics.gameObject);
            var squads = _sim.AllySquads.ToList();
            _tactics = UiKit.Panel(_root, "Strategy");
            _tactics.Place(new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(1780f, 600f));
            var inner = UiKit.Inner(_tactics);
            Label(inner, "Title", 30, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(30, -34), new Vector2(1100, 44),
                $"작전 회의 — 전선마다 전략을 고르세요   (시험 {_sim.TrialLevel}단계 · 날씨 {_cfg.Weather(_sim.Weather)?.Name})");
            Label(inner, "Cycle", 15, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(30, -70), new Vector2(1400, 26),
                "상성: " + string.Join("  ·  ", _cfg.Strategies.Where(s => s.Beats != null).Select(s => $"{s.Name} > {_cfg.Strategy(s.Beats)?.Name}")) + "   (우위면 공격 +" + Mathf.RoundToInt(_cfg.CounterAtk * 100) + "%, 돌발 사건 방어 ↑)");

            float colW = 1720f / Mathf.Max(1, squads.Count);
            for (int i = 0; i < squads.Count; i++)
            {
                var q = squads[i];
                var foe = _sim.OpponentOf(q);
                float x = 30f + i * colW;
                bool seen = _sim.Revealed(q);
                var theirs = foe != null ? _cfg.Strategy(foe.Strategy) : null;
                string mine = string.Join(", ", _sim.Members(q).Select(u => u.Name + "(" + u.ClassName + ")"));
                string foes = foe == null ? "-" : string.Join(", ", _sim.Members(foe).GroupBy(u => u.Name).Select(g => g.Key + (g.Count() > 1 ? "×" + g.Count() : "")));
                Label(inner, "Sq" + i, 21, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, -108), new Vector2(colW - 20, 30), $"{q.Id + 1}분대 전선");
                var t = Label(inner, "Mine" + i, 14, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(x, -138), new Vector2(colW - 24, 40), "아군: " + mine);
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                var f = Label(inner, "Foe" + i, 14, EnemyName, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(x, -180), new Vector2(colW - 24, 40), "마주한 적: " + foes);
                f.horizontalOverflow = HorizontalWrapMode.Wrap;
                Label(inner, "Intel" + i, 15, seen ? EnemyName : UiTheme.InkMuted, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(x, -224), new Vector2(colW - 24, 26),
                    seen ? $"적 전략: {theirs?.Name ?? "?"} (정찰 성공)" : "적 전략: ??? — 암살자·그리핀 기수나 망루가 있으면 보인다");

                float by = -258f;
                foreach (var s in _cfg.Strategies)
                {
                    var sd = s;
                    bool on = q.Strategy == s.Id;
                    int m = seen && theirs != null ? _sim.Matchup(s.Id, theirs.Id) : 0;
                    string mark = m > 0 ? "  ▲우위" : m < 0 ? "  ▼열세" : "";
                    var b = Btn(inner, "S" + i + s.Id, (on ? "● " : "○ ") + s.Name + mark, new Vector2(0, 1), new Vector2(x, by), new Vector2(Mathf.Min(300f, colW - 30f), 38), () => { _sim.SetStrategy(q, sd.Id); ShowStrategy(); }, 16);
                    var img = b.GetComponent<Image>();
                    if (img != null && on) img.color = UiTheme.GoldLight;
                    by -= 43f;
                }
                var chosen = _cfg.Strategy(q.Strategy);
                var d = Label(inner, "Desc" + i, 14, UiTheme.Ink, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(x, by - 4f), new Vector2(colW - 24, 60),
                    chosen != null ? chosen.Description : "고르지 않으면 지구전으로 싸운다.");
                d.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
            Btn(inner, "Go", _sim.Omen != null ? "작전 확정 · 운명 판정 ▶" : "작전 확정 · 선전포고 ▶", new Vector2(1, 0), new Vector2(-180, 30), new Vector2(320, 54), BeginOmen, 20);
            Btn(inner, "Auto", "자동 (지구전)", new Vector2(1, 0), new Vector2(-420, 30), new Vector2(150, 54), () => { _sim.Omen?.AutoResolve(); BeginPrelude(); }, 16);
        }

        // ───────────────────────── 운명 판정(카드 + 주사위) ─────────────────────────

        void BeginOmen()
        {
            if (_sim.Omen == null || _sim.Omen.Resolved) { BeginPrelude(); return; }
            if (_tactics != null) Destroy(_tactics.gameObject);
            _phase = Phase.Omen;
            var view = OmenView.Open(_root, _sim.Omen, $"시험 {_sim.TrialLevel}단계 · 뽑은 카드와 주사위 결과는 전투 시작에 바로 걸린다", BeginPrelude);
            _tactics = (RectTransform)view.transform;
        }

        // ───────────────────────── 선전포고·대화 ─────────────────────────

        void BeginPrelude()
        {
            if (_tactics != null) Destroy(_tactics.gameObject);
            _tactics = null;
            _sim.Commit();
            _phase = Phase.Prelude;
            _preludeIndex = 0;
            _tactics = UiKit.Rect("Prelude", _root);
            _tactics.Fill();
            foreach (var top in new[] { true, false }) // 영화 같은 위·아래 검은 띠
            {
                var bar = UiKit.Image(_tactics, "Letterbox", null, new Color(0f, 0f, 0f, 0.92f), false).rectTransform;
                bar.anchorMin = new Vector2(0f, top ? 1f : 0f);
                bar.anchorMax = new Vector2(1f, top ? 1f : 0f);
                bar.pivot = new Vector2(0.5f, top ? 1f : 0f);
                bar.sizeDelta = new Vector2(0f, 110f);
                bar.anchoredPosition = Vector2.zero;
            }
            var box = UiKit.Panel(_tactics, "Dialog");
            box.Place(new Vector2(0.5f, 0f), new Vector2(0f, 130f), new Vector2(1320f, 190f));
            var bi = UiKit.Inner(box);
            _dialogName = Label(bi, "Name", 24, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(30, -28), new Vector2(900, 34), "");
            _dialogText = Label(bi, "Text", 26, UiTheme.Ink, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(30, -62), new Vector2(1250, 110), "");
            _dialogText.horizontalOverflow = HorizontalWrapMode.Wrap;
            Label(bi, "Hint", 14, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleRight, new Vector2(1, 0), new Vector2(-24, 18), new Vector2(500, 22), "클릭 · Space · Enter: 다음");
            var click = UiKit.Image(_tactics, "Click", null, new Color(0f, 0f, 0f, 0f), false);
            click.raycastTarget = true;
            click.rectTransform.Fill();
            var catcher = click.gameObject.AddComponent<Button>();
            catcher.transition = Selectable.Transition.None;
            catcher.onClick.AddListener(AdvancePrelude);

            Btn(_tactics, "Skip", "건너뛰기 ▶▶", new Vector2(1, 1), new Vector2(-30, -130), new Vector2(180, 44), EndPrelude, 16);
            ShowLine();
        }

        void ShowLine()
        {
            if (_preludeIndex >= _sim.Prelude.Count) { EndPrelude(); return; }
            var d = _sim.Prelude[_preludeIndex];
            _typeStart = Time.unscaledTime;
            _dialogName.text = d.Side < 0 ? "— 해설 —" : (d.Side == 1 ? "적 · " : "") + d.Name;
            _dialogName.color = d.Side < 0 ? Narrator : d.Side == 1 ? EnemyName : AllyName;
            _dialogText.fontStyle = d.Side < 0 ? FontStyle.Italic : FontStyle.Normal;
            _dialogText.text = "";
            _talkingId = d.Speaker != null ? d.Speaker.Id : -1;
            _focusX = d.Speaker != null ? StageOrigin.x + d.Speaker.X : (float?)null;
        }

        void AdvancePrelude()
        {
            if (_phase != Phase.Prelude || _preludeIndex >= _sim.Prelude.Count) return;
            var d = _sim.Prelude[_preludeIndex];
            if (_dialogText.text.Length < d.Text.Length) { _typeStart = -999f; return; } // 다 나오지 않았으면 한 번에 보여 주기
            _preludeIndex++;
            ShowLine();
        }

        void EndPrelude()
        {
            if (_phase != Phase.Prelude) return;
            if (_tactics != null) Destroy(_tactics.gameObject);
            _tactics = null;
            _phase = Phase.Fight;
            _focusX = null;
            _talkingId = -1;
            if (_battleUi != null) _battleUi.gameObject.SetActive(true);
            StartCoroutine(Banner("전투 개시!"));
        }

        IEnumerator Banner(string text)
        {
            var t = Label(_root, "Banner", 84, UiTheme.GoldLight, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1400f, 120f), text);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var shadow = t.gameObject.AddComponent<Outline>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(3f, -3f);
            for (float k = 0f; k < 1.4f; k += Time.unscaledDeltaTime)
            {
                float a = k < 0.2f ? k / 0.2f : 1f - Mathf.Clamp01((k - 0.9f) / 0.5f);
                t.color = new Color(UiTheme.GoldLight.r, UiTheme.GoldLight.g, UiTheme.GoldLight.b, a);
                t.rectTransform.localScale = Vector3.one * (1f + 0.25f * (1f - Mathf.Clamp01(k / 0.25f)));
                yield return null;
            }
            Destroy(t.gameObject);
        }

        /// <summary>Update에서 매 프레임: 타자 효과·키 입력·돌발 사건 창 열기. 참이면 이번 프레임 전투를 진행하지 않는다.</summary>
        bool UpdateTactics()
        {
            var kb = Keyboard.current;
            if (_phase == Phase.Prelude && _preludeIndex < _sim.Prelude.Count && _dialogText != null)
            {
                var d = _sim.Prelude[_preludeIndex];
                int n = Mathf.Clamp(Mathf.FloorToInt((Time.unscaledTime - _typeStart) * 38f), 0, d.Text.Length);
                if (_dialogText.text.Length != n) _dialogText.text = d.Text.Substring(0, n);
                if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) AdvancePrelude();
            }
            if (Cinematic) return true;
            bool pauses = _cfg.IncidentPausesBattle;
            if (IncidentOpen && _sim.Over && !_wheelBusy) CloseIncident(); // 판정 전에 전투가 끝났다
            var pending = _sim.PendingIncident;
            if (pending != null && !_sim.Over)
            {
                if (_autoWheel && !IncidentOpen)
                {
                    _sim.Spin();
                    if (_sim.CanReroll) _sim.Reroll();
                    _sim.ApplyIncident();
                    return false;
                }
                if (_shownIncident != pending && !_wheelBusy) ShowIncident(pending);
                // 전투가 계속되는 동안: 정해진 시간이 지나면 화면이 대신 돌리고, 결과를 본 뒤에도 그대로 두면 받아들인다
                if (!pauses && _shownIncident == pending && _incidentTimer != null)
                {
                    float left = _cfg.IncidentDecisionSeconds - (_sim.Time - pending.StartTime);
                    if (pending.Result < 0)
                    {
                        _incidentTimer.text = left > 0f ? $"전투는 계속된다 · {Mathf.CeilToInt(left)}초 뒤 자동으로 {(pending.Device == "slot" ? "당긴다" : "돌린다")}" : "";
                        if (left <= 0f && !_wheelBusy && !_incidentAutoSpun) { _incidentAutoSpun = true; _incidentSpin?.Invoke(); }
                    }
                    else if (!_wheelBusy)
                    {
                        float take = left + _cfg.IncidentDecisionSeconds * 0.5f;
                        _incidentTimer.text = take > 0f ? $"{Mathf.CeilToInt(take)}초 뒤 그대로 받는다" : "";
                        if (take <= 0f) CloseIncident();
                    }
                    else _incidentTimer.text = "";
                }
                return pauses;
            }
            return pauses && IncidentOpen;
        }

        // ───────────────────────── 돌발 사건·룰렛 ─────────────────────────

        static Sprite Disc()
        {
            if (_disc != null) return _disc;
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            _disc = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _disc;
        }

        // 옆 판정 창 크기: 오른쪽 위 판정 기록 자리에 잠깐 겹쳐 뜬다(전투 화면 가운데는 가리지 않는다)
        const float SideW = 460f, SideH = 700f, WheelD = 280f;

        void ShowIncident(TrialIncident inc)
        {
            _shownIncident = inc;
            _wheelBusy = false;
            _incidentAutoSpun = false;
            if (_incidentView != null) Destroy(_incidentView.gameObject);
            SetCardsPanel(false);
            _incidentView = UiKit.Panel(_root, "Incident");
            _incidentView.Place(new Vector2(1f, 1f), new Vector2(-20f, -110f), new Vector2(SideW, SideH));
            var inner = UiKit.Inner(_incidentView);
            const float W = SideW - 40f;
            var title = Label(inner, "Title", 24, EnemyName, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(16, -24), new Vector2(W, 34), $"돌발 사건! {inc.Def.Name}");
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            var where = Label(inner, "Where", 14, UiTheme.InkMuted, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(16, -48), new Vector2(W, 40), $"{inc.Where} · {inc.Def.Description}");
            where.horizontalOverflow = HorizontalWrapMode.Wrap;
            var stake = Label(inner, "Stake", 13, UiTheme.Ink, FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(16, -88), new Vector2(W, 36),
                $"막지 못하면: {inc.Def.BadText}  ·  대성공: {inc.Def.GoodText}");
            stake.horizontalOverflow = HorizontalWrapMode.Wrap;

            bool slot = inc.Device == "slot";
            float total = inc.Total;
            RectTransform wheel = null;
            Text[][] reels = null;
            if (slot) reels = BuildSlotMachine(inner, inc);
            else wheel = BuildWheel(inner, inc);

            // 판정 근거(짧게)와 막아낼 확률
            float good = inc.Slots.Where(s => s.Outcome.BadScale <= 0f).Sum(s => s.Weight) / total;
            var why = string.Join(" · ", inc.Reasons.Take(4).Select(r => r.label));
            var odds = Label(inner, "Odds", 15, UiTheme.Ink, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(16, slot ? -492 : -440), new Vector2(W, 44),
                $"막아낼 확률 {Mathf.RoundToInt(good * 100)}%" + (why.Length > 0 ? $"  ({why}{(inc.Reasons.Count > 4 ? " …" : "")})" : "  (도움 없음)"));
            odds.horizontalOverflow = HorizontalWrapMode.Wrap;

            var result = Label(inner, "Result", 19, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 0), new Vector2(16, 104), new Vector2(W, 56), "");
            result.horizontalOverflow = HorizontalWrapMode.Wrap;
            _incidentTimer = Label(inner, "Timer", 13, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0, 0), new Vector2(16, 70), new Vector2(W, 22), "");
            var buttons = UiKit.Rect("Buttons", inner);
            buttons.Fill();
            System.Func<IEnumerator> spin = () => slot ? SpinSlots(inc, reels, result, buttons) : SpinWheel(inc, wheel, result, buttons);
            _incidentSpin = () => { if (!_wheelBusy) StartCoroutine(spin()); };
            Btn(buttons, "Spin", slot ? "레버 당기기!" : "룰렛 돌리기!", new Vector2(1, 0), new Vector2(-16, 14), new Vector2(220, 52), _incidentSpin, 20);
            Btn(buttons, "AutoWheel", _autoWheel ? "자동 끄기" : "앞으로 자동", new Vector2(0, 0), new Vector2(16, 14), new Vector2(170, 52), () => { _autoWheel = !_autoWheel; _incidentSpin(); }, 15);
        }

        RectTransform BuildWheel(Transform inner, TrialIncident inc)
        {
            var holder = UiKit.Rect("WheelHolder", inner);
            holder.Place(new Vector2(0.5f, 1), new Vector2(0, -136 - WheelD * 0.5f), new Vector2(WheelD + 20f, WheelD + 20f));
            var wheel = UiKit.Rect("Wheel", holder);
            wheel.anchorMin = wheel.anchorMax = wheel.pivot = new Vector2(0.5f, 0.5f);
            wheel.sizeDelta = new Vector2(WheelD, WheelD);
            wheel.anchoredPosition = Vector2.zero;
            var rim = UiKit.Image(wheel, "Rim", Disc(), new Color(0.25f, 0.18f, 0.1f), false);
            rim.rectTransform.anchorMin = rim.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rim.rectTransform.sizeDelta = new Vector2(WheelD, WheelD);
            float total = inc.Total, start = 0f;
            foreach (var sl in inc.Slots)
            {
                float frac = sl.Weight / total;
                var seg = UiKit.Image(wheel, "Seg " + sl.Outcome.Id, Disc(), SlotColors.TryGetValue(sl.Outcome.Id, out var c) ? c : Color.gray, false);
                seg.type = Image.Type.Filled;
                seg.fillMethod = Image.FillMethod.Radial360;
                seg.fillOrigin = (int)Image.Origin360.Top;
                seg.fillClockwise = true;
                seg.fillAmount = Mathf.Max(0.002f, frac - 0.004f);
                seg.rectTransform.anchorMin = seg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                seg.rectTransform.sizeDelta = new Vector2(WheelD - 14f, WheelD - 14f);
                seg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -start * 360f);
                float mid = (start + frac * 0.5f) * 2f * Mathf.PI;
                var lbl = Label(wheel, "L " + sl.Outcome.Id, frac < 0.08f ? 11 : 13, sl.Outcome.Id == "disaster" ? Color.white : UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleCenter,
                    new Vector2(0.5f, 0.5f), new Vector2(Mathf.Sin(mid) * WheelD * 0.32f, Mathf.Cos(mid) * WheelD * 0.32f), new Vector2(100f, 36f), $"{sl.Outcome.Name}\n{Mathf.RoundToInt(frac * 100)}%");
                lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
                start += frac;
            }
            var hub = UiKit.Image(wheel, "Hub", Disc(), new Color(0.3f, 0.22f, 0.12f), false);
            hub.rectTransform.anchorMin = hub.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            hub.rectTransform.sizeDelta = new Vector2(36f, 36f);
            var pointer = Label(holder, "Pointer", 36, new Color(0.15f, 0.1f, 0.06f), FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, 10f), new Vector2(60f, 40f), "▼");
            pointer.horizontalOverflow = HorizontalWrapMode.Overflow;
            return wheel;
        }

        /// <summary>오른쪽 위 판정 기록 창: 돌발 사건 창이 떠 있는 동안 숨긴다.</summary>
        void SetCardsPanel(bool on)
        {
            var cards = _battleUi != null ? _battleUi.Find("Cards") : null;
            if (cards != null) cards.gameObject.SetActive(on);
        }

        IEnumerator SpinWheel(TrialIncident inc, RectTransform wheel, Text result, RectTransform buttons)
        {
            _wheelBusy = true;
            UiKit.Clear(buttons);
            bool again = inc.Result >= 0;
            int k = again ? _sim.Reroll() : _sim.Spin();
            if (k < 0) k = inc.Result;
            float total = inc.Total, before = 0f;
            for (int i = 0; i < k; i++) before += inc.Slots[i].Weight / total;
            float angle = (before + inc.Spot * inc.Slots[k].Weight / total) * 360f; // 시계 방향, 맨 위에서
            float from = wheel.localEulerAngles.z % 360f;
            float to = 360f * (again ? 4f : 6f) + angle;
            result.text = again ? "행운아가 다시 돌린다…" : "돌아간다…";
            result.color = UiTheme.InkMuted;
            float dur = again ? 2.4f : 3.4f;
            for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
            {
                float e = 1f - Mathf.Pow(1f - t / dur, 3f);
                wheel.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(from, to, e));
                yield return null;
            }
            wheel.localRotation = Quaternion.Euler(0f, 0f, to);
            yield return AfterSpin(inc, result, buttons, () => SpinWheel(inc, wheel, result, buttons));
        }

        /// <summary>판정 결과가 전선에 주는 일 한 줄.</summary>
        internal static string EffectText(TrialIncident inc)
        {
            var o = inc.Outcome;
            if (o == null) return "";
            return o.BadScale > 0f ? inc.Def.BadText + (o.BadScale < 1f ? " (절반)" : o.BadScale > 1f ? " (더 크게!)" : "") : o.GoodScale > 0f ? inc.Def.GoodText : "피해 없이 막아냈다";
        }

        /// <summary>룰렛·슬롯 공통: 결과 글, 행운아 다시 돌리기, 계속 버튼.</summary>
        IEnumerator AfterSpin(TrialIncident inc, Text result, RectTransform buttons, System.Func<IEnumerator> again)
        {
            var o = inc.Outcome;
            string effect = EffectText(inc);
            result.text = $"{o.Name}!\n{effect}";
            result.color = o.BadScale > 0f ? new Color(0.6f, 0.2f, 0.15f) : new Color(0.2f, 0.48f, 0.2f);
            if (o.Id == "great" || o.Id == "disaster") _flashUntil = Time.unscaledTime + 0.3f;
            yield return new WaitForSecondsRealtime(0.35f);
            if (_sim.CanReroll)
            {
                Btn(buttons, "Reroll", $"{inc.Lucky.Name}의 행운: 다시 {(inc.Device == "slot" ? "당기기" : "돌리기")}", new Vector2(1, 0), new Vector2(-360, 40), new Vector2(330, 66), () => StartCoroutine(again()), 18);
                Btn(buttons, "Take", "그대로 받기", new Vector2(1, 0), new Vector2(-40, 40), new Vector2(220, 66), CloseIncident, 20);
                if (_autoWheel) { yield return new WaitForSecondsRealtime(0.6f); StartCoroutine(again()); yield break; }
            }
            else
            {
                Btn(buttons, "Continue", "전투 계속 ▶", new Vector2(1, 0), new Vector2(-40, 40), new Vector2(260, 66), CloseIncident, 22);
                if (_autoWheel) { yield return new WaitForSecondsRealtime(1.2f); CloseIncident(); }
            }
            _wheelBusy = false;
        }

        // ───────────────────────── 슬롯머신 ─────────────────────────

        internal static readonly string[] SlotSymbols = { "별", "검", "방패", "약초", "해골" };
        internal static readonly Color[] SlotSymbolColors =
        {
            new Color(0.85f, 0.62f, 0.08f), new Color(0.3f, 0.42f, 0.62f), new Color(0.5f, 0.33f, 0.16f), new Color(0.25f, 0.55f, 0.25f), new Color(0.35f, 0.3f, 0.32f),
        };
        const float ReelW = 112f, SymbolH = 72f;
        const int Star = 0, Sword = 1, Shield = 2, Herb = 3, Skull = 4;

        /// <summary>판정 결과 → 세 릴의 그림. 확률은 룰렛과 같고(TrialSim.Spin), 그림만 결과에 맞춰 고른다. Spot으로 모양을 섞는다.</summary>
        internal static int[] SlotCombo(TrialIncident inc)
        {
            int v = Mathf.Clamp(Mathf.FloorToInt(inc.Spot * 1000f), 0, 999);
            int pos = v % 3; // 다른 그림이 들어갈 자리
            int[] Pair(int same, int odd) { var r = new[] { same, same, same }; r[pos] = odd; return r; }
            switch (inc.Outcome?.Id)
            {
                case "great": return new[] { Star, Star, Star };
                case "success": { int same = v % 2 == 0 ? Sword : Shield; return Pair(same, (v / 7) % 2 == 0 ? Herb : (same == Sword ? Shield : Sword)); }
                case "fail": return Pair(Skull, new[] { Sword, Shield, Herb }[(v / 7) % 3]);
                case "disaster": return new[] { Skull, Skull, Skull };
                default: // 부분 성공: 모두 다른 그림, 해골 없이
                {
                    var pool = new System.Collections.Generic.List<int> { Star, Sword, Shield, Herb };
                    var r = new int[3];
                    for (int i = 0; i < 3; i++) { int k = (v / (i * 5 + 1)) % pool.Count; r[i] = pool[k]; pool.RemoveAt(k); }
                    return r;
                }
            }
        }

        static string ComboText(string outcomeId)
        {
            switch (outcomeId)
            {
                case "great": return "별 별 별";
                case "success": return "검·방패 둘";
                case "fail": return "해골 둘";
                case "disaster": return "해골 셋";
                default: return "모두 다름";
            }
        }

        Text[][] BuildSlotMachine(Transform inner, TrialIncident inc)
        {
            const float MW = 3 * ReelW + 60f; // 기계 폭
            var holder = UiKit.Rect("SlotHolder", inner);
            holder.Place(new Vector2(0.5f, 1), new Vector2(0, -136 - 170f), new Vector2(MW, 340f));
            var body = UiKit.Image(holder, "Body", null, new Color(0.42f, 0.16f, 0.12f), false);
            body.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -115f), new Vector2(MW, 230f));
            var top = UiKit.Image(holder, "Top", null, new Color(0.82f, 0.62f, 0.22f), false);
            top.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(MW, 36f));
            Label(holder, "Brand", 18, new Color(0.3f, 0.12f, 0.08f), FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(MW, 34f), "운명의 슬롯");
            var window = UiKit.Image(holder, "Window", null, new Color(0.15f, 0.08f, 0.05f), false);
            window.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -132f), new Vector2(3 * ReelW + 36f, SymbolH * 2.2f + 14f));
            var reels = new Text[3][];
            for (int r = 0; r < 3; r++)
            {
                var reel = UiKit.Rect("Reel" + r, window.transform);
                reel.Place(new Vector2(0.5f, 0.5f), new Vector2((r - 1) * (ReelW + 8f), 0f), new Vector2(ReelW, SymbolH * 2.2f));
                var bg = UiKit.Image(reel, "Bg", null, new Color(0.98f, 0.95f, 0.88f), false);
                bg.rectTransform.Fill();
                reel.gameObject.AddComponent<RectMask2D>();
                reels[r] = new Text[3];
                for (int k = 0; k < 3; k++)
                {
                    int sym = (r * 2 + k) % SlotSymbols.Length;
                    reels[r][k] = Label(reel, "S" + k, 26, SlotSymbolColors[sym], FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, (1 - k) * SymbolH), new Vector2(ReelW, SymbolH), SlotSymbols[sym]);
                    reels[r][k].horizontalOverflow = HorizontalWrapMode.Overflow;
                }
            }
            var line = UiKit.Image(window.transform, "PayLine", null, new Color(0.9f, 0.2f, 0.15f, 0.55f), false);
            line.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(3 * ReelW + 32f, 3f));

            // 배당표: 그림 조합 = 결과, 확률은 룰렛 칸과 같다
            float total = inc.Total, y = -244f;
            Label(holder, "PayTitle", 14, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(4f, y), new Vector2(MW, 20f), "배당표");
            foreach (var s in inc.Slots)
            {
                y -= 19f;
                var t = Label(holder, "Pay " + s.Outcome.Id, 13, SlotColors.TryGetValue(s.Outcome.Id, out var c) ? Color.Lerp(c, Color.black, 0.35f) : UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft,
                    new Vector2(0, 1), new Vector2(4f, y), new Vector2(MW, 20f), $"{ComboText(s.Outcome.Id)}  →  {s.Outcome.Name}  ({Mathf.RoundToInt(s.Weight / total * 100f)}%)");
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            return reels;
        }

        static void SetSymbol(Text t, int sym)
        {
            t.text = SlotSymbols[sym];
            t.color = SlotSymbolColors[sym];
        }

        IEnumerator SpinSlots(TrialIncident inc, Text[][] reels, Text result, RectTransform buttons)
        {
            _wheelBusy = true;
            UiKit.Clear(buttons);
            bool again = inc.Result >= 0;
            if (again) _sim.Reroll(); else _sim.Spin();
            var combo = SlotCombo(inc);
            result.text = again ? "행운아가 레버를 다시 당긴다…" : "릴이 돈다…";
            result.color = UiTheme.InkMuted;
            float baseDur = again ? 1.0f : 1.4f, gap = again ? 0.35f : 0.5f;
            var offset = new float[3];
            var head = new int[3]; // 가운데 칸의 그림 번호
            for (int r = 0; r < 3; r++) head[r] = (r * 2 + 1) % SlotSymbols.Length;
            var stopped = new bool[3];
            float t = 0f;
            while (!stopped[2])
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                for (int r = 0; r < 3; r++)
                {
                    if (stopped[r]) continue;
                    float stopAt = baseDur + r * gap;
                    float speed = Mathf.Lerp(2400f, 900f, Mathf.Clamp01(t / stopAt));
                    offset[r] += speed * dt;
                    while (offset[r] >= SymbolH)
                    {
                        offset[r] -= SymbolH;
                        head[r] = (head[r] + SlotSymbols.Length - 1) % SlotSymbols.Length; // 위에서 새 그림이 내려온다
                    }
                    if (t >= stopAt) { stopped[r] = true; offset[r] = 0f; head[r] = combo[r]; }
                    for (int k = 0; k < 3; k++)
                    {
                        int sym = (head[r] + (k - 1) + SlotSymbols.Length * 2) % SlotSymbols.Length;
                        SetSymbol(reels[r][k], sym);
                        reels[r][k].rectTransform.anchoredPosition = new Vector2(0f, (1 - k) * SymbolH - offset[r]);
                    }
                    if (stopped[r]) reels[r][1].rectTransform.localScale = Vector3.one * 1.15f;
                }
                yield return null;
            }
            yield return AfterSpin(inc, result, buttons, () =>
            {
                for (int r = 0; r < 3; r++) reels[r][1].rectTransform.localScale = Vector3.one;
                return SpinSlots(inc, reels, result, buttons);
            });
        }

        void CloseIncident()
        {
            if (_sim != null && _sim.PendingIncident != null && !_sim.Over) _sim.ApplyIncident();
            if (_incidentView != null) Destroy(_incidentView.gameObject);
            _incidentView = null;
            _incidentTimer = null;
            _incidentSpin = null;
            SetCardsPanel(true);
            _shownIncident = null;
            _wheelBusy = false;
            _accumulator = 0f;
        }

        void EndTactics()
        {
            if (_tactics != null) Destroy(_tactics.gameObject);
            if (_incidentView != null) Destroy(_incidentView.gameObject);
            _tactics = null;
            _incidentView = null;
            _incidentTimer = null;
            _incidentSpin = null;
            SetCardsPanel(true);
            _shownIncident = null;
            _phase = Phase.Fight;
            _focusX = null;
            _talkingId = -1;
        }
    }
}
