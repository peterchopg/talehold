using Talehold.Sim.Core;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Lord
{
    /// <summary>
    /// 부름 판 (07 7.17 부름 판, 24.6). 주민 카드의 [부르기]가 연다. 식탁 손님 고르기판과 같은 자리(띠 바로 위, 폭 860)에 솟고
    /// 같은 규칙으로 시간을 붙든다(Hold "lord"). 두 판은 함께 열리지 않는다. 내용은 AudiencePanelModel이 정한다.
    /// </summary>
    public sealed partial class LordStripPanel
    {
        // 판 배치 (기준 해상도 픽셀, 07 7.17 부름 판). 머리·안내·사실·예상·단추는 손님 고르기판의 상수를 쓴다.
        const float OptColW = 380f, OptRowH = 52f, OptLabelH = 24f, OptSubH = 22f, CiteGap = 20f, CiteRowH = 34f, CiteWhenW = 96f, MoreH = 24f;

        readonly AudiencePanelModel _audience = new AudiencePanelModel();
        RectTransform _audiencePanel;
        bool _audienceOpen;
        int _drawnAudience;

        public AudiencePanelModel Audience => _audience;
        public bool AudienceOpen => _audienceOpen;

        /// <summary>주민 카드의 [부르기]: 그 주민의 부름 판을 연다. 식탁 판이 열려 있으면 닫는다.</summary>
        public void OpenAudience(CharacterId who) => OpenAudience(who, null, default, null);

        void OpenAudience(CharacterId who, string option, EntryId cite, string rejectedKey)
        {
            var world = _runner?.World;
            if (world == null || _root == null || AudiencePanelModel.SummonDef(world, _data) == null) return;
            if (_pickerOpen) ClosePicker();
            if (!_audienceOpen) _runner.Hold("lord", true); // 다른 관리 창처럼 시간을 붙든다 (7.3)
            _audienceOpen = true;
            _audience.Open(world, _data, who, option, cite, rejectedKey);
            _drawnAudience = 0;
            RemoveAudience();
            RefreshAudience();
        }

        public void CloseAudience()
        {
            if (!_audienceOpen) return;
            _audienceOpen = false;
            _runner.Hold("lord", false);
            RemoveAudience();
        }

        /// <summary>자동 캡처용: 실제 누름과 같은 길로 갈래를 고른다.</summary>
        public void SelectOptionForShot(string option) => SelectOption(option);

        /// <summary>자동 캡처용: [부른다]를 누른다.</summary>
        public void SubmitAudienceForShot() => SubmitAudience();

        void SelectOption(string option)
        {
            var world = _runner?.World;
            if (world == null || !_audienceOpen) return;
            _audience.Select(world, _data, option);
            RefreshAudience();
        }

        void PickCite(EntryId cite)
        {
            var world = _runner?.World;
            if (world == null || !_audienceOpen) return;
            _audience.PickCite(world, _data, cite);
            RefreshAudience();
        }

        void SubmitAudience()
        {
            var world = _runner?.World;
            if (world == null || _audience.Submit(world) == null) return;
            CloseAudience(); // 식탁 판과 같은 길: 판을 닫고 띠에 "보내는 중"을 보인다 (07 7.17)
            Refresh();
        }

        /// <summary>보낸 부름의 결과: 거절이면 고른 갈래·인용 그대로 판을 다시 열고 그 문구를 붉게 보인다.</summary>
        void PollAudience(World world)
        {
            var sent = _audience.Sent;
            var result = _audience.Poll(world, out var key);
            if (result == DinnerSent.Rejected && sent != null && sent.Participants.Count > 0)
                OpenAudience(sent.Participants[0], sent.Option, sent.Cite, key);
        }

        void RefreshAudience()
        {
            var world = _runner?.World;
            if (world == null || !_audienceOpen) return;
            _audience.Refresh(world, _data);
            if (_audiencePanel != null && _audience.Signature == _drawnAudience) return;
            RemoveAudience();
            _audiencePanel = BuildAudience(world);
            _drawnAudience = _audience.Signature;
        }

        void RemoveAudience()
        {
            if (_audiencePanel == null) return;
            _audiencePanel.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_audiencePanel.gameObject);
            else DestroyImmediate(_audiencePanel.gameObject);
            _audiencePanel = null;
        }

        RectTransform BuildAudience(World world)
        {
            var s = _data.Strings;
            var m = _audience;
            float w = PickerW - Pad * 2f;
            float optionsH = OptRowH * m.Options.Count;
            float citesH = LineH + (m.NeedsCite ? CiteRowH * Mathf.Max(1, m.Cites.Count) + (m.MoreCites > 0 ? MoreH : 0f) : LineH);
            float sectionH = Mathf.Max(optionsH, citesH);
            float factsH = LineH * 5;
            float expectH = LineH + ExpectLineH * m.Expectations.Count;
            float height = HeaderH + Gap + GuideH + Gap + sectionH + Gap + Mathf.Max(factsH, expectH + 4f) + Gap + FooterH + Pad;

            var panel = UiKit.Panel(_root, "Lord Audience").Place(new Vector2(0.5f, 0), new Vector2(0, PickerBottom), new Vector2(PickerW, height));
            var inner = UiKit.Inner(panel);
            var head = UiKit.Header(inner, m.Title ?? "", s.Get("hud.lord.attention"), "hud_people");
            UiKit.Button(head, "Close", CloseAudience, out var closeLabel, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-4, 0), new Vector2(84, 30));
            closeLabel.text = s.Get("lord.pick.close");

            float y = HeaderH + Gap;
            var guide = UiKit.Text(inner, "Guide", 16, m.GuideBad ? UiTheme.Bad : UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(guide.rectTransform, Pad, y, w, GuideH);
            guide.text = m.Guide;
            y += GuideH + Gap;

            // 갈래 (왼쪽): 정의 차례. 고른 줄은 옅은 금색, 잠긴 줄은 회색 이름과 붉은 까닭
            for (int i = 0; i < m.Options.Count; i++) BuildOptionRow(inner, m.Options[i], Pad, y + i * OptRowH, OptColW);

            // 인용 후보 (오른쪽): 최근 먼저, 기본은 가장 최근
            float cx = Pad + OptColW + CiteGap, cw = w - OptColW - CiteGap, cy = y;
            Line(inner, s.Get("lord.aud.cites"), 14, UiTheme.InkMuted, FontStyle.Bold, cx, ref cy, cw, LineH);
            if (!m.NeedsCite) Line(inner, s.Get("lord.aud.cites.none"), 16, UiTheme.InkMuted, FontStyle.Normal, cx, ref cy, cw, LineH);
            else
            {
                for (int i = 0; i < m.Cites.Count; i++) { BuildCiteRow(inner, m.Cites[i], cx, cy, cw); cy += CiteRowH; }
                if (m.MoreCites > 0) Line(inner, s.Get("lord.aud.cites.more", m.MoreCites.ToString()), 14, UiTheme.InkMuted, FontStyle.Normal, cx, ref cy, cw, MoreH);
            }
            y += sectionH + Gap;

            // 사실 (왼쪽): 누구를 · 근거 · 드는 것 · 언제
            float fy = y, vx = Pad + FactLabelW, vw = FactsW - FactLabelW;
            Line(inner, s.Get("lord.pick.facts"), 14, UiTheme.InkMuted, FontStyle.Bold, Pad, ref fy, FactsW, LineH);
            Fact(inner, s.Get("lord.aud.label.who"), m.WhoText, UiTheme.Ink, vx, vw, ref fy);
            Fact(inner, s.Get("lord.aud.label.basis"), m.Basis, UiTheme.Ink, vx, vw, ref fy);
            Fact(inner, s.Get("lord.aud.label.cost"), m.Cost, m.CostShort ? UiTheme.Bad : UiTheme.Ink, vx, vw, ref fy);
            Fact(inner, s.Get("lord.aud.label.when"), m.When, UiTheme.Ink, vx, vw, ref fy);

            // 예상 (오른쪽): 옅은 상자
            float ex = Pad + FactsW + 24f, ew = w - FactsW - 24f, ey = y;
            var box = UiKit.Image(inner, "Expect Box", UiTheme.PanelPlain, new Color(UiTheme.ParchmentDark.r, UiTheme.ParchmentDark.g, UiTheme.ParchmentDark.b, 0.6f), false);
            Top(box.rectTransform, ex - 10f, y, ew + 10f, expectH + 4f);
            Line(inner, s.Get("lord.pick.expect"), 14, UiTheme.InkMuted, FontStyle.Bold, ex, ref ey, ew - 6f, LineH);
            foreach (var e in m.Expectations)
                Line(inner, e, 16, UiTheme.Ink, FontStyle.Normal, ex, ref ey, ew - 6f, ExpectLineH, TextAnchor.UpperLeft);
            y += Mathf.Max(factsH, expectH + 4f) + Gap;

            // [부른다]와 까닭
            var submit = UiKit.Button(inner, "Submit", SubmitAudience, out var submitLabel, 18);
            Top(submit.GetComponent<RectTransform>(), Pad + w - SubmitW, y, SubmitW, FooterH - 4f);
            submit.interactable = m.CanSubmit;
            submit.GetComponent<Image>().color = m.CanSubmit ? UiTheme.Gold : UiTheme.Parchment;
            submitLabel.text = s.Get("lord.aud.submit");
            submitLabel.color = UiTheme.Ink;
            if (m.SubmitReason != null)
            {
                var reason = UiKit.Text(inner, "Submit Reason", 16, UiTheme.Bad, TextAnchor.MiddleRight, FontStyle.Bold);
                Top(reason.rectTransform, Pad, y, w - SubmitW - 12f, FooterH - 4f);
                reason.text = m.SubmitReason;
            }
            return panel;
        }

        void BuildOptionRow(Transform parent, AudienceOptionRow row, float x, float y, float w)
        {
            string id = row.Id;
            var button = UiKit.Button(parent, "Option " + id, () => SelectOption(id), out var label, 18);
            var r = button.GetComponent<RectTransform>();
            Top(r, x, y, w, OptRowH - 4f);
            SelectableFace(button, row.Selected);
            button.interactable = row.Open;
            label.text = row.Label;
            label.color = row.Open ? UiTheme.Ink : UiTheme.InkMuted;
            label.alignment = TextAnchor.MiddleLeft;
            label.fontStyle = FontStyle.Bold;
            Top(label.rectTransform, 10f, 2f, w - 20f, OptLabelH);
            var sub = UiKit.Text(r, "Sub", 14, row.Open ? UiTheme.InkMuted : UiTheme.Bad, TextAnchor.MiddleLeft, row.Open ? FontStyle.Normal : FontStyle.Bold);
            Top(sub.rectTransform, 10f, 2f + OptLabelH, w - 20f, OptSubH);
            sub.text = row.Sub;
        }

        void BuildCiteRow(Transform parent, AudienceCiteRow row, float x, float y, float w)
        {
            var id = row.Id;
            var button = UiKit.Button(parent, "Cite " + id.Value, () => PickCite(id), out var label, 16);
            var r = button.GetComponent<RectTransform>();
            Top(r, x, y, w, CiteRowH - 4f);
            SelectableFace(button, row.Selected);
            label.text = row.Text;
            label.color = UiTheme.Ink;
            label.fontStyle = row.Selected ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            Top(label.rectTransform, 8f, 0f, w - CiteWhenW - 16f, CiteRowH - 4f);
            var when = UiKit.Text(r, "When", 14, UiTheme.InkMuted, TextAnchor.MiddleRight);
            Top(when.rectTransform, w - CiteWhenW - 8f, 0f, CiteWhenW, CiteRowH - 4f);
            when.text = row.When;
            HudTip.On(button.targetGraphic, () => row.Text); // 잘린 문장은 툴팁에서 다 읽는다
        }

        /// <summary>고를 수 있는 줄의 바탕: 고른 줄은 옅은 금색, 아니면 비우고 마우스를 올리면 밝아진다 (손님 칸과 같은 색).</summary>
        static void SelectableFace(Button button, bool selected)
        {
            var face = button.GetComponent<Image>();
            face.sprite = UiTheme.PanelPlain;
            face.color = Color.white;
            var colors = button.colors;
            var pickedFill = new Color(UiTheme.GoldLight.r, UiTheme.GoldLight.g, UiTheme.GoldLight.b, 0.55f);
            colors.normalColor = selected ? pickedFill : new Color(1, 1, 1, 0);
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = selected ? UiTheme.GoldLight : new Color(UiTheme.GoldLight.r, UiTheme.GoldLight.g, UiTheme.GoldLight.b, 0.35f);
            colors.pressedColor = UiTheme.Gold;
            colors.disabledColor = new Color(1, 1, 1, 0);
            button.colors = colors;
        }
    }
}
