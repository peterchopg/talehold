using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 돌발 사건 판정 소식판: 지금 보고 있지 않은 교전에서 난 사건의 룰렛·슬롯머신을 작은 카드로 돌려 보여 준다.
    /// 판정 결과는 이미 정해져 있고(교전 시뮬이 자동 판정) 카드는 그 결과로 멈춘다. 전투를 멈추지 않는다.
    /// 부대 지도전 작전판(F5)과 교전 화면(다른 교전 소식)에 함께 쓴다. 카드를 누르면 그 교전으로 간다.
    /// </summary>
    public sealed class IncidentTicker : MonoBehaviour
    {
        const float CardW = 380f, CardH = 104f, Gap = 8f, Device = 88f;
        const float SpinSeconds = 1.7f, HoldSeconds = 4.5f, FadeSeconds = 0.5f;

        sealed class Item
        {
            public TrialIncident Incident;
            public string Where;
            public Action OnClick;
            public RectTransform Card;
            public CanvasGroup Group;
            public float Born;
            public bool Done;
        }

        readonly Queue<Item> _queue = new Queue<Item>();
        readonly List<Item> _shown = new List<Item>();
        RectTransform _root;
        int _max;

        public static IncidentTicker Create(Transform parent, Vector2 anchor, Vector2 pos, int maxCards)
        {
            var rt = UiKit.Rect("IncidentTicker", parent);
            rt.Place(anchor, pos, new Vector2(CardW, maxCards * (CardH + Gap)));
            var t = rt.gameObject.AddComponent<IncidentTicker>();
            t._root = rt;
            t._max = Math.Max(1, maxCards);
            return t;
        }

        public int Pending => _queue.Count + _shown.Count;

        public void Push(TrialIncident inc, string where, Action onClick)
        {
            if (inc?.Outcome == null) return;
            _queue.Enqueue(new Item { Incident = inc, Where = where, OnClick = onClick });
            if (_queue.Count > 6) _queue.Dequeue(); // 너무 밀리면 오래된 것부터 버린다(기록은 교전 판정 기록에 남는다)
        }

        public void Clear()
        {
            _queue.Clear();
            foreach (var it in _shown) if (it.Card != null) Destroy(it.Card.gameObject);
            _shown.Clear();
            _cardParts.Clear();
            StopAllCoroutines();
        }

        void Update()
        {
            while (_shown.Count < _max && _queue.Count > 0)
            {
                var it = _queue.Dequeue();
                Build(it);
                _shown.Add(it);
                StartCoroutine(Play(it));
            }
            for (int i = _shown.Count - 1; i >= 0; i--)
                if (_shown[i].Done) { if (_shown[i].Card != null) Destroy(_shown[i].Card.gameObject); _shown.RemoveAt(i); }
            for (int i = 0; i < _shown.Count; i++) // 위에서 아래로 쌓는다(부드럽게)
            {
                var c = _shown[i].Card;
                if (c == null) continue;
                var goal = new Vector2(0f, -i * (CardH + Gap));
                c.anchoredPosition = Vector2.Lerp(c.anchoredPosition, goal, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            }
        }

        // ───────────────────────── 카드 ─────────────────────────

        RectTransform _device;
        Text[] _reels;
        Text _status;

        void Build(Item it)
        {
            var inc = it.Incident;
            var card = UiKit.Panel(_root, "Incident");
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0f, 1f);
            card.sizeDelta = new Vector2(CardW, CardH);
            card.anchoredPosition = new Vector2(0f, -_shown.Count * (CardH + Gap));
            it.Card = card;
            it.Group = card.gameObject.AddComponent<CanvasGroup>();
            it.Born = Time.unscaledTime;
            var btn = card.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            var click = it.OnClick;
            btn.onClick.AddListener(() => click?.Invoke());
            var inner = UiKit.Inner(card);

            var holder = UiKit.Rect("Device", inner);
            holder.Place(new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(Device, Device));
            var title = Label(inner, "Title", 15, UiTheme.Ink, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(Device + 20f, -8f), new Vector2(CardW - Device - 36f, 22f), $"{it.Where} · {inc.Def.Name}");
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            var status = Label(inner, "Status", 14, UiTheme.InkMuted, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(Device + 20f, -34f), new Vector2(CardW - Device - 36f, 56f),
                inc.Device == "slot" ? "슬롯머신 돌리는 중…" : "룰렛 돌리는 중…");
            status.horizontalOverflow = HorizontalWrapMode.Wrap;
            it.Card.gameObject.name = "Incident " + inc.Def.Id;
            _status = status;
            if (inc.Device == "slot") BuildReels(holder); else BuildWheel(holder, inc);
            _cardParts[it] = (_device, _reels, _status);
        }

        readonly Dictionary<Item, (RectTransform wheel, Text[] reels, Text status)> _cardParts = new Dictionary<Item, (RectTransform, Text[], Text)>();

        void BuildWheel(RectTransform holder, TrialIncident inc)
        {
            _reels = null;
            var wheel = UiKit.Rect("Wheel", holder);
            wheel.anchorMin = wheel.anchorMax = wheel.pivot = new Vector2(0.5f, 0.5f);
            wheel.sizeDelta = new Vector2(Device - 10f, Device - 10f);
            wheel.anchoredPosition = new Vector2(0f, -4f);
            var rim = UiKit.Image(wheel, "Rim", OmenView.Dot(), new Color(0.25f, 0.18f, 0.1f), false);
            rim.rectTransform.anchorMin = rim.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rim.rectTransform.sizeDelta = new Vector2(Device - 10f, Device - 10f);
            float total = inc.Total, start = 0f;
            foreach (var sl in inc.Slots)
            {
                float frac = sl.Weight / total;
                var seg = UiKit.Image(wheel, "Seg", OmenView.Dot(), TrialScreen.SlotColors.TryGetValue(sl.Outcome.Id, out var c) ? c : Color.gray, false);
                seg.type = Image.Type.Filled;
                seg.fillMethod = Image.FillMethod.Radial360;
                seg.fillOrigin = (int)Image.Origin360.Top;
                seg.fillClockwise = true;
                seg.fillAmount = Mathf.Max(0.002f, frac - 0.006f);
                seg.rectTransform.anchorMin = seg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                seg.rectTransform.sizeDelta = new Vector2(Device - 16f, Device - 16f);
                seg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -start * 360f);
                start += frac;
            }
            var hub = UiKit.Image(wheel, "Hub", OmenView.Dot(), new Color(0.3f, 0.22f, 0.12f), false);
            hub.rectTransform.anchorMin = hub.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            hub.rectTransform.sizeDelta = new Vector2(14f, 14f);
            var pointer = Label(holder, "Pointer", 18, new Color(0.15f, 0.1f, 0.06f), FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, 2f), new Vector2(30f, 20f), "▼");
            pointer.horizontalOverflow = HorizontalWrapMode.Overflow;
            _device = wheel;
        }

        void BuildReels(RectTransform holder)
        {
            _device = null;
            var body = UiKit.Image(holder, "Body", null, new Color(0.42f, 0.16f, 0.12f), false);
            body.rectTransform.Fill();
            _reels = new Text[3];
            for (int r = 0; r < 3; r++)
            {
                var cell = UiKit.Image(holder, "Reel" + r, null, new Color(0.98f, 0.95f, 0.88f), false);
                cell.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2((r - 1) * 27f, 0f), new Vector2(25f, 46f));
                _reels[r] = Label(cell.transform, "S", 13, Color.black, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(25f, 46f), "");
                _reels[r].horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            var line = UiKit.Image(holder, "PayLine", null, new Color(0.9f, 0.2f, 0.15f, 0.6f), false);
            line.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(84f, 2f));
        }

        IEnumerator Play(Item it)
        {
            var inc = it.Incident;
            var (wheel, reels, status) = _cardParts[it];
            // 펼치기
            it.Group.alpha = 0f;
            for (float t = 0f; t < 0.2f; t += Time.unscaledDeltaTime) { if (it.Card == null) yield break; it.Group.alpha = t / 0.2f; yield return null; }
            it.Group.alpha = 1f;
            if (wheel != null)
            {
                int k = inc.Result;
                float total = inc.Total, before = 0f;
                for (int i = 0; i < k; i++) before += inc.Slots[i].Weight / total;
                float to = 360f * 4f + (before + inc.Spot * inc.Slots[k].Weight / total) * 360f;
                for (float t = 0f; t < SpinSeconds; t += Time.unscaledDeltaTime)
                {
                    if (wheel == null) yield break;
                    float e = 1f - Mathf.Pow(1f - t / SpinSeconds, 3f);
                    wheel.localRotation = Quaternion.Euler(0f, 0f, to * e);
                    yield return null;
                }
                if (wheel != null) wheel.localRotation = Quaternion.Euler(0f, 0f, to);
            }
            else if (reels != null)
            {
                var combo = TrialScreen.SlotCombo(inc);
                int n = TrialScreen.SlotSymbols.Length, tick = 0;
                float next = 0f;
                for (float t = 0f; t < SpinSeconds + 0.6f; t += Time.unscaledDeltaTime)
                {
                    if (reels[0] == null) yield break;
                    if (t >= next) { tick++; next = t + 0.06f; }
                    for (int r = 0; r < 3; r++)
                    {
                        bool stopped = t >= SpinSeconds * 0.6f + r * 0.3f;
                        int sym = stopped ? combo[r] : (tick + r * 2) % n;
                        reels[r].text = TrialScreen.SlotSymbols[sym];
                        reels[r].color = TrialScreen.SlotSymbolColors[sym];
                    }
                    yield return null;
                }
            }
            if (it.Card == null) yield break;
            var o = inc.Outcome;
            status.text = $"<b>{o.Name}!</b>{(inc.Rerolled ? $" ({inc.Lucky?.Name}가 다시)" : "")}\n{TrialScreen.EffectText(inc)}";
            status.supportRichText = true;
            status.color = TrialScreen.SlotColors.TryGetValue(o.Id, out var col) ? Color.Lerp(col, Color.black, 0.4f) : UiTheme.Ink;
            for (float t = 0f; t < HoldSeconds; t += Time.unscaledDeltaTime) { if (it.Card == null) yield break; yield return null; }
            for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime) { if (it.Card == null) yield break; it.Group.alpha = 1f - t / FadeSeconds; yield return null; }
            _cardParts.Remove(it);
            it.Done = true;
        }

        static Text Label(Transform parent, string name, int size, Color color, FontStyle style, TextAnchor anchor, Vector2 at, Vector2 pos, Vector2 box, string text)
        {
            var t = UiKit.Text(parent, name, size, color, anchor, style);
            t.rectTransform.Place(at, pos, box);
            t.text = text;
            return t;
        }
    }
}
