using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 장 카드와 캠페인 띠 (22.8 구현 규칙 단계 7). 보고서 확인 뒤 장 번호가 오르면 멈춘 채로 카드를 띄운다.
    /// [계속]은 일시정지만 푼다(Command 없음). 날짜를 누르면 캠페인 띠, 지난 장 칸을 누르면 그 장 카드.
    /// </summary>
    public sealed class ChapterPanel : MonoBehaviour
    {
        SimRunner _runner;
        RectTransform _root, _card, _strip;
        int _last = -2;
        bool _pausedByCard;

        GameData Data => _runner.Data;

        public void Build(SimRunner runner, RectTransform root)
        {
            _runner = runner;
            _root = root;
        }

        CampaignDef Campaign
        {
            get
            {
                var id = _runner.World?.Setup?.Campaign;
                return string.IsNullOrEmpty(id) ? null : Data.Campaign(id);
            }
        }

        void Update()
        {
            var world = _runner.World;
            var campaign = Campaign;
            if (world == null || campaign == null || campaign.Chapters.Count == 0) return;
            if (Battle.PhasePanel.EndPhase(world.Run.Phase)) // 결말 화면이 덮는다: 장 카드·띠를 닫는다 (22.10)
            {
                if (_card != null) CloseCard();
                if (_strip != null) _strip.gameObject.SetActive(false);
                return;
            }
            int index = Chapters.Index(world, campaign);
            if (_last == -2) { _last = index; return; } // 이어하기 직후에는 띄우지 않는다
            if (index > _last && world.Run.Phase == RunPhase.Life)
            {
                _last = index;
                ShowCard(index, pause: true);
            }
            if (_strip != null && _strip.gameObject.activeSelf && Time.frameCount % 30 == 0) BuildStrip(); // 오늘 표시를 따라간다
        }

        // ---------- 장 카드 ----------

        public void ShowCard(int index, bool pause)
        {
            var world = _runner.World;
            var campaign = Campaign;
            if (world == null || campaign == null) return;
            CloseCard();
            var card = ChapterModel.For(world, Data, campaign, index);
            var s = Data.Strings;

            _card = UiKit.Panel(_root, "Chapter Card").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 600));
            var inner = UiKit.Inner(_card);
            var title = UiKit.Text(inner, "Title", 46, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.font = UiTheme.TitleFont;
            title.text = card.Title;
            title.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(760, 70));

            float y = -150;
            if (index > 0) // 첫 장에는 지난 장이 없다
            {
                var past = UiKit.Text(inner, "Past Head", 22, UiTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
                past.text = s.Get("chapterCard.past");
                past.rectTransform.Place(new Vector2(0, 1), new Vector2(40, -110), new Vector2(740, 30));
            }
            if (index > 0 && card.Past.Count == 0)
            {
                var none = UiKit.Text(inner, "Past None", 20, UiTheme.Ink, TextAnchor.MiddleLeft);
                none.text = s.Get("chapterCard.past.none");
                none.rectTransform.Place(new Vector2(0, 1), new Vector2(40, y), new Vector2(740, 40));
                y -= 50;
            }
            foreach (var h in card.Past)
            {
                var c = h.Face.HasValue ? world.Characters.Get(h.Face.Value) : null;
                if (c != null)
                {
                    var face = UiKit.Image(inner, "Face", Art.ArtRegistry.Current.Portrait(c.ArchetypeId, EmotionIds.Calm)
                        ?? PlaceholderPortrait.Get(Data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, EmotionIds.Calm), Color.white, false);
                    face.preserveAspect = true;
                    face.rectTransform.Place(new Vector2(0, 1), new Vector2(40, y), new Vector2(72, 72));
                }
                var line = UiKit.Text(inner, "Highlight", 20, UiTheme.Ink, TextAnchor.MiddleLeft);
                line.text = h.Text;
                line.rectTransform.Place(new Vector2(0, 1), new Vector2(128, y), new Vector2(652, 72));
                y -= 86;
            }

            var nextHead = UiKit.Text(inner, "Next Head", 22, UiTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            nextHead.text = s.Get("chapterCard.next");
            nextHead.rectTransform.Place(new Vector2(0, 0), new Vector2(40, 140), new Vector2(740, 30));
            var next = UiKit.Text(inner, "Next", 21, UiTheme.Ink, TextAnchor.MiddleLeft);
            next.text = card.Next;
            next.rectTransform.Place(new Vector2(0, 0), new Vector2(40, 96), new Vector2(740, 40));

            var button = UiKit.Button(inner, "Continue", CloseCard, out var label, 24);
            label.text = s.Get(pause ? "chapterCard.continue" : "chapterCard.close");
            ((RectTransform)button.transform).Place(new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(300, 56));

            if (pause && !_runner.Paused) { _runner.Paused = true; _pausedByCard = true; }
        }

        void CloseCard()
        {
            if (_card != null) Destroy(_card.gameObject);
            _card = null;
            if (_pausedByCard) { _runner.Paused = false; _pausedByCard = false; }
        }

        // ---------- 캠페인 띠 ----------

        public void ToggleStrip()
        {
            if (Campaign == null || Campaign.Chapters.Count == 0) return;
            if (_strip != null && _strip.gameObject.activeSelf) { _strip.gameObject.SetActive(false); return; }
            BuildStrip();
        }

        void BuildStrip()
        {
            var world = _runner.World;
            var model = ChapterModel.StripOf(world, Data, Campaign);
            if (_strip == null) _strip = UiKit.Panel(_root, "Campaign Strip").Place(new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(1560, 150));
            _strip.gameObject.SetActive(true);
            var inner = UiKit.Inner(_strip);
            UiKit.Clear(inner);
            const float left = 30, width = 1500;
            float X(float day) => left + (day - 1) / Mathf.Max(1, model.Days) * width;

            foreach (var ch in model.Chapters)
            {
                bool past = ch.Index < model.Current, now = ch.Index == model.Current;
                var seg = UiKit.Image(inner, "Chapter " + ch.Title, UiTheme.ButtonFace,
                    now ? UiTheme.GoldLight : past ? UiTheme.Parchment : UiTheme.ParchmentDark);
                float x0 = X(ch.FromDay), x1 = X(ch.ToDay + 1);
                seg.rectTransform.Place(new Vector2(0, 1), new Vector2(x0, -20), new Vector2(Mathf.Max(8, x1 - x0 - 2), 54));
                var t = UiKit.Text(seg.transform, "Label", 15, UiTheme.Ink, TextAnchor.MiddleCenter, now ? FontStyle.Bold : FontStyle.Normal);
                t.text = (ch.Index + 1) + ". " + ch.Title;
                t.resizeTextForBestFit = true; t.resizeTextMinSize = 10; t.resizeTextMaxSize = 15;
                t.rectTransform.Fill(2, 2, 2, 2);
                if (past || now)
                {
                    seg.raycastTarget = true;
                    int index = ch.Index;
                    seg.gameObject.AddComponent<Button>().onClick.AddListener(() => ShowCard(index, pause: false)); // 지난 장 카드 다시 보기
                }
            }
            foreach (var w in model.Waves)
            {
                var color = w.Mark == ChapterModel.WaveMark.Defended ? UiTheme.Good : w.Mark == ChapterModel.WaveMark.Fallen ? UiTheme.Bad : UiTheme.InkMuted;
                var dot = UiKit.Image(inner, "Wave", UiTheme.ButtonFace, color);
                dot.rectTransform.Place(new Vector2(0, 1), new Vector2(X(w.Day + 0.5f) - 9, -84), new Vector2(18, 18));
                if (w.Mark == ChapterModel.WaveMark.Ahead)
                {
                    var q = UiKit.Text(dot.transform, "Q", 13, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                    q.text = Data.Strings.Get("strip.wave.unknown");
                    q.rectTransform.Fill();
                }
            }
            var today = UiKit.Image(inner, "Today", null, UiTheme.Bad);
            today.rectTransform.Place(new Vector2(0, 1), new Vector2(X(model.Today + 0.5f) - 2, -14), new Vector2(4, 66));
            var todayLabel = UiKit.Text(inner, "Today Label", 14, UiTheme.Bad, TextAnchor.MiddleCenter, FontStyle.Bold);
            todayLabel.text = Data.Strings.Get("strip.today") + " " + model.Today;
            todayLabel.rectTransform.Place(new Vector2(0, 1), new Vector2(X(model.Today + 0.5f) - 40, -106), new Vector2(80, 22));
        }
    }
}
