using System.Collections.Generic;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Lord
{
    /// <summary>식탁 손님 고르기판 (07 7.17). 띠 바로 위에 솟는다. 열린 동안 시간을 붙든다(Hold "lord").</summary>
    public sealed partial class LordStripPanel
    {
        // 판 배치 (기준 해상도 픽셀, 07 7.17)
        const float PickerW = 860f, PickerBottom = 118f, Pad = 18f, HeaderH = 52f, GuideH = 30f, Gap = 8f;
        const float CellFace = 64f, CellNameH = 24f, CellSubH = 38f, CellGap = 6f;
        const float LineH = 24f, BackstoryH = 22f, ExpectLineH = 46f, FactsW = 500f, FooterH = 44f, SubmitW = 150f;
        /// <summary>상한을 넘겨 누른 알림이 붉게 남는 시간(초, 07 7.17). 화면 연출 값이라 패널 상수다.</summary>
        const float FullAlertSeconds = 1.2f;

        readonly DinnerPickerModel _picker = new DinnerPickerModel();
        RectTransform _root, _pickerPanel;
        bool _pickerOpen;
        int _drawnPicker;
        float _fullUntil;

        public DinnerPickerModel Picker => _picker;
        public bool PickerOpen => _pickerOpen;

        /// <summary>HUD 캔버스에 판 자리를 둔다. 결정 창보다 먼저 붙여 그 아래에 그린다.</summary>
        public void MountPicker(RectTransform root) => _root = root;

        public void OpenPicker() => OpenPicker(null, null);

        void OpenPicker(IEnumerable<CharacterId> keep, string rejectedKey)
        {
            var world = _runner?.World;
            if (world == null || _root == null) return;
            if (!_pickerOpen) _runner.Hold("lord", true); // 다른 관리 창처럼 시간을 붙든다 (7.3)
            _pickerOpen = true;
            _picker.Open(world, _data, keep, rejectedKey);
            _drawnPicker = 0;
            RefreshPicker();
        }

        public void ClosePicker()
        {
            if (!_pickerOpen) return;
            _pickerOpen = false;
            _runner.Hold("lord", false);
            RemovePicker();
        }

        /// <summary>자동 캡처용: 실제 누름과 같은 길로 손님을 고른다.</summary>
        public void PickForShot(CharacterId id) => Pick(id);

        /// <summary>자동 캡처용: [차린다]를 누른다.</summary>
        public void SubmitForShot() => Submit();

        void Pick(CharacterId id)
        {
            var world = _runner?.World;
            if (world == null || !_pickerOpen) return;
            _picker.Toggle(world, _data, id);
            if (_picker.FullAlert) _fullUntil = Time.unscaledTime + FullAlertSeconds;
            RefreshPicker();
        }

        void Submit()
        {
            var world = _runner?.World;
            if (world == null || _picker.Submit(world) == null) return;
            ClosePicker(); // 시간이 멈춘 채로는 명령이 처리되지 않는다. 판을 닫고 띠에 "보내는 중"을 보인다 (07 7.17)
            Refresh();
        }

        /// <summary>보낸 명령의 결과: 거절이면 고른 그대로 판을 다시 열고 그 문구를 붉게 보인다.</summary>
        void PollSent(World world)
        {
            var keep = _picker.Sent?.Participants;
            var result = _picker.Poll(world, out var key);
            if (result == DinnerSent.Rejected) OpenPicker(keep, key);
        }

        void RefreshPicker()
        {
            var world = _runner?.World;
            if (world == null || !_pickerOpen) return;
            if (_picker.FullAlert && Time.unscaledTime >= _fullUntil) _picker.ClearFull(world, _data);
            _picker.Refresh(world, _data);
            if (_pickerPanel != null && _picker.Signature == _drawnPicker) return;
            RemovePicker();
            _pickerPanel = BuildPicker(world);
            _drawnPicker = _picker.Signature;
        }

        void RemovePicker()
        {
            if (_pickerPanel == null) return;
            _pickerPanel.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_pickerPanel.gameObject);
            else DestroyImmediate(_pickerPanel.gameObject); // 에디터 스냅샷 도구
            _pickerPanel = null;
        }

        RectTransform BuildPicker(World world)
        {
            var s = _data.Strings;
            var m = _picker;
            int columns = Mathf.Max(1, _data.Balance.Hud.Lord.PickerColumns);
            int rows = Mathf.Max(1, (m.Candidates.Count + columns - 1) / columns);
            float w = PickerW - Pad * 2f;
            float cellW = w / columns;
            float cellH = CellFace + CellNameH + CellSubH + CellGap;
            int backstories = 0;
            foreach (var p in m.Pairs) if (p.Backstory != null) backstories++;
            float factsH = LineH * (4 + m.Pairs.Count) + BackstoryH * backstories;
            float expectH = LineH + ExpectLineH * m.Expectations.Count;
            float height = HeaderH + Gap + GuideH + Gap + rows * cellH + Gap + Mathf.Max(factsH, expectH) + Gap + FooterH + Pad;

            var panel = UiKit.Panel(_root, "Lord Picker").Place(new Vector2(0.5f, 0), new Vector2(0, PickerBottom), new Vector2(PickerW, height));
            var inner = UiKit.Inner(panel);
            var head = UiKit.Header(inner, s.Get("lord.pick.title"), s.Get("hud.lord.attention"), "hud_people");
            UiKit.Button(head, "Close", ClosePicker, out var closeLabel, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-4, 0), new Vector2(84, 30));
            closeLabel.text = s.Get("lord.pick.close");

            float y = HeaderH + Gap;
            var guide = UiKit.Text(inner, "Guide", 16, m.GuideBad ? UiTheme.Bad : UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(guide.rectTransform, Pad, y, w, GuideH);
            guide.text = m.Guide;
            y += GuideH + Gap;

            // 초상 격자: 주민 ID 순, hud.lord.pickerColumns열
            for (int i = 0; i < m.Candidates.Count; i++)
                BuildCell(inner, world, m.Candidates[i], Pad + (i % columns) * cellW, y + (i / columns) * cellH, cellW, cellH);
            y += rows * cellH + Gap;

            // 사실 (왼쪽)
            float fy = y;
            Line(inner, s.Get("lord.pick.facts"), 14, UiTheme.InkMuted, FontStyle.Bold, Pad, ref fy, FactsW, LineH);
            Line(inner, m.Who, 16, UiTheme.Ink, FontStyle.Normal, Pad, ref fy, FactsW, LineH);
            Line(inner, m.When, 16, UiTheme.Ink, FontStyle.Normal, Pad, ref fy, FactsW, LineH);
            string bad = "<color=#" + ColorUtility.ToHtmlStringRGB(UiTheme.Bad) + ">";
            Line(inner, m.CostLine(_data, bad, "</color>"), 16, UiTheme.Ink, FontStyle.Normal, Pad, ref fy, FactsW, LineH);
            foreach (var p in m.Pairs)
            {
                Line(inner, p.Text, 16, p.Hostile ? UiTheme.Bad : UiTheme.Ink, FontStyle.Normal, Pad, ref fy, FactsW, LineH);
                if (p.Backstory != null) Line(inner, p.Backstory, 14, UiTheme.InkMuted, FontStyle.Italic, Pad + 16f, ref fy, FactsW - 16f, BackstoryH);
            }

            // 예상 (오른쪽)
            float ex = Pad + FactsW + 24f, ew = w - FactsW - 24f, ey = y;
            Line(inner, s.Get("lord.pick.expect"), 14, UiTheme.InkMuted, FontStyle.Bold, ex, ref ey, ew, LineH);
            foreach (var e in m.Expectations)
                Line(inner, e, 16, UiTheme.Ink, FontStyle.Normal, ex, ref ey, ew, ExpectLineH, TextAnchor.UpperLeft);
            var split = UiKit.Image(inner, "Split", UiTheme.PanelPlain, UiTheme.BorderLight, false);
            Top(split.rectTransform, ex - 12f, y + 4f, 2f, Mathf.Max(factsH, expectH) - 8f);
            y += Mathf.Max(factsH, expectH) + Gap;

            // [차린다]와 까닭
            var submit = UiKit.Button(inner, "Submit", Submit, out var submitLabel, 18);
            Top(submit.GetComponent<RectTransform>(), Pad + w - SubmitW, y, SubmitW, FooterH - 4f);
            submit.interactable = m.CanSubmit;
            submit.GetComponent<Image>().color = m.CanSubmit ? UiTheme.Gold : UiTheme.Parchment;
            submitLabel.text = s.Get("lord.pick.submit");
            submitLabel.color = m.CanSubmit ? UiTheme.Ink : UiTheme.InkMuted;
            if (m.SubmitReason != null)
            {
                var reason = UiKit.Text(inner, "Submit Reason", 16, UiTheme.Bad, TextAnchor.MiddleRight);
                Top(reason.rectTransform, Pad, y, w - SubmitW - 12f, FooterH - 4f);
                reason.text = m.SubmitReason;
            }
            return panel;
        }

        void BuildCell(Transform parent, World world, DinnerCandidate cand, float x, float y, float w, float h)
        {
            var id = cand.Id;
            var cell = UiKit.Button(parent, "Guest " + cand.Name, () => Pick(id), out var name, 18);
            var r = cell.GetComponent<RectTransform>();
            Top(r, x, y, w - 4f, h - CellGap);
            var face = cell.GetComponent<Image>();
            face.color = new Color(1, 1, 1, 0); // 칸 바탕 없이, 누르는 영역만
            cell.interactable = cand.Available;

            var ring = UiKit.Image(r, "Ring", UiTheme.Circle, cand.Picked ? UiTheme.Gold : UiTheme.BorderLight, false);
            ring.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -2), new Vector2(CellFace, CellFace));
            cell.targetGraphic = ring; // 마우스를 올리면 테가 밝아진다, 막힌 칸은 테가 흐려진다
            var back = UiKit.Image(ring.transform, "Back", UiTheme.Circle, UiTheme.ParchmentDark, false);
            back.rectTransform.Fill(3, 3, 3, 3);
            back.gameObject.AddComponent<Mask>().showMaskGraphic = true; // 원형 초상
            var c = world.Characters.Get(id);
            var pic = UiKit.Image(back.transform, "Face", c == null ? null : Face(c), cand.Available ? Color.white : new Color(1, 1, 1, 0.45f), false);
            pic.rectTransform.Fill();
            pic.preserveAspect = true;
            pic.enabled = pic.sprite != null;
            if (cand.Picked) // 고른 사람: 놋쇠 금색 테, 순번 없음 (07 7.17)
            {
                var gold = UiKit.Image(ring.transform, "Picked", UiTheme.Ring, Color.white, false);
                gold.rectTransform.Fill(-6, -6, -6, -6);
            }

            name.text = cand.Name;
            name.color = cand.Available ? UiTheme.Ink : UiTheme.InkMuted;
            name.alignment = TextAnchor.MiddleCenter;
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            Top(name.rectTransform, 0f, CellFace + 4f, w - 4f, CellNameH);
            var sub = UiKit.Text(r, "Sub", 14, cand.Available ? UiTheme.InkMuted : UiTheme.Bad, TextAnchor.UpperCenter);
            Top(sub.rectTransform, 2f, CellFace + 4f + CellNameH, w - 8f, CellSubH);
            sub.text = cand.Sub;
        }

        static void Line(Transform parent, string text, int size, Color color, FontStyle style, float x, ref float y, float w, float h, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var t = UiKit.Text(parent, "Line", size, color, anchor, style);
            Top(t.rectTransform, x, y, w, h);
            t.text = text;
            y += h;
        }
    }
}
