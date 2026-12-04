using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>다른 화면(부대 지도전)이 돌리는 교전 하나를 고를 수 있게 넘겨주는 항목.</summary>
    public sealed class WatchTarget
    {
        public string Label;
        public bool Current;
        public Action Open;
    }

    /// <summary>
    /// 시험의 장 횡스크롤 화면을 "보기 모드"로 연다: 전투는 바깥(부대 지도전)이 돌리고, 이 화면은 그리기만 한다.
    /// 돌발 사건 룰렛은 보는 동안 직접 돌린다(그 교전만 멈춘다). 교전이 끝나거나 Tab·Esc를 누르면 지도로 돌아간다.
    /// </summary>
    public sealed partial class TrialScreen
    {
        public bool Watching { get; private set; }
        /// <summary>보고 있는 교전의 시뮬(부대 지도전이 다른 교전 소식과 구분할 때).</summary>
        public TrialSim WatchedSim => Watching ? _sim : null;
        IncidentTicker _watchTicker;
        BoardMinimap _watchMinimap;
        /// <summary>교전 화면 오른쪽 아래 미니맵: 부대 지도전이 작전판과 채우기·누르기를 넘긴다(없으면 미니맵 없음).</summary>
        public BattleBoard MinimapBoard;
        public Action<BoardMinimap> MinimapFill;
        public Action<Vector3> MinimapClick;

        /// <summary>지금 보지 않는 다른 교전의 돌발 사건 판정을 오른쪽 아래 작은 룰렛·슬롯 카드로 보여 준다.</summary>
        public void PushOtherIncident(TrialIncident inc, string where, Action open)
        {
            if (Watching && _watchTicker != null) _watchTicker.Push(inc, where, open);
        }
        /// <summary>보기 모드에서 틱 사이 보간 비율(바깥이 채운다).</summary>
        public float ExternalAlpha = 1f;

        Func<TrialUnit, TrialMember> _watchMember;
        Func<IReadOnlyList<WatchTarget>> _watchOthers;
        Action _watchEnd;
        Action<int> _watchSpeed;
        Func<string> _watchStatus;
        string _watchTitle;
        RectTransform _watchUi, _watchList;
        Text _watchBanner;
        float _watchOverAt = -1f;
        int _watchListSig = -1;

        /// <summary>
        /// 교전 하나를 본다. title: 맨 위 제목 · memberOf: 유닛 → 주민(모델) · others: 다른 교전 목록 · onEnd: 지도로 돌아갈 때 · speed: 배속 버튼 · status: 지도 쪽 한 줄 요약.
        /// 이미 보고 있으면 그 자리에서 바꾼다. 시험의 장을 직접 쓰는 중이면 아무것도 하지 않는다.
        /// </summary>
        public bool Watch(TrialSim sim, string title, Func<TrialUnit, TrialMember> memberOf, Func<IReadOnlyList<WatchTarget>> others, Action onEnd, Action<int> speed, Func<string> status)
        {
            if (sim == null || (Open && !Watching)) return false;
            if (Watching)
            {
                if (_sim != null) _sim.AutoResolveIncidents = true;
                EndBattleView();
                if (_watchUi != null) Destroy(_watchUi.gameObject);
            }
            else
            {
                Open = true;
                _canvas.enabled = true;
                UiKit.Clear(_root);
            }
            Watching = true;
            _watchMember = memberOf;
            _watchOthers = others;
            _watchEnd = onEnd;
            _watchSpeed = speed;
            _watchStatus = status;
            _watchTitle = title;
            _watchOverAt = -1f;
            _watchListSig = -1;
            _sim = sim;
            _sim.AutoResolveIncidents = false;
            BeginBattleView();
            if (_watchWall != null) _watchWall.gameObject.SetActive(true);
            _phase = Phase.Fight;
            foreach (var n in new[] { "Speed1", "Speed2", "Speed4", "Pause" }) // 배속은 지도 쪽이 정한다
            {
                var b = _battleUi.Find(n);
                if (b != null) b.gameObject.SetActive(false);
            }
            BuildWatchUi();
            return true;
        }

        /// <summary>지도로 돌아간다. 열린 룰렛이 있으면 그 교전은 자동으로 마저 돌린다.</summary>
        public void StopWatching()
        {
            if (!Watching) return;
            if (_sim != null) _sim.AutoResolveIncidents = true;
            Watching = false;
            if (_watchWall != null) _watchWall.gameObject.SetActive(false);
            EndBattleView();
            if (_watchUi != null) Destroy(_watchUi.gameObject);
            _watchUi = null;
            UiKit.Clear(_root);
            Open = false;
            _canvas.enabled = false;
            var end = _watchEnd;
            _watchEnd = null;
            _watchMember = null;
            _watchOthers = null;
            end?.Invoke();
        }

        void BuildWatchUi()
        {
            _watchUi = UiKit.Rect("Watch", _root);
            _watchUi.Fill();
            _watchTicker = IncidentTicker.Create(_watchUi, new Vector2(0f, 1f), new Vector2(20f, -580f), 2);
            if (MinimapBoard != null)
            {
                _watchMinimap = BoardMinimap.Create(_watchUi, MinimapBoard, new Vector2(-20f, 10f), 230f);
                var click = MinimapClick;
                _watchMinimap.Clicked = w => click?.Invoke(w);
            }
            _watchBanner = Label(_watchUi, "Banner", 30, UiTheme.GoldLight, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(-160f, -112f), new Vector2(1200f, 44f), "⚔ " + _watchTitle);
            _watchBanner.horizontalOverflow = HorizontalWrapMode.Overflow;
            _watchBanner.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            Btn(_watchUi, "Back", "◀ 지도로 (Tab)", new Vector2(0.5f, 1f), new Vector2(590f, -40f), new Vector2(230f, 44f), StopWatching, 17);
            float bx = 830f;
            foreach (var sp in new[] { 1, 2, 4 })
            {
                int v = sp;
                Btn(_watchUi, "WSpeed" + v, v + "×", new Vector2(0.5f, 1f), new Vector2(bx, -40f), new Vector2(56f, 44f), () => _watchSpeed?.Invoke(v), 16);
                bx += 60f;
            }
            var panel = UiKit.Panel(_watchUi, "Others");
            panel.Place(new Vector2(0f, 1f), new Vector2(20f, -200f), new Vector2(330f, 360f));
            var inner = UiKit.Inner(panel);
            Label(inner, "Title", 18, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(14f, -20f), new Vector2(300f, 26f), "다른 교전 (누르면 전환)");
            _watchList = UiKit.Rect("List", inner);
            _watchList.Fill(10, 10, 10, 40);
        }

        /// <summary>Update에서: 보기 모드면 참을 돌려 직접 진행하지 않게 한다.</summary>
        bool UpdateWatch()
        {
            if (!Watching || _sim == null) return false;
            var kb = Keyboard.current;
            if (kb != null && (kb.tabKey.wasPressedThisFrame || (kb.escapeKey.wasPressedThisFrame && !IncidentOpen))) { StopWatching(); return true; }
            UpdateTactics(); // 돌발 사건 창
            UpdateCutIns();
            if (_watchMinimap != null && MinimapFill != null) { _watchMinimap.BeginFrame(); MinimapFill(_watchMinimap); }
            var others = _watchOthers?.Invoke() ?? Array.Empty<WatchTarget>();
            int sig = others.Count * 1000 + others.Sum(o => o.Label.Length);
            if (sig != _watchListSig)
            {
                _watchListSig = sig;
                UiKit.Clear(_watchList);
                float y = 0f;
                foreach (var o in others.Take(8))
                {
                    var target = o;
                    var b = Btn(_watchList, "O", o.Label, new Vector2(0f, 1f), new Vector2(0f, y), new Vector2(306f, 38f), () => target.Open?.Invoke(), 13);
                    if (o.Current) { var img = b.GetComponent<Image>(); if (img != null) img.color = UiTheme.GoldLight; }
                    y -= 42f;
                }
                if (others.Count == 0) Label(_watchList, "None", 14, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(4f, -14f), new Vector2(300f, 24f), "지금은 이 교전뿐");
            }
            if (_sim.Over && _watchOverAt < 0f)
            {
                _watchOverAt = Time.unscaledTime;
                _watchBanner.text = _sim.Winner == 0 ? $"교전 승리! — {_sim.EndReason}" : $"교전 패배… — {_sim.EndReason}";
                _watchBanner.color = _sim.Winner == 0 ? new Color(0.7f, 0.95f, 0.6f) : new Color(1f, 0.55f, 0.45f);
            }
            if (_watchOverAt >= 0f && Time.unscaledTime - _watchOverAt > 2.6f) { StopWatching(); return true; }
            return true;
        }

        string WatchTop()
        {
            int a = _sim.Units.Count(u => u.Side == 0 && u.Alive && !u.Summoned), e = _sim.Units.Count(u => u.Side == 1 && u.Alive && !u.Summoned);
            var w = _cfg.Weather(_sim.Weather);
            string map = _watchStatus?.Invoke();
            return $"{(int)_sim.Time / 60}:{(int)_sim.Time % 60:00}   ·   날씨 {w?.Name ?? _sim.Weather}   ·   아군 {a}  vs  적 {e}" + (string.IsNullOrEmpty(map) ? "" : "   ·   " + map);
        }
    }
}
