using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.View.Portraits;
using UnityEngine;
using UnityEngine.UI;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 장원 HUD 2층 선택 카드(07 7.3 Main3D 2층): 오른쪽 아래 폭 400, 카드 위로 나온 초상 · 이름 · 지금 · 막대 3개 ·
    /// 고민 한 줄 · 가까운 사이 2명 · 행동 3개 · 아래 줄. 수치·원인은 툴팁(ResidentInfo)과 정보창(3층)에 둔다.
    /// </summary>
    public sealed partial class GameHud
    {
        // WhyH: 지금 칸 아래 이유 한 줄(두 줄까지)의 자리. 문장이 없어도 자리를 잡아 아래 칸이 오르내리지 않는다 (07 7.3)
        // SummonH: 행동 줄 위의 [부르기]와 그 아래 한 줄(07 7.17 부름). 부를 종류가 없으면 접는다
        const float CardW = 400f, CardTop = 66f, WhyH = 40f, SummonH = 68f, CardH = 436f + WhyH + SummonH;
        const float SummonW = 170f, SummonButtonH = 34f, SummonLineH = 20f, SummonBottom = 80f;

        RectTransform _eCard, _eConcern, _eRelRow;
        Image _ePortrait, _eNowIcon;
        Text _eName, _eSub, _eNow, _eWork, _eWhy, _eConcernText, _eFoot, _eFollowLabel;
        readonly ResidentCard.WhyCache _eWhyCache = new ResidentCard.WhyCache();
        string _eWhyRaw; // 지금 _eWhy에 넣은 원문 (참조로 견준다: 캐시는 열쇠가 같으면 같은 문자열을 준다)
        readonly List<(Text label, RectTransform fill, Image img)> _eBars = new List<(Text, RectTransform, Image)>();
        readonly List<(RectTransform root, Image ring, Image face, Text label)> _eRels = new List<(RectTransform, Image, Image, Text)>();
        readonly List<CharacterId> _eRelIds = new List<CharacterId>();
        Button _eFollow;
        RectTransform _eSummonRow;
        Button _eSummon;
        Image _eSummonFace;
        Text _eSummonLabel, _eSummonLine;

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
            _eWork = UiKit.Text(now, "Work status", 14, UiTheme.Navy);
            _eWork.rectTransform.Fill(46, 2, 10, 19);
            HudTip.On(now, WorkTip);

            // 이유 한 줄 (07 7.3, 12.10 첫 문장): 카드 본문과 같은 크기, 두 줄까지 감싸고 넘치면 말줄임
            _eWhy = UiKit.Text(inner, "Why", 14, UiTheme.Ink, TextAnchor.UpperLeft);
            _eWhy.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 106), new Vector2(CardW - 44, WhyH - 4));
            _eWhy.supportRichText = false;

            string[] names = { s.Get("hud.card.mood"), s.Get("hud.card.stress"), s.Get("hud.card.loyalty") };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var row = UiKit.Rect("Bar " + i, inner).Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - WhyH - 112 - i * 26), new Vector2(CardW - 40, 22));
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
            _eConcern.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - WhyH - 196), new Vector2(CardW - 36, 40));
            UiKit.Image(_eConcern, "Stripe", UiTheme.Bar, UiTheme.Bad).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(4, 40));
            _eConcernText = UiKit.Text(_eConcern, "Text", 14, UiTheme.Ink);
            _eConcernText.rectTransform.Fill(12, 2, 62, 2);
            UiKit.Button(_eConcern, "Why", () => { if (_markers.Selected.HasValue) _info.Show(_markers.Selected.Value, Info.InfoPanel.Tab.Overview); }, out var why, 13)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(46, 26));
            why.text = s.Get("hud.card.why");

            _eRelRow = UiKit.Rect("Relations", inner);
            _eRelRow.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - WhyH - 246), new Vector2(CardW - 40, 36));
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
            // [부르기] (07 7.17 부름): 띠의 [식탁]과 같은 모양. 누를 수 있으면 금색 바탕, 막혔으면 아래에 까닭 한 줄(붉게)
            _eSummonRow = UiKit.Rect("Summon", inner);
            _eSummonRow.Place(new Vector2(0.5f, 0), new Vector2(0, SummonBottom), new Vector2(CardW - 40, SummonButtonH + 4 + SummonLineH));
            _eSummon = UiKit.Button(_eSummonRow, "Summon", SummonSelected, out _eSummonLabel, 18);
            _eSummon.GetComponent<RectTransform>().Place(new Vector2(0.5f, 1), Vector2.zero, new Vector2(SummonW, SummonButtonH));
            _eSummonFace = _eSummon.GetComponent<Image>();
            _eSummonLabel.text = s.Get("hud.lord.summon");
            _eSummonLabel.font = UiTheme.TitleFont;
            _eSummonLabel.color = UiTheme.Ink; // 막힌 단추도 글자는 읽힌다
            HudTip.On(_eSummon.targetGraphic, () => s.Get("hud.lord.summon.tip"));
            _eSummonLine = UiKit.Text(_eSummonRow, "Line", 14, UiTheme.Bad, TextAnchor.MiddleCenter, FontStyle.Bold);
            _eSummonLine.rectTransform.Place(new Vector2(0.5f, 0), Vector2.zero, new Vector2(CardW - 40, SummonLineH));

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

        /// <summary>[부르기]: 고른 주민의 부름 판을 연다 (07 7.17). 판정은 판이 Sim 질의로 한다.</summary>
        void SummonSelected()
        {
            if (!_markers.Selected.HasValue || _lord == null) return;
            _lord.OpenAudience(_markers.Selected.Value);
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
            _eNow.text = world.Timber?.IsReturning(c.Id) == true ? s.Get("hud.work.timber_carry") : card.Action;
            var work = WorkStatus(world, c);
            _eNow.rectTransform.Fill(46, work.Line == null ? 2 : 19, 10, 2);
            _eWork.gameObject.SetActive(work.Line != null);
            _eWork.text = work.Line;

            // 이유 한 줄: 열쇠가 바뀔 때만 문장을 새로 만들고, 원문이 바뀔 때만 말줄임을 다시 한다
            string why = _eWhyCache.Get(world, _data, c);
            if (!ReferenceEquals(why, _eWhyRaw))
            {
                _eWhyRaw = why;
                _eWhy.text = why == null ? "" : FitLines(_eWhy, why);
            }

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
                if (f.Value < worstValue) { worstValue = f.Value; worst = Info.ResidentInfo.MoodFactorName(_data, f.DefId) + " " + DailyChange.Format(f.Value); }
            string concern = card.Injury != null ? "<b>" + card.Injury + "</b>" // 부상이 먼저 (07 부상 표시)
                : !string.IsNullOrEmpty(warn) && worst != null ? s.Get("hud.card.concern", "<b>" + warn + "</b>", worst)
                : !string.IsNullOrEmpty(warn) ? "<b>" + warn + "</b>" : worst;
            bool hasConcern = !string.IsNullOrEmpty(concern);
            _eConcern.gameObject.SetActive(hasConcern);
            if (hasConcern) _eConcernText.text = concern;
            float shift = hasConcern ? 0 : 50;
            _eRelRow.anchoredPosition = new Vector2(0, -CardTop - WhyH - 246 + shift);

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

            // [부르기]: 막혔으면 까닭(붉게), 눌리면 안내(보조 글자). 부를 종류가 없거나 전투 단계면 칸을 접는다
            var summon = _lord == null ? default : Lord.AudiencePanelModel.Button(world, _data, id.Value);
            _eSummonRow.gameObject.SetActive(summon.Visible);
            if (summon.Visible)
            {
                _eSummon.interactable = summon.Enabled;
                _eSummonFace.color = summon.Enabled ? UiTheme.Gold : UiTheme.Parchment;
                _eSummonLine.text = summon.Line ?? "";
                _eSummonLine.color = summon.Enabled ? UiTheme.InkMuted : UiTheme.Bad;
                _eSummonLine.fontStyle = summon.Enabled ? FontStyle.Normal : FontStyle.Bold;
            }
            else shift += SummonH;

            _eCard.sizeDelta = new Vector2(CardW, CardH - shift);
        }

        /// <summary>글 칸에 다 들어가면 그대로, 넘치면 들어가는 데까지 자르고 말줄임(…)을 붙인다. 원문이 바뀔 때만 부른다.</summary>
        static string FitLines(Text t, string s)
        {
            var settings = t.GetGenerationSettings(t.rectTransform.rect.size);
            var gen = t.cachedTextGeneratorForLayout;
            gen.Populate(s, settings);
            if (gen.characterCountVisible >= s.Length) return s;
            for (int n = gen.characterCountVisible - 1; n > 0; n--)
            {
                string cut = s.Substring(0, n).TrimEnd() + Bubbles.BubbleLayout.Ellipsis;
                gen.Populate(cut, settings);
                if (gen.characterCountVisible >= cut.Length) return cut;
            }
            return Bubbles.BubbleLayout.Ellipsis;
        }

        void SetCardBar(int i, float ratio, string label, Color color)
        {
            var (text, fill, img) = _eBars[i];
            UiKit.SetBar(fill, ratio);
            img.color = color;
            text.text = label;
        }

        // ---------- 툴팁(올린 순간 만든다) ----------

        string WorkTip()
        {
            var world = _runner.World;
            if (!_markers.Selected.HasValue) return null;
            var c = world.Characters.Get(_markers.Selected.Value);
            return c == null ? null : WorkStatus(world, c, true).Tip;
        }

        (string Line, string Tip) WorkStatus(World world, Character c, bool includeTip = false)
        {
            if (world.Run.Phase != RunPhase.Life || c.Status != CharacterStatus.Active) return default;
            var s = _data.Strings;
            if (world.Outdoor?.WorkOf(c.Id) is { } outdoor)
            {
                if (outdoor.Returning) return (s.Get("hud.work.outdoor_return", outdoor.Load.ToString()), null);
                if (!outdoor.IsWorking(c)) return (s.Get("hud.work.outdoor_travel"), null);
                return (s.Get("hud.work.outdoor_" + outdoor.Kind, outdoor.Progress.ToString(), world.Outdoor.RequiredFor(outdoor).ToString()), null);
            }
            if (world.Timber?.Worker == c.Id)
            {
                var timber = world.Timber;
                if (timber.Returning) return (s.Get(timber.SearchingHerbs ? "hud.work.herb_return" : "hud.work.timber_return"), null);
                string progress = s.Get(timber.SearchingHerbs ? "hud.work.herb_progress" : "hud.work.timber_progress",
                    timber.Progress.ToString(), timber.Required.ToString());
                if (timber.IsSearching(world, c)) return (progress, null);
                bool toHerbs = timber.SearchingHerbs && c.Move.Destination == timber.WorkDestination(c.Id) && c.Move.Moving;
                return (s.Get(toHerbs ? "hud.work.herb_travel" : timber.SearchingHerbs ? "hud.work.herb_wait" : "hud.work.timber_wait"), progress);
            }
            var production = world.Production;
            var action = c.Action;
            var exec = action?.Completed == false ? action.Def.Exec : null;
            if (exec != null)
            {
                if (action.Errand != null)
                    return (s.Get(action.Errand.Kind == ToolErrandKind.Return ? "hud.work.tool_return" : "hud.work.tool_fetch"), null);
                if (action.Haul.HasValue)
                {
                    var task = action.Haul.Value;
                    string target = FacilityOrders.PlaceName(_data, action.HaulPhase == 0 ? task.From : task.To);
                    string line = c.Carrying != null
                        ? s.Get("hud.work.cargo", Item(c.Carrying.Item), c.Carrying.Total.ToString(), target)
                        : s.Get("hud.work.pickup", target);
                    string item = c.Carrying?.Item ?? (world.Map.Facilities.Pending(task.To) != null ? ItemIds.Material : ItemIds.Food);
                    string capacity = s.Get("hud.work.haul_capacity", world.Haul.Capacity(world, item).ToString());
                    return (line, capacity);
                }
                if (exec.RequireTool && c.Tool?.Item != exec.Tool)
                    return (s.Get("hud.work.tool_wait"), null);
                if (action.FarmTask.HasValue)
                {
                    var farm = world.Farm;
                    if (!action.Performing || c.Move.Moving) return (s.Get("hud.work.to_plot"), null);
                    int minutes = farm.WorkMinutes(world, c, exec.DurationMinutes);
                    if (!includeTip || world.Options.TestWorkTicks > 0) return (WorkElapsed(world, action, minutes), null);
                    var f = farm.WorkFactors(world, c);
                    string tip = s.Get("hud.work.farm_factors", Factor(f.Skill), Factor(f.Facility), Factor(f.Collaboration), Factor(f.Fatigue));
                    return (WorkElapsed(world, action, minutes), tip);
                }
                if (exec.Kind == ExecKinds.Treat && action.Target.HasValue)
                {
                    var patient = world.Characters.Get(action.Target.Value);
                    if (patient == null) return default;
                    int duration = Treatment.Minutes(_data, c, patient, action.HerbTreatment);
                    string line = action.Performing ? WorkElapsed(world, action, duration) : s.Get("hud.work.to_patient", patient.Name);
                    int level = c.Skill(_data.Balance.Treatment.Skill)?.Level ?? 0;
                    string tip = s.Get("hud.work.treatment_tip", patient.Name, level.ToString());
                    return (line, action.HerbTreatment ? tip + "\n" + s.Get("hud.work.herb_treatment") : tip);
                }
                if (exec.Activity == nameof(Activity.Training))
                {
                    if (!action.Performing || c.Move.Moving) return (s.Get("hud.work.to_training"), null);
                    var skill = c.Skill(c.TrainingSkill);
                    if (skill == null) return default;
                    string name = _data.Skills.Find(k => k.Id == skill.Id)?.Name ?? skill.Id;
                    var balance = _data.Balance.Skills;
                    string line = skill.Level >= balance.MaxLevel ? s.Get("hud.work.max_skill", name, skill.Level.ToString())
                        : s.Get("hud.work.xp", name, Factor(skill.Xp), (balance.XpPerLevelStep * (skill.Level + 1)).ToString());
                    return (line, s.Get("hud.work.training_tip"));
                }
                if (exec.Place == ExecPlaces.Workplace && exec.Activity == nameof(Activity.Working))
                {
                    string place = LifeActionSystem.PlaceOf(world, exec, c, _data);
                    if (!action.Performing || c.Move.Moving)
                        return (s.Get(place == ConstructionSite.Place ? "hud.work.to_construction" : "hud.work.to_workplace"), null);
                    if (place == ConstructionSite.Place)
                    {
                        var site = world.Map.Facilities.Queue.FirstOrDefault();
                        if (site != null) return (s.Get("hud.work.at_construction", FacilityOrders.PlaceName(_data, site.Def.Id)), null);
                    }
                }
            }

            var job = production?.OutputJob(world, c);
            if (job == null || world.Economy == null) return default;
            if (c.ProductionProgress >= 1f)
            {
                string blocked = production.DeliveryBlock(world, c, job);
                if (blocked != null)
                    return (s.Get(blocked), s.Get("hud.work.buffer", Factor(c.ProductionProgress), Item(job.Output.Item)));
            }
            if (c.Activity != Activity.Working)
                return c.ProductionProgress >= 1f ? (s.Get("hud.work.delivering"), null) : default;
            if (world.Options.TestWorkTicks > 0) return (s.Get("hud.work.test_progress", Factor(c.ProductionProgress)), null);

            var rate = production.CurrentRate(world, c, job);
            string lineRate = s.Get("hud.work.rate", Item(job.Output.Item), Factor(rate.Rate));
            if (!includeTip) return (lineRate, null);
            var tipLines = new List<string>
            {
                s.Get("hud.work.buffer", Factor(c.ProductionProgress), Item(job.Output.Item)),
                s.Get("hud.work.ability", Factor(rate.Ability))
            };
            if (rate.Facility != 1f) tipLines.Add(s.Get("hud.work.facility_factor", Factor(rate.Facility)));
            if (rate.Collaboration != 1f) tipLines.Add(s.Get("hud.work.collab_factor", Factor(rate.Collaboration)));
            if (rate.Mood != 1f) tipLines.Add(s.Get("hud.work.mood_factor", Factor(rate.Mood)));
            if (rate.Fatigue != 1f) tipLines.Add(s.Get("hud.work.fatigue_factor", Factor(rate.Fatigue)));
            if (rate.Season != 1f) tipLines.Add(s.Get("hud.work.season_factor", Factor(rate.Season)));
            if (rate.Adapt != 1f) tipLines.Add(s.Get("hud.work.adapt_factor", Factor(rate.Adapt)));
            if (rate.Crew != 1f) tipLines.Add(s.Get("hud.work.crew_factor", Factor(rate.Crew)));
            return (lineRate, string.Join("\n", tipLines));
        }

        static string Factor(float value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        string WorkElapsed(World world, ActionState action, int minutes) =>
            _data.Strings.Get("hud.work.elapsed", System.Math.Min(world.Clock.Tick - action.PerformStartTick, minutes).ToString(), minutes.ToString());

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
