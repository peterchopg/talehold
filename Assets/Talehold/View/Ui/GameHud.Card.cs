using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.View.Portraits;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 장원 HUD 2층 선택 카드(07 7.3 Main3D 2층): 오른쪽 아래 폭 400, 카드 위로 나온 초상 · 이름 · 지금 · 막대 3개 ·
    /// 고민 한 줄 · 가까운 사이 2명 · 행동 3개 · 아래 줄. 수치·원인은 툴팁(ResidentInfo)과 정보창(3층)에 둔다.
    /// </summary>
    public sealed partial class GameHud
    {
        const float CardW = 400f, CardTop = 66f, CardH = 436f;

        RectTransform _eCard, _eConcern, _eRelRow;
        Image _ePortrait, _eNowIcon;
        Text _eName, _eSub, _eNow, _eConcernText, _eFoot, _eFollowLabel;
        readonly List<(Text label, RectTransform fill, Image img)> _eBars = new List<(Text, RectTransform, Image)>();
        readonly List<(RectTransform root, Image ring, Image face, Text label)> _eRels = new List<(RectTransform, Image, Image, Text)>();
        readonly List<CharacterId> _eRelIds = new List<CharacterId>();
        Button _eFollow;

        void BuildEstateCard(RectTransform root)
        {
            var s = _data.Strings;
            _eCard = UiKit.Panel(root, "Selection Card").Place(new Vector2(1, 0), new Vector2(-12, 12), new Vector2(CardW, CardH));
            var inner = UiKit.Inner(_eCard);

            // 카드 위로 나온 초상: 놋쇠 고리 + 바탕 + 그림
            var frame = UiKit.Image(inner, "Portrait", UiTheme.Circle, UiTheme.ParchmentDark, false).rectTransform;
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 1);
            frame.pivot = new Vector2(0.5f, 0.5f);
            frame.anchoredPosition = new Vector2(0, 6);
            frame.sizeDelta = new Vector2(116, 116);
            _ePortrait = UiKit.Image(frame, "Face", null, Color.white, false);
            _ePortrait.rectTransform.Fill(8, 8, 8, 8);
            _ePortrait.preserveAspect = true;
            UiKit.Image(frame, "Ring", UiTheme.Ring, Color.white, false).rectTransform.Fill(-4, -4, -4, -4);

            UiKit.Button(inner, "Close", () => { _markers.Selected = null; Refresh(true); }, out var x, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 1), new Vector2(-12, -12), new Vector2(28, 28));
            x.text = "✕";

            _eName = UiKit.Text(inner, "Name", 26, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _eName.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop), new Vector2(CardW - 40, 34));
            HudTip.On(_eName, NameTip);
            _eSub = UiKit.Text(inner, "Sub", 14, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            _eSub.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 34), new Vector2(CardW - 40, 22));

            var now = UiKit.Image(inner, "Now", UiTheme.PanelPlain, UiTheme.ParchmentDark).rectTransform;
            now.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 62), new Vector2(CardW - 36, 40));
            _eNowIcon = UiKit.Icon(now, "", UiTheme.Navy, 28, "act_work");
            _eNowIcon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(28, 28));
            _eNow = UiKit.Text(now, "Text", 15, UiTheme.Ink);
            _eNow.rectTransform.Fill(46, 2, 10, 2);

            string[] names = { s.Get("hud.card.mood"), s.Get("hud.card.stress"), s.Get("hud.card.loyalty") };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var row = UiKit.Rect("Bar " + i, inner).Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 112 - i * 26), new Vector2(CardW - 40, 22));
                var title = UiKit.Text(row, "Title", 14, UiTheme.InkMuted);
                title.rectTransform.Place(new Vector2(0, 0.5f), Vector2.zero, new Vector2(74, 22));
                title.text = names[i];
                UiKit.Bar(row, "Bar", out var fill, out var img).Place(new Vector2(0, 0.5f), new Vector2(80, 0), new Vector2(190, 10));
                var label = UiKit.Text(row, "Label", 14, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                label.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(280, 0), new Vector2(84, 22));
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                HudTip.On(row, () => BarTip(index));
                _eBars.Add((label, fill, img));
            }

            _eConcern = UiKit.Image(inner, "Concern", UiTheme.PanelPlain, new Color(UiTheme.Bad.r, UiTheme.Bad.g, UiTheme.Bad.b, 0.12f)).rectTransform;
            _eConcern.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 196), new Vector2(CardW - 36, 40));
            UiKit.Image(_eConcern, "Stripe", UiTheme.Bar, UiTheme.Bad).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(4, 40));
            _eConcernText = UiKit.Text(_eConcern, "Text", 14, UiTheme.Ink);
            _eConcernText.rectTransform.Fill(12, 2, 62, 2);
            UiKit.Button(_eConcern, "Why", () => { if (_markers.Selected.HasValue) _info.Show(_markers.Selected.Value, Info.InfoPanel.Tab.Overview); }, out var why, 13)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(46, 26));
            why.text = s.Get("hud.card.why");

            _eRelRow = UiKit.Rect("Relations", inner);
            _eRelRow.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 246), new Vector2(CardW - 40, 36));
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                var ring = UiKit.Image(_eRelRow, "Rel " + i, UiTheme.Circle, UiTheme.Good, false);
                ring.raycastTarget = true;
                var r = ring.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(i * 180, 0), new Vector2(34, 34));
                var b = ring.gameObject.AddComponent<Button>();
                b.targetGraphic = ring;
                b.onClick.AddListener(() => { if (index < _eRelIds.Count) _portraits.Click(_eRelIds[index]); });
                var back = UiKit.Image(r, "Back", UiTheme.Circle, UiTheme.ParchmentDark, false);
                back.rectTransform.Fill(3, 3, 3, 3);
                var face = UiKit.Image(back.transform, "Face", null, Color.white, false);
                face.rectTransform.Fill(1, 1, 1, 1);
                face.preserveAspect = true;
                var label = UiKit.Text(_eRelRow, "RelLabel " + i, 13, UiTheme.InkMuted);
                label.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(i * 180 + 40, 0), new Vector2(136, 34));
                _eRels.Add((r, ring, face, label));
            }

            string[] actions = { s.Get("hud.card.more"), s.Get("hud.card.follow"), s.Get("hud.card.job") };
            float bw = (CardW - 36 - 16) / 3f;
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var b = UiKit.Button(inner, "Act " + i, () => CardAction(index), out var label, 15);
                b.GetComponent<RectTransform>().Place(new Vector2(0, 0), new Vector2(18 + i * (bw + 8), 40), new Vector2(bw, 34));
                label.text = actions[i];
                label.font = UiTheme.TitleFont;
                if (i == 0) { b.GetComponent<Image>().color = UiTheme.Navy; label.color = UiTheme.BarInk; }
                if (i == 1) { _eFollow = b; _eFollowLabel = label; }
            }
            _eFoot = UiKit.Text(inner, "Foot", 13, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            _eFoot.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(CardW - 40, 22));
            HudTip.On(_eFoot, NeedsTip);
            _eCard.gameObject.SetActive(false);
        }

        void CardAction(int index)
        {
            if (!_markers.Selected.HasValue) return;
            var id = _markers.Selected.Value;
            if (index == 0) _info.Show(id);
            else if (index == 1) OnToggleFollow?.Invoke(id);
            else _jobs.Toggle();
        }

        void RefreshEstateCard(World world)
        {
            var id = _markers.Selected;
            _cardFor = id;
            var card = id.HasValue ? ResidentCard.Build(world, _data, id.Value) : null;
            var c = id.HasValue ? world.Characters.Get(id.Value) : null;
            _eCard.gameObject.SetActive(card != null && c != null);
            if (card == null || c == null) return;
            var s = _data.Strings;
            var hud = _data.Balance.Hud;

            _ePortrait.sprite = Art.ArtRegistry.Current.Portrait(card.ArchetypeId, card.Emotion)
                ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, card.Emotion);
            _ePortrait.enabled = _ePortrait.sprite != null;
            _eName.text = card.Name;
            string fame = card.Fame == s.Get("hud.card.fame.0") ? null : card.Fame;
            _eSub.text = string.Join(" · ", new[] { card.Subtitle, card.Job, fame, card.Hero ? s.Get("hud.card.hero") : null }.Where(t => !string.IsNullOrEmpty(t)));
            _eNow.text = card.Action;

            SetCardBar(0, (card.Mood + 100f) / 200f, card.MoodLabel, card.Mood >= 0 ? UiTheme.Good : UiTheme.Bad);
            int st = Bands.Of(hud.StressBands, card.Stress);
            SetCardBar(1, card.Stress / 100f, s.Get("hud.stress." + st), st >= 2 ? UiTheme.Bad : UiTheme.IconMood);
            int lo = Bands.Of(hud.LoyaltyBands, card.Loyalty);
            SetCardBar(2, card.Loyalty / 100f, s.Get("hud.loyalty." + lo), lo <= 1 ? UiTheme.Bad : UiTheme.IconPeople);

            // 고민 한 줄: 초상화 경고 + 가장 큰 나쁜 기분 요인. 없으면 칸을 접고 아래를 올린다.
            var row = _portraits.Rows.FirstOrDefault(r => r.Id == id.Value);
            string warn = row == null ? null : string.Join(" · ", row.WarningLabels(s));
            string worst = null;
            int worstValue = 0;
            foreach (var f in c.MoodFactors.Items)
                if (f.Value < worstValue) { worstValue = f.Value; worst = (_data.MoodFactors.Find(d => d.Id == f.DefId)?.Name ?? f.DefId) + " " + DailyChange.Format(f.Value); }
            string concern = card.Injury != null ? "<b>" + card.Injury + "</b>" // 부상이 먼저 (07 부상 표시)
                : !string.IsNullOrEmpty(warn) && worst != null ? s.Get("hud.card.concern", "<b>" + warn + "</b>", worst)
                : !string.IsNullOrEmpty(warn) ? "<b>" + warn + "</b>" : worst;
            bool hasConcern = !string.IsNullOrEmpty(concern);
            _eConcern.gameObject.SetActive(hasConcern);
            if (hasConcern) _eConcernText.text = concern;
            float shift = hasConcern ? 0 : 50;
            _eRelRow.anchoredPosition = new Vector2(0, -CardTop - 246 + shift);

            _eRelIds.Clear();
            var present = world.Characters.Present().ToList();
            for (int i = 0; i < _eRels.Count; i++)
            {
                var slot = _eRels[i];
                var rel = i < card.Relations.Count ? card.Relations[i] : null;
                var other = rel == null ? null : present.FirstOrDefault(p => p.Name == rel.Name);
                slot.root.gameObject.SetActive(other != null);
                slot.label.gameObject.SetActive(other != null);
                if (other == null) continue;
                _eRelIds.Add(other.Id);
                slot.ring.color = rel.Hostile ? UiTheme.Bad : UiTheme.Heart;
                slot.face.sprite = Art.ArtRegistry.Current.Portrait(other.ArchetypeId, EmotionIds.Calm)
                    ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, other.ArchetypeId, other.RaceId, other.JobId, EmotionIds.Calm);
                slot.face.enabled = slot.face.sprite != null;
                slot.label.text = rel.Name + " · " + rel.Label;
            }
            bool hasRel = _eRelIds.Count > 0;
            _eRelRow.gameObject.SetActive(hasRel);
            if (!hasRel) shift += 42;

            bool following = IsFollowing?.Invoke(id.Value) == true;
            _eFollowLabel.text = s.Get(following ? "hud.card.unfollow" : "hud.card.follow");
            _eFollow.image.color = following ? UiTheme.GoldLight : UiTheme.ParchmentDark;

            string low = null;
            float lowValue = hud.NeedLow;
            foreach (var (label, value) in card.Needs) if (value < lowValue) { lowValue = value; low = label; }
            _eFoot.text = s.Get("hud.card.wallet", c.Wallet.Balance.ToString()) + "  ·  " + (low != null ? s.Get("hud.card.need_low", low) : s.Get("hud.card.needs_ok"));

            _eCard.sizeDelta = new Vector2(CardW, CardH - shift);
        }

        void SetCardBar(int i, float ratio, string label, Color color)
        {
            var (text, fill, img) = _eBars[i];
            UiKit.SetBar(fill, ratio);
            img.color = color;
            text.text = label;
        }

        // ---------- 툴팁(올린 순간 만든다) ----------

        Info.ResidentInfo SelectedInfo() => _markers.Selected.HasValue ? Info.ResidentInfo.Build(_runner.World, _data, _markers.Selected.Value) : null;

        string BarTip(int index)
        {
            var info = SelectedInfo();
            if (info == null) return null;
            IEnumerable<string> lines = index == 0 ? new[] { info.Mood }.Concat(info.MoodFactors.Take(6))
                : index == 1 ? new[] { info.Stress }.Concat(info.StressWhy.Take(4))
                : new[] { info.Loyalty }.Concat(info.LoyaltyWhy.Take(4));
            return string.Join("\n", lines);
        }

        string NameTip()
        {
            if (!_markers.Selected.HasValue) return null;
            var card = ResidentCard.Build(_runner.World, _data, _markers.Selected.Value);
            if (card == null) return null;
            var s = _data.Strings;
            return card.Traits.Count == 0 ? s.Get("hud.card.no_traits") : s.Get("hud.card.traits_tip", string.Join(", ", card.Traits.Select(t => t.Name)));
        }

        string NeedsTip()
        {
            var info = SelectedInfo();
            if (info == null) return null;
            return string.Join("\n", info.Needs.Select(n => n.label + "  " + n.value.ToString("0")));
        }
    }
}
