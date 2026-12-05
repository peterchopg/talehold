using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Feed;
using UnityEngine;
using UnityEngine.UI;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.View.Ui
{
    /// <summary>시작 안내 모델 (07 7.13 부관 쪽지, 7.3 식량이 줄어드는 이유). 씬 없이 시험한다.</summary>
    public static class GuideModel
    {
        /// <summary>부관 쪽지 한 장: 사실 ID · 화자 이름 · 문구.</summary>
        public sealed class Note
        {
            public long FactId;
            public string Speaker, Text;
        }

        /// <summary>화자가 있는 가이드 사건인가 (부관 쪽지로 보이는 것).</summary>
        public static bool IsGuide(FeedItem item, GameData data) =>
            item.Type == LogType.Storylet && data.Storylets.Find(s => s.Id == item.SubType)?.SpeakerKey != null;

        /// <summary>쪽지가 지난 안내인가 (07 7.13): 쪽지 뒤에 런 단계가 바뀌었으면 접는다(예: 보고서 확인 안내는 생활로 돌아오면 끝).</summary>
        public static bool Stale(World world, long noteFactId)
        {
            foreach (var list in new[] { world.Log.Volatile, world.Log.Permanent })
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var e = list[i];
                    if (e.Id.Value <= noteFactId) break;
                    if (e.Type == LogType.Phase) return true;
                }
            return false;
        }

        /// <summary>피드에서 화자가 있는 가이드 사건 가운데 가장 최근 것. 없으면 null.</summary>
        public static Note Latest(IEnumerable<FeedItem> items, GameData data)
        {
            Note best = null;
            foreach (var item in items)
            {
                if (item.Type != LogType.Storylet || (best != null && item.LastFactId <= best.FactId)) continue;
                var key = data.Storylets.Find(s => s.Id == item.SubType)?.SpeakerKey;
                if (key == null) continue;
                string speaker = data.Strings.Get(key), prefix = speaker + ": ";
                string text = item.Text != null && item.Text.StartsWith(prefix) ? item.Text.Substring(prefix.Length) : item.Text;
                best = new Note { FactId = item.LastFactId, Speaker = speaker, Text = text };
            }
            return best;
        }

        /// <summary>
        /// 식량이 줄고 있으면 이유 한 줄, 아니면 null (07 7.3 식량이 줄어드는 이유).
        /// change = 최근 24시간 변화(하루치가 모이기 전이면 null). 0 이상이면 쪽지가 없다.
        /// 식량을 만드는 직무 = output.item이 식량인 직무(직무 ID로 분기하지 않는다).
        /// </summary>
        public static string FoodWhy(World world, GameData data, long? change)
        {
            if (change >= 0 || world.Run.Phase != RunPhase.Life) return null;
            var producers = Producers(data, ItemIds.Food);
            if (producers.Count == 0) return null;
            var present = world.Characters.Present().ToList();
            int working = present.Count(c => producers.Any(j => j.Id == c.JobId));
            string names = string.Join("·", producers.Select(j => j.Name));
            if (working == 0) return data.Strings.Get("hud.food.why.none", names);
            return change.HasValue ? data.Strings.Get("hud.food.why.short", names, working.ToString(), present.Count.ToString()) : null;
        }

        /// <summary>
        /// 자재를 만드는 직무에 아무도 없고 자재가 balance.hud.materialLow 아래면 이유 한 줄, 아니면 null (07 7.3 자재 쪽지).
        /// </summary>
        public static string MaterialWhy(World world, GameData data, int material)
        {
            if (world.Run.Phase != RunPhase.Life || material >= data.Balance.Hud.MaterialLow) return null;
            var producers = Producers(data, ItemIds.Material);
            if (producers.Count == 0) return null;
            if (world.Characters.Present().Any(c => producers.Any(j => j.Id == c.JobId))) return null;
            return data.Strings.Get("hud.material.why.none", string.Join("·", producers.Select(j => j.Name)), material.ToString());
        }

        static List<JobDef> Producers(GameData data, string item) =>
            data.Jobs.Where(j => j.Output?.Item == item).OrderBy(j => j.Id, System.StringComparer.Ordinal).ToList();
    }

    /// <summary>장원 HUD 시작 안내: 부관 쪽지와 식량 쪽지 (07 7.13, 7.3, 2026-11-26 플레이 시험).</summary>
    public sealed partial class GameHud
    {
        const float FoodSlipW = 420f, FoodSlipH = 40f;
        RectTransform _guideNote, _foodSlip, _followSlip;
        Text _guideSpeaker, _guideText, _foodSlipText, _followText;
        long _guideDismissed = -1, _guideShown = -1, _staleChecked = -1;
        bool _stale;
        RunPhase _stalePhase = (RunPhase)(-1);
        long? _foodDay;
        int _materialNow;
        readonly RollingChange _foodRolling = new RollingChange();
        string _notice;
        float _noticeUntil;
        long _noticeSeen = -1;

        /// <summary>가운데 셋째 칸에 잠깐 띄우는 알림 (07 7.3 성 밖 주민).</summary>
        public void Notice(string text)
        {
            _notice = text;
            _noticeUntil = Time.unscaledTime + _data.Balance.Hud.NoticeSeconds;
            Refresh();
        }

        void BuildGuide(RectTransform root)
        {
            var s = _data.Strings;
            _guideNote = UiKit.Panel(root, "Guide Note").Place(new Vector2(0.5f, 1), new Vector2(0, -TopBarHeight - 8), new Vector2(620, 104));
            var inner = UiKit.Inner(_guideNote);
            _guideSpeaker = UiKit.Text(inner, "Speaker", 15, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            _guideSpeaker.rectTransform.Place(new Vector2(0, 1), new Vector2(16, -8), new Vector2(300, 22));
            _guideSpeaker.font = UiTheme.TitleFont;
            _guideText = UiKit.Text(inner, "Text", 15, UiTheme.Ink, TextAnchor.UpperLeft);
            _guideText.rectTransform.Fill(16, 10, 120, 32);
            _guideText.horizontalOverflow = HorizontalWrapMode.Wrap;
            var ok = UiKit.Button(inner, "Ok", () => { _guideDismissed = _guideShown; Refresh(); }, out var okLabel, 15);
            ok.GetComponent<RectTransform>().Place(new Vector2(1, 0), new Vector2(-14, 12), new Vector2(96, 32));
            okLabel.text = s.Get("hud.guide.ok");
            _guideNote.gameObject.SetActive(false);

            _foodSlip = UiKit.Panel(root, "Food Slip").Place(new Vector2(0.5f, 1), new Vector2(0, -TopBarHeight - 6), new Vector2(FoodSlipW, FoodSlipH)); // 가운데: 왼쪽 위 소식 열과 겹치지 않게
            var slipInner = UiKit.Inner(_foodSlip);
            UiKit.Image(slipInner, "Stripe", UiTheme.Bar, UiTheme.Bad).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(4, 0), new Vector2(4, 28));
            var slip = UiKit.Button(slipInner, "Open Jobs", () => _jobs?.Toggle(), out _foodSlipText, 13);
            slip.GetComponent<RectTransform>().Fill(12, 2, 4, 2);
            slip.image.color = new Color(0, 0, 0, 0);
            _foodSlipText.alignment = TextAnchor.MiddleLeft;
            _foodSlipText.color = UiTheme.Ink;
            HudTip.On(slip.image, () => s.Get("hud.food.why.tip"));
            _foodSlip.gameObject.SetActive(false);

            // 따라가기 쪽지 (07 7.3 카메라): 고정이 켜진 줄과 푸는 법
            _followSlip = UiKit.Panel(root, "Follow Slip").Place(new Vector2(0.5f, 1), Vector2.zero, new Vector2(FoodSlipW, FoodSlipH));
            _followText = UiKit.Text(UiKit.Inner(_followSlip), "Text", 13, UiTheme.Ink, TextAnchor.MiddleCenter);
            _followText.rectTransform.Fill(12, 2, 12, 2);
            _followSlip.gameObject.SetActive(false);
        }

        void RefreshGuide(World world)
        {
            if (_guideNote == null) return;
            bool busy = _info.Open.HasValue || _jobs.IsOpen || (_facilities?.IsOpen ?? false) || (_decisions?.Showing ?? false) || (_lord?.PickerOpen ?? false);
            WatchNotices();

            var note = GuideModel.Latest(_feed.Feed.Items, _data);
            string why = GuideModel.FoodWhy(world, _data, _foodDay) ?? GuideModel.MaterialWhy(world, _data, _materialNow);
            bool showSlip = why != null && !busy && !_foodOpen;
            _foodSlip.gameObject.SetActive(showSlip);
            if (showSlip) _foodSlipText.text = why;

            if (note != null && note.FactId != _staleChecked) { _staleChecked = note.FactId; _stale = false; }
            if (note != null && !_stale && world.Run.Phase != _stalePhase) { _stalePhase = world.Run.Phase; _stale = GuideModel.Stale(world, note.FactId); }
            bool showNote = note != null && note.FactId != _guideDismissed && !busy && !_stale;
            // 칸 고정 (07 7.13): 식량 쪽지 칸 → 부관 쪽지 칸 → 따라가기·알림 칸. 앞 칸이 비어도 당기지 않는다.
            float y = -TopBarHeight - 8 - (FoodSlipH + 6);
            _guideNote.anchoredPosition = new Vector2(0, y);
            y -= _guideNote.sizeDelta.y + 6;

            var sel = _markers.Selected;
            bool following = sel.HasValue && IsFollowing?.Invoke(sel.Value) == true && !busy;
            bool notice = _notice != null && Time.unscaledTime < _noticeUntil;
            _followSlip.gameObject.SetActive(following || notice);
            _followSlip.anchoredPosition = new Vector2(0, y);
            if (notice) _followText.text = _notice;
            else if (following) _followText.text = _data.Strings.Get("hud.follow.slip", world.Characters.Get(sel.Value)?.Name ?? "?");
            _guideNote.gameObject.SetActive(showNote);
            if (showNote)
            {
                _guideShown = note.FactId;
                _guideSpeaker.text = note.Speaker;
                _guideText.text = note.Text;
            }
        }

        /// <summary>완공 같은 기록이 새로 들어오면 알림 칸에 띄운다 (07 시설 완공 알림). 처음 본 기록들은 넘긴다.</summary>
        void WatchNotices()
        {
            var kinds = _data.Balance.Hud.NoticeSubTypes;
            FeedItem latest = null;
            long max = _noticeSeen;
            foreach (var item in _feed.Feed.Items)
            {
                if (item.LastFactId <= _noticeSeen || !kinds.Contains(item.SubType)) continue;
                if (item.LastFactId > max) { max = item.LastFactId; latest = item; }
            }
            bool first = _noticeSeen < 0;
            if (max > _noticeSeen) _noticeSeen = max;
            else if (first) _noticeSeen = 0;
            if (latest != null && !first)
            {
                _notice = latest.Text;
                _noticeUntil = Time.unscaledTime + _data.Balance.Hud.NoticeSeconds;
            }
        }

        /// <summary>부관 쪽지 닫기 (확인 캡처용, 평소에는 [알겠소]).</summary>
        public void DismissGuide() { _guideDismissed = _guideShown; Refresh(); }
    }
}
