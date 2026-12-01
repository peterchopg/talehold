using System.Collections.Generic;
using System.Linq;
using Talehold.Sim.Core;
using Talehold.View.Portraits;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 장원 HUD 1층(07 7.3 Main3D 1층): 왼쪽 알림 아이콘 열 · 소식 쪽지 · 오른쪽 얼굴 열 · 상단 수치 툴팁.
    /// 상시 열린 소식 판·주민 표 대신 쓴다. 장원 양식(UiTheme.Estate)일 때만 짓는다.
    /// </summary>
    public sealed partial class GameHud
    {
        const float AlertSize = 46f, AlertGap = 10f, FaceSize = 46f, FaceGap = 8f, ToastWidth = 430f, ToastHeight = 44f;

        HudToasts _toasts;
        bool _feedOpen;
        RectTransform _feedPanel, _alertsRoot, _facesRoot;
        readonly List<long> _feedIds = new List<long>();
        // 알림 아이콘: 소식 · 결정 · 위기
        (RectTransform root, Text badge) _alertNews, _alertInbox, _alertCrisis;
        readonly List<(RectTransform root, Text text, Image icon, Button why, long id)> _toastSlots = new List<(RectTransform, Text, Image, Button, long)>();
        readonly List<(RectTransform root, Image ring, Image face, Image sel, RectTransform dot)> _faces = new List<(RectTransform, Image, Image, Image, RectTransform)>();
        readonly List<CharacterId> _faceIds = new List<CharacterId>();

        // ---------- 알림 아이콘 열 ----------

        void BuildAlerts(RectTransform root)
        {
            var s = _data.Strings;
            _toasts = new HudToasts(_data.Balance.Hud.ToastShown, _data.Balance.Hud.ToastSeconds);
            _alertsRoot = UiKit.Rect("Alerts", root).Place(new Vector2(0, 1), new Vector2(12, -TopBarHeight - 10), new Vector2(AlertSize, 3 * (AlertSize + AlertGap)));
            _alertNews = Alert("News", "hud_news", "!", UiTheme.IconMood, ToggleFeed, () => s.Get("hud.alert.news", _toasts.Unread(_feedIds).ToString()));
            _alertInbox = Alert("Inbox", "hud_inbox", "!", UiTheme.Hex("7E62A8"), () => _decisions.ToggleInbox(), () => s.Get("hud.alert.inbox", _runner.World.Decisions.Items.Count.ToString()));
            _alertNews.badge.transform.parent.GetComponent<Image>().color = UiTheme.NavyLight; // 안 읽은 소식은 급하지 않다 (07 3차 플레이 시험)
            _alertCrisis = Alert("Crisis", null, "!", UiTheme.IconWave, NextCrisis, () => s.Get("hud.alert.crisis", _portraits.Rows.Count(r => r.Warnings != PortraitWarnings.None).ToString()));

            for (int i = 0; i < _data.Balance.Hud.ToastShown; i++)
            {
                int index = i;
                var b = UiKit.Button(root, "Toast " + i, () => ToastClicked(index), out var text, 15);
                var r = b.GetComponent<RectTransform>().Place(new Vector2(0, 1), Vector2.zero, new Vector2(ToastWidth, ToastHeight));
                b.GetComponent<Image>().sprite = UiTheme.Panel;
                b.GetComponent<Image>().color = Color.white;
                text.alignment = TextAnchor.MiddleLeft;
                text.fontStyle = FontStyle.Normal;
                text.rectTransform.Fill(46, 2, 58, 2);
                var icon = UiKit.Icon(r, "", UiTheme.IconFood, 28);
                icon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(28, 28));
                var why = UiKit.Button(r, "Why", () => ToastWhy(index), out var whyText, 13);
                why.GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-10, 0), new Vector2(44, 26));
                whyText.text = s.Get("info.why");
                r.gameObject.SetActive(false);
                _toastSlots.Add((r, text, icon, why, 0));
            }
        }

        (RectTransform, Text) Alert(string name, string iconId, string glyph, Color color, System.Action onClick, System.Func<string> tip)
        {
            var icon = UiKit.Icon(_alertsRoot, glyph, color, AlertSize, iconId);
            icon.name = "Alert " + name;
            icon.raycastTarget = true;
            var b = icon.gameObject.AddComponent<Button>();
            b.targetGraphic = icon;
            b.onClick.AddListener(() => onClick());
            var badge = UiKit.Badge(icon.transform, new Vector2(4, 4));
            HudTip.On(icon, tip);
            return (icon.rectTransform, badge);
        }

        void ToggleFeed()
        {
            _feedOpen = !_feedOpen;
            if (_feedOpen) _toasts.MarkAllRead();
            Refresh();
        }

        void NextCrisis()
        {
            var next = PortraitList.NextWithWarning(_portraits.Rows, _markers.Selected);
            if (next.HasValue) _portraits.Click(next.Value);
        }

        void RefreshAlerts(World world)
        {
            _feedIds.Clear();
            foreach (var item in _feed.Feed.Items)
                if (!GuideModel.IsGuide(item, _data)) _feedIds.Add(item.LastFactId); // 부관 안내는 가운데 부관 쪽지가 보인다: 소식 쪽지로 한 번 더 띄우지 않는다 (07 7.13)
            _toasts.Update(_feedIds, Time.unscaledTime, _feedOpen);

            int unread = _toasts.Unread(_feedIds), inbox = world.Decisions.Items.Count;
            int crisis = 0;
            foreach (var r in _portraits.Rows) if (r.Warnings != PortraitWarnings.None) crisis++;
            float y = 0;
            void Place((RectTransform root, Text badge) a, bool show, int count)
            {
                a.root.gameObject.SetActive(show);
                if (!show) return;
                a.root.Place(new Vector2(0.5f, 1), new Vector2(0, -y), new Vector2(AlertSize, AlertSize));
                UiKit.SetBadge(a.badge, count > 0 ? count.ToString() : null);
                y += AlertSize + AlertGap;
            }
            Place(_alertNews, true, unread);
            Place(_alertInbox, inbox > 0, inbox);
            Place(_alertCrisis, crisis > 0, crisis);
            _alertsRoot.sizeDelta = new Vector2(AlertSize, y);

            // 소식 판: 알림 열 오른쪽, 펼 때만
            if (_feedPanel != null) _feedPanel.gameObject.SetActive(_feedOpen);

            var visible = _toasts.Visible;
            float toastY = -TopBarHeight - 10;
            for (int i = 0; i < _toastSlots.Count; i++)
            {
                var slot = _toastSlots[i];
                var item = i < visible.Count ? _feed.Feed.Items.FirstOrDefault(x => x.LastFactId == visible[i]) : null;
                slot.root.gameObject.SetActive(item != null && !_feedOpen);
                if (item == null) continue;
                slot.text.text = item.Label(_data.Strings);
                // 긴 소식은 두 줄까지: 글자 높이에 맞춰 쪽지를 늘이고 아래 쪽지를 민다
                float h = Mathf.Clamp(slot.text.preferredHeight + 18f, ToastHeight, 66f);
                slot.root.sizeDelta = new Vector2(ToastWidth, h);
                slot.root.anchoredPosition = new Vector2(12 + AlertSize + 12, toastY);
                toastY -= h + 6;
                var cat = FeedCategories.Of(item.Type);
                slot.icon.color = UiTheme.IconTint(CategoryColor(cat));
                UiKit.SetIcon(slot.icon, UiIcons.Feed(cat), _data.Strings.Get(FeedCategories.GlyphKey(cat)));
                slot.why.gameObject.SetActive(CanExplain(item));
                _toastSlots[i] = (slot.root, slot.text, slot.icon, slot.why, item.LastFactId);
            }
        }

        Feed.FeedItem ToastItem(int index)
        {
            long id = _toastSlots[index].id;
            return _feed.Feed.Items.FirstOrDefault(x => x.LastFactId == id);
        }

        void ToastClicked(int index)
        {
            var item = ToastItem(index);
            if (item == null) return;
            _feed.Focus(item);
            _toasts.Dismiss(item.LastFactId);
            Refresh();
        }

        void ToastWhy(int index)
        {
            var item = ToastItem(index);
            if (item == null || !CanExplain(item) || _info == null) return;
            _feed.Focus(item);
            _info.ShowFact(item.Actors[0], item.LastFactId);
        }

        // ---------- 얼굴 열 ----------

        void BuildFaces(RectTransform root)
        {
            _facesRoot = UiKit.Rect("Faces", root).Place(new Vector2(1, 1), new Vector2(-12, -TopBarHeight - 10), new Vector2(FaceSize, MaxResidentRows * (FaceSize + FaceGap)));
            for (int i = 0; i < MaxResidentRows; i++)
            {
                int index = i;
                var ring = UiKit.Image(_facesRoot, "Face " + i, UiTheme.Circle, UiTheme.Good, false);
                ring.raycastTarget = true;
                var r = ring.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -i * (FaceSize + FaceGap)), new Vector2(FaceSize, FaceSize));
                var b = ring.gameObject.AddComponent<Button>();
                b.targetGraphic = ring;
                b.onClick.AddListener(() => FaceClicked(index));
                var back = UiKit.Image(r, "Back", UiTheme.Circle, UiTheme.ParchmentDark, false);
                back.rectTransform.Fill(4, 4, 4, 4);
                var face = UiKit.Image(back.transform, "Face", null, Color.white, false);
                face.rectTransform.Fill(2, 2, 2, 2);
                face.preserveAspect = true;
                var sel = UiKit.Image(r, "Selected", UiTheme.Ring, Color.white, false);
                sel.rectTransform.Fill(-5, -5, -5, -5);
                var dot = UiKit.Image(r, "Warn", UiTheme.Circle, UiTheme.Alert, false).rectTransform;
                dot.Place(new Vector2(1, 0), new Vector2(3, -3), new Vector2(17, 17));
                var dotT = UiKit.Text(dot, "!", 12, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                dotT.rectTransform.Fill();
                dotT.text = "!";
                HudTip.On(ring, () => FaceTip(index));
                r.gameObject.SetActive(false);
                _faces.Add((r, ring, face, sel, dot));
            }
        }

        string FaceTip(int index)
        {
            if (index >= _faceIds.Count) return null;
            var id = _faceIds[index];
            var world = _runner.World;
            var c = world.Characters.Get(id);
            if (c == null) return null;
            var s = _data.Strings;
            string job = c.JobId == null ? s.Get("info.no_job") : _data.Job(c.JobId)?.Name ?? c.JobId;
            var lines = new List<string> { s.Get("hud.face.tip", c.Name, job) };
            var row = _portraits.Rows.FirstOrDefault(x => x.Id == id);
            if (row != null)
            {
                lines.Add(s.Get("emotion." + row.Emotion));
                lines.AddRange(row.WarningLabels(s).Select(w => "! " + w));
            }
            return string.Join("\n", lines);
        }

        void FaceClicked(int index)
        {
            if (index >= _faceIds.Count) return;
            var c = _runner.World.Characters.Get(_faceIds[index]);
            if (c != null && c.Status == Talehold.Sim.Characters.CharacterStatus.Away)
            {
                Notice(_data.Strings.Get("hud.away.notice", c.Name)); // 성 밖: 카메라가 갈 곳이 없다 (07 7.3)
                return;
            }
            _portraits.Click(_faceIds[index]);
        }

        void RefreshFaces(World world)
        {
            var rows = _portraits.Rows;
            _faceIds.Clear();
            int shown = Mathf.Min(rows.Count, _faces.Count);
            for (int i = 0; i < _faces.Count; i++)
            {
                var f = _faces[i];
                bool has = i < shown;
                f.root.gameObject.SetActive(has);
                if (!has) continue;
                var row = rows[i];
                _faceIds.Add(row.Id);
                var c = world.Characters.Get(row.Id);
                f.ring.color = EmotionColor(row.Emotion);
                f.face.sprite = c == null ? null : Art.ArtRegistry.Current.Portrait(c.ArchetypeId, row.Emotion)
                    ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, row.Emotion);
                f.face.enabled = f.face.sprite != null;
                f.sel.gameObject.SetActive(_markers.Selected == row.Id);
                f.dot.gameObject.SetActive(row.Warnings != PortraitWarnings.None);
            }
            // 웨이브 쪽지가 보이면 그 아래로
            float top = -TopBarHeight - 10 - (_waveSlip != null && _waveSlip.gameObject.activeSelf ? _waveSlip.sizeDelta.y + 8 : 0);
            _facesRoot.anchoredPosition = new Vector2(-12, top);
            _facesRoot.sizeDelta = new Vector2(FaceSize, shown * (FaceSize + FaceGap)); // 말풍선 피하기 영역(Blockers)도 보이는 만큼만
        }

        // ---------- 상단 수치 툴팁 ----------

        void AttachTopBarTips()
        {
            var s = _data.Strings;
            Hud.TopBar Bar() => Hud.TopBar.Build(_runner.World, _data, _runner.Paused, _runner.SpeedIndex);
            Tip(_food, () => Bar().Food.Tooltip);
            Tip(_material, () => Bar().Material.Tooltip);
            Tip(_silver, () => Bar().Silver.Tooltip);
            Tip(_people, () =>
            {
                var present = _runner.World.Characters.Present().ToList();
                int away = present.Count(c => c.Status == Talehold.Sim.Characters.CharacterStatus.Away);
                return s.Get("hud.people.tip", (present.Count - away).ToString(), away.ToString());
            });
            Tip(_mood, () => s.Get("hud.mood.tip"));
            if (_waveBack != null) HudTip.On(_waveBack, () => Bar().Wave.Tooltip);
        }

        /// <summary>수치 글자의 칸(부모) 전체에 툴팁을 붙인다.</summary>
        static void Tip(Text value, System.Func<string> text)
        {
            if (value != null && value.transform.parent != null) HudTip.On(value.transform.parent, text);
        }
    }
}
