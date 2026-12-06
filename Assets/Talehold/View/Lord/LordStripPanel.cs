using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Lord;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Lord
{
    /// <summary>
    /// 성주의 하루 띠와 식탁 손님 고르기판·부름 판 (07 7.17). 그리기만 한다: 내용은 LordStripModel·DinnerPickerModel·AudiencePanelModel이 정하고,
    /// 상태는 HoldOccasion 명령으로만 바꾼다. 띠는 HUD 캔버스 바로 아래 자식이라 말풍선 피하기(Blockers)에 든다.
    /// </summary>
    public sealed partial class LordStripPanel : MonoBehaviour
    {
        // 띠 배치 (기준 해상도 픽셀, 07 7.17)
        // 띠 폭은 고르기판과 같고, 높이는 왼쪽 명령 메달 판(112)과 같아 위 가장자리가 한 줄에 선다.
        const float StripW = 860f, StripH = 112f, StripBottom = 10f;
        /// <summary>칸 머리글(짬·오늘의 자리)의 위치와 높이, 내용이 시작하는 높이. 두 머리글이 같은 줄에 선다.</summary>
        const float HeadY = 10f, HeadH = 26f, BodyY = 40f, BodyH = 60f;
        const float AttentionX = 18f, AttentionW = 170f, DotSize = 20f, DotGap = 6f;
        const float EntriesX = 204f, EntriesW = 452f, EntryFace = 30f, EntryOverlap = 10f, EntryRowH = 30f;
        const float TableX = 672f, TableW = 170f, TableButtonH = 40f;

        SimRunner _runner;
        GameData _data;
        readonly LordStripModel _strip = new LordStripModel();
        RectTransform _stripPanel, _dotsRow;
        Text _attentionLabel, _entriesHead, _empty, _tableLabel, _tableReason;
        Button _table;
        Image _tableFace;
        readonly List<Image> _dots = new List<Image>();
        readonly List<EntryRow> _entryRows = new List<EntryRow>();
        int _drawnStrip;

        sealed class EntryRow
        {
            public Button Button;
            public RectTransform Root;
            public readonly List<Image> Rings = new List<Image>();
            public readonly List<Image> Faces = new List<Image>();
            public Text Text;
            public LordStripEntry Entry;
        }

        /// <summary>띠의 자리를 누르면 부른다: (장소 시설, 먼저 볼 손님). 카메라를 옮기고 주민을 고르는 일은 부르는 쪽(부트스트랩)이 한다.</summary>
        public System.Action<string, CharacterId?> OnFocus;

        public LordStripModel Strip => _strip;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        /// <summary>HUD 캔버스에 띠를 붙인다. 관리 창보다 먼저 붙여 그 아래에 그린다(07 7.17).</summary>
        public void MountStrip(RectTransform root)
        {
            var s = _data.Strings;
            _stripPanel = UiKit.Panel(root, "Lord Strip").Place(new Vector2(0.5f, 0), new Vector2(0, StripBottom), new Vector2(StripW, StripH));
            var inner = UiKit.Inner(_stripPanel);

            // 짬
            var attention = UiKit.Rect("Attention", inner);
            Top(attention, AttentionX, 0f, AttentionW, BodyY + BodyH);
            _attentionLabel = UiKit.Text(attention, "Label", 18, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(_attentionLabel.rectTransform, 0f, HeadY, AttentionW, HeadH);
            _dotsRow = UiKit.Rect("Dots", attention);
            Top(_dotsRow, 0f, BodyY + (BodyH - DotSize - 4f) * 0.5f, AttentionW, DotSize + 4f); // 내용 칸 가운데
            HudTip.On(attention, () => _strip.AttentionTip);

            Divider(inner, EntriesX - 8f);
            Divider(inner, TableX - 8f);

            // 오늘의 자리
            var entries = UiKit.Rect("Occasions", inner);
            Top(entries, EntriesX, 0f, EntriesW, BodyY + BodyH);
            _entriesHead = UiKit.Text(entries, "Head", 18, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold); // 짬 머리글과 같은 크기·줄
            Top(_entriesHead.rectTransform, 0f, HeadY, EntriesW, HeadH);
            _entriesHead.text = s.Get("hud.lord.occasions");
            _empty = UiKit.Text(entries, "Empty", 16, UiTheme.InkMuted, TextAnchor.MiddleLeft);
            Top(_empty.rectTransform, 0f, BodyY, EntriesW, BodyH);
            for (int i = 0; i < LordStripModel.MaxEntries; i++) _entryRows.Add(BuildEntryRow(entries, i));

            // [식탁]
            var table = UiKit.Rect("Table", inner);
            Top(table, TableX, HeadY, TableW, BodyY + BodyH - HeadY);
            _table = UiKit.Button(table, "Table", OpenPickerFromStrip, out _tableLabel, 18);
            _tableFace = _table.GetComponent<Image>();
            Top(_table.GetComponent<RectTransform>(), 0f, 0f, TableW, TableButtonH);
            HudTip.On(_table.targetGraphic, () => _strip.TableTip);
            _tableReason = UiKit.Text(table, "Reason", 14, UiTheme.Bad, TextAnchor.UpperCenter, FontStyle.Bold);
            Top(_tableReason.rectTransform, 0f, TableButtonH + 6f, TableW, BodyY + BodyH - HeadY - TableButtonH - 6f);
            _drawnStrip = 0;
            Refresh();
        }

        EntryRow BuildEntryRow(Transform parent, int index)
        {
            var row = new EntryRow();
            row.Button = UiKit.Button(parent, "Occasion " + index, () => Focus(row), out row.Text, 16);
            row.Root = row.Button.GetComponent<RectTransform>();
            Top(row.Root, 0f, BodyY + index * EntryRowH, EntriesW, EntryRowH - 2f);
            // 바탕 없이 줄 전체가 누르는 영역. 마우스를 올리면 줄 바탕이 옅게 서서 누를 수 있다는 것이 보인다 (07 7.17)
            var colors = row.Button.colors;
            colors.normalColor = new Color(1, 1, 1, 0);
            colors.highlightedColor = UiTheme.GoldLight;
            colors.pressedColor = UiTheme.Gold;
            colors.selectedColor = new Color(1, 1, 1, 0);
            colors.disabledColor = new Color(1, 1, 1, 0);
            row.Button.colors = colors;
            for (int f = 0; f < 4; f++)
            {
                var ring = UiKit.Image(row.Root, "Ring " + f, UiTheme.Circle, UiTheme.BorderLight, false);
                ring.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(f * (EntryFace - EntryOverlap), 0), new Vector2(EntryFace, EntryFace));
                var back = UiKit.Image(ring.transform, "Back", UiTheme.Circle, UiTheme.ParchmentDark, false);
                back.rectTransform.Fill(2, 2, 2, 2);
                back.gameObject.AddComponent<Mask>().showMaskGraphic = true; // 원형 초상 (07 7.17 품질 잣대)
                var face = UiKit.Image(back.transform, "Face", null, Color.white, false);
                face.rectTransform.Fill();
                face.preserveAspect = true;
                row.Rings.Add(ring);
                row.Faces.Add(face);
            }
            row.Text.alignment = TextAnchor.MiddleLeft;
            row.Text.fontStyle = FontStyle.Normal;
            row.Text.font = UiTheme.Font;
            row.Text.color = UiTheme.Ink;
            row.Text.horizontalOverflow = HorizontalWrapMode.Overflow;
            HudTip.On(row.Button.targetGraphic, () => row.Entry?.Tip);
            return row;
        }

        static void Divider(Transform parent, float x)
        {
            var line = UiKit.Image(parent, "Divider", UiTheme.PanelPlain, UiTheme.BorderLight, false);
            Top(line.rectTransform, x, 14f, 2f, StripH - 28f);
        }

        static RectTransform Top(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        void Update()
        {
            if (_runner?.World == null || _stripPanel == null) return;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.tKey.wasPressedThisFrame)
                {
                    if (_pickerOpen) ClosePicker();
                    else if (_strip.Visible && _strip.TableEnabled) OpenPicker();
                }
                else if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    if (_pickerOpen) ClosePicker();
                    else if (_audienceOpen) CloseAudience();
                }
            }
            if (_pickerOpen) RefreshPicker();
            if (_audienceOpen) RefreshAudience();
        }

        /// <summary>그리기만 (GameHud가 0.2초마다 부른다). 보낸 명령의 결과도 여기서 읽는다.</summary>
        public void Refresh()
        {
            var world = _runner?.World;
            if (world == null || _stripPanel == null) return;
            PollSent(world);
            PollAudience(world);
            _strip.Update(world, _data, _picker.Sent ?? _audience.Sent);
            if (_strip.Signature != _drawnStrip || _drawnStrip == 0) DrawStrip(world);
            if (!_strip.Visible) // 전투 단계: 띠와 함께 판도 닫는다
            {
                if (_pickerOpen) ClosePicker();
                if (_audienceOpen) CloseAudience();
            }
        }

        void DrawStrip(World world)
        {
            _drawnStrip = _strip.Signature;
            _stripPanel.gameObject.SetActive(_strip.Visible);
            if (!_strip.Visible) return;
            _attentionLabel.text = _strip.AttentionLabel;
            while (_dots.Count < _strip.AttentionMax)
            {
                var dot = UiKit.Image(_dotsRow, "Dot " + _dots.Count, UiTheme.Circle, UiTheme.Gold, false);
                dot.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(_dots.Count * (DotSize + DotGap), 0), new Vector2(DotSize, DotSize));
                var ring = UiKit.Image(dot.transform, "Ring", UiTheme.Ring, Color.white, false);
                ring.rectTransform.Fill(-2, -2, -2, -2);
                _dots.Add(dot);
            }
            for (int i = 0; i < _dots.Count; i++)
            {
                _dots[i].gameObject.SetActive(i < _strip.AttentionMax);
                _dots[i].color = i < _strip.Attention ? UiTheme.Gold : new Color(1, 1, 1, 0); // 찬 점은 놋쇠 금색, 빈 점은 테두리만
            }

            var entries = _strip.Entries;
            _empty.gameObject.SetActive(entries.Count == 0);
            _empty.text = _strip.EmptyText;
            for (int i = 0; i < _entryRows.Count; i++)
            {
                var row = _entryRows[i];
                bool has = i < entries.Count;
                row.Root.gameObject.SetActive(has);
                row.Entry = has ? entries[i] : null;
                if (!has) continue;
                var e = entries[i];
                int faces = Mathf.Min(e.Guests.Count, row.Faces.Count);
                bool dim = e.Pending || e.Status == OccasionStatus.Done; // 끝난 자리는 흐리게 (다음 식탁은 단추 아래 줄이 알린다)
                for (int f = 0; f < row.Faces.Count; f++)
                {
                    bool show = f < faces;
                    row.Rings[f].gameObject.SetActive(show);
                    if (!show) continue;
                    var c = world.Characters.Get(e.Guests[f]);
                    row.Faces[f].sprite = c == null ? null : Face(c);
                    row.Faces[f].enabled = row.Faces[f].sprite != null;
                    row.Faces[f].color = dim ? new Color(1, 1, 1, 0.6f) : Color.white;
                }
                row.Text.text = e.Text;
                row.Text.color = dim ? UiTheme.InkMuted : UiTheme.Ink;
                row.Text.rectTransform.Fill(faces * (EntryFace - EntryOverlap) + EntryOverlap + 10f, 0, 4, 0);
                row.Button.interactable = !e.Pending;
            }

            _tableLabel.text = _strip.TableLabel;
            _table.interactable = _strip.TableEnabled;
            _tableFace.color = _strip.TableEnabled ? UiTheme.Gold : UiTheme.Parchment; // 누를 수 있으면 금색 바탕 (07 7.17)
            _tableLabel.color = UiTheme.Ink; // 막힌 단추도 글자는 읽힌다. 막힘은 회색 바탕과 아래 까닭 줄이 알린다
            // 막혔으면 까닭(붉게), 열 수 있으면 잡을 날·시각(보조 글자)
            _tableReason.text = _strip.TableReason ?? _strip.TableNext ?? "";
            _tableReason.color = _strip.TableReason != null ? UiTheme.Bad : UiTheme.InkMuted;
            _tableReason.fontStyle = _strip.TableReason != null ? FontStyle.Bold : FontStyle.Normal;
        }

        void Focus(EntryRow row)
        {
            var e = row.Entry;
            if (e == null || e.Pending) return;
            OnFocus?.Invoke(e.Place, e.Focus);
        }

        Sprite Face(Character c)
        {
            string emotion = PortraitList.EmotionOf(c, _data, false);
            return Art.ArtRegistry.Current.Portrait(c.ArchetypeId, emotion)
                   ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, emotion);
        }

        void OpenPickerFromStrip()
        {
            if (_strip.TableEnabled) OpenPicker();
        }
    }
}
