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
        enum Phase { Strategy, Prelude, Fight }

        static readonly Color AllyName = new Color(0.25f, 0.42f, 0.72f), EnemyName = new Color(0.7f, 0.2f, 0.16f), Narrator = new Color(0.55f, 0.42f, 0.15f);
        static readonly Dictionary<string, Color> SlotColors = new Dictionary<string, Color>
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
            Btn(inner, "Go", "작전 확정 · 선전포고 ▶", new Vector2(1, 0), new Vector2(-180, 30), new Vector2(320, 54), BeginPrelude, 20);
            Btn(inner, "Auto", "자동 (지구전)", new Vector2(1, 0), new Vector2(-420, 30), new Vector2(150, 54), BeginPrelude, 16);
        }

        // ───────────────────────── 선전포고·대화 ─────────────────────────

        void BeginPrelude()
        {
            if (_tactics != null) Destroy(_tactics.gameObject);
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
            if (_sim.PendingIncident != null)
            {
                if (_autoWheel && !IncidentOpen)
                {
                    _sim.Spin();
                    if (_sim.CanReroll) _sim.Reroll();
                    _sim.ApplyIncident();
                    return false;
                }
                if (_shownIncident != _sim.PendingIncident) ShowIncident(_sim.PendingIncident);
                return true;
            }
            return IncidentOpen;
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

        void ShowIncident(TrialIncident inc)
        {
            _shownIncident = inc;
            _wheelBusy = false;
            if (_incidentView != null) Destroy(_incidentView.gameObject);
            _incidentView = UiKit.Rect("Incident", _root);
            _incidentView.Fill();
            var dim = UiKit.Image(_incidentView, "Dim", null, new Color(0.05f, 0.03f, 0.02f, 0.55f), false);
            dim.raycastTarget = true;
            dim.rectTransform.Fill();
            var panel = UiKit.Panel(_incidentView, "Panel");
            panel.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(1280f, 800f));
            var inner = UiKit.Inner(panel);
            Label(inner, "Title", 40, EnemyName, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(40, -44), new Vector2(1100, 56), $"돌발 사건! {inc.Def.Name}");
            Label(inner, "Where", 20, UiTheme.InkMuted, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(40, -96), new Vector2(1100, 30),
                $"{inc.Where} · {inc.Def.Description}");
            Label(inner, "Stake", 17, UiTheme.Ink, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(40, -128), new Vector2(1180, 28),
                $"막지 못하면: {inc.Def.BadText}   ·   대성공이면: {inc.Def.GoodText}");

            // 룰렛 바퀴
            var holder = UiKit.Rect("WheelHolder", inner);
            holder.Place(new Vector2(0, 1), new Vector2(60, -170), new Vector2(520, 520));
            var wheel = UiKit.Rect("Wheel", holder);
            wheel.anchorMin = wheel.anchorMax = wheel.pivot = new Vector2(0.5f, 0.5f);
            wheel.sizeDelta = new Vector2(500f, 500f);
            wheel.anchoredPosition = Vector2.zero;
            var rim = UiKit.Image(wheel, "Rim", Disc(), new Color(0.25f, 0.18f, 0.1f), false);
            rim.rectTransform.anchorMin = rim.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rim.rectTransform.sizeDelta = new Vector2(500f, 500f);
            float total = inc.Total, start = 0f;
            foreach (var slot in inc.Slots)
            {
                float frac = slot.Weight / total;
                var seg = UiKit.Image(wheel, "Seg " + slot.Outcome.Id, Disc(), SlotColors.TryGetValue(slot.Outcome.Id, out var c) ? c : Color.gray, false);
                seg.type = Image.Type.Filled;
                seg.fillMethod = Image.FillMethod.Radial360;
                seg.fillOrigin = (int)Image.Origin360.Top;
                seg.fillClockwise = true;
                seg.fillAmount = Mathf.Max(0.002f, frac - 0.004f);
                seg.rectTransform.anchorMin = seg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                seg.rectTransform.sizeDelta = new Vector2(476f, 476f);
                seg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -start * 360f);
                float mid = (start + frac * 0.5f) * 2f * Mathf.PI;
                var lbl = Label(wheel, "L " + slot.Outcome.Id, frac < 0.08f ? 14 : 18, slot.Outcome.Id == "disaster" ? Color.white : UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleCenter,
                    new Vector2(0.5f, 0.5f), new Vector2(Mathf.Sin(mid) * 160f, Mathf.Cos(mid) * 160f), new Vector2(150f, 50f), $"{slot.Outcome.Name}\n{Mathf.RoundToInt(frac * 100)}%");
                lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
                start += frac;
            }
            var hub = UiKit.Image(wheel, "Hub", Disc(), new Color(0.3f, 0.22f, 0.12f), false);
            hub.rectTransform.anchorMin = hub.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            hub.rectTransform.sizeDelta = new Vector2(60f, 60f);
            var pointer = Label(holder, "Pointer", 54, new Color(0.15f, 0.1f, 0.06f), FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, 22f), new Vector2(80f, 60f), "▼");
            pointer.horizontalOverflow = HorizontalWrapMode.Overflow;

            // 판정 근거
            float y = -176f;
            Label(inner, "WhyTitle", 22, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(640, y), new Vector2(600, 30), "방어 판정 근거 (직업 · 특성 · 시설 · 날씨 · 전략)");
            y -= 36f;
            if (inc.Reasons.Count == 0) { Label(inner, "None", 17, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(660, y), new Vector2(580, 26), "도움이 되는 것이 없다 — 기본 확률"); y -= 28f; }
            foreach (var r in inc.Reasons.Take(10))
            {
                bool good = r.value.StartsWith("방어") || r.value.StartsWith("나쁜") || r.value.StartsWith("대성공");
                Label(inner, "R", 17, good ? new Color(0.2f, 0.45f, 0.2f) : new Color(0.6f, 0.22f, 0.15f), FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(660, y), new Vector2(580, 26), $"{r.label}: {r.value}");
                y -= 28f;
            }
            y -= 8f;
            float good2 = inc.Slots.Where(s => s.Outcome.BadScale <= 0f).Sum(s => s.Weight) / total;
            Label(inner, "Odds", 20, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(660, y), new Vector2(580, 30), $"막아낼 확률 {Mathf.RoundToInt(good2 * 100)}%");

            var result = Label(inner, "Result", 30, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 0), new Vector2(640, 150), new Vector2(600, 90), "");
            result.horizontalOverflow = HorizontalWrapMode.Wrap;
            var buttons = UiKit.Rect("Buttons", inner);
            buttons.Fill();
            Btn(buttons, "Spin", "룰렛 돌리기!", new Vector2(1, 0), new Vector2(-40, 40), new Vector2(300, 66), () => { if (!_wheelBusy) StartCoroutine(SpinWheel(inc, wheel, result, buttons)); }, 24);
            Btn(buttons, "AutoWheel", _autoWheel ? "자동 룰렛 끄기" : "앞으로 자동", new Vector2(1, 0), new Vector2(-360, 40), new Vector2(200, 66), () => { _autoWheel = !_autoWheel; if (!_wheelBusy) StartCoroutine(SpinWheel(inc, wheel, result, buttons)); }, 16);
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
            var o = inc.Outcome;
            string effect = o.BadScale > 0f ? inc.Def.BadText + (o.BadScale < 1f ? " (절반)" : o.BadScale > 1f ? " (더 크게!)" : "") : o.GoodScale > 0f ? inc.Def.GoodText : "피해 없이 막아냈다";
            result.text = $"{o.Name}!\n{effect}";
            result.color = o.BadScale > 0f ? new Color(0.6f, 0.2f, 0.15f) : new Color(0.2f, 0.48f, 0.2f);
            if (o.Id == "great" || o.Id == "disaster") _flashUntil = Time.unscaledTime + 0.3f;
            yield return new WaitForSecondsRealtime(0.35f);
            if (_sim.CanReroll)
            {
                Btn(buttons, "Reroll", $"{inc.Lucky.Name}의 행운: 다시 돌리기", new Vector2(1, 0), new Vector2(-360, 40), new Vector2(330, 66), () => StartCoroutine(SpinWheel(inc, wheel, result, buttons)), 18);
                Btn(buttons, "Take", "그대로 받기", new Vector2(1, 0), new Vector2(-40, 40), new Vector2(220, 66), CloseIncident, 20);
                if (_autoWheel) { yield return new WaitForSecondsRealtime(0.6f); StartCoroutine(SpinWheel(inc, wheel, result, buttons)); yield break; }
            }
            else
            {
                Btn(buttons, "Continue", "전투 계속 ▶", new Vector2(1, 0), new Vector2(-40, 40), new Vector2(260, 66), CloseIncident, 22);
                if (_autoWheel) { yield return new WaitForSecondsRealtime(1.2f); CloseIncident(); }
            }
            _wheelBusy = false;
        }

        void CloseIncident()
        {
            if (_sim != null && _sim.PendingIncident != null) _sim.ApplyIncident();
            if (_incidentView != null) Destroy(_incidentView.gameObject);
            _incidentView = null;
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
            _shownIncident = null;
            _phase = Phase.Fight;
            _focusX = null;
            _talkingId = -1;
        }
    }
}
