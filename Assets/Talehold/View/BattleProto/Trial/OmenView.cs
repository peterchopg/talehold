using System;
using System.Collections;
using System.Linq;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 전투 시작의 운명 판정 화면: 엎어 둔 카드 중 한 장을 뒤집고 → 기세 주사위를 굴린다.
    /// 결과는 OmenDraw가 이미 정해 두고(시드), 여기서는 뒤집기·굴리기 연출만 한다. 굴러가는 동안 보이는 눈은 장식이다.
    /// 시험의 장(F8)과 부대 지도전(F5)이 함께 쓴다.
    /// </summary>
    public sealed class OmenView : MonoBehaviour
    {
        static readonly Color Good = new Color(0.22f, 0.46f, 0.24f), Bad = new Color(0.62f, 0.2f, 0.15f), Mixed = new Color(0.55f, 0.42f, 0.15f);
        static readonly Color Back = new Color(0.2f, 0.14f, 0.24f), BackEdge = new Color(0.82f, 0.68f, 0.32f), Face = new Color(0.97f, 0.93f, 0.84f);
        const float CardW = 250f, CardH = 340f, Die = 112f;
        static Sprite _dot;

        OmenDraw _omen;
        Action _done;
        RectTransform _root, _cardsRow, _diceRow, _buttons;
        Text _title, _result;
        RectTransform[] _cards;
        bool _busy;

        public static OmenView Open(Transform parent, OmenDraw omen, string subtitle, Action onDone)
        {
            var rt = UiKit.Rect("Omen", parent);
            rt.Fill();
            var v = rt.gameObject.AddComponent<OmenView>();
            v.Build(rt, omen, subtitle, onDone);
            return v;
        }

        void Build(RectTransform root, OmenDraw omen, string subtitle, Action onDone)
        {
            _root = root;
            _omen = omen;
            _done = onDone;
            var dim = UiKit.Image(root, "Dim", null, new Color(0.04f, 0.03f, 0.05f, 0.7f), false);
            dim.raycastTarget = true;
            dim.rectTransform.Fill();
            var panel = UiKit.Panel(root, "Panel");
            panel.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 880f));
            var inner = UiKit.Inner(panel);
            _title = Label(inner, "Title", 38, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(40, -44), new Vector2(1100, 54), "운명의 카드 — 한 장을 뒤집으세요");
            Label(inner, "Sub", 18, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(40, -90), new Vector2(1300, 28),
                subtitle + (omen.LuckyName != null ? $"   ·   행운아 {omen.LuckyName}: 주사위를 한 번 다시 굴릴 수 있다" : "") + (omen.Gambler ? "   ·   과적재 도박: 주사위를 하나 더 굴려 높은 것만 쓴다" : ""));
            Btn(inner, "Skip", "자동으로 정하기", new Vector2(1, 1), new Vector2(-130, -46), new Vector2(220, 46), Skip, 16);

            _cardsRow = UiKit.Rect("Cards", inner);
            _cardsRow.Place(new Vector2(0.5f, 1f), new Vector2(-150f, -320f), new Vector2(1000f, CardH));
            _cards = new RectTransform[omen.Cards.Count];
            float gap = 30f, w = omen.Cards.Count * CardW + (omen.Cards.Count - 1) * gap;
            for (int i = 0; i < omen.Cards.Count; i++)
            {
                int k = i;
                var c = UiKit.Rect("Card" + i, _cardsRow);
                c.Place(new Vector2(0.5f, 0.5f), new Vector2(-w * 0.5f + CardW * 0.5f + i * (CardW + gap), 0f), new Vector2(CardW, CardH));
                _cards[i] = c;
                DrawBack(c);
                var b = c.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { if (!_busy && _omen.Chosen < 0) StartCoroutine(Flip(k)); });
            }

            // 오른쪽: 주사위 구간표
            float y = -150f;
            Label(inner, "BandsTitle", 20, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(1, 1), new Vector2(-190f, y), new Vector2(340f, 28f), $"기세 주사위 ({DiceText()})");
            y -= 8f;
            foreach (var band in Bands())
            {
                y -= 48f;
                var t = Label(inner, "Band" + band.Min, 15, BandColor(band), FontStyle.Normal, TextAnchor.UpperLeft, new Vector2(1, 1), new Vector2(-190f, y), new Vector2(340f, 46f),
                    $"<b>{band.Min}–{band.Max}  {band.Name}</b>  {(band.Effects.Count == 0 ? "변화 없음" : string.Join(", ", band.Effects.Select(OmenDraw.Describe)))}");
                t.supportRichText = true;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
            }

            _diceRow = UiKit.Rect("Dice", inner);
            _diceRow.Place(new Vector2(0.5f, 0f), new Vector2(-150f, 220f), new Vector2(600f, Die + 20f));
            _result = Label(inner, "Result", 26, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(-150f, 120f), new Vector2(1100f, 80f), "");
            _result.horizontalOverflow = HorizontalWrapMode.Wrap;
            _buttons = UiKit.Rect("Buttons", inner);
            _buttons.Fill();
        }

        string DiceText() => $"{_omen.Cfg.DiceCount}d{_omen.Cfg.DiceSides}";
        System.Collections.Generic.IEnumerable<TrialDiceBand> Bands() => _omen.Cfg.DiceBands.OrderBy(b => b.Min);

        static Color BandColor(TrialDiceBand b) => b.Effects.Count == 0 ? UiTheme.InkMuted : b.Effects.All(e => !OmenDraw.IsBadForUs(e)) ? Good : b.Effects.All(OmenDraw.IsBadForUs) ? Bad : Mixed;
        static Color ToneColor(string tone) => tone == "bad" ? Bad : tone == "mixed" ? Mixed : Good;

        // ───────────────────────── 카드 ─────────────────────────

        void DrawBack(RectTransform c)
        {
            UiKit.Clear(c);
            var edge = UiKit.Image(c, "Edge", null, BackEdge, false);
            edge.raycastTarget = true;
            edge.rectTransform.Fill();
            var bg = UiKit.Image(c, "Back", null, Back, false);
            bg.rectTransform.Fill(8, 8, 8, 8);
            var inner = UiKit.Image(c, "Diamond", null, new Color(0.32f, 0.22f, 0.38f), false);
            inner.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 120f));
            inner.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Label(c, "Q", 64, BackEdge, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CardW, 100f), "?");
        }

        void DrawFace(RectTransform c, TrialOmenCardDef card, bool chosen)
        {
            UiKit.Clear(c);
            var tone = ToneColor(card.Tone);
            var edge = UiKit.Image(c, "Edge", null, chosen ? BackEdge : tone, false);
            edge.raycastTarget = true;
            edge.rectTransform.Fill();
            var bg = UiKit.Image(c, "Face", null, chosen ? Face : new Color(Face.r * 0.8f, Face.g * 0.8f, Face.b * 0.8f), false);
            bg.rectTransform.Fill(8, 8, 8, 8);
            var band = UiKit.Image(c, "Tone", null, tone, false);
            band.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(CardW - 16f, 50f));
            var n = Label(c, "Name", 22, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(CardW - 20f, 46f), card.Name);
            n.horizontalOverflow = HorizontalWrapMode.Overflow;
            var d = Label(c, "Desc", 15, UiTheme.Ink, FontStyle.Italic, TextAnchor.UpperLeft, new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(CardW - 36f, 90f), card.Description);
            d.horizontalOverflow = HorizontalWrapMode.Wrap;
            var fx = Label(c, "Fx", 16, tone, FontStyle.Bold, TextAnchor.UpperLeft, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(CardW - 36f, 110f),
                string.Join("\n", card.Effects.Select(e => "· " + OmenDraw.Describe(e))));
            fx.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (!chosen) Label(c, "Missed", 14, UiTheme.InkMuted, FontStyle.Normal, TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(CardW, 24f), "(뽑지 않은 카드)");
        }

        IEnumerator Flip(int k)
        {
            _busy = true;
            _omen.ChooseCard(k);
            yield return FlipOne(_cards[k], () => DrawFace(_cards[k], _omen.Cards[k], true), 0.35f);
            _cards[k].localScale = Vector3.one * 1.08f;
            _title.text = $"운명의 카드: {_omen.Card.Name}";
            yield return new WaitForSecondsRealtime(0.35f);
            for (int i = 0; i < _cards.Length; i++)
            {
                if (i == k) continue;
                int j = i;
                StartCoroutine(FlipOne(_cards[i], () => DrawFace(_cards[j], _omen.Cards[j], false), 0.25f));
            }
            yield return new WaitForSecondsRealtime(0.4f);
            ShowDiceButton();
            _busy = false;
        }

        static IEnumerator FlipOne(RectTransform c, Action swap, float half)
        {
            for (float t = 0f; t < half; t += Time.unscaledDeltaTime) { c.localScale = new Vector3(1f - t / half, 1f, 1f); yield return null; }
            swap();
            for (float t = 0f; t < half; t += Time.unscaledDeltaTime) { c.localScale = new Vector3(t / half, 1f, 1f); yield return null; }
            c.localScale = Vector3.one;
        }

        // ───────────────────────── 주사위 ─────────────────────────

        void ShowDiceButton()
        {
            UiKit.Clear(_buttons);
            _result.text = "기세 주사위를 굴려 이 전투의 기운을 정한다.";
            _result.color = UiTheme.InkMuted;
            Btn(_buttons, "Roll", "주사위 굴리기!", new Vector2(1, 0), new Vector2(-40, 40), new Vector2(300, 66), () => { if (!_busy) StartCoroutine(RollDice(false)); }, 24);
        }

        IEnumerator RollDice(bool again)
        {
            _busy = true;
            UiKit.Clear(_buttons);
            var final = again ? _omen.Reroll() : _omen.Roll();
            UiKit.Clear(_diceRow);
            var dice = new RectTransform[final.Length];
            float gap = 26f, w = final.Length * Die + (final.Length - 1) * gap;
            for (int i = 0; i < final.Length; i++)
            {
                dice[i] = UiKit.Rect("Die" + i, _diceRow);
                dice[i].Place(new Vector2(0.5f, 0.5f), new Vector2(-w * 0.5f + Die * 0.5f + i * (Die + gap), 0f), new Vector2(Die, Die));
            }
            _result.text = again ? $"{_omen.LuckyName}가 다시 굴린다…" : "데구르르…";
            _result.color = UiTheme.InkMuted;
            float dur = 1.3f, next = 0f;
            int tick = 0;
            for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
            {
                if (t >= next) // 굴러가는 눈은 장식: 결과와 무관한 해시로 바꾼다
                {
                    tick++;
                    for (int i = 0; i < dice.Length; i++) DrawDie(dice[i], 1 + (int)((uint)(tick * 2654435761u + (uint)i * 40503u) >> 16) % _omen.Cfg.DiceSides, false);
                    next = t + Mathf.Lerp(0.05f, 0.2f, t / dur);
                }
                for (int i = 0; i < dice.Length; i++)
                {
                    dice[i].localRotation = Quaternion.Euler(0f, 0f, (1f - t / dur) * 360f * (i % 2 == 0 ? 2f : -2f));
                    dice[i].anchoredPosition = new Vector2(dice[i].anchoredPosition.x, Mathf.Abs(Mathf.Sin(t * 14f + i)) * 40f * (1f - t / dur));
                }
                yield return null;
            }
            var used = final.Select((d, i) => (d, i)).OrderByDescending(p => p.d).Take(_omen.Cfg.DiceCount).Select(p => p.i).ToHashSet();
            for (int i = 0; i < dice.Length; i++)
            {
                dice[i].localRotation = Quaternion.identity;
                dice[i].anchoredPosition = new Vector2(dice[i].anchoredPosition.x, 0f);
                DrawDie(dice[i], final[i], !used.Contains(i));
            }
            var band = _omen.Band;
            _result.text = $"{_omen.Total} — {band?.Name ?? "?"}!  {band?.Description}\n" +
                           (band == null || band.Effects.Count == 0 ? "변화 없음" : string.Join(", ", band.Effects.Select(OmenDraw.Describe)));
            _result.color = band != null ? BandColor(band) : UiTheme.Ink;
            yield return new WaitForSecondsRealtime(0.3f);
            if (_omen.CanReroll)
                Btn(_buttons, "Reroll", $"{_omen.LuckyName}의 행운: 다시 굴리기", new Vector2(1, 0), new Vector2(-360, 40), new Vector2(330, 66), () => { if (!_busy) StartCoroutine(RollDice(true)); }, 18);
            Btn(_buttons, "Go", "전투로 ▶", new Vector2(1, 0), new Vector2(-40, 40), new Vector2(260, 66), Finish, 22);
            _busy = false;
        }

        static readonly Vector2[][] Pips =
        {
            new[] { new Vector2(0, 0) },
            new[] { new Vector2(-1, 1), new Vector2(1, -1) },
            new[] { new Vector2(-1, 1), new Vector2(0, 0), new Vector2(1, -1) },
            new[] { new Vector2(-1, 1), new Vector2(1, 1), new Vector2(-1, -1), new Vector2(1, -1) },
            new[] { new Vector2(-1, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(-1, -1), new Vector2(1, -1) },
            new[] { new Vector2(-1, 1), new Vector2(1, 1), new Vector2(-1, 0), new Vector2(1, 0), new Vector2(-1, -1), new Vector2(1, -1) },
        };

        static void DrawDie(RectTransform d, int face, bool unused)
        {
            UiKit.Clear(d);
            var edge = UiKit.Image(d, "Edge", null, new Color(0.25f, 0.18f, 0.1f, unused ? 0.4f : 1f), false);
            edge.rectTransform.Fill();
            var body = UiKit.Image(d, "Body", null, unused ? new Color(0.75f, 0.72f, 0.66f) : new Color(0.98f, 0.96f, 0.9f), false);
            body.rectTransform.Fill(5, 5, 5, 5);
            if (face >= 1 && face <= 6)
                foreach (var p in Pips[face - 1])
                {
                    var pip = UiKit.Image(d, "Pip", Dot(), face == 1 ? new Color(0.7f, 0.12f, 0.1f) : new Color(0.15f, 0.1f, 0.08f), false);
                    pip.rectTransform.Place(new Vector2(0.5f, 0.5f), p * (Die * 0.27f), Vector2.one * (face == 1 ? 30f : 20f));
                }
            else Label(d, "N", 48, UiTheme.Ink, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Die, Die), face.ToString());
        }

        internal static Sprite Dot()
        {
            if (_dot != null) return _dot;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy)) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            _dot = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _dot;
        }

        // ───────────────────────── 끝 ─────────────────────────

        void Skip()
        {
            _omen.AutoResolve();
            Finish();
        }

        void Finish()
        {
            if (!_omen.Resolved) _omen.AutoResolve();
            var done = _done;
            _done = null;
            Destroy(gameObject);
            done?.Invoke();
        }

        static Text Label(Transform parent, string name, int size, Color color, FontStyle style, TextAnchor anchor, Vector2 at, Vector2 pos, Vector2 box, string text)
        {
            var t = UiKit.Text(parent, name, size, color, anchor, style);
            t.rectTransform.Place(at, pos, box);
            t.text = text;
            return t;
        }

        static Button Btn(Transform parent, string name, string text, Vector2 at, Vector2 pos, Vector2 box, Action onClick, int fontSize = 18)
        {
            var b = UiKit.Button(parent, name, onClick, out var label, fontSize);
            label.text = text;
            ((RectTransform)b.transform).Place(at, pos, box);
            return b;
        }
    }
}
