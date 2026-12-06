using System;
using System.Collections.Generic;
using System.Linq;

namespace Talehold.Data
{
    /// <summary>
    /// 로드된 정의 전체를 검사해 오류를 모은다: 범위 밖 수치, 없는 ID 참조, 중복 ID 등 (08 8.6).
    /// 정의 종류가 늘면 검사 메서드를 추가하고 Validate에서 부른다.
    /// </summary>
    public static class Validator
    {
        public static void Validate(GameData data, List<DataError> errors)
        {
            if (data.Balance != null) ValidateBalance(data.Balance, errors);
            ValidateCharacters(data, errors);
            ValidateState(data, errors);
            ValidateSchedule(data, errors);
            ValidateMaps(data, errors);
            ValidateActions(data, errors);
            ValidateJobs(data, errors);
            ValidateEconomy(data, errors);
            ValidateInteractions(data, errors);
            ValidateLines(data, errors);
            ValidateWorld3d(data, errors);
            ValidateMotions(data, errors);
            ValidateTools(data, errors);
            ValidateFurniture(data, errors);
            ValidateFacilities(data, errors);
            ValidateOccasions(data, errors);
            ValidateStrings(data, errors);
        }

        // ---------- 성주의 자리 (24.4, 24.11) ----------

        static void ValidateOccasions(GameData data, List<DataError> errors)
        {
            const string src = "occasions.json";
            UniqueIds(src, data.Occasions, o => o.Id, errors);
            var categories = new HashSet<string>(ActionCategories.All);
            SortedSet<string> known = null; // citeKinds 검증 때만 만든다
            foreach (var o in data.Occasions)
            {
                string at = o.Id ?? "(id 없음)";
                if (string.IsNullOrEmpty(o.LabelKey)) errors.Add(new DataError(src, $"{at}: labelKey가 없습니다"));
                if (o.Attention < 0) errors.Add(new DataError(src, $"{at}: attention은 0 이상이어야 합니다"));
                if (o.DailyPerPerson < 1) errors.Add(new DataError(src, $"{at}: dailyPerPerson은 1 이상이어야 합니다"));
                if (o.Cost == null || o.Cost.FoodPerGuest < 0) errors.Add(new DataError(src, $"{at}: cost.foodPerGuest는 0 이상이어야 합니다"));
                CheckKeys(src, at, "unavailableCategories", o.UnavailableCategories ?? new List<string>(), categories, errors);
                var g = o.Gather;
                if (g == null) { errors.Add(new DataError(src, $"{at}: gather가 없습니다")); continue; }
                if (g.When != OccasionWhen.Now && g.When != OccasionWhen.Hour)
                    errors.Add(new DataError(src, $"{at}: gather.when '{g.When}'는 now·hour 가운데 하나여야 합니다"));
                if (g.When == OccasionWhen.Hour && (g.Hour < 0 || g.Hour > 23)) errors.Add(new DataError(src, $"{at}: gather.hour는 0~23이어야 합니다"));
                if (g.FurnitureCount < 1 || g.PerDay < 1) errors.Add(new DataError(src, $"{at}: gather.furnitureCount·perDay는 1 이상이어야 합니다"));
                // 장소는 시설 ID이고, 그 시설 Lv1에 막을 가구가 furnitureCount개 이상 있다 (24.11 검증기).
                // 가구가 없는 자리(부름, 24.6)는 가구를 막지 않고 맵 workplaces[place]에 선다: 가구 검사를 건너뛴다.
                bool standing = string.IsNullOrEmpty(g.Furniture);
                var places = data.Facilities.Values.SelectMany(list => list).Where(f => f.Id == g.Place).ToList();
                if (places.Count == 0) errors.Add(new DataError(src, $"{at}: gather.place '{g.Place}'가 시설 ID가 아닙니다"));
                if (!standing)
                    foreach (var f in places)
                    {
                        int count = f.Level(1)?.Furniture.Count(x => x.Type == g.Furniture) ?? 0;
                        if (count < g.FurnitureCount)
                            errors.Add(new DataError(src, $"{at}: 시설 '{f.Id}' Lv1에 가구 '{g.Furniture}'가 {g.FurnitureCount}개 이상 없습니다"));
                    }
                // 인원 범위: 1 ≤ 최소 ≤ 최대 ≤ 막는 가구들의 자리 수 합 (선 자리는 자리 수 제한 없음)
                int seats = (data.FurnitureType(g.Furniture)?.Seats.Count ?? 0) * g.FurnitureCount;
                if (o.Participants == null || o.Participants.Length != 2 || o.MinParticipants < 1 || o.MaxParticipants < o.MinParticipants)
                    errors.Add(new DataError(src, $"{at}: participants는 1 ≤ 최소 ≤ 최대인 [최소, 최대]여야 합니다"));
                else if (!standing && o.MaxParticipants > seats)
                    errors.Add(new DataError(src, $"{at}: 최대 인원 {o.MaxParticipants}이 막는 가구의 자리 수 {seats}보다 많습니다"));
                // 부를 수 있는 일과 칸 (24.6): schedule.json의 칸 이름이어야 한다
                CheckKeys(src, at, "gather.slots", g.Slots ?? new List<string>(), new HashSet<string>(SlotIds.All), errors);
                if (o.OptionRequired && (o.Options == null || o.Options.Count == 0))
                    errors.Add(new DataError(src, $"{at}: optionRequired인데 갈래가 없습니다"));
                // 모이기 (24.4, 단계 1b): 자리 행동은 scene 범주, 기다림·길이는 양수, 대화 간격은 있으면 1 이상
                if (g.Action != null)
                {
                    var act = data.Actions.FirstOrDefault(a => a.Id == g.Action);
                    if (act == null || act.Category != ActionCategories.Scene || act.Exec == null)
                        errors.Add(new DataError(src, $"{at}: gather.action '{g.Action}'가 actions.json의 scene 범주 행동이 아닙니다"));
                    else if (act.Exec.Place != ExecPlaces.Occasion)
                        errors.Add(new DataError(src, $"{at}: gather.action '{g.Action}'의 exec.place가 '{ExecPlaces.Occasion}'이 아닙니다(자리를 쥐어 줄 수 없음)"));
                    if (g.TimeoutMinutes <= 0 || g.DurationMinutes <= 0)
                        errors.Add(new DataError(src, $"{at}: gather.timeoutMinutes·durationMinutes는 양수여야 합니다"));
                }
                if (g.TalkEveryMinutes < 0) errors.Add(new DataError(src, $"{at}: gather.talkEveryMinutes는 0 이상이어야 합니다(0이면 대화 판정 없음)"));
                if (g.NoNewOutsideMinutes < 0 || g.ReturnMarginMinutes < 0)
                    errors.Add(new DataError(src, $"{at}: gather.noNewOutsideMinutes·returnMarginMinutes는 0 이상이어야 합니다(24.4 성 밖의 손님)"));
                // 바탕 효과: 효과식 파싱, 배역은 guest·victim만 (24.4)
                o.ParsedBaseEffects = new List<Dsl.DslEffect>();
                var check = new Dsl.DslEffectCheck(data, new[] { "guest", "victim" });
                foreach (var e in o.BaseEffects ?? new List<string>())
                {
                    try
                    {
                        var eff = Dsl.DslParser.ParseEffect(e);
                        var problems = check.Check(eff);
                        if (problems.Count == 0) o.ParsedBaseEffects.Add(eff);
                        foreach (var pr in problems) errors.Add(new DataError(src, $"{at}: 바탕 효과 '{e}': {pr}"));
                    }
                    catch (Dsl.DslParseException ex) { errors.Add(new DataError(src, $"{at}: 바탕 효과 '{e}': {ex.Message}")); }
                }
                if (data.Languages.Count > 0 && g.Action != null && !data.Strings.Has("log.occasion." + o.Id + ".held"))
                    errors.Add(new DataError(src, $"{at}: 문자열 'log.occasion.{o.Id}.held'가 없습니다"));
                // 갈래 (24.11, 단계 2a): ID 중복 없음, drinkPerGuest ≥ 0, 바탕 효과는 종류와 같은 배역, 이름 문자열
                var optionIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var opt in o.Options ?? new List<OccasionOptionDef>())
                {
                    if (string.IsNullOrEmpty(opt.Id) || !optionIds.Add(opt.Id)) { errors.Add(new DataError(src, $"{at}: 갈래 ID '{opt.Id}'가 비었거나 중복됩니다")); continue; }
                    if (opt.DrinkPerGuest < 0) errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id}의 drinkPerGuest는 0 이상이어야 합니다"));
                    opt.ParsedBaseEffects = new List<Dsl.DslEffect>();
                    foreach (var e in opt.BaseEffects ?? new List<string>())
                    {
                        try
                        {
                            var eff = Dsl.DslParser.ParseEffect(e);
                            var problems = check.Check(eff);
                            if (problems.Count == 0) opt.ParsedBaseEffects.Add(eff);
                            foreach (var pr in problems) errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id} 바탕 효과 '{e}': {pr}"));
                        }
                        catch (Dsl.DslParseException ex) { errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id} 바탕 효과 '{e}': {ex.Message}")); }
                    }
                    if (data.Languages.Count > 0 && !data.Strings.Has("occasion." + o.Id + "." + opt.Id))
                        errors.Add(new DataError(src, $"{at}: 문자열 'occasion.{o.Id}.{opt.Id}'가 없습니다"));
                    // 부름의 갈래 (24.6, 단계 3): 은화 ≥ 0, 인용 종류는 알려진 SubType, 기간 ≥ 1, 되풀이 기간 ≥ 0
                    if (opt.Silver < 0) errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id}의 silver는 0 이상이어야 합니다"));
                    if (opt.NeedsCite)
                    {
                        if (known == null) known = FactKinds.Known(data);
                        foreach (var k in opt.CiteKinds)
                            if (!known.Contains(k)) errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id}의 citeKinds '{k}'가 알려진 사실 종류(SubType)가 아닙니다"));
                        if (opt.CiteWindowDays < 1) errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id}의 citeWindowDays는 1 이상이어야 합니다"));
                    }
                    else if (!string.IsNullOrEmpty(opt.CiteGroup))
                        errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id}에 citeKinds 없이 citeGroup이 있습니다"));
                    if (opt.RepeatWindowDays < 0) errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id}의 repeatWindowDays는 0 이상이어야 합니다"));
                    if (opt.RepeatWindowDays == 0 && opt.RepeatEffects != null && opt.RepeatEffects.Count > 0)
                        errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id}에 repeatWindowDays 없이 repeatEffects가 있습니다"));
                    opt.ParsedRepeatEffects = new List<Dsl.DslEffect>();
                    foreach (var e in opt.RepeatEffects ?? new List<string>())
                    {
                        try
                        {
                            var eff = Dsl.DslParser.ParseEffect(e);
                            var problems = check.Check(eff);
                            if (problems.Count == 0) opt.ParsedRepeatEffects.Add(eff);
                            foreach (var pr in problems) errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id} 되풀이 효과 '{e}': {pr}"));
                        }
                        catch (Dsl.DslParseException ex) { errors.Add(new DataError(src, $"{at}: 갈래 {opt.Id} 되풀이 효과 '{e}': {ex.Message}")); }
                    }
                }
                // 같은 인용 묶음의 갈래는 인용 종류가 같아야 한다 (24.6: 한 사실을 묶음 안 어느 갈래로 인용했는지 가리지 않는다)
                var groups = new Dictionary<string, OccasionOptionDef>(StringComparer.Ordinal);
                foreach (var opt in (o.Options ?? new List<OccasionOptionDef>()).Where(x => x.NeedsCite && x.Id != null))
                {
                    if (!groups.TryGetValue(opt.CiteGroupOrId, out var first)) { groups[opt.CiteGroupOrId] = opt; continue; }
                    if (!first.CiteKinds.OrderBy(k => k, StringComparer.Ordinal).SequenceEqual(opt.CiteKinds.OrderBy(k => k, StringComparer.Ordinal), StringComparer.Ordinal))
                        errors.Add(new DataError(src, $"{at}: 인용 묶음 '{opt.CiteGroupOrId}'의 갈래 {first.Id}·{opt.Id}의 citeKinds가 다릅니다"));
                }
            }
            // 근심으로 말할 수 있는 기분 요인 (24.6): 음수 요인이어야 하고 [왜?] 문구가 근심 문장이 된다
            foreach (var f in data.MoodFactors.Where(m => m.Concern))
            {
                if (f.Value >= 0) errors.Add(new DataError("moodFactors.json", $"{f.Id}: concern은 음수 요인에만 붙입니다"));
                if (data.Languages.Count > 0 && !data.Strings.Has("mood.why." + f.Id))
                    errors.Add(new DataError("moodFactors.json", $"{f.Id}: concern 요인의 근심 문장 'mood.why.{f.Id}'가 없습니다"));
            }
        }

        // ---------- 문자열 (07 7.12) ----------

        static void ValidateStrings(GameData data, List<DataError> errors)
        {
            foreach (var lang in data.Languages.OrderBy(l => l.Key, StringComparer.Ordinal))
            {
                // 출처는 그 키가 든 파일이다 (07 7.12). 파일을 모르는 키(검증기 시험 등)는 strings/<언어>.json으로 본다.
                data.StringSources.TryGetValue(lang.Key, out var sources);
                foreach (var key in lang.Value.Keys.OrderBy(k => k, StringComparer.Ordinal))
                    foreach (var p in Talehold.Data.Text.Strings.Check(lang.Value.Raw(key)))
                    {
                        string src = sources != null && sources.TryGetValue(key, out var file) ? file : "strings/" + lang.Key + ".json";
                        errors.Add(new DataError(src, $"{key}: {p}"));
                    }
            }

            if (!data.Languages.TryGetValue(GameData.DefaultLanguage, out var strings)) return;
            string at = "strings/" + GameData.DefaultLanguage; // 꼭 있어야 하는 키가 없을 때의 출처 (07 7.12)
            foreach (var key in RequiredStringKeys(data).Where(k => !strings.Has(k)))
                errors.Add(new DataError(at, $"키 '{key}'가 없습니다"));
        }

        /// <summary>데이터 ID에서 만들어지는 사실 문구 키 (07 7.12 구현 규칙).</summary>
        public static IEnumerable<string> RequiredStringKeys(GameData data)
        {
            foreach (var x in data.Interactions)
            {
                yield return "log.interaction." + x.Id;
                yield return "log.interaction." + x.Id + LineKeys.FailSuffix;
            }
            if (data.Balance?.Relations != null)
            {
                foreach (var l in data.Balance.Relations.Labels) yield return "log.relation." + l.Id;
                yield return "log.relation.none";
                foreach (var t in data.Balance.Relations.Templates) yield return "log.backstory." + t.Id;
            }
            foreach (var a in data.Actions.Where(a => a.LogImportance > 0)) yield return "log.decision." + a.Id;
            foreach (var e in EmotionIds.All) yield return "emotion." + e;
            // 정보창 (07 7.8 구현 규칙)
            foreach (var a in data.Actions.Where(a => !string.IsNullOrEmpty(a.LabelKey))) yield return a.LabelKey;
            foreach (var input in data.Actions.Where(a => a.Considerations != null).SelectMany(a => a.Considerations).Select(c => c.Input).Distinct()) yield return "input." + input;
            foreach (var v in FixedIds.Values) yield return "value." + v;
            foreach (var axis in new[] { "affinity", "trust", "respect" }) yield return "relation." + axis;
            yield return "ai.momentum";
            yield return "ai.order";
            yield return "ai.engagement";
            yield return "ai.noise";
            if (data.Balance?.Relations != null)
            {
                foreach (var l in data.Balance.Relations.Labels) yield return "relation.label." + l.Id;
                yield return "relation.label.none";
            }
            foreach (var kind in new[] { "Trigger", "Motive", "Condition", "Command" }) yield return "cause." + kind;
            foreach (var n in NeedIds.All) yield return "need." + n;
            foreach (var m in data.Memories) yield return "memory." + m.Id;
            foreach (var r in data.TraitRules) yield return r.LogKey;
            foreach (var map in data.Maps) // 장소 이름표 (07 7.3 W6 UI 2차)
            {
                foreach (var w in map.Workplaces.Keys) yield return "place." + w;
                foreach (var z in map.Zones) yield return "place." + z.Id;
            }
            if (data.Balance?.Battle?.Orders != null) // 배치 화면 교전 방침 이름 (07 7.9 W6 배치 화면 1차)
                foreach (var e in data.Balance.Battle.Orders.Engagements) yield return "deploy.order." + e.Id;
            if (data.Balance?.Hud != null)
                for (int i = 0; i <= data.Balance.Hud.MoodBands.Count; i++) yield return "hud.mood." + i;
            foreach (var st in data.Storylets.Where(st => st.Speaker != null)) // 화자 대사 (07 7.13, 14.5)
            {
                yield return st.TextKey;
                yield return st.SpeakerKey;
            }
            yield return "log.hero.solo_defense"; // 영웅의 순간·탄생 (03 3.13)
            yield return "log.hero.HeroBorn";
            yield return "log.hero.rescue";
            yield return "log.battle.Rescue";
            if (data.Economy?.Production != null)
                foreach (var s in data.Economy.Production.Seasons.Where(s => !string.IsNullOrEmpty(s.LabelKey))) yield return s.LabelKey;
            foreach (var o in data.Occasions) // 성주의 자리 (24.13): 종류 이름, 명령 사실 문구
            {
                if (!string.IsNullOrEmpty(o.LabelKey)) yield return o.LabelKey;
                yield return "log.command.HoldOccasion." + o.Id;
            }
            var th = data.Balance?.Log?.Thresholds;
            if (th != null)
            {
                foreach (var v in th.Stress) yield return "log.threshold.Stress" + v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                foreach (var v in th.LoyaltyBelow) yield return "log.threshold.LoyaltyBelow" + v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            }
            foreach (var key in WhyRequiredKeys(data)) yield return key;
        }

        /// <summary>
        /// 코드가 만드는 생활 요인 라벨 가운데 이유 문장(12.10)에 양(+)으로 나오는 것.
        /// 명령 압력·관성·직무 불만(04 4.9), 밭 점수(13.5.1), 나르기 점수(20.4). 늘 음수인 거리 요인은 뺀다.
        /// </summary>
        public static readonly IReadOnlyList<string> WhyCodeLabels = new[]
        {
            "ai.order", "ai.momentum",
            "grievance.misfit", "grievance.uprooted", "grievance.overwork",
            "farm.cause.preparation", "farm.cause.fallow", "farm.cause.quick", "farm.cause.yield", "farm.cause.dry",
            "farm.cause.needFood", "farm.cause.ready", "farm.cause.preference",
            "haul.cause.pile", "haul.cause.needFood", "haul.cause.farmer", "haul.cause.carrying", "haul.cause.site", "haul.cause.builder",
        };

        /// <summary>
        /// 코드가 만드는 상황 문장 키 (12.10 상황 표): 상호작용 받은 쪽·건 쪽, 장면 두 틀, 결정 밖의 일 갈래(Sim.AI.OutsideWork의 None 밖 이름).
        /// Talehold.Data는 Sim 열거형을 볼 수 없어 문자열로 둔다. 어긋나면 StringsTests가 잡는다.
        /// </summary>
        public static readonly IReadOnlyList<string> WhySituationKeys = new[]
        {
            "why.situation.Listening", "why.situation.Talking", "why.situation.scene", "why.situation.scene.bare",
            "why.situation.ClearingPassage", "why.situation.TimberReturn", "why.situation.HerbReturn",
            "why.situation.OutdoorTask", "why.situation.OutdoorReturn", "why.situation.TerrainWork",
        };

        /// <summary>
        /// 이유 문장의 필수 키 (12.10, 12.13 단계 9): 생활·붕괴 범주 행동의 why.act.{id}.go·.do와
        /// 그 행동들에 붙는 생활 요인의 .pro, 상황 문장 키. 장면·전투 행동은 필수가 아니다(11 Q92).
        /// </summary>
        public static IEnumerable<string> WhyRequiredKeys(GameData data)
        {
            foreach (var key in WhySituationKeys) yield return key;
            var life = data.Actions.Where(a => (a.Category == ActionCategories.Life || a.Category == ActionCategories.Breakdown) && a.Exec != null).ToList();
            var lifeIds = new HashSet<string>(life.Select(a => a.Id));
            var labels = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var a in life)
            {
                yield return "why.act." + a.Id + ".go";
                yield return "why.act." + a.Id + ".do";
                if (a.Considerations != null) foreach (var c in a.Considerations) labels.Add("input." + c.Input);
                foreach (var kv in a.RelationBonus) if (kv.Value != 0f) labels.Add("relation." + kv.Key);
                foreach (var kv in a.MemoryBonus) if (kv.Value > 0f) labels.Add("memory." + kv.Key);
                foreach (var kv in a.ValueBonus) if (kv.Value != 0f) labels.Add("value." + kv.Key);
            }
            foreach (var t in data.Traits)
                if (t.ActionMultipliers.Any(kv => lifeIds.Contains(kv.Key) && kv.Value > 1f)) labels.Add("trait." + t.Id);
            foreach (var l in WhyCodeLabels) labels.Add(l);
            foreach (var l in labels) yield return "why." + l + ".pro";
            // 동기: .pro가 없으면 reasonKey를 쓴다 (12.10)
            foreach (var m in data.Motives.Where(m => m.ActionBonus.Any(kv => lifeIds.Contains(kv.Key) && kv.Value > 0f)))
                yield return string.IsNullOrEmpty(m.ReasonKey) ? "why.motive." + m.Id + ".pro" : m.ReasonKey;
        }

        // ---------- 스토리렛 (05 5.7) ----------

        static void ValidateStorylets(GameData data, List<DataError> errors)
        {
            const string src = "storylets";
            var ids = new HashSet<string>();
            foreach (var s in data.Storylets)
            {
                string at = $"스토리렛 {s.Id}";
                void Err(string m) => errors.Add(new DataError(src, $"{at}: {m}"));
                if (!ids.Add(s.Id ?? "")) Err("ID가 중복됩니다");
                var t = s.Trigger;
                if (t == null || !StoryletTriggers.All.Contains(t.Type ?? "")) { Err($"trigger.type '{t?.Type}'는 hourly·onFact·scheduled·onOccasion 중 하나"); continue; }
                bool onFact = t.Type == StoryletTriggers.OnFact;
                bool onOccasion = t.Type == StoryletTriggers.OnOccasion;
                if (onOccasion) // 자리 사건 (24.4): 종류는 occasions.json에, 갈래는 그 종류에 있어야 한다. 장면은 쓰지 않는다
                {
                    var kind = data.Occasion(t.Occasion ?? "");
                    if (kind == null) Err($"trigger.occasion '{t.Occasion}'가 occasions.json에 없습니다");
                    else if (t.Option != null && kind.Option(t.Option) == null) Err($"trigger.option '{t.Option}'가 자리 '{t.Occasion}'의 갈래가 아닙니다");
                    if (s.Scene.Count > 0) Err("onOccasion 스토리렛에는 scene을 쓰지 않습니다(손님은 자리 행동에 묶여 있다, 24.4)");
                }
                else
                {
                    if (t.Occasion != null || t.Option != null) Err("trigger.occasion·option은 onOccasion에서만 씁니다 (24.4)");
                    if (s.ReplacesBase) Err("replacesBase는 onOccasion에서만 씁니다 (24.4)");
                }
                if (onFact) // fact + facts (05 5.7): 하나 이상, 빈 이름·중복 금지
                {
                    var named = new List<string>();
                    if (t.Fact != null) named.Add(t.Fact);
                    if (t.Facts != null) named.AddRange(t.Facts);
                    if (named.Count == 0) Err("onFact에는 trigger.fact나 trigger.facts가 필요합니다");
                    if (named.Any(string.IsNullOrEmpty)) Err("trigger.fact·facts에 빈 이름이 있습니다");
                    foreach (var dup in named.Where(f => !string.IsNullOrEmpty(f)).GroupBy(f => f, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
                        Err($"trigger.fact·facts에 '{dup}'가 두 번 있습니다");
                }
                if (t.Type == StoryletTriggers.Scheduled && (t.Day < 1 || t.Hour < 0 || t.Hour > 23)) Err("scheduled에는 day(1+)·hour(0~23)가 필요합니다");
                if (s.Log == null || s.Log.Importance < 1 || s.Log.Importance > 5) Err("log.importance는 1~5");
                if (s.Weight <= 0f) Err("weight는 양수");
                if (s.DayRange != null && (s.DayRange.Length != 2 || s.DayRange[0] > s.DayRange[1])) Err("dayRange는 [시작, 끝]");

                var bound = new List<string>();
                var seated = new List<string>(); // from: participants 배역 (leaveOccasion을 쓸 수 있다, 24.4)
                foreach (var r in s.Roles)
                {
                    if (string.IsNullOrEmpty(r.Name) || r.Name == "self" || r.Name == "fact" || bound.Contains(r.Name)) { Err($"배역 이름 '{r.Name}'를 쓸 수 없습니다"); continue; }
                    if (r.From != null && !onOccasion) Err($"배역 {r.Name}: from은 onOccasion에서만 씁니다 (24.4)");
                    else if (r.From != null && r.From != StoryletRoleFrom.Participants && r.From != StoryletRoleFrom.All)
                        Err($"배역 {r.Name}: from '{r.From}'는 participants·all 가운데 하나여야 합니다");
                    if (onOccasion && r.From != StoryletRoleFrom.All) seated.Add(r.Name);
                    var vocab = Dsl.DslVocabulary.ForStorylets(data, bound.Concat(new[] { "self" }), onFact, onOccasion);
                    r.ParsedFilter = ParseChecked(r.Filter ?? "true", vocab, false, e => Err($"배역 {r.Name} filter: {e}"));
                    if (r.Priority != null) r.ParsedPriority = ParseChecked(r.Priority, vocab, true, e => Err($"배역 {r.Name} priority: {e}"));
                    bound.Add(r.Name);
                }
                var all = Dsl.DslVocabulary.ForStorylets(data, bound, onFact, onOccasion);
                s.ParsedConditions.Clear();
                foreach (var c in s.Conditions)
                {
                    var parsed = ParseChecked(c, all, false, e => Err($"조건 '{c}': {e}"));
                    if (parsed != null) s.ParsedConditions.Add(parsed);
                }
                s.ParsedEffects.Clear();
                var check = new Dsl.DslEffectCheck(data, bound, onOccasion ? seated : null);
                var choiceCheck = new Dsl.DslEffectCheck(data, bound); // 결정은 자리가 끝난 뒤에도 고른다: leaveOccasion을 쓰지 않는다
                foreach (var e in s.Effects)
                {
                    try
                    {
                        var eff = Dsl.DslParser.ParseEffect(e);
                        var problems = check.Check(eff);
                        if (problems.Count == 0) s.ParsedEffects.Add(eff);
                        foreach (var pr in problems) Err($"효과 '{e}': {pr}");
                    }
                    catch (Dsl.DslParseException ex) { Err($"효과 '{e}': {ex.Message}"); }
                }
                if (s.CooldownScope != StoryletCooldownScope.Global && !(StoryletCooldownScope.PerRoleName(s.CooldownScope) is string scopeRole && bound.Contains(scopeRole)))
                    Err($"cooldownScope '{s.CooldownScope}'는 global 또는 perRole:배역");
                if (data.Languages.Count > 0 && !data.Strings.Has(s.TextKey)) Err($"문자열 '{s.TextKey}'가 없습니다");
                foreach (var sc in s.Scene) // 이야기 장면 (17.13)
                {
                    if (!bound.Contains(sc.Role ?? "")) Err($"scene 배역 '{sc.Role}'가 없습니다");
                    if (sc.Target != null && (!bound.Contains(sc.Target) || sc.Target == sc.Role)) Err($"scene 상대 '{sc.Target}'가 없거나 자기 자신입니다");
                    var act = data.Actions.FirstOrDefault(a => a.Id == sc.Action);
                    if (act == null || act.Category != ActionCategories.Scene || act.Exec == null) { Err($"scene 행동 '{sc.Action}'가 없거나 scene 범주가 아닙니다"); continue; }
                    bool needsTarget = act.Exec.Kind == ExecKinds.Follow;
                    if (needsTarget != (sc.Target != null)) Err($"scene 행동 '{sc.Action}': follow면 target이 있어야 하고, 아니면 없어야 합니다");
                }
                var d = s.Decision;
                if (d != null)
                {
                    if (d.Urgency != DecisionUrgency.Urgent && d.Urgency != DecisionUrgency.Request) Err($"decision.urgency '{d.Urgency}'는 urgent·request");
                    if (d.Choices.Count == 0) Err("decision.choices가 비었습니다");
                    var choiceIds = new HashSet<string>();
                    foreach (var ch in d.Choices)
                    {
                        if (!choiceIds.Add(ch.Id ?? "")) Err($"선택지 '{ch.Id}'가 중복됩니다");
                        foreach (var v in ch.Values.Keys.Where(v => !FixedIds.Values.Contains(v))) Err($"선택지 {ch.Id}: 가치관 '{v}'가 없습니다");
                        ch.ParsedEffects.Clear();
                        foreach (var e in ch.Effects)
                        {
                            try
                            {
                                var eff = Dsl.DslParser.ParseEffect(e);
                                var problems = choiceCheck.Check(eff);
                                if (problems.Count == 0) ch.ParsedEffects.Add(eff);
                                foreach (var pr in problems) Err($"선택지 {ch.Id} 효과 '{e}': {pr}");
                            }
                            catch (Dsl.DslParseException ex) { Err($"선택지 {ch.Id} 효과 '{e}': {ex.Message}"); }
                        }
                        if (data.Languages.Count > 0)
                            foreach (var key in new[] { s.ChoiceKey(ch.Id), s.ChoiceLogKey(ch.Id) })
                                if (!data.Strings.Has(key)) Err($"문자열 '{key}'가 없습니다");
                    }
                    if (d.Choice(d.DefaultChoice) == null) Err($"defaultChoice '{d.DefaultChoice}'가 선택지에 없습니다");
                    if (data.Languages.Count > 0 && !data.Strings.Has(s.PromptKey)) Err($"문자열 '{s.PromptKey}'가 없습니다");
                }
            }
        }

        static Dsl.DslExpr ParseChecked(string source, Dsl.DslVocabulary vocab, bool number, Action<string> err)
        {
            try
            {
                var expr = Dsl.DslParser.Parse(source);
                foreach (var p in number ? vocab.CheckNumber(expr) : vocab.CheckCondition(expr)) err(p);
                return expr;
            }
            catch (Dsl.DslParseException ex)
            {
                err(ex.Message);
                return null;
            }
        }

        // ---------- 특성 변화 규칙 (03 3.10) ----------

        static void ValidateTraitRules(GameData data, List<DataError> errors)
        {
            const string src = "traitRules.json";
            var ids = new HashSet<string>();
            var traits = new HashSet<string>(data.Traits.Select(t => t.Id));
            var memories = new HashSet<string>(data.Memories.Select(m => m.Id));
            var ages = new HashSet<string>(data.Ages.Select(a => a.Id));
            var vocab = Dsl.DslVocabulary.ForStorylets(data, new[] { "self" }, false);
            foreach (var r in data.TraitRules)
            {
                void Err(string m) => errors.Add(new DataError(src, $"규칙 {r.Id}: {m}"));
                if (!ids.Add(r.Id ?? "")) Err("ID가 중복됩니다");
                foreach (var t in r.Requires.Concat(r.Remove).Concat(r.Add == null ? Enumerable.Empty<string>() : new[] { r.Add }).Where(t => !traits.Contains(t)))
                    Err($"특성 '{t}'가 없습니다");
                if (r.Add == null && r.Remove.Count == 0) Err("add 또는 remove가 필요합니다");
                if (r.Importance < 1 || r.Importance > 5) Err("importance는 1~5");
                r.ParsedCondition = r.Condition == null ? null : ParseChecked(r.Condition, vocab, false, e => Err($"condition: {e}"));
                if (r.Streak != null)
                {
                    if (r.Streak.Days < 1) Err("streak.days는 1 이상");
                    r.Streak.Parsed = ParseChecked(r.Streak.Condition ?? "", vocab, false, e => Err($"streak.condition: {e}"));
                }
                if (r.Evidence.Count == 0) Err("evidence가 하나 이상 필요합니다");
                foreach (var e in r.Evidence)
                {
                    if ((e.Memories == null) == (e.Ledger == null)) { Err("증거는 memories와 ledger 중 하나만 씁니다"); continue; }
                    if (e.Min < 1) Err("증거 min은 1 이상");
                    if (e.Memories != null)
                    {
                        foreach (var m in e.Memories.Where(m => !memories.Contains(m))) Err($"기억 '{m}'가 없습니다");
                        if (e.CauseFlag != null && !TraitRuleNames.CauseFlags.Contains(e.CauseFlag)) Err($"causeFlag '{e.CauseFlag}'가 없습니다");
                        if (e.SubjectAge != null && !ages.Contains(e.SubjectAge)) Err($"나이대 '{e.SubjectAge}'가 없습니다");
                        if (e.WithinDays.HasValue && e.WithinDays < 0) Err("withinDays는 0 이상");
                    }
                    else
                    {
                        if (!TraitRuleNames.Ledgers.Contains(e.Ledger)) Err($"장부 '{e.Ledger}'는 loyalty·stress 중 하나");
                        if (e.CauseType != null && !TraitRuleNames.CauseTypes.Contains(e.CauseType)) Err($"causeType '{e.CauseType}'가 없습니다");
                        if (e.Sign != 1 && e.Sign != -1) Err("sign은 1 또는 -1");
                    }
                }
            }
        }

        // ---------- 캠페인 (02 2.6) ----------

        static void ValidateCampaigns(GameData data, List<DataError> errors)
        {
            foreach (var c in data.Campaigns)
            {
                string src = "campaigns/" + c.Id + ".json";
                foreach (var p in c.ChapterProblems(data.Languages.Count > 0 ? data.Strings.Has : (System.Func<string, bool>)null))
                    errors.Add(new DataError(src, p)); // 장 (22.8)
                foreach (var p in c.EndingProblems(data.Languages.Count > 0 ? data.Strings.Has : (System.Func<string, bool>)null))
                    errors.Add(new DataError(src, p)); // 엔딩 (02 2.7)
                var map = data.Map(c.Map);
                if (map == null) { errors.Add(new DataError(src, $"맵 '{c.Map}'가 없습니다")); continue; }
                var ids = new HashSet<string>();
                long previous = long.MinValue;
                int finals = 0;
                foreach (var w in c.Waves)
                {
                    string at = $"웨이브 {w.Id}";
                    if (!ids.Add(w.Id ?? "")) errors.Add(new DataError(src, $"{at}: ID가 중복됩니다"));
                    if (w.Day < 1 || w.Day > c.Days) errors.Add(new DataError(src, $"{at}: day {w.Day}는 1~{c.Days}"));
                    if (w.Hour < 0 || w.Hour > 23) errors.Add(new DataError(src, $"{at}: hour {w.Hour}는 0~23"));
                    long t = (long)w.Day * 24 + w.Hour;
                    if (t == previous) errors.Add(new DataError(src, $"{at}: 앞 웨이브와 시각이 같습니다"));
                    else if (t < previous) errors.Add(new DataError(src, $"{at}: 날짜 순서가 아닙니다"));
                    previous = t;
                    if (w.Final) finals++;
                    float fixedCost = 0f;
                    foreach (var kv in w.Fixed)
                    {
                        var e = data.Enemy(kv.Key);
                        if (e == null) errors.Add(new DataError(src, $"{at}: 고정 유닛 '{kv.Key}'가 없습니다"));
                        else fixedCost += e.Cost * kv.Value;
                    }
                    if (fixedCost > w.Budget) errors.Add(new DataError(src, $"{at}: 고정 유닛 비용 {fixedCost}이 예산 {w.Budget}을 넘습니다"));
                    if (w.Variants.Count == 0) errors.Add(new DataError(src, $"{at}: variants가 비었습니다"));
                    foreach (var v in w.Variants)
                    {
                        if (v.Weight <= 0f) errors.Add(new DataError(src, $"{at}: 변형 가중치는 양수"));
                        foreach (var u in v.Units.Keys.Where(u => data.Enemy(u) == null))
                            errors.Add(new DataError(src, $"{at}: 적 '{u}'가 없습니다"));
                        foreach (var a in v.Approaches.Where(a => !map.Approaches.ContainsKey(a)))
                            errors.Add(new DataError(src, $"{at}: 접근로 '{a}'가 맵에 없습니다"));
                        if (w.Directions < 1 || w.Directions > v.Approaches.Distinct().Count())
                            errors.Add(new DataError(src, $"{at}: directions {w.Directions}가 변형의 접근로 수보다 많습니다"));
                        if (v.Units.Count == 0) errors.Add(new DataError(src, $"{at}: 변형의 units가 비었습니다"));
                    }
                }
                if (finals > 1) errors.Add(new DataError(src, $"최종전(final: true)은 많아야 하나입니다 ({finals}개)"));
                if (c.Days < 1) errors.Add(new DataError(src, "days는 1 이상"));
            }
        }

        // ---------- 적 (06 6.9) ----------

        static void ValidateEnemies(GameData data, List<DataError> errors)
        {
            const string src = "enemies.json";
            var ids = new HashSet<string>();
            foreach (var e in data.Enemies)
            {
                if (!ids.Add(e.Id)) errors.Add(new DataError(src, $"적 '{e.Id}'가 중복됩니다"));
                if (data.Weapons?.Kind(e.Kind) == null) errors.Add(new DataError(src, $"{e.Id}: 공격 종류 '{e.Kind}'가 없습니다"));
                if (e.Hp <= 0f || e.Damage <= 0f || e.Interval <= 0f || e.Range <= 0f || e.Speed <= 0f)
                    errors.Add(new DataError(src, $"{e.Id}: hp·damage·interval·range·speed는 양수"));
                if (e.Defense < 0f || e.Cost <= 0f) errors.Add(new DataError(src, $"{e.Id}: defense는 0 이상, cost는 양수"));
            }
        }

        // ---------- 무기·방어구 (06 6.6, 03 3.15) ----------

        static void ValidateWeapons(GameData data, List<DataError> errors)
        {
            const string src = "weapons.json";
            var w = data.Weapons;
            if (w == null) return;
            var skills = new HashSet<string>(data.Skills.Select(x => x.Id));
            var kinds = new HashSet<string>();
            foreach (var k in w.AttackKinds)
            {
                if (!kinds.Add(k.Id)) errors.Add(new DataError(src, $"공격 종류 '{k.Id}'가 중복됩니다"));
                if (!skills.Contains(k.Skill)) errors.Add(new DataError(src, $"공격 종류 {k.Id}: 기술 '{k.Skill}'가 없습니다"));
                if (k.EvadeSkill != null && !skills.Contains(k.EvadeSkill)) errors.Add(new DataError(src, $"공격 종류 {k.Id}: 회피 기술 '{k.EvadeSkill}'가 없습니다"));
                if (!FixedIds.Stats.Contains(k.Stat)) errors.Add(new DataError(src, $"공격 종류 {k.Id}: 능력치 '{k.Stat}'가 없습니다"));
            }
            var weapons = new HashSet<string>();
            foreach (var x in w.Weapons)
            {
                if (!weapons.Add(x.Id)) errors.Add(new DataError(src, $"무기 '{x.Id}'가 중복됩니다"));
                if (!kinds.Contains(x.Kind)) errors.Add(new DataError(src, $"무기 {x.Id}: 공격 종류 '{x.Kind}'가 없습니다"));
                if (x.Damage <= 0f || x.Interval <= 0f || x.Range <= 0f) errors.Add(new DataError(src, $"무기 {x.Id}: damage·interval·range는 양수"));
            }
            var armors = new HashSet<string>();
            foreach (var x in w.Armors)
            {
                if (!armors.Add(x.Id)) errors.Add(new DataError(src, $"방어구 '{x.Id}'가 중복됩니다"));
                if (x.Defense < 0f || x.Speed <= 0f) errors.Add(new DataError(src, $"방어구 {x.Id}: defense는 0 이상, speed는 양수"));
            }
            var qualities = new HashSet<string>(w.Qualities.Select(q => q.Id));
            if (!weapons.Contains(w.DefaultWeapon ?? "")) errors.Add(new DataError(src, $"defaultWeapon '{w.DefaultWeapon}'가 없습니다"));
            if (!qualities.Contains(w.DefaultQuality ?? "")) errors.Add(new DataError(src, $"defaultQuality '{w.DefaultQuality}'가 없습니다"));
            foreach (var a in data.Archetypes)
            {
                if (a.DefaultGear.TryGetValue("weapon", out var wid) && !weapons.Contains(wid))
                    errors.Add(new DataError("archetypes.json", $"{a.Id}: 무기 '{wid}'가 weapons.json에 없습니다"));
                if (a.DefaultGear.TryGetValue("armor", out var aid) && !armors.Contains(aid))
                    errors.Add(new DataError("archetypes.json", $"{a.Id}: 방어구 '{aid}'가 weapons.json에 없습니다"));
            }
        }

        // ---------- 도트 3D 화면 (09 9.17) ----------

        static void ValidateWorld3d(GameData data, List<DataError> errors)
        {
            var w = data.Balance?.World3d;
            if (w == null) return;
            const string src = "balance.json";
            if (w.UnitsPerTexel <= 0f) errors.Add(new DataError(src, "world3d.unitsPerTexel은 양수"));
            if (w.Scales.Count == 0 || w.Scales.Any(x => x <= 0)) errors.Add(new DataError(src, "world3d.scales는 양의 정수 목록"));
            else if (!w.Scales.Contains(w.DefaultScale)) errors.Add(new DataError(src, $"world3d.defaultScale {w.DefaultScale}이 scales에 없습니다"));
            if (w.CastleWallHeight <= 0f || w.TowerHeight <= 0f || w.BuildingHeight <= 0f)
                errors.Add(new DataError(src, "world3d: castleWallHeight·towerHeight·buildingHeight는 양수"));
            foreach (var surface in World3dBalance.Surfaces)
                if (!w.Tiles.TryGetValue(surface, out var tile) || string.IsNullOrEmpty(tile))
                    errors.Add(new DataError(src, $"world3d.tiles: '{surface}' 타일이 없습니다"));
            foreach (var key in w.Tints.Keys.Where(k => !World3dBalance.Surfaces.Contains(k)).OrderBy(k => k, System.StringComparer.Ordinal))
                errors.Add(new DataError(src, $"world3d.tints: 알 수 없는 면 '{key}'"));
            var r = w.Residents;
            if (r.CellW <= 0 || r.CellH <= 0 || r.Columns < 8 || r.Rows < 2)
                errors.Add(new DataError(src, "world3d.residents: cellW·cellH는 양수, columns ≥ 8, rows ≥ 2 (09 9.14)"));
            if (r.WalkFps <= 0f || r.IdleFps <= 0f || r.PickRadius <= 0f || r.Lift < 0f)
                errors.Add(new DataError(src, "world3d.residents: walkFps·idleFps·pickRadius는 양수, lift는 0 이상"));
            if (w.Walls.Low <= 0f || w.Walls.Low >= w.BuildingHeight || w.Walls.Inner <= 0f || w.Walls.Inner > w.BuildingHeight)
                errors.Add(new DataError(src, "world3d.walls: low는 0보다 크고 buildingHeight보다 작고, inner는 0보다 크고 buildingHeight 이하"));
            foreach (var kv in w.Places.OrderBy(k => k.Key, System.StringComparer.Ordinal))
                if (kv.Value == null || string.IsNullOrEmpty(kv.Value.Floor))
                    errors.Add(new DataError(src, $"world3d.places.{kv.Key}: floor 타일이 없습니다"));
            var o = w.Overlay;
            if (o.HeadHeight <= 0f || o.IconSize <= 0f || o.FontSize <= 0 || o.TitleSize <= 0 || o.NameSize <= 0)
                errors.Add(new DataError(src, "world3d.overlay: headHeight·iconSize·글자 크기는 양수"));
            if (o.Pad < 0f || o.IconGap < 0f || o.Edge < 0f || o.TailWidth <= 0f || o.TailHeight <= 0f || o.StackGap < 0f || o.EdgeMargin < 0f || o.EmoteRise < 0f)
                errors.Add(new DataError(src, "world3d.overlay: 여백은 0 이상, 꼬리는 양수"));
        }

        // ---------- 요새 시설 (16.4) ----------

        static void ValidateFacilities(GameData data, List<DataError> errors)
        {
            const string src = "facilities.json";
            foreach (var kv in data.Facilities.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var map = data.Map(kv.Key);
                if (map == null) { errors.Add(new DataError(src, $"맵 '{kv.Key}'가 없습니다")); continue; }
                var list = kv.Value;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                var owner = new Dictionary<Tile, string>();
                // 전투 지점: 집결 슬롯·대피 지점·망루·사다리·접근로는 부지 밖이어야 한다
                var battle = new List<Tile>();
                foreach (var z in map.Zones) { battle.AddRange(z.Slots.Where(p => p != null && p.Length == 2).Select(Tile.From)); if (z.Fallback != null && z.Fallback.Length == 2) battle.Add(Tile.From(z.Fallback)); }
                battle.AddRange(map.Towers.Where(t => t.Pos != null && t.Pos.Length == 2).Select(t => Tile.From(t.Pos)));
                foreach (var l in map.LadderPoints.Values) battle.AddRange(l.Where(p => p != null && p.Length == 2).Select(Tile.From));
                foreach (var l in map.Approaches.Values) battle.AddRange(l.Where(p => p != null && p.Length == 2).Select(Tile.From));
                foreach (var f in list)
                {
                    string at = $"{kv.Key} 시설 '{f.Id}'";
                    if (string.IsNullOrEmpty(f.Id) || !ids.Add(f.Id)) errors.Add(new DataError(src, $"{at}: id가 비었거나 중복입니다"));
                    if (!FacilityKinds.All.Contains(f.Kind)) errors.Add(new DataError(src, $"{at}: kind '{f.Kind}'"));
                    if (!FacilityGrowths.All.Contains(f.Growth)) errors.Add(new DataError(src, $"{at}: growth '{f.Growth}'"));
                    if (!FacilityZones.All.Contains(f.Zone)) errors.Add(new DataError(src, $"{at}: zone '{f.Zone}'"));
                    if (f.Kind == FacilityKinds.Core && !map.Workplaces.ContainsKey(f.Id ?? "")) errors.Add(new DataError(src, $"{at}: core 시설은 맵 workplaces에 장소가 있어야 합니다"));
                    if (!FacilityStarts.All.Contains(f.Start ?? "")) errors.Add(new DataError(src, $"{at}: start '{f.Start}' (built·open·locked, 16.4)"));
                    if (f.Fixed && f.Start != FacilityStarts.Built) errors.Add(new DataError(src, $"{at}: fixed 시설은 start가 built여야 합니다"));
                    if ((f.Start == FacilityStarts.Locked) != (f.Unlock.Count > 0)) errors.Add(new DataError(src, $"{at}: locked 시설만, 그리고 반드시 unlock 조건을 가진다 (23.5)"));
                    foreach (var u in f.Unlock)
                    {
                        if (!UnlockTypes.All.Contains(u.Type ?? "")) { errors.Add(new DataError(src, $"{at}: unlock type '{u.Type}'")); continue; }
                        if (u.Count < 1 || u.Days < 1) errors.Add(new DataError(src, $"{at}: unlock count·days는 1 이상"));
                        if ((u.Type == UnlockTypes.Interest || u.Type == UnlockTypes.Skill) && data.Skills.All(k => k.Id != u.Skill))
                            errors.Add(new DataError(src, $"{at}: unlock 기술 '{u.Skill}'가 skills.json에 없습니다"));
                        if (u.Type == UnlockTypes.Interest && (u.Min < 1 || u.Min > 2)) errors.Add(new DataError(src, $"{at}: unlock interest min은 1(흥미)·2(열정)"));
                        if (u.Type == UnlockTypes.Skill && u.Min < 1) errors.Add(new DataError(src, $"{at}: unlock skill min은 1 이상"));
                        if (u.Type == UnlockTypes.Fact && !u.FactKinds.Any()) errors.Add(new DataError(src, $"{at}: unlock fact는 kind나 kinds가 필요합니다"));
                        if (u.Type == UnlockTypes.Metric && !UnlockMetrics.All.Contains(u.Metric ?? "")) errors.Add(new DataError(src, $"{at}: unlock metric '{u.Metric}'"));
                    }
                    if (f.Start != FacilityStarts.Built && f.Levels.Count > 0 && f.Levels[0].Cost != null && f.Levels[0].Cost.Work <= 0)
                        errors.Add(new DataError(src, $"{at}: 지어야 하는 시설의 Lv1은 cost.work가 양수여야 합니다 (16.5)"));
                    if (f.Levels.Count == 0) errors.Add(new DataError(src, $"{at}: 레벨이 없습니다"));
                    foreach (var lv in f.Levels.Where(l => l.Issue != null))
                    {
                        var iss = lv.Issue;
                        if (iss.Count <= 0 || (iss.Weapon == null && iss.Armor == null)) errors.Add(new DataError(src, $"{at}: issue는 weapon·armor 중 하나와 양수 count가 필요합니다"));
                        if (iss.Weapon != null && data.Weapons?.Weapon(iss.Weapon) == null) errors.Add(new DataError(src, $"{at}: issue.weapon '{iss.Weapon}'가 weapons.json에 없습니다"));
                        if (iss.Armor != null && data.Weapons?.Armor(iss.Armor) == null) errors.Add(new DataError(src, $"{at}: issue.armor '{iss.Armor}'가 weapons.json에 없습니다"));
                    }
                    foreach (var lv in f.Levels)
                        foreach (var zs in lv.ZoneSlots)
                        {
                            if (!map.Zones.Any(z => z.Id == zs.Key)) { errors.Add(new DataError(src, $"{at}: zoneSlots 구역 '{zs.Key}'가 맵에 없습니다")); continue; }
                            foreach (var p in zs.Value)
                                if (p == null || p.Length != 2 || map.BaseGrid == null || !map.BaseGrid.InBounds(Tile.From(p)) || !map.BaseGrid.IsWalkable(Tile.From(p)))
                                    errors.Add(new DataError(src, $"{at}: zoneSlots '{zs.Key}' 좌표가 맵 안의 걸을 수 있는 칸이 아닙니다"));
                                else if (list.Any(o => o.PlotValid && o.InPlot(p[0], p[1])))
                                    errors.Add(new DataError(src, $"{at}: zoneSlots '{zs.Key}' ({p[0]},{p[1]})가 시설 부지 안입니다"));
                        }
                    if (f.Growth != FacilityGrowths.Command && f.Levels.Count > 1)
                    {
                        var d = f.Demand;
                        if (d == null) errors.Add(new DataError(src, $"{at}: growth '{f.Growth}'인 시설은 demand가 있어야 합니다 (16.7)"));
                        else
                        {
                            if (!FacilityMetrics.All.Contains(d.Metric)) errors.Add(new DataError(src, $"{at}: demand.metric '{d.Metric}'"));
                            if (d.Grow.Count != f.Levels.Count - 1) errors.Add(new DataError(src, $"{at}: demand.grow는 레벨 수 − 1 = {f.Levels.Count - 1}개여야 합니다"));
                            if (d.GrowDays < 1 || d.ShrinkDays < 0) errors.Add(new DataError(src, $"{at}: demand의 growDays는 1 이상, shrinkDays는 0 이상"));
                        }
                    }
                    if (!f.PlotValid) { errors.Add(new DataError(src, $"{at}: plot은 [x, y, 가로, 세로]")); continue; }
                    for (int y = f.Plot[1]; y < f.Plot[1] + f.Plot[3]; y++)
                        for (int x = f.Plot[0]; x < f.Plot[0] + f.Plot[2]; x++)
                        {
                            var t = new Tile(x, y);
                            if (map.Grid != null && !map.Grid.InBounds(t)) { errors.Add(new DataError(src, $"{at}: 부지 ({x},{y})가 맵 밖입니다")); continue; }
                            if (map.BaseGrid != null && !map.BaseGrid.IsWalkable(t)) errors.Add(new DataError(src, $"{at}: 부지 ({x},{y})가 지형(성벽 등) 위입니다"));
                            if (owner.TryGetValue(t, out var other)) errors.Add(new DataError(src, $"{at}: 부지 ({x},{y})가 '{other}' 부지와 겹칩니다"));
                            else owner[t] = f.Id;
                        }
                    foreach (var t in battle.Where(t => f.InPlot(t.X, t.Y)))
                        errors.Add(new DataError(src, $"{at}: 전투 지점 ({t.X},{t.Y})이 부지 안입니다"));
                    BuildingDef previous = null;
                    for (int i = 0; i < f.Levels.Count; i++)
                    {
                        var lv = f.Levels[i];
                        string lat = $"{at} Lv{i + 1}";
                        var b = lv.Building;
                        if (b != null)
                        {
                            if (!b.Valid) errors.Add(new DataError(src, $"{lat}: 건물 rect가 잘못됐습니다"));
                            else
                            {
                                if (!f.InPlot(b.Rect[0], b.Rect[1]) || !f.InPlot(b.Rect[0] + b.Rect[2] - 1, b.Rect[1] + b.Rect[3] - 1))
                                    errors.Add(new DataError(src, $"{lat}: 건물이 부지 밖입니다"));
                                if (previous != null && previous.Valid && !(b.Contains(new Tile(previous.Rect[0], previous.Rect[1])) && b.Contains(new Tile(previous.Rect[0] + previous.Rect[2] - 1, previous.Rect[1] + previous.Rect[3] - 1))))
                                    errors.Add(new DataError(src, $"{lat}: 건물이 이전 레벨 건물을 덮지 않습니다(줄어들 수 없음)"));
                            }
                            previous = b;
                        }
                        foreach (var p in lv.Furniture)
                        {
                            if (p.Pos == null || p.Pos.Length != 2) { errors.Add(new DataError(src, $"{lat}: 가구 pos는 [x, y]")); continue; }
                            if (data.FurnitureType(p.Type) == null) errors.Add(new DataError(src, $"{lat}: 가구 '{p.Type}'가 furniture.json에 없습니다"));
                            if (!f.InPlot(p.Pos[0], p.Pos[1])) errors.Add(new DataError(src, $"{lat}: 가구 '{p.Type}' ({p.Pos[0]},{p.Pos[1]})가 부지 밖입니다"));
                            else if (b != null && b.Valid && !b.IsRoom(Tile.From(p.Pos))) errors.Add(new DataError(src, $"{lat}: 가구 '{p.Type}' ({p.Pos[0]},{p.Pos[1]})가 방 안이 아닙니다"));
                        }
                        foreach (var job in lv.Jobs.Keys.Where(j => data.Job(j) == null)) errors.Add(new DataError(src, $"{lat}: 직무 '{job}'가 jobs.json에 없습니다"));
                        foreach (var r in lv.Requires)
                        {
                            var parts = (r ?? "").Split(':');
                            var target = parts.Length == 2 ? list.FirstOrDefault(x => x.Id == parts[0]) : null;
                            if (target == null || !int.TryParse(parts[1], out int need) || target.Level(need) == null)
                                errors.Add(new DataError(src, $"{lat}: requires '{r}'가 있는 시설·레벨을 가리키지 않습니다"));
                        }
                        if (lv.Cost.Silver < 0 || lv.Cost.Material < 0 || lv.Cost.Work < 0) errors.Add(new DataError(src, $"{lat}: 비용은 0 이상"));
                    }
                }
            }
        }

        // ---------- 가구와 자리 (15.3) ----------

        static void ValidateFurniture(GameData data, List<DataError> errors)
        {
            const string src = "furniture.json";
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in data.Furniture)
            {
                string at = $"가구 '{f.Id}'";
                if (string.IsNullOrEmpty(f.Id) || !ids.Add(f.Id)) errors.Add(new DataError(src, $"{at}: id가 비었거나 중복입니다"));
                if ((f.Seats.Count == 0) != (f.Activities.Count == 0)) // 둘 다 없으면 장식 가구 (15.3 단계 6 2차)
                    errors.Add(new DataError(src, $"{at}: 자리와 activities는 함께 있거나 함께 없어야 합니다(장식 가구)"));
                foreach (var act in f.Activities.Where(x => !ActivityIds.All.Contains(x)))
                    errors.Add(new DataError(src, $"{at}: 알 수 없는 활동 '{act}'"));
                foreach (var s in f.Seats)
                {
                    if (s.Offset == null || s.Offset.Length != 2) errors.Add(new DataError(src, $"{at}: 자리 offset은 [dx, dy]"));
                    if (!Facings.All.Contains(s.Facing)) errors.Add(new DataError(src, $"{at}: facing '{s.Facing}'는 N·E·S·W 중 하나"));
                }
                if (f.Look?.Size == null || f.Look.Size.Length != 3 || f.Look.Size.Any(v => v <= 0f))
                    errors.Add(new DataError(src, $"{at}: look.size는 양수 세 개"));
            }

            foreach (var map in data.Maps)
            {
                string msrc = $"maps/{map.Id}.json";
                if (map.Grid == null) continue;
                ValidateBuildings(map, msrc, errors);
                var bodies = new Dictionary<Tile, int>(); // 가구 칸 → 가구 번호 (자기 칸 위 자리는 된다: 침상)
                for (int i = 0; i < map.Furniture.Count; i++)
                    if (map.Furniture[i].Pos != null && map.Furniture[i].Pos.Length == 2) bodies[Tile.From(map.Furniture[i].Pos)] = i;
                var seats = new HashSet<Tile>();
                var gate = new HashSet<Tile>(map.GatePassage.Select(Tile.From));
                bool[] reach = map.Spawn != null && map.Spawn.Length == 2 ? map.Grid.Reachable(Tile.From(map.Spawn), gate) : null;
                for (int i = 0; i < map.Furniture.Count; i++)
                {
                    var p = map.Furniture[i];
                    string at = $"가구 #{i} '{p.Type}'";
                    var def = data.FurnitureType(p.Type);
                    if (def == null) { errors.Add(new DataError(msrc, $"{at}: furniture.json에 없습니다")); continue; }
                    if (p.Place == null || !map.Workplaces.ContainsKey(p.Place)) errors.Add(new DataError(msrc, $"{at}: 장소 '{p.Place}'가 workplaces에 없습니다"));
                    if (p.Pos == null || p.Pos.Length != 2) { errors.Add(new DataError(msrc, $"{at}: pos는 [x, y]")); continue; }
                    foreach (var s in def.Seats.Where(s => s.Offset != null && s.Offset.Length == 2))
                    {
                        var t = s.TileAt(p.Pos, p.Flip);
                        string st = $"{at} 자리 ({t.X},{t.Y})";
                        if (!map.Grid.IsWalkable(t)) errors.Add(new DataError(msrc, $"{st}: 걸을 수 없는 칸입니다"));
                        else if (reach != null && !reach[map.Grid.Index(t)]) errors.Add(new DataError(msrc, $"{st}: 시작점에서 가는 길이 없습니다"));
                        if (gate.Contains(t)) errors.Add(new DataError(msrc, $"{st}: 성문 통로입니다"));
                        if (bodies.TryGetValue(t, out var other) && other != i) errors.Add(new DataError(msrc, $"{st}: 다른 가구 칸과 겹칩니다"));
                        if (!seats.Add(t)) errors.Add(new DataError(msrc, $"{st}: 다른 자리와 겹칩니다"));
                    }
                }
            }
        }

        /// <summary>건물 정의 (15.3 단계 6 구현 규칙): 비트맵과 맞는지, 문, 겹침, 작업장·가구가 실내인지.</summary>
        static void ValidateBuildings(MapDef map, string src, List<DataError> errors)
        {
            var grid = map.Grid;
            var gate = new HashSet<Tile>(map.GatePassage.Select(Tile.From));
            bool[] reach = map.Spawn != null && map.Spawn.Length == 2 ? grid.Reachable(Tile.From(map.Spawn), gate) : null;
            var owner = new Dictionary<Tile, int>();
            for (int i = 0; i < map.Buildings.Count; i++)
            {
                var b = map.Buildings[i];
                string at = $"건물 #{i} '{b.Place}'";
                if (!b.Valid) { errors.Add(new DataError(src, $"{at}: rect는 [x, y, 가로, 세로]이고 가로·세로는 3 이상")); continue; }
                if (b.Place == null || !map.Workplaces.ContainsKey(b.Place)) errors.Add(new DataError(src, $"{at}: 장소가 workplaces에 없습니다"));
                for (int y = b.Rect[1]; y < b.Rect[1] + b.Rect[3]; y++)
                    for (int x = b.Rect[0]; x < b.Rect[0] + b.Rect[2]; x++)
                    {
                        var t = new Tile(x, y);
                        if (!grid.InBounds(t)) { errors.Add(new DataError(src, $"{at}: ({x},{y})가 맵 밖입니다")); continue; }
                        if (owner.TryGetValue(t, out var other)) errors.Add(new DataError(src, $"{at}: ({x},{y})가 건물 #{other}와 겹칩니다"));
                        else owner[t] = i;
                        bool open = !b.IsWall(t);
                        if (open != grid.IsWalkable(t))
                            errors.Add(new DataError(src, $"{at}: ({x},{y})는 {(open ? "걸을 수 있어야" : "막혀 있어야")} 합니다(벽·문·실내와 비트맵이 다름)"));
                        else if (open && reach != null && !reach[grid.Index(t)])
                            errors.Add(new DataError(src, $"{at}: ({x},{y})에 시작점에서 가는 길이 없습니다"));
                    }
                if (b.Doors.Count == 0) errors.Add(new DataError(src, $"{at}: 문이 없습니다"));
                foreach (var pt in b.Partitions)
                    if (pt == null || pt.Length != 4 || pt[0] != pt[2] && pt[1] != pt[3]
                        || !b.IsInterior(new Tile(pt[0], pt[1])) || !b.IsInterior(new Tile(pt[2], pt[3])))
                        errors.Add(new DataError(src, $"{at}: 칸막이는 실내 안의 곧은 선 [x0, y0, x1, y1]이어야 합니다"));
                foreach (var d in b.Doors)
                {
                    if (d == null || d.Length != 2) { errors.Add(new DataError(src, $"{at}: 문은 [x, y]")); continue; }
                    var t = Tile.From(d);
                    if (b.IsInterior(t) && b.IsPartition(t)) // 방 사이 문: 칸막이 양옆이 걸을 수 있다
                    {
                        int px = b.OnVerticalPartition(t) ? 1 : 0, py = 1 - px;
                        if (!grid.IsWalkable(new Tile(t.X + px, t.Y + py)) || !grid.IsWalkable(new Tile(t.X - px, t.Y - py)))
                            errors.Add(new DataError(src, $"{at}: 방 사이 문 ({t.X},{t.Y})의 양옆이 걸을 수 있어야 합니다"));
                        continue;
                    }
                    bool corner = (t.X == b.Rect[0] || t.X == b.Rect[0] + b.Rect[2] - 1) && (t.Y == b.Rect[1] || t.Y == b.Rect[1] + b.Rect[3] - 1);
                    if (!b.IsBorder(t) || corner) { errors.Add(new DataError(src, $"{at}: 문 ({t.X},{t.Y})은 모서리가 아닌 테두리 칸이나 칸막이 칸이어야 합니다")); continue; }
                    int nx = t.X == b.Rect[0] ? -1 : t.X == b.Rect[0] + b.Rect[2] - 1 ? 1 : 0;
                    int ny = nx != 0 ? 0 : t.Y == b.Rect[1] ? -1 : 1;
                    if (!grid.IsWalkable(new Tile(t.X + nx, t.Y + ny)) || !grid.IsWalkable(new Tile(t.X - nx, t.Y - ny)))
                        errors.Add(new DataError(src, $"{at}: 문 ({t.X},{t.Y})의 바로 바깥·안 칸이 걸을 수 있어야 합니다"));
                }
                if (b.Place != null && map.Workplaces.TryGetValue(b.Place, out var points))
                    foreach (var p in points.Where(p => p != null && p.Length == 2 && !b.IsRoom(Tile.From(p))))
                        errors.Add(new DataError(src, $"{at}: 작업장 좌표 ({p[0]},{p[1]})가 실내가 아닙니다"));
                foreach (var f in map.Furniture.Where(f => f.Place == b.Place && f.Pos != null && f.Pos.Length == 2 && !b.IsRoom(Tile.From(f.Pos))))
                    errors.Add(new DataError(src, $"{at}: 가구 '{f.Type}' ({f.Pos[0]},{f.Pos[1]})가 실내가 아닙니다"));
            }
        }

        // ---------- 도구·기준점 (09 9.18.11) ----------

        static void ValidateTools(GameData data, List<DataError> errors)
        {
            const string src = "tools.json";
            var tools = data.Tools ?? new ToolsDef();
            if (tools.ReferenceHeight <= 0) errors.Add(new DataError(src, "referenceHeight는 양수"));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in tools.Tools)
            {
                string at = $"도구 '{t.Id}'";
                if (string.IsNullOrEmpty(t.Id) || !ids.Add(t.Id)) errors.Add(new DataError(src, $"{at}: id가 비었거나 중복입니다"));
                if (t.Length <= 0) errors.Add(new DataError(src, $"{at}: length는 양수"));
                if (t.Angles.Count != 0 && t.Angles.Count != 3) errors.Add(new DataError(src, $"{at}: angles는 0개(그림 없음) 또는 3개(위·앞·앞 아래)"));
                foreach (var a in t.Angles)
                    if (string.IsNullOrEmpty(a.Sprite) || a.Grip == null || a.Grip.Length != 2)
                        errors.Add(new DataError(src, $"{at}: 각도마다 sprite와 grip [x, y]가 필요합니다"));
            }
            if (ids.Contains(ToolSlots.Weapon)) errors.Add(new DataError(src, $"'{ToolSlots.Weapon}'은 동작의 특별 값이라 도구 ID로 쓸 수 없습니다"));

            if (data.Weapons != null)
                foreach (var w in data.Weapons.Weapons)
                {
                    if (!WeaponVerbs.All.Contains(w.Verb ?? "")) errors.Add(new DataError("weapons.json", $"무기 '{w.Id}': verb '{w.Verb}'는 swing·thrust·shoot 중 하나"));
                    if (data.Tools != null && tools.Tools.Count > 0 && w.Id != data.Weapons.DefaultWeapon && !ids.Contains(w.Id ?? ""))
                        errors.Add(new DataError(src, $"무기 '{w.Id}'의 손 그림 항목이 없습니다"));
                }
            if (data.Motions != null)
                foreach (var m in data.Motions.Motions.Where(m => m.Tool != null && m.Tool != ToolSlots.Weapon && !ids.Contains(m.Tool)))
                    errors.Add(new DataError("motions.json", $"동작 '{m.Id}': tool '{m.Tool}'가 tools.json에 없습니다"));

            int cw = data.Balance?.World3d?.Residents?.CellW ?? 32, ch = data.Balance?.World3d?.Residents?.CellH ?? 48;
            int columns = data.Balance?.World3d?.Residents?.Columns ?? 8;
            foreach (var kv in data.Anchors.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                string asrc = $"anchors/{kv.Key}.json";
                if (!data.Archetypes.Any(a => a.Id == kv.Key)) errors.Add(new DataError(asrc, $"원형 '{kv.Key}'가 archetypes.json에 없습니다"));
                foreach (var sheet in kv.Value.Sheets.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    if (data.Motions == null || !data.Motions.Sheets.TryGetValue(sheet.Key, out var sd))
                    {
                        errors.Add(new DataError(asrc, $"시트 '{sheet.Key}'가 motions.json에 없습니다"));
                        continue;
                    }
                    var cells = new HashSet<(int, int)>();
                    foreach (var a in sheet.Value)
                    {
                        string at = $"{sheet.Key} ({a.Row},{a.Col})";
                        if (a.Row < 0 || a.Row >= sd.Rows || a.Col < 0 || a.Col >= columns) errors.Add(new DataError(asrc, $"{at}: 칸이 시트 밖입니다"));
                        if (!cells.Add((a.Row, a.Col))) errors.Add(new DataError(asrc, $"{at}: 같은 칸이 두 번 있습니다"));
                        if (a.Angle < 0 || a.Angle > 2) errors.Add(new DataError(asrc, $"{at}: angle은 0·1·2"));
                        bool handOk = a.Hand != null && a.Hand.Length == 2 && a.Hand[0] >= 0 && a.Hand[1] >= 0 && a.Hand[0] < cw && a.Hand[1] < ch;
                        if (!handOk) errors.Add(new DataError(asrc, $"{at}: hand는 칸({cw}×{ch}) 안의 [x, y]"));
                        var f = a.Fist;
                        bool fistOk = f != null && f.Length == 4 && f[0] >= 0 && f[1] >= 0 && f[2] > 0 && f[3] > 0 && f[0] + f[2] <= cw && f[1] + f[3] <= ch;
                        if (!fistOk) errors.Add(new DataError(asrc, $"{at}: fist는 칸 안의 [x, y, w, h]"));
                        else if (handOk && (a.Hand[0] < f[0] || a.Hand[1] < f[1] || a.Hand[0] >= f[0] + f[2] || a.Hand[1] >= f[1] + f[3]))
                            errors.Add(new DataError(asrc, $"{at}: fist가 hand를 품어야 합니다"));
                    }
                }
            }
        }

        // ---------- 주민 동작 (09 9.18) ----------

        static void ValidateMotions(GameData data, List<DataError> errors)
        {
            var m = data.Motions;
            if (m == null) return;
            const string src = "motions.json";
            int columns = data.Balance?.World3d?.Residents?.Columns ?? 8;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in m.Motions)
            {
                if (string.IsNullOrEmpty(d.Id)) { errors.Add(new DataError(src, "동작 id가 비어 있습니다")); continue; }
                if (!ids.Add(d.Id)) errors.Add(new DataError(src, $"동작 '{d.Id}'가 중복입니다"));
            }

            foreach (var d in m.Motions.Where(d => !string.IsNullOrEmpty(d.Id)))
            {
                string at = $"동작 '{d.Id}'";
                if (!MotionHolds.All.Contains(d.Holds)) errors.Add(new DataError(src, $"{at}: holds '{d.Holds}'는 none·tool·weapon 중 하나"));
                if (d.FpsMul <= 0f || d.Jitter < 0f) errors.Add(new DataError(src, $"{at}: fpsMul은 양수, jitter는 0 이상"));
                if (d.Like != null)
                {
                    var like = m.Motion(d.Like);
                    if (like == null) errors.Add(new DataError(src, $"{at}: like '{d.Like}'가 없습니다"));
                    else if (like.Like != null) errors.Add(new DataError(src, $"{at}: like '{d.Like}'는 그림이 있는 동작이어야 합니다"));
                    if (d.Front != null || d.Back != null || d.Sheet != null) errors.Add(new DataError(src, $"{at}: like 동작은 sheet·front·back을 두지 않습니다"));
                }
                else
                {
                    if (d.Sheet == null || !m.Sheets.TryGetValue(d.Sheet, out var sheet))
                        errors.Add(new DataError(src, $"{at}: 시트 '{d.Sheet}'가 없습니다"));
                    else
                    {
                        if (d.Front == null) errors.Add(new DataError(src, $"{at}: front가 없습니다"));
                        foreach (var c in new[] { d.Front, d.Back }.Where(c => c != null))
                            if (c.Row < 0 || c.Row >= sheet.Rows || c.Col < 0 || c.Col + d.Frames > columns)
                                errors.Add(new DataError(src, $"{at}: 칸 (줄 {c.Row}, 칸 {c.Col}~{c.Col + d.Frames - 1})이 시트 '{d.Sheet}'({sheet.Rows}줄 × {columns}칸) 밖입니다"));
                    }
                    if (d.Frames <= 0 || d.Fps <= 0f) errors.Add(new DataError(src, $"{at}: frames·fps는 양수"));
                }
                if (d.HitFrame >= 0 && (d.Loop || d.HitFrame >= Math.Max(1, d.Frames)))
                    errors.Add(new DataError(src, $"{at}: hitFrame은 1회 동작의 칸 안이어야 합니다"));
                if (d.Fallback == null)
                {
                    if (d.Id != m.Defaults.Idle) errors.Add(new DataError(src, $"{at}: fallback이 없습니다(끝은 '{m.Defaults.Idle}')"));
                }
                else if (!ids.Contains(d.Fallback)) errors.Add(new DataError(src, $"{at}: fallback '{d.Fallback}'가 없습니다"));
                else
                {
                    var seen = new HashSet<string>(StringComparer.Ordinal) { d.Id };
                    for (var cur = m.Motion(d.Fallback); cur != null; cur = m.Motion(cur.Fallback))
                    {
                        if (!seen.Add(cur.Id)) { errors.Add(new DataError(src, $"{at}: fallback이 순환합니다")); break; }
                        if (cur.Fallback == null && cur.Id != m.Defaults.Idle) { errors.Add(new DataError(src, $"{at}: fallback이 '{m.Defaults.Idle}'에 닿지 않습니다")); break; }
                    }
                }
            }

            foreach (var kv in m.Sheets.OrderBy(k => k.Key, StringComparer.Ordinal))
                if (string.IsNullOrEmpty(kv.Value.Suffix) || kv.Value.Rows <= 0)
                    errors.Add(new DataError(src, $"시트 '{kv.Key}': suffix가 있고 rows는 양수"));
            if (m.InjuredWalkFrom < 1) errors.Add(new DataError(src, "injuredWalkFrom은 1 이상(경상)"));

            void Ref(string file, string where, string id)
            {
                if (id != null && !ids.Contains(id)) errors.Add(new DataError(file, $"{where}: 동작 '{id}'가 motions.json에 없습니다"));
            }
            var df = m.Defaults;
            if (m.Motions.Count > 0) // 동작이 하나도 없으면(손으로 만든 시험 데이터) 기본 동작은 보지 않는다
                foreach (var (name, id) in new[] { ("idle", df.Idle), ("walk", df.Walk), ("injuredWalk", df.InjuredWalk), ("down", df.Down), ("lying", df.Lying), ("hurt", df.Hurt) })
                    Ref(src, "defaults." + name, id ?? "");
            foreach (var kv in m.Forced.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (!ForcedMotionKeys.All.Contains(kv.Key)) errors.Add(new DataError(src, $"forced: 알 수 없는 강제 행동 '{kv.Key}'"));
                Ref(src, $"forced.{kv.Key}.move", kv.Value.Move);
                Ref(src, $"forced.{kv.Key}.stay", kv.Value.Stay);
            }
            foreach (var kv in m.EmotionIdles.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (!EmotionIds.All.Contains(kv.Key)) errors.Add(new DataError(src, $"emotionIdles: 알 수 없는 감정 '{kv.Key}'"));
                Ref(src, $"emotionIdles.{kv.Key}", kv.Value);
            }

            foreach (var j in data.Jobs)
            {
                Ref("jobs.json", $"직무 '{j.Id}' workMotion", j.WorkMotion);
                Ref("jobs.json", $"직무 '{j.Id}' siteMotion", j.SiteMotion);
                Ref("jobs.json", $"직무 '{j.Id}' siteMoveMotion", j.SiteMoveMotion);
            }
            foreach (var s in data.Skills) Ref("skills.json", $"기술 '{s.Id}' trainMotion", s.TrainMotion);
            foreach (var t in data.Traits) Ref("traits.json", $"특성 '{t.Id}' gait", t.Gait);
            foreach (var x in data.Interactions)
            {
                Ref("interactions.json", $"상호작용 '{x.Id}' motion", x.Motion);
                Ref("interactions.json", $"상호작용 '{x.Id}' targetMotion", x.TargetMotion);
            }
            foreach (var a in data.Actions)
            {
                Ref("actions.json", $"행동 '{a.Id}' motion", a.Motion);
                Ref("actions.json", $"행동 '{a.Id}' moveMotion", a.MoveMotion);
                if (a.MotionFrom != null && !MotionSources.All.Contains(a.MotionFrom))
                    errors.Add(new DataError("actions.json", $"행동 '{a.Id}': motionFrom '{a.MotionFrom}'는 job·trainSkill 중 하나"));
            }
        }

        // ---------- 대사 (05 5.9) ----------

        static void ValidateLines(GameData data, List<DataError> errors)
        {
            const string src = "lines";
            var vocabulary = Dsl.DslVocabulary.ForLines(data);
            var races = new HashSet<string>(data.Races.Select(r => r.Id));
            var keys = new HashSet<string>(data.Interactions.SelectMany(x => new[] { LineKeys.For(x.Id, true), LineKeys.For(x.Id, false) }));
            var ids = new HashSet<string>();
            if (data.Balance?.Bubbles != null && (data.Balance.Bubbles.MaxVisible <= 0 || data.Balance.Bubbles.Seconds <= 0f))
                errors.Add(new DataError("balance.json", "bubbles: maxVisible·seconds는 양수"));
            if (data.Balance?.PlaceholderArt != null) // 종족 얼굴 (09 9.8 W6 종족 얼굴)
                foreach (var key in data.Balance.PlaceholderArt.Races.Keys.Where(k => !races.Contains(k)).OrderBy(k => k, System.StringComparer.Ordinal))
                    errors.Add(new DataError("balance.json", $"placeholderArt.races: 알 수 없는 종족 '{key}'"));
            if (data.Balance?.Bubbles != null)
            {
                var bubbles = data.Balance.Bubbles;
                if (bubbles.LineChars <= 0 || bubbles.MaxLines <= 0)
                    errors.Add(new DataError("balance.json", "bubbles: lineChars·maxLines는 양수"));
                if (bubbles.SpreadMax < 0f || bubbles.EdgeMargin < 0f || bubbles.StackWeight <= 0f)
                    errors.Add(new DataError("balance.json", "bubbles: spreadMax·edgeMargin은 0 이상, stackWeight는 양수"));
                var interactionIds = new HashSet<string>(data.Interactions.Select(x => x.Id));
                foreach (var key in bubbles.Icons.Keys.Where(k => !interactionIds.Contains(k)).OrderBy(k => k, System.StringComparer.Ordinal))
                    errors.Add(new DataError("balance.json", $"bubbles.icons: 알 수 없는 상호작용 '{key}'"));
            }
            if (data.Languages.ContainsKey(GameData.DefaultLanguage))
                foreach (var interaction in data.Interactions.Where(x => x.TopicTextKey != null && !data.Strings.Has(x.TopicTextKey)))
                    errors.Add(new DataError(src, $"{interaction.Id}: 화제 문구 키 '{interaction.TopicTextKey}'가 없습니다"));
            foreach (var bad in data.Interactions.Where(x => x.Emotion != null && !EmotionIds.All.Contains(x.Emotion)))
                errors.Add(new DataError("interactions.json", $"{bad.Id}: 알 수 없는 emotion '{bad.Emotion}'"));
            foreach (var bad in data.MoodFactors.Where(x => x.Emotion != null && !EmotionIds.All.Contains(x.Emotion)))
                errors.Add(new DataError("moodFactors.json", $"{bad.Id}: 알 수 없는 emotion '{bad.Emotion}'"));
            ValidateWeapons(data, errors);
            ValidateMotives(data, errors);
            var memoryIds = new HashSet<string>();
            foreach (var m in data.Memories)
            {
                if (!memoryIds.Add(m.Id ?? "")) errors.Add(new DataError("memories.json", $"기억 '{m.Id}'가 중복됩니다"));
                if (m.Emotion < -100 || m.Emotion > 100 || m.Strength <= 0f || m.Strength > 100f)
                    errors.Add(new DataError("memories.json", $"{m.Id}: emotion은 -100~100, strength는 0~100"));
            }
            foreach (var x in data.Interactions)
                foreach (var e in x.Success.Concat(x.Failure).Where(e => e.Memory != null && !memoryIds.Contains(e.Memory)))
                    errors.Add(new DataError("interactions.json", $"{x.Id}: 기억 '{e.Memory}'가 없습니다"));
            var memLabels = data.Balance?.Memory?.FriendLabels;
            if (memLabels != null && data.Balance.Relations != null)
                foreach (var l in memLabels.Where(l => data.Balance.Relations.Labels.All(x => x.Id != l)))
                    errors.Add(new DataError("balance.json", $"memory.friendLabels: 관계 라벨 '{l}'가 없습니다"));
            var hostileLabels = data.Balance?.Lord?.HostileLabels; // 사이가 나쁜 쌍 (24.5, 24.15)
            if (hostileLabels != null && data.Balance.Relations != null)
                foreach (var l in hostileLabels.Where(l => data.Balance.Relations.Labels.All(x => x.Id != l)))
                    errors.Add(new DataError("balance.json", $"lord.hostileLabels: 관계 라벨 '{l}'가 없습니다"));
            ValidateHudLord(data, errors);
            ValidateLeverAll(data, errors);
            ValidateRelationMoods(data, errors);
            ValidateEnemies(data, errors);
            ValidateCampaigns(data, errors);
            ValidateStorylets(data, errors);
            ValidateTraitRules(data, errors);
            var fame = data.Balance?.Fame;
            if (fame != null)
            {
                if (!(fame.Known < fame.Renowned && fame.Renowned < fame.Legend) || fame.PerKill < 0f)
                    errors.Add(new DataError("balance.json", "fame: known < renowned < legend, perKill은 0 이상"));
                foreach (var s in fame.Sources.Where(s => string.IsNullOrEmpty(s.Fact) || (s.Who != FameWho.Actors && s.Who != FameWho.Survivors && s.Who != FameWho.First)))
                    errors.Add(new DataError("balance.json", $"fame.sources '{s.Fact}': fact가 필요하고 who는 actors·survivors·first 중 하나"));
            }
            var h = data.Heroes;
            if (h != null && (h.CapableStatTotal <= 0 || h.CapableFieldSkill <= 0 || h.SoloDefense.MinSquad < 2 || h.SoloDefense.MinKills < 1 || h.Fields.All(f => f.Id != h.SoloDefense.Field)))
                errors.Add(new DataError("heroes.json", "capableStatTotal·capableFieldSkill은 양수, soloDefense.minSquad ≥ 2, minKills ≥ 1, field는 있는 분야"));
            var battle = data.Balance?.Battle;
            if (battle != null && (battle.StepSeconds <= 0f || battle.UnitRadius <= 0f || battle.SpeedBase <= 0f || battle.SeparationPasses < 0))
                errors.Add(new DataError("balance.json", "battle: stepSeconds·unitRadius·speedBase는 양수, separationPasses는 0 이상"));
            foreach (var job in data.Jobs.Where(j => j.DefaultZone != null))
                foreach (var map in data.Maps.Where(m => m.Zones.Find(z => z.Id == job.DefaultZone) == null))
                    errors.Add(new DataError("jobs.json", $"{job.Id}: defaultZone '{job.DefaultZone}'가 맵 {map.Id}에 없습니다"));
            var dec = data.Balance?.Decisions;
            if (dec != null && data.MoodFactors.Count > 0)
                foreach (var id in new[] { dec.LikedMood, dec.DislikedMood }.Where(id => id != null && data.MoodFactors.All(m => m.Id != id)))
                    errors.Add(new DataError("balance.json", $"decisions: 기분 요인 '{id}'가 없습니다"));
            var orders = data.Balance?.Battle?.Orders;
            if (orders != null)
            {
                foreach (var set in orders.Engagements.Concat(orders.Emergencies))
                {
                    foreach (var k in set.Compliant.Where(k => !BattleExecKinds.All.Contains(k)))
                        errors.Add(new DataError("balance.json", $"battle.orders.{set.Id}: 실행 종류 '{k}'가 없습니다"));
                    foreach (var a in set.ScoreBonus.Keys.Where(a => data.Actions.Find(x => x.Id == a) == null))
                        errors.Add(new DataError("balance.json", $"battle.orders.{set.Id}: 행동 '{a}'가 없습니다"));
                }
                foreach (var k in orders.MoveCompliant.Where(k => !BattleExecKinds.All.Contains(k)))
                    errors.Add(new DataError("balance.json", $"battle.orders.moveCompliant: 실행 종류 '{k}'가 없습니다"));
                if (orders.Engagement(orders.DefaultEngagement) == null)
                    errors.Add(new DataError("balance.json", $"battle.orders.defaultEngagement '{orders.DefaultEngagement}'가 engagements에 없습니다"));
                if (orders.CommandPoints < 0) errors.Add(new DataError("balance.json", "battle.orders.commandPoints는 0 이상"));
            }
            var loot = data.Balance?.Battle?.Loot;
            if (loot != null)
            {
                foreach (var f in loot.Facilities)
                {
                    foreach (var map in data.Maps.Where(m => !m.Workplaces.ContainsKey(f.Id)))
                        errors.Add(new DataError("balance.json", $"battle.loot: 시설 '{f.Id}'가 맵 {map.Id}에 없습니다"));
                    foreach (var key in f.Stocks)
                    {
                        var parts = key.Split(':');
                        bool ok = parts.Length == 2 && ((parts[0] == "market" && ItemIds.All.Contains(parts[1]))
                                                       || (parts[0] == "stockpile" && (parts[1] == ItemIds.Food || parts[1] == ItemIds.Material)));
                        if (!ok) errors.Add(new DataError("balance.json", $"battle.loot.{f.Id}: 재고 키 '{key}'가 올바르지 않습니다"));
                    }
                }
                if (loot.Fraction <= 0f || loot.WaveCap <= 0f || loot.WaveCap > 1f || loot.DamageAfter <= 0 || loot.Seconds <= 0f)
                    errors.Add(new DataError("balance.json", "battle.loot: fraction·seconds·damageAfter는 양수, waveCap은 0~1"));
            }
            var fear = data.Balance?.Battle?.Fear;
            if (fear != null && data.Balance.Relations != null)
            {
                var labels = new HashSet<string>(data.Balance.Relations.Labels.Select(l => l.Id));
                foreach (var l in fear.AllyDownByLabel.Keys.Concat(fear.FriendLabels).Where(l => !labels.Contains(l)))
                    errors.Add(new DataError("balance.json", $"battle.fear: 관계 라벨 '{l}'가 없습니다"));
                if (fear.Stages == null || fear.Stages.Length != 3 || fear.Stages[0] >= fear.Stages[1] || fear.Stages[1] >= fear.Stages[2])
                    errors.Add(new DataError("balance.json", "battle.fear.stages는 오름차순 3개"));
            }
            if (data.Balance?.Feed != null && (data.Balance.Feed.MaxItems <= 0 || data.Balance.Feed.MinImportance < 0))
                errors.Add(new DataError("balance.json", "feed: maxItems는 양수, minImportance는 0 이상"));
            if (data.Balance?.Lines != null && data.Balance.Lines.RepeatWindowHours < 0f)
                errors.Add(new DataError("balance.json", "lines.repeatWindowHours는 0 이상"));

            foreach (var set in data.LineSets)
            {
                string at = set.Id ?? "(id 없음)";
                if (string.IsNullOrEmpty(set.Id) || set.Id.Contains(".")) errors.Add(new DataError(src, $"{at}: id가 없거나 '.'을 포함합니다"));
                else if (!ids.Add(set.Id)) errors.Add(new DataError(src, $"대사 항목 ID '{set.Id}'가 중복됩니다"));
                if (set.Key == null || !keys.Contains(set.Key)) errors.Add(new DataError(src, $"{at}: key '{set.Key}'는 상호작용 결과(ID 또는 ID.fail)가 아닙니다"));
                if (set.Lines.Count == 0 || set.Lines.Any(string.IsNullOrWhiteSpace)) errors.Add(new DataError(src, $"{at}: 빈 문장 없이 문장이 하나 이상 있어야 합니다"));

                var parsed = new List<Dsl.DslExpr>();
                bool ok = set.Lines.All(line => (line?.Contains(LineSetDef.TopicSlot) == true) == set.RequiresTopic);
                if (!ok) errors.Add(new DataError(src, $"{at}: 모든 문장의 화제 자리표시자가 requiresTopic과 맞아야 합니다"));
                foreach (var condition in set.Conditions)
                {
                    try
                    {
                        var expr = Dsl.DslParser.Parse(condition);
                        var problems = vocabulary.CheckCondition(expr);
                        foreach (var r in RaceLiterals(expr).Where(r => !races.Contains(r))) problems.Add($"종족 '{r}'가 없습니다");
                        foreach (var p in problems) errors.Add(new DataError(src, $"{at}: 조건 \"{condition}\": {p}"));
                        if (problems.Count == 0) parsed.Add(expr); else ok = false;
                    }
                    catch (Dsl.DslParseException e)
                    {
                        errors.Add(new DataError(src, $"{at}: 조건 \"{condition}\": {e.Message}"));
                        ok = false;
                    }
                }
                set.ParsedConditions = ok ? parsed : null;
            }
        }

        /// <summary>`*.race`와 ==/!= 로 비교하는 문자열 리터럴.</summary>
        static IEnumerable<string> RaceLiterals(Dsl.DslExpr e)
        {
            switch (e)
            {
                case Dsl.DslBinary b:
                    if (b.Op == Dsl.DslOp.Eq || b.Op == Dsl.DslOp.Ne)
                    {
                        if (IsRace(b.Left) && b.Right is Dsl.DslLiteral rl && rl.Kind == Dsl.DslKind.String) yield return rl.Text;
                        if (IsRace(b.Right) && b.Left is Dsl.DslLiteral ll && ll.Kind == Dsl.DslKind.String) yield return ll.Text;
                    }
                    foreach (var x in RaceLiterals(b.Left)) yield return x;
                    foreach (var x in RaceLiterals(b.Right)) yield return x;
                    break;
                case Dsl.DslNot n:
                    foreach (var x in RaceLiterals(n.Operand)) yield return x;
                    break;
            }
        }

        static bool IsRace(Dsl.DslExpr e) => e is Dsl.DslPath p && p.Segments.Count == 2 && p.Segments[1] == "race";

        // ---------- 상호작용 (05 5.3) ----------

        static void ValidateInteractions(GameData data, List<DataError> errors)
        {
            const string src = "interactions.json";
            var ids = new HashSet<string>();
            var moods = new HashSet<string>(data.MoodFactors.Select(m => m.Id));
            var traits = new HashSet<string>(data.Traits.Select(t => t.Id));
            var vocabulary = Dsl.DslVocabulary.ForInteractions(data);

            Dsl.DslExpr Parse(string where, string condition)
            {
                if (condition == null) return null;
                try
                {
                    var expr = Dsl.DslParser.Parse(condition);
                    var problems = vocabulary.CheckCondition(expr);
                    foreach (var p in problems) errors.Add(new DataError(src, $"{where}: 조건 \"{condition}\": {p}"));
                    return problems.Count == 0 ? expr : null;
                }
                catch (Dsl.DslParseException e)
                {
                    errors.Add(new DataError(src, $"{where}: 조건 \"{condition}\": {e.Message}"));
                    return null;
                }
            }

            void Traits(string where, Dictionary<string, float> m)
            {
                foreach (var key in m.Keys.Where(k => !traits.Contains(k))) errors.Add(new DataError(src, $"{where}: 특성 '{key}'가 없습니다"));
            }

            foreach (var x in data.Interactions)
            {
                string at = x.Id ?? "(id 없음)";
                if (!ids.Add(x.Id ?? "")) errors.Add(new DataError(src, $"상호작용 ID '{x.Id}'가 중복됩니다"));
                if (x.Importance < 1 || x.Importance > 5) errors.Add(new DataError(src, $"{at}: importance는 1~5"));
                if (x.DurationMinutes <= 0) errors.Add(new DataError(src, $"{at}: durationMinutes는 양수"));
                if (x.CooldownHours < 0f) errors.Add(new DataError(src, $"{at}: cooldownHours는 0 이상"));
                if (x.CalmHours < 0f || x.OffenseRequiredHours < 0f)
                    errors.Add(new DataError(src, $"{at}: calmHours와 offenseRequiredHours는 0 이상"));
                if (x.SuccessChance.HasValue && (x.SuccessChance < 0f || x.SuccessChance > 1f)) errors.Add(new DataError(src, $"{at}: successChance는 0~1"));
                if (x.Selectable && (x.Tendency == null || x.Tendency.Base < 0f)) errors.Add(new DataError(src, $"{at}: 고를 수 있는 상호작용은 0 이상의 tendency.base가 필요합니다"));
                // occasionOnly는 차려진 자리의 추첨에만 드는 종류다. selectable:false(어떤 추첨에도 들지 않음)와 함께 켤 수 없다 (24.5, 05 5.3)
                if (x.OccasionOnly && !x.Selectable) errors.Add(new DataError(src, $"{at}: occasionOnly와 selectable:false를 함께 켤 수 없습니다"));
                if (x.Tendency != null) Traits($"{at} tendency", x.Tendency.TraitMultipliers);
                Traits($"{at} targetTraitChance", x.TargetTraitChance);
                x.ParsedCondition = Parse(at, x.Condition);

                foreach (var (list, name) in new[] { (x.Success, "success"), (x.Failure, "failure") })
                    for (int i = 0; i < list.Count; i++)
                    {
                        var f = list[i];
                        string where = $"{at} {name}[{i}]";
                        if (!EffectWho.All.Contains(f.Who ?? "")) errors.Add(new DataError(src, $"{where}: who '{f.Who}'가 없습니다"));
                        int kinds = (f.Axis != null ? 1 : 0) + (f.MoodFactor != null ? 1 : 0) + (f.Stress.HasValue ? 1 : 0) + (f.Need != null ? 1 : 0) + (f.Memory != null ? 1 : 0) + (f.Injury != null ? 1 : 0);
                        if (kinds != 1) errors.Add(new DataError(src, $"{where}: axis·moodFactor·stress·need·memory·injury 중 정확히 하나여야 합니다"));
                        if (f.Injury != null && !InjuryIds.All.Contains(f.Injury)) errors.Add(new DataError(src, $"{where}: 부상 단계 '{f.Injury}'가 없습니다"));
                        if (f.Chance.HasValue && (f.Chance < 0f || f.Chance > 1f)) errors.Add(new DataError(src, $"{where}: chance는 0~1"));
                        if (f.Axis != null && !RelationAxes.All.Contains(f.Axis)) errors.Add(new DataError(src, $"{where}: 축 '{f.Axis}'가 없습니다"));
                        if (f.MoodFactor != null && !moods.Contains(f.MoodFactor)) errors.Add(new DataError(src, $"{where}: 기분 요인 '{f.MoodFactor}'가 없습니다"));
                        if (f.Need != null && !NeedIds.All.Contains(f.Need)) errors.Add(new DataError(src, $"{where}: 욕구 '{f.Need}'가 없습니다"));
                        Traits(where, f.TraitMultipliers);
                    }

                if (x.Escalate != null)
                {
                    var to = data.Interaction(x.Escalate.To ?? "");
                    if (to == null) errors.Add(new DataError(src, $"{at}: escalate.to '{x.Escalate.To}'가 없습니다"));
                    if (x.Escalate.Chance < 0f || x.Escalate.Chance > 1f) errors.Add(new DataError(src, $"{at}: escalate.chance는 0~1"));
                    if (x.Escalate.PreviousFailureHours < 0f)
                        errors.Add(new DataError(src, $"{at}: escalate.previousFailureHours는 0 이상"));
                    Traits($"{at} escalate", x.Escalate.TraitMultipliers);
                    x.Escalate.ParsedCondition = Parse($"{at} escalate", x.Escalate.Condition);
                }
            }

            if (data.Interactions.Count > 0)
                foreach (var id in InteractionIds.Required.Where(id => data.Interactions.All(x => x.Id != id)))
                    errors.Add(new DataError("interactions.json", $"수동 상호작용(05 5.4)이 쓰는 '{id}'가 없습니다"));

            var pb = data.Balance?.Passive;
            if (pb != null)
            {
                bool chance(float v) => v >= 0f && v <= 1f;
                if (!chance(pb.ChatChance) || !chance(pb.TeachChance) || !chance(pb.FrictionChance)
                    || pb.ChatChance + pb.TeachChance + pb.FrictionChance > 1f)
                    errors.Add(new DataError("balance.json", "passive: 잡담·가르침·마찰 확률은 0~1이고 합이 1 이하"));
                if (pb.TeachSkillGap <= 0 || pb.CollaborationBadPenalty < 0f || pb.CollaborationMin <= 0f || pb.CollaborationMin > 1f || pb.CollaborationMax < 1f)
                    errors.Add(new DataError("balance.json", "passive: teachSkillGap은 양수, collaborationBadPenalty ≥ 0, 0 < collaborationMin ≤ 1 ≤ collaborationMax"));
                // 함께 먹는 자리 (05 5.4, 2026-12-05)
                if (!chance(pb.MealTalkChance) || !chance(pb.MealFrictionChance))
                    errors.Add(new DataError("balance.json", "passive: mealTalkChance·mealFrictionChance는 0~1"));
                if (pb.MealTalkInteraction != null && data.Interactions.Count > 0)
                {
                    var meal = data.Interactions.FirstOrDefault(x => x.Id == pb.MealTalkInteraction);
                    if (meal == null)
                        errors.Add(new DataError("balance.json", $"passive.mealTalkInteraction: '{pb.MealTalkInteraction}' 상호작용이 없습니다"));
                    else if (meal.Selectable)
                        errors.Add(new DataError("balance.json", $"passive.mealTalkInteraction: '{meal.Id}'는 selectable:false여야 합니다(L7 뽑기 밖)"));
                }
                foreach (var act in (pb.MealActivities ?? new List<string>()).Where(a => !ActivityIds.All.Contains(a)))
                    errors.Add(new DataError("balance.json", $"passive.mealActivities: '{act}'는 Activity가 아닙니다"));
                var sk = data.Balance.Skills; // 기술 경험치 (03 3.8 구현 규칙)
                if (sk.XpPerLevelStep <= 0f || sk.MaxLevel <= 0 || sk.InterestFactors == null || sk.InterestFactors.Length < 3 || sk.TeacherMultiplier < 1f)
                    errors.Add(new DataError("balance.json", "skills: xpPerLevelStep·maxLevel은 양수, interestFactors 3개(없음·흥미·열정), teacherMultiplier ≥ 1"));
            }

            var ib = data.Balance?.Interactions;
            if (ib != null)
            {
                foreach (var act in ib.InterruptibleActivities.Where(a => !ActivityIds.All.Contains(a)))
                    errors.Add(new DataError("balance.json", $"interactions.interruptibleActivities: '{act}'는 Activity가 아닙니다"));
                if (ib.DailyPairCap <= 0 || ib.ApproachDistance <= 0f || ib.TargetRange <= 0f || ib.SuccessMin > ib.SuccessMax)
                    errors.Add(new DataError("balance.json", "interactions: 하루 상한·접근 거리·대상 범위는 양수, successMin ≤ successMax"));
            }
        }

        // ---------- 경제 (13) ----------

        static void ValidateEconomy(GameData data, List<DataError> errors)
        {
            const string src = "economy.json";
            var e = data.Economy;
            var cropIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var crop in e.Crops ?? new List<CropDef>())
                if (crop == null || string.IsNullOrWhiteSpace(crop.Id) || !cropIds.Add(crop.Id) ||
                    crop.PlantFromDay < 1 || crop.PlantThroughDay < crop.PlantFromDay ||
                    crop.LastGrowingDay < crop.PlantThroughDay || crop.GrowthMinutes < 1 || crop.MoistMinutes < 1 ||
                    crop.Yield < 1 || crop.StartSeeds < 0 || crop.ReturnSeeds < 1)
                    errors.Add(new DataError(src, "crops: expected unique crop IDs, valid season windows, growth, moisture, yield and seed stock"));
            if (e.TreeClearMaterial < 0 || e.RockClearMaterial < 0)
                errors.Add(new DataError(src, "treeClearMaterial 및 rockClearMaterial은 0 이상이어야 합니다"));
            if (e.OutdoorGathering is OutdoorGatheringDef outdoor && (outdoor.ChopMinutes <= 0 || outdoor.MineMinutes <= 0 || outdoor.ContractDistancePerSilver <= 0))
                errors.Add(new DataError(src, "outdoorGathering 작업 시간은 양수여야 합니다"));
            if (e.OutdoorGathering is OutdoorGatheringDef fruit &&
                (fruit.FruitMinutes < 0 || fruit.FruitYield < 0 || fruit.FruitTreeEvery < 0 || fruit.FruitMarketTarget < 0 ||
                 (fruit.FruitTreeEvery > 0 && (fruit.FruitMinutes <= 0 || fruit.FruitYield <= 0))))
                errors.Add(new DataError(src, "outdoorGathering: invalid fruit gathering configuration"));
            if (e.TimberSearch is TimberSearchDef search &&
                (search.Minutes <= 0 || !(search.Chance >= 0f && search.Chance <= 1f) || search.FoodBonus <= 0 || search.MaterialBonus <= 0))
                errors.Add(new DataError(src, "timberSearch의 시간·용량 보너스는 양수, 확률은 0~1이어야 합니다"));
            if (e.TimberSearch?.Herbs is HerbSearchDef herbs)
            {
                if (herbs.Minutes <= 0 || herbs.Capacity <= 0 || !(herbs.Chance >= 0f && herbs.Chance <= 1f) ||
                    !(herbs.TreatmentFactor > 0f && herbs.TreatmentFactor < 1f) || herbs.Sites == null || herbs.Sites.Count == 0)
                    errors.Add(new DataError(src, "timberSearch.herbs의 시간·재고·확률·치료 배율·장소를 확인하세요"));
                else foreach (var site in herbs.Sites)
                {
                    var map = data.Map(site.Key);
                    if (map?.Grid == null || site.Value == null || site.Value.Count == 0 ||
                        site.Value.Any(p => p?.Length != 2 || !map.Grid.IsWalkable(Tile.From(p))))
                        errors.Add(new DataError(src, $"약초숲 후보가 걸을 수 있는 칸이 아닙니다: {site.Key}"));
                }
            }
            if (e.StartTreasury < 0) errors.Add(new DataError(src, "startTreasury는 0 이상이어야 합니다"));
            if (e.StartWallet == null || e.StartWallet.Min < 0 || e.StartWallet.Max < e.StartWallet.Min)
                errors.Add(new DataError(src, "startWallet은 0 ≤ min ≤ max여야 합니다"));
            if (e.MealsPerDay <= 0 || e.TargetFoodStockDays <= 0) errors.Add(new DataError(src, "mealsPerDay·targetFoodStockDays는 양수여야 합니다"));
            foreach (var item in ItemIds.All.Where(i => i != ItemIds.Gear && !e.Prices.ContainsKey(i)))
                errors.Add(new DataError(src, $"prices에 '{item}'가 없습니다"));
            foreach (var pair in e.Prices.Where(p => p.Value <= 0))
                errors.Add(new DataError(src, $"prices.{pair.Key}는 양수여야 합니다"));
            if (e.FoodShortageMarkupMax < 0f) errors.Add(new DataError(src, "foodShortageMarkupMax는 0 이상이어야 합니다"));
            if (e.DefaultTaxRate < 0f || e.DefaultTaxRate >= 1f) errors.Add(new DataError(src, "defaultTaxRate는 0 이상 1 미만이어야 합니다"));

            var p = e.Production;
            if (p == null || p.MoodDivisor <= 0f || p.EfficiencyMin <= 0f || p.EfficiencyMax < p.EfficiencyMin)
                errors.Add(new DataError(src, "production: moodDivisor 양수, 0 < efficiencyMin ≤ efficiencyMax"));
            else
            {
                // 계절 구간은 1일부터 빈틈·겹침 없이 이어져야 한다.
                int next = 1;
                foreach (var s in p.Seasons)
                {
                    if (s.FromDay != next || s.ToDay < s.FromDay || s.Factor < 0f)
                        errors.Add(new DataError(src, $"production.seasons: {s.FromDay}~{s.ToDay}일 구간이 잘못됐습니다 ({next}일부터 이어져야 함)"));
                    next = s.ToDay + 1;
                }
                if (p.Seasons.Count == 0) errors.Add(new DataError(src, "production.seasons가 비어 있습니다"));
            }

            // 2차: 급여·식사 방법·밀린 급여·직무 변경
            var moods = new HashSet<string>(data.MoodFactors.Select(m => m.Id));
            void Mood(string what, string id, bool required)
            {
                if (id == null) { if (required) errors.Add(new DataError(src, $"{what}: 기분 요인이 필요합니다")); return; }
                if (!moods.Contains(id)) errors.Add(new DataError(src, $"{what}: 기분 요인 '{id}'가 moodFactors.json에 없습니다"));
            }
            if (e.PayHour < 0 || e.PayHour > 23) errors.Add(new DataError(src, "payHour는 0~23이어야 합니다"));
            // 장터 1 (13.6 장터 단계 15)
            var st = e.Stalls;
            if (st.ChooseHour < 0 || st.ChooseHour > 23 || st.EveningFrom < 0 || st.EveningTo > 24 || st.EveningFrom >= st.EveningTo)
                errors.Add(new DataError(src, "stalls: chooseHour 0~23, 0 ≤ eveningFrom < eveningTo ≤ 24이어야 합니다"));
            if (st.ShopInputHours <= 0) errors.Add(new DataError(src, "stalls.shopInputHours는 0보다 커야 합니다"));
            if (st.Items.Count == 0) errors.Add(new DataError(src, "stalls.items가 비어 있습니다"));
            foreach (var item in st.Items)
                if (!e.Prices.ContainsKey(item)) errors.Add(new DataError(src, $"stalls.items: '{item}'의 가격이 prices에 없습니다"));
            if (data.Facilities.Count > 0 && !data.Facilities.Values.Any(l => l.Any(f => f.Id == st.Place)))
                errors.Add(new DataError(src, $"stalls.place: 시설 '{st.Place}'가 facilities.json에 없습니다"));
            if (e.FoodSurplusStartMultiple <= 0 || e.FoodSurplusDiscountMax < 0 || e.FoodSurplusDiscountMax >= 1)
                errors.Add(new DataError(src, "foodSurplusStartMultiple > 0, 0 ≤ foodSurplusDiscountMax < 1이어야 합니다"));
            for (int i = 0; i < e.MealMethods.Count; i++)
            {
                var m = e.MealMethods[i];
                if (!MealMethods.All.Contains(m.Method ?? "")) { errors.Add(new DataError(src, $"mealMethods[{i}]: 방법 '{m.Method}'가 없습니다")); continue; }
                bool needsItem = m.Method == MealMethods.Canteen || m.Method == MealMethods.Raw || m.Method == MealMethods.Own;
                if (needsItem != (m.Item != null) || (m.Item != null && !e.Prices.ContainsKey(m.Item)))
                    errors.Add(new DataError(src, $"mealMethods[{i}]: 식당·자기 식량·날식량만 가격이 있는 item이 필요합니다"));
                Mood($"mealMethods[{i}]", m.MoodFactor, false);
            }
            if (e.MealMethods.Count == 0 || e.MealMethods[e.MealMethods.Count - 1].Method != MealMethods.Starve)
                errors.Add(new DataError(src, "mealMethods는 마지막이 starve여야 합니다 (13.7)"));
            for (int i = 0; i < e.Arrears.Count; i++)
            {
                if (e.Arrears[i].FromDay < 1 || (i > 0 && e.Arrears[i].FromDay <= e.Arrears[i - 1].FromDay))
                    errors.Add(new DataError(src, $"arrears[{i}]: fromDay는 1 이상 오름차순이어야 합니다"));
                Mood($"arrears[{i}]", e.Arrears[i].MoodFactor, true);
            }
            if (e.Arrears.Count == 0 || e.Arrears[0].FromDay != 1) errors.Add(new DataError(src, "arrears는 1일부터 시작해야 합니다"));
            Mood("arrearsPaidMoodFactor", e.ArrearsPaidMoodFactor, true);
            var jc = e.JobChange;
            if (jc == null || jc.AdaptHours < 0 || jc.AdaptProductionFactor <= 0f || jc.ChurnDays < 0)
                errors.Add(new DataError(src, "jobChange: adaptHours·churnDays는 0 이상, adaptProductionFactor는 양수"));
            else Mood("jobChange.churnMoodFactor", jc.ChurnMoodFactor, true);

            const string jobsSrc = "jobs.json";
            var stats = new HashSet<string>(FixedIds.Stats);
            foreach (var j in data.Jobs)
            {
                if (j.Kind == JobKinds.Employed && j.Wage <= 0) errors.Add(new DataError(jobsSrc, $"{j.Id}: 고용 직무는 양수 wage가 필요합니다"));
                if (j.Kind != JobKinds.Employed && j.Wage != 0) errors.Add(new DataError(jobsSrc, $"{j.Id}: 급여는 고용 직무만 받습니다"));
                if ((j.Kind == JobKinds.Livelihood) != (j.Output != null))
                    errors.Add(new DataError(jobsSrc, $"{j.Id}: 생업 직무만 output이 있고, 생업 직무는 반드시 있어야 합니다"));
                var o = j.Output;
                if (o == null) continue;
                if (!ItemIds.All.Contains(o.Item ?? "")) errors.Add(new DataError(jobsSrc, $"{j.Id}: 산출 품목 '{o.Item}'가 없습니다"));
                if (o.PerHour <= 0f) errors.Add(new DataError(jobsSrc, $"{j.Id}: perHour는 양수여야 합니다"));
                if (o.AlternateInput != null && (o.Input == null || !ItemIds.All.Contains(o.AlternateInput) || !e.Prices.TryGetValue(o.AlternateInput, out int alternatePrice) || alternatePrice <= 0))
                    errors.Add(new DataError(jobsSrc, $"{j.Id}: 대체 재료와 양수 시세가 필요합니다"));
                if (o.Input != null && (!ItemIds.All.Contains(o.Input) || o.InputPerOutput <= 0f))
                    errors.Add(new DataError(jobsSrc, $"{j.Id}: 재료 '{o.Input}'와 양수 inputPerOutput이 필요합니다"));
                if (o.StockCap < 0) errors.Add(new DataError(jobsSrc, $"{j.Id}: stockCap은 0 이상이어야 합니다"));
                if (o.StatFactor != null && !stats.Contains(o.StatFactor.Stat ?? ""))
                    errors.Add(new DataError(jobsSrc, $"{j.Id}: statFactor 능력치 '{o.StatFactor.Stat}'가 없습니다"));
                if (o.StatFactor == null && j.Skill == null)
                    errors.Add(new DataError(jobsSrc, $"{j.Id}: 기술도 statFactor도 없어 산출 계수를 정할 수 없습니다"));
            }
        }

        static bool IsSorted(float[] values, bool ascending)
        {
            if (values == null || values.Length == 0) return false;
            for (int i = 1; i < values.Length; i++)
                if (ascending ? values[i] <= values[i - 1] : values[i] >= values[i - 1]) return false;
            return true;
        }

        // ---------- 직무 (13.4) ----------

        static void ValidateJobs(GameData data, List<DataError> errors)
        {
            const string src = "jobs.json";
            var ids = new HashSet<string>();
            var kinds = new HashSet<string>(JobKinds.All);
            var skills = new HashSet<string>(data.Skills.Select(s => s.Id));
            foreach (var j in data.Jobs)
            {
                if (!ids.Add(j.Id ?? "")) errors.Add(new DataError(src, $"직무 ID '{j.Id}'가 중복됩니다"));
                if (!kinds.Contains(j.Kind ?? "")) errors.Add(new DataError(src, $"{j.Id}: kind '{j.Kind}'가 없습니다"));
                if (j.Skill != null && !skills.Contains(j.Skill)) errors.Add(new DataError(src, $"{j.Id}: 기술 '{j.Skill}'가 없습니다"));
                if ((j.Kind == JobKinds.None) != (j.Workplace == null))
                    errors.Add(new DataError(src, $"{j.Id}: 무직만 작업장이 없고, 나머지는 작업장이 있어야 합니다"));
                if (j.Basic && data.Facilities.Values.Any(l => l.Any(f => f.Id == j.Workplace && f.Start != FacilityStarts.Built)))
                    errors.Add(new DataError(src, $"{j.Id}: 기본 일(basic)의 일터는 시설이 아니거나 처음부터 있는(built) 시설이어야 합니다 (13.4)"));
                if (j.Beds != null && !data.Facilities.Values.Any(l => l.Any(f => f.Id == j.Beds)))
                    errors.Add(new DataError(src, $"{j.Id}: 침상 시설 '{j.Beds}'가 facilities.json에 없습니다"));
                // 작업장 시설은 모든 맵에 지점이 있어야 한다 (13.14).
                if (j.Workplace != null)
                    foreach (var map in data.Maps.Where(m => !m.Workplaces.ContainsKey(j.Workplace)))
                        errors.Add(new DataError(src, $"{j.Id}: 작업장 '{j.Workplace}'가 맵 {map.Id}의 workplaces에 없습니다"));
            }
            foreach (var a in data.Archetypes.Where(a => a.DefaultJob != null && !ids.Contains(a.DefaultJob)))
                errors.Add(new DataError("archetypes.json", $"{a.Id}: 기본 직무 '{a.DefaultJob}'가 jobs.json에 없습니다"));
        }

        // ---------- 행동 (04 4.13) ----------

        static void ValidateActions(GameData data, List<DataError> errors)
        {
            const string src = "actions.json";
            var ids = new HashSet<string>();
            var categories = new HashSet<string>(ActionCategories.All);
            var targets = new HashSet<string>(ActionTargets.All);
            var curves = new HashSet<string>(CurveIds.All);
            var inputs = new HashSet<string>(InputIds.All);
            var skillArgs = new HashSet<string>(data.Skills.Select(s => s.Id)) { InputIds.ArgJob, InputIds.ArgTraining };
            var axes = new HashSet<string>(RelationAxes.All);
            var memories = new HashSet<string>(data.Memories.Select(m => m.Id));
            var values = new HashSet<string>(FixedIds.Values);
            var gateVocabulary = Dsl.DslVocabulary.ForActionGates(data);

            foreach (var a in data.Actions)
            {
                string at = a.Id ?? "(id 없음)";
                if (!ids.Add(a.Id ?? "")) errors.Add(new DataError(src, $"행동 ID '{a.Id}'가 중복됩니다"));
                if (!categories.Contains(a.Category ?? "")) errors.Add(new DataError(src, $"{at}: category '{a.Category}'가 없습니다"));
                if (a.Target != null && !targets.Contains(a.Target)) errors.Add(new DataError(src, $"{at}: target '{a.Target}'가 없습니다"));
                if (a.Base < data.Balance?.Ai.ScoreMin || a.Base > data.Balance?.Ai.ScoreMax)
                    errors.Add(new DataError(src, $"{at}: base {a.Base}가 점수 범위 밖입니다"));
                if (a.MinCommitMinutes < 0) errors.Add(new DataError(src, $"{at}: minCommitMinutes는 0 이상이어야 합니다"));
                if (a.LogImportance < 0 || a.LogImportance > 5) errors.Add(new DataError(src, $"{at}: logImportance는 0~5여야 합니다"));
                if (a.TargetSelector != null && (a.Target == null || !TargetSelectors.All.Contains(a.TargetSelector)))
                    errors.Add(new DataError(src, $"{at}: targetSelector '{a.TargetSelector}'가 없거나 대상이 없는 행동입니다"));
                if (string.IsNullOrEmpty(a.LabelKey)) errors.Add(new DataError(src, $"{at}: labelKey가 없습니다"));
                // gate: 05 5.7 조건식으로 파싱하고 04 4.13 gate 어휘로 검사한다. 모두 통과해야 ParsedGate를 채운다.
                var parsed = new List<Dsl.DslExpr>();
                foreach (var g in a.Gate)
                {
                    try
                    {
                        var expr = Dsl.DslParser.Parse(g);
                        var problems = gateVocabulary.CheckCondition(expr);
                        foreach (var p in problems) errors.Add(new DataError(src, $"{at}: gate \"{g}\": {p}"));
                        if (problems.Count == 0) parsed.Add(expr);
                    }
                    catch (Dsl.DslParseException e)
                    {
                        errors.Add(new DataError(src, $"{at}: gate \"{g}\": {e.Message}"));
                    }
                }
                a.ParsedGate = parsed.Count == a.Gate.Count ? parsed : new List<Dsl.DslExpr>();

                for (int i = 0; i < a.Considerations.Count; i++)
                {
                    var c = a.Considerations[i];
                    string where = $"{at} 고려 요소 {i}";
                    if (!inputs.Contains(c.Input ?? "")) errors.Add(new DataError(src, $"{where}: 입력 '{c.Input}'가 없습니다 (04 4.4)"));
                    bool needsArg = InputIds.WithSkillArg.Contains(c.Input);
                    bool motiveArg = c.Input == InputIds.Motive;
                    if (needsArg && !skillArgs.Contains(c.Arg ?? ""))
                        errors.Add(new DataError(src, $"{where}: {c.Input}의 arg '{c.Arg}'는 기술 ID, job, training 중 하나여야 합니다"));
                    if (motiveArg && data.Motive(c.Arg ?? "") == null)
                        errors.Add(new DataError(src, $"{where}: self.motive의 arg '{c.Arg}'는 동기 ID여야 합니다"));
                    if (!needsArg && !motiveArg && c.Arg != null) errors.Add(new DataError(src, $"{where}: {c.Input}는 arg를 받지 않습니다"));

                    if (!curves.Contains(c.Curve ?? ""))
                    {
                        errors.Add(new DataError(src, $"{where}: 곡선 '{c.Curve}'가 없습니다 (04 4.5)"));
                        continue;
                    }
                    if (c.Curve == CurveIds.Range && !(c.Min >= 0f && c.Min <= 1f))
                        errors.Add(new DataError(src, $"{where}: range 곡선은 0~1의 min이 필요합니다"));
                    if (c.Curve == CurveIds.Step && !(c.Threshold >= 0f && c.Threshold <= 1f))
                        errors.Add(new DataError(src, $"{where}: step 곡선은 0~1의 threshold가 필요합니다"));
                    if (c.Curve == CurveIds.Logistic && (!(c.Mid >= 0f && c.Mid <= 1f) || !(c.Steepness > 0f)))
                        errors.Add(new DataError(src, $"{where}: logistic 곡선은 0~1의 mid와 양수 steepness가 필요합니다"));
                }

                foreach (var key in a.RelationBonus.Keys.Where(k => !axes.Contains(k)))
                    errors.Add(new DataError(src, $"{at}: relationBonus 축 '{key}'가 없습니다"));
                if (a.RelationBonus.Count > 0 && a.Target == null)
                    errors.Add(new DataError(src, $"{at}: 대상이 없는 행동에 relationBonus가 있습니다"));
                foreach (var key in a.MemoryBonus.Keys.Where(k => !memories.Contains(k)))
                    errors.Add(new DataError(src, $"{at}: 기억 타입 '{key}'가 없습니다 (08 8.6)"));
                foreach (var key in a.ValueBonus.Keys.Where(k => !values.Contains(k)))
                    errors.Add(new DataError(src, $"{at}: 가치관 '{key}'가 없습니다"));

                if (a.Exec != null) ValidateExec(a, data, errors);
                if (a.BattleExec != null && (a.Category != ActionCategories.Battle || !BattleExecKinds.All.Contains(a.BattleExec)))
                    errors.Add(new DataError("actions.json", $"{a.Id}: battleExec '{a.BattleExec}'는 전투 행동의 실행 종류여야 합니다"));
            }

            // 특성 배수는 traits.json에만 있다. 거기서 가리키는 행동이 있어야 한다.
            foreach (var t in data.Traits)
                foreach (var pair in t.ActionMultipliers)
                {
                    if (!ids.Contains(pair.Key))
                        errors.Add(new DataError("traits.json", $"{t.Id}: actionMultipliers의 행동 '{pair.Key}'가 actions.json에 없습니다"));
                    if (pair.Value < 0f) errors.Add(new DataError("traits.json", $"{t.Id}: {pair.Key} 배수는 0 이상이어야 합니다"));
                }
        }

        /// <summary>
        /// 성주의 하루 띠 (07 7.17, 24.11 hud.lord): 격자 열 수 1 이상, 비우는 시각 0~23, 여는 자리 종류가 occasions.json에 있다.
        /// 자리 종류가 하나도 없는 데이터(손잡이를 붙이지 않은 시험 데이터)는 종류를 보지 않는다.
        /// </summary>
        static void ValidateHudLord(GameData data, List<DataError> errors)
        {
            var lord = data.Balance?.Hud?.Lord;
            if (lord == null) return;
            if (lord.PickerColumns < 1)
                errors.Add(new DataError("balance.json", $"hud.lord.pickerColumns는 1 이상이어야 합니다 ({lord.PickerColumns})"));
            if (lord.DoneClearHour < 0 || lord.DoneClearHour > 23)
                errors.Add(new DataError("balance.json", $"hud.lord.doneClearHour는 0~23이어야 합니다 ({lord.DoneClearHour})"));
            if (data.Occasions != null && data.Occasions.Count > 0 && data.Occasions.All(o => o.Id != lord.Occasion))
                errors.Add(new DataError("balance.json", $"hud.lord.occasion: 자리 종류 '{lord.Occasion}'가 없습니다"));
            if (!string.IsNullOrEmpty(lord.Summon) && data.Occasions != null && data.Occasions.Count > 0 && data.Occasions.All(o => o.Id != lord.Summon))
                errors.Add(new DataError("balance.json", $"hud.lord.summon: 자리 종류 '{lord.Summon}'가 없습니다"));
            if (lord.CiteRows < 1)
                errors.Add(new DataError("balance.json", $"hud.lord.citeRows는 1 이상이어야 합니다 ({lord.CiteRows})"));
        }

        /// <summary>헤드리스 봇 lever_all의 차례 목록 (08 8.9, 24.11 headless.leverAll.occasions): 종류가 occasions.json에 있어야 한다.</summary>
        static void ValidateLeverAll(GameData data, List<DataError> errors)
        {
            var order = data.Balance?.Headless?.LeverAll?.Occasions;
            if (order == null) return;
            foreach (var kind in order)
                if (data.Occasions == null || data.Occasions.All(o => o.Id != kind))
                    errors.Add(new DataError("balance.json", $"headless.leverAll.occasions: 자리 종류 '{kind}'가 없습니다"));
            // 종류별 갈래 차례 (24.15 부름은 reward → listen): 비지 않은 목록이고, 모두 그 종류의 갈래이며, 겹치지 않아야 한다
            var options = data.Balance.Headless.LeverAll.Options;
            if (options != null)
                foreach (var pair in options.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if (pair.Value == null || pair.Value.Count == 0)
                    {
                        errors.Add(new DataError("balance.json", $"headless.leverAll.options: 자리 종류 '{pair.Key}'의 갈래 목록이 비었습니다"));
                        continue;
                    }
                    var def = data.Occasions?.FirstOrDefault(o => o.Id == pair.Key);
                    foreach (var id in pair.Value)
                        if (def?.Option(id) == null)
                            errors.Add(new DataError("balance.json", $"headless.leverAll.options: 자리 종류 '{pair.Key}'에 갈래 '{id}'가 없습니다"));
                    if (pair.Value.Distinct(StringComparer.Ordinal).Count() != pair.Value.Count)
                        errors.Add(new DataError("balance.json", $"headless.leverAll.options: 자리 종류 '{pair.Key}'의 갈래가 겹칩니다"));
                }
            // listen (24.6 근심 고르기): 무게는 0 이상
            var listen = data.Balance.Listen;
            if (listen != null && (listen.MotiveWeight < 0f || listen.RequestWeight < 0f || listen.FactorWeight < 0f))
                errors.Add(new DataError("balance.json", "listen: motiveWeight·requestWeight·factorWeight는 0 이상이어야 합니다"));
        }

        /// <summary>관계 기분 요인과 관계별 사교 회복 (03 3.9, 05 5.3): 라벨이 있어야 하고 범위가 맞아야 한다.</summary>
        static void ValidateRelationMoods(GameData data, List<DataError> errors)
        {
            var labels = data.Balance?.Relations?.Labels;
            if (labels == null) return;
            bool Known(string l) => labels.Any(x => x.Id == l);
            foreach (var f in data.MoodFactors.Where(f => f.RelationLabels != null))
            {
                foreach (var l in f.RelationLabels.Where(l => !Known(l)))
                    errors.Add(new DataError("moodFactors.json", $"{f.Id}: 관계 라벨 '{l}'가 없습니다"));
                if (f.Need != null || f.DurationHours > 0)
                    errors.Add(new DataError("moodFactors.json", $"{f.Id}: 관계 조건형 요인은 need·durationHours를 쓰지 않는다"));
                if (f.CountAtLeast == null && f.CountAtMost == null)
                    errors.Add(new DataError("moodFactors.json", $"{f.Id}: countAtLeast·countAtMost 중 하나는 있어야 한다"));
                if (f.CountAtLeast < 0 || f.CountAtMost < 0 || f.CountAtLeast > f.CountAtMost || f.FromDay < 1)
                    errors.Add(new DataError("moodFactors.json", $"{f.Id}: 사람 수 범위나 fromDay가 잘못됐다"));
            }
            var passive = data.Balance?.Passive;
            if (passive != null)
            {
                foreach (var t in passive.TrustTraitMultipliers.Keys.Where(t => data.Traits.All(x => x.Id != t)))
                    errors.Add(new DataError("balance.json", $"passive.trustTraitMultipliers: 특성 '{t}'가 없습니다"));
                if (passive.TrustEveryHours < 0 || passive.TrustDelta < 0f)
                    errors.Add(new DataError("balance.json", "passive.trustEveryHours·trustDelta는 0 이상이어야 한다"));
                foreach (var l in passive.CompanyLabels.Where(l => !Known(l)))
                    errors.Add(new DataError("balance.json", $"passive.companyLabels: 관계 라벨 '{l}'가 없습니다"));
                if (passive.CompanySocialPerFriend < 0f || passive.CompanySocialPerAcquaintance < 0f || passive.CompanySocialMax < 0f || passive.CompanyDistance < 0f)
                    errors.Add(new DataError("balance.json", "passive.companySocialPerFriend·companySocialMax·companyDistance는 0 이상이어야 한다"));
            }
            var restore = data.Balance?.Interactions?.SocialRestoreByLabel;
            if (restore != null)
                foreach (var kv in restore)
                {
                    if (!Known(kv.Key)) errors.Add(new DataError("balance.json", $"interactions.socialRestoreByLabel: 관계 라벨 '{kv.Key}'가 없습니다"));
                    if (kv.Value < 0f) errors.Add(new DataError("balance.json", $"interactions.socialRestoreByLabel.{kv.Key}: 0 이상이어야 한다"));
                }
        }

        /// <summary>동기 (04 4.15): ID 중복, 대상 종류, 계기는 사실·기억 중 하나, 기억·바뀜 대상이 있는지.</summary>
        static void ValidateMotives(GameData data, List<DataError> errors)
        {
            const string src = "motives.json";
            var ids = new HashSet<string>();
            var memories = new HashSet<string>(data.Memories.Select(m => m.Id));
            foreach (var m in data.Motives)
            {
                string at = m.Id ?? "(id 없음)";
                if (!ids.Add(m.Id ?? "")) errors.Add(new DataError(src, $"동기 '{m.Id}'가 중복됩니다"));
                if (!MotiveSubjects.All.Contains(m.Subject ?? "")) errors.Add(new DataError(src, $"{at}: subject '{m.Subject}'가 없습니다"));
                if (m.DecayPerDay <= 0f) errors.Add(new DataError(src, $"{at}: decayPerDay는 양수"));
                foreach (var s in m.Sources)
                {
                    if ((s.Fact == null) == (s.Memory == null)) errors.Add(new DataError(src, $"{at}: 계기는 fact·memory 중 정확히 하나"));
                    if (s.Memory != null && !memories.Contains(s.Memory)) errors.Add(new DataError(src, $"{at}: 기억 '{s.Memory}'가 없습니다"));
                    if (!MotiveWho.WhoAll.Contains(s.Who ?? "")) errors.Add(new DataError(src, $"{at}: who '{s.Who}'가 없습니다"));
                    if (!MotiveWho.SubjectAll.Contains(s.SubjectOf ?? "")) errors.Add(new DataError(src, $"{at}: subjectOf '{s.SubjectOf}'가 없습니다"));
                    if (s.Intensity <= 0f) errors.Add(new DataError(src, $"{at}: intensity는 양수"));
                }
                foreach (var k in m.Resolve.Memories.Concat(m.Relief.Keys))
                    if (!memories.Contains(k)) errors.Add(new DataError(src, $"{at}: 기억 '{k}'가 없습니다"));
                foreach (var k in m.ActionBonus.Keys)
                    if (!data.Actions.Exists(a => a.Id == k)) errors.Add(new DataError(src, $"{at}: actionBonus의 행동 '{k}'가 없습니다"));
                foreach (var k in m.InteractionTendency.Keys)
                    if (data.Interaction(k) == null) errors.Add(new DataError(src, $"{at}: interactionTendency의 상호작용 '{k}'가 없습니다"));
            }
            foreach (var m in data.Motives)
                foreach (var e in m.Escalate)
                    if (!ids.Contains(e.Becomes ?? "")) errors.Add(new DataError(src, $"{m.Id}: escalate.becomes '{e.Becomes}'가 없습니다"));
        }

        /// <summary>exec (04 4.13): 실행 종류·활동·시간·반경·회복 욕구, 장소가 모든 맵에 있는지.</summary>
        static void ValidateExec(ActionDef a, GameData data, List<DataError> errors)
        {
            const string src = "actions.json";
            var e = a.Exec;
            string at = $"{a.Id} exec";
            if (!ExecKinds.All.Contains(e.Kind ?? "")) errors.Add(new DataError(src, $"{at}: kind '{e.Kind}'가 없습니다"));
            if (!ActivityIds.All.Contains(e.Activity ?? "")) errors.Add(new DataError(src, $"{at}: activity '{e.Activity}'가 없습니다"));
            if ((e.Kind == ExecKinds.Timed || e.Kind == ExecKinds.Wander) && e.DurationMinutes <= 0)
                errors.Add(new DataError(src, $"{at}: {e.Kind}는 양수 durationMinutes가 필요합니다"));
            if (e.Kind == ExecKinds.Wander && e.Radius <= 0) errors.Add(new DataError(src, $"{at}: wander는 양수 radius가 필요합니다"));
            foreach (var pair in e.Restore)
            {
                if (!NeedIds.All.Contains(pair.Key)) errors.Add(new DataError(src, $"{at}: 욕구 '{pair.Key}'가 없습니다"));
                if (pair.Value <= 0f) errors.Add(new DataError(src, $"{at}: {pair.Key} 회복량은 양수여야 합니다"));
            }
            bool occasionPlace = e.Place == ExecPlaces.Occasion; // 성주의 자리 행동: 끝은 자리 진행이 정한다 (24.4, 04 S18)
            if (e.Restore.Count > 0 && e.Kind != ExecKinds.Timed && !occasionPlace) errors.Add(new DataError(src, $"{at}: restore는 완료가 있는 timed 또는 장소 occasion에만 씁니다"));
            if (occasionPlace && a.Category != ActionCategories.Scene) errors.Add(new DataError(src, $"{at}: 장소 occasion은 scene 범주 행동에만 씁니다"));
            if (e.MealAs != null && (data.Economy?.MealMethods == null || !data.Economy.MealMethods.Any(m => m.Method == e.MealAs)))
                errors.Add(new DataError(src, $"{at}: mealAs '{e.MealAs}'가 economy.json mealMethods에 없습니다"));
            if (e.JobBeds && (e.Place == ExecPlaces.Here || e.Place == ExecPlaces.Workplace))
                errors.Add(new DataError(src, $"{at}: jobBeds는 시설 장소가 있는 행동에만 씁니다"));
            if (e.StressRelief < 0f || (e.StressRelief > 0f && e.Kind != ExecKinds.Timed))
                errors.Add(new DataError(src, $"{at}: stressRelief는 timed 행동의 0 이상 값입니다"));
            if (e.Consume != null && (e.Kind != ExecKinds.Timed
                || (e.Consume != ExecConsumes.Meal && !(ItemIds.All.Contains(e.Consume) && data.Economy.Prices.ContainsKey(e.Consume)))))
                errors.Add(new DataError(src, $"{at}: consume은 timed 행동의 'meal' 또는 가격이 있는 품목 ID여야 합니다"));
            bool storyPicked = a.Category == ActionCategories.Scene; // 이야기 장면은 대상을 이야기 배역이 정한다 (17.13)
            if (a.Target != null && a.TargetSelector == null && !storyPicked) errors.Add(new DataError(src, $"{at}: 대상이 있는 행동의 실행은 targetSelector가 있어야 합니다 (04 4.8)"));
            if (e.Kind == ExecKinds.Interact && (a.Target == null || a.TargetSelector == null))
                errors.Add(new DataError(src, $"{at}: interact는 대상과 targetSelector가 필요합니다"));
            if (e.FinishInteraction != null && (e.Kind != ExecKinds.Follow || data.Interaction(e.FinishInteraction) == null))
                errors.Add(new DataError(src, $"{at}: finishInteraction '{e.FinishInteraction}'은 follow 실행이어야 하고 interactions.json에 있어야 합니다"));
            if (e.Interaction != null && (e.Kind != ExecKinds.Interact || data.Interaction(e.Interaction) == null))
                errors.Add(new DataError(src, $"{at}: interaction '{e.Interaction}'은 interact 실행이어야 하고 interactions.json에 있어야 합니다"));

            string place = e.Place ?? ExecPlaces.Here;
            if ((e.Kind == ExecKinds.Follow) && (a.Target == null || (a.TargetSelector == null && !storyPicked) || e.DurationMinutes <= 0))
                errors.Add(new DataError(src, $"{at}: follow는 대상·targetSelector와 양수 durationMinutes가 필요합니다"));
            foreach (var k in e.MotiveRelief.Keys)
                if (data.Motive(k) == null) errors.Add(new DataError(src, $"{at}: motiveRelief의 동기 '{k}'가 없습니다"));
            if (place == ExecPlaces.SubjectWorkplace && a.TargetSelector == null)
                errors.Add(new DataError(src, $"{at}: subjectWorkplace는 대상이 필요합니다"));
            if (place != ExecPlaces.Here && place != ExecPlaces.Workplace && place != ExecPlaces.SubjectWorkplace && place != ExecPlaces.Occasion)
                foreach (var map in data.Maps.Where(m => !m.Workplaces.ContainsKey(place)))
                    errors.Add(new DataError(src, $"{at}: 장소 '{place}'가 맵 {map.Id}의 workplaces에 없습니다"));
        }

        // ---------- 맵 (06 6.2) ----------

        static void ValidateMaps(GameData data, List<DataError> errors)
        {
            foreach (var dup in data.Maps.GroupBy(m => m.Id).Where(g => g.Count() > 1))
                errors.Add(new DataError("maps", $"맵 ID '{dup.Key}'가 중복됩니다"));
            foreach (var map in data.Maps)
                if (map.Grid != null) ValidateMap(map, errors);
        }

        /// <summary>좌표 규칙, 구역 정의, 도달 가능성. 작업장 키는 facilities.json이 생기면 그 ID와 대조한다.</summary>
        public static void ValidateMap(MapDef map, List<DataError> errors)
        {
            string src = "maps/" + map.Id + ".json";
            var grid = map.Grid;
            var mustReach = new List<(string what, Tile tile)>();

            // 맵 안의 걸을 수 있는 칸이어야 하는 좌표. 통과하면 도달 검사 대상으로 모은다.
            bool Point(string what, int[] p, bool reach = true)
            {
                if (p == null || p.Length != 2)
                {
                    errors.Add(new DataError(src, $"{what}: 좌표는 [x, y]여야 합니다"));
                    return false;
                }
                var t = Tile.From(p);
                if (!grid.InBounds(t))
                {
                    errors.Add(new DataError(src, $"{what} {t}: 맵 밖입니다"));
                    return false;
                }
                if (!grid.IsWalkable(t))
                {
                    errors.Add(new DataError(src, $"{what} {t}: 걸을 수 없는 칸입니다"));
                    return false;
                }
                if (reach) mustReach.Add((what, t));
                return true;
            }

            foreach (var r in map.BuildArea) // 짓는 땅 (16.6 자리 고르기)
                if (r == null || r.Length != 4 || r[2] <= 0 || r[3] <= 0 || r[0] < 0 || r[1] < 0
                    || (map.Grid != null && (r[0] + r[2] > map.Grid.Width || r[1] + r[3] > map.Grid.Height)))
                    errors.Add(new DataError(src, "buildArea는 맵 안의 [x, y, 가로, 세로]여야 합니다"));

            var kinds = new HashSet<string>(ZoneKinds.All);
            var rocks = new HashSet<Tile>();
            foreach (var p in map.RockTiles)
                if (Point("rockTiles", p, reach: false))
                {
                    var t = Tile.From(p);
                    if (!rocks.Add(t) || map.Buildings.Any(b => b.Contains(t)))
                        errors.Add(new DataError(src, $"rockTiles {t}: 중복되거나 건물 안에 있습니다"));
                }
            var zoneIds = new HashSet<string>();
            foreach (var z in map.Zones)
            {
                if (!zoneIds.Add(z.Id ?? "")) errors.Add(new DataError(src, $"구역 ID '{z.Id}'가 중복됩니다"));
                if (!kinds.Contains(z.Kind ?? "")) errors.Add(new DataError(src, $"구역 {z.Id}: kind '{z.Kind}'가 없습니다"));
                if (z.Slots.Count == 0) errors.Add(new DataError(src, $"구역 {z.Id}: 슬롯이 없습니다"));
                for (int i = 0; i < z.Slots.Count; i++) Point($"구역 {z.Id} 슬롯 {i}", z.Slots[i]);
                if (z.Fallback != null) Point($"구역 {z.Id} 후퇴 지점", z.Fallback);
                if ((z.Kind == ZoneKinds.Gate) != (z.GateHp.HasValue))
                    errors.Add(new DataError(src, $"구역 {z.Id}: gateHp는 성문 구역에만, 성문 구역에는 반드시 있어야 합니다"));
                if (z.GateHp.HasValue && z.GateHp.Value <= 0) errors.Add(new DataError(src, $"구역 {z.Id}: gateHp는 양수여야 합니다"));
            }
            if (!map.Zones.Any(z => z.Kind == ZoneKinds.Gate)) errors.Add(new DataError(src, "성문 구역이 없습니다"));

            foreach (var t in map.Towers)
            {
                if (!zoneIds.Add(t.Id ?? "")) errors.Add(new DataError(src, $"망루 ID '{t.Id}'가 구역·망루와 중복됩니다"));
                Point($"망루 {t.Id}", t.Pos);
                if (t.Slots <= 0) errors.Add(new DataError(src, $"망루 {t.Id}: 슬롯 수는 양수여야 합니다"));
            }

            foreach (var key in map.LadderPoints.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var zone = map.Zones.Find(z => z.Id == key);
                if (zone == null || zone.Kind != ZoneKinds.Wall)
                    errors.Add(new DataError(src, $"ladderPoints '{key}'는 성벽 구역이 아닙니다"));
                var points = map.LadderPoints[key];
                for (int i = 0; i < points.Count; i++) Point($"사다리 {key} {i}", points[i], reach: false);
            }

            foreach (var key in map.Workplaces.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var points = map.Workplaces[key];
                if (points.Count == 0) errors.Add(new DataError(src, $"작업장 {key}: 좌표가 없습니다"));
                for (int i = 0; i < points.Count; i++) Point($"작업장 {key} {i}", points[i]);
            }

            // 성채: 두 모서리 안의 칸이 모두 걸을 수 있어야 한다. 도달 검사의 출발점이다.
            Tile? keepStart = null;
            if (map.Keep.Area.Count != 2 || map.Keep.Area.Any(p => p == null || p.Length != 2))
            {
                errors.Add(new DataError(src, "keep.area는 [[x0, y0], [x1, y1]]이어야 합니다"));
            }
            else
            {
                var a = Tile.From(map.Keep.Area[0]);
                var b = Tile.From(map.Keep.Area[1]);
                if (a.X > b.X || a.Y > b.Y) errors.Add(new DataError(src, "keep.area는 왼쪽 위, 오른쪽 아래 순서여야 합니다"));
                bool ok = true;
                for (int y = a.Y; y <= b.Y && ok; y++)
                    for (int x = a.X; x <= b.X && ok; x++)
                        ok = Point("성채", new[] { x, y });
                if (ok && a.X <= b.X && a.Y <= b.Y) keepStart = a;
            }
            if (map.Keep.Hp <= 0) errors.Add(new DataError(src, "keep.hp는 양수여야 합니다"));
            Point("spawn", map.Spawn);

            // 성문 통로: 맵 안의 걸을 수 있는 칸이고, 막으면 성 안과 접근로가 끊겨야 한다 (06 6.2).
            var passage = new List<Tile>();
            if (map.GatePassage.Count == 0) errors.Add(new DataError(src, "gatePassage가 없습니다"));
            for (int i = 0; i < map.GatePassage.Count; i++)
                if (Point($"성문 통로 {i}", map.GatePassage[i], reach: false)) passage.Add(Tile.From(map.GatePassage[i]));
            if (keepStart.HasValue && passage.Count == map.GatePassage.Count && passage.Count > 0)
            {
                var inside = grid.Reachable(keepStart.Value, passage);
                foreach (var key in map.Approaches.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    var last = map.Approaches[key].Where(p => p != null && p.Length == 2).Select(Tile.From).Where(grid.IsWalkable).LastOrDefault();
                    if (grid.IsWalkable(last) && inside[grid.Index(last)])
                        errors.Add(new DataError(src, $"접근로 {key}: 성문 통로를 막아도 성 안과 이어집니다 (다른 틈이 있음)"));
                }
            }

            // 도달 가능성: 성채에서 모든 지점에 걸어서 닿아야 한다.
            if (keepStart.HasValue)
            {
                var fromKeep = grid.Reachable(keepStart.Value);
                foreach (var (what, tile) in mustReach)
                    if (!fromKeep[grid.Index(tile)])
                        errors.Add(new DataError(src, $"{what} {tile}: 성채에서 걸어서 닿지 않습니다"));
            }

            // 접근로: 첫 지점만 맵 밖이어도 된다. 맵 안 마지막 지점에서 성문 슬롯에 닿아야 한다.
            var gateSlots = map.Zones.Where(z => z.Kind == ZoneKinds.Gate).SelectMany(z => z.Slots)
                .Where(p => p != null && p.Length == 2).Select(Tile.From).Where(grid.IsWalkable).ToList();
            foreach (var key in map.Approaches.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var points = map.Approaches[key];
                Tile? last = null;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    if (i == 0 && p != null && p.Length == 2 && !grid.InBounds(Tile.From(p))) continue;
                    if (Point($"접근로 {key} {i}", p, reach: false)) last = Tile.From(p);
                }
                if (last == null)
                {
                    errors.Add(new DataError(src, $"접근로 {key}: 맵 안 지점이 없습니다"));
                    continue;
                }
                var fromApproach = grid.Reachable(last.Value);
                if (gateSlots.Count > 0 && !gateSlots.Any(g => fromApproach[grid.Index(g)]))
                    errors.Add(new DataError(src, $"접근로 {key}: 성문에 닿지 않습니다"));
            }
        }

        /// <summary>일과표 하나는 24시간을 빈틈·겹침 없이 덮고 근무 칸이 있어야 한다.</summary>
        static void ValidateDayTable(string name, List<ScheduleBlockDef> blocks, HashSet<string> slots, string src, List<DataError> errors)
        {
            var covered = new int[24];
            foreach (var b in blocks)
            {
                if (!slots.Contains(b.Slot)) errors.Add(new DataError(src, $"{name}: 칸 '{b.Slot}'가 없습니다"));
                if (b.From < 0 || b.From > 23 || b.To <= b.From || b.To - b.From > 24)
                {
                    errors.Add(new DataError(src, $"{name}: 구간 {b.From}~{b.To}가 잘못됐습니다"));
                    continue;
                }
                for (int h = b.From; h < b.To; h++) covered[h % 24]++;
            }
            for (int h = 0; h < 24; h++)
                if (covered[h] != 1)
                    errors.Add(new DataError(src, $"{name}: {h}시가 {covered[h]}번 덮였습니다 (정확히 1번이어야 함)"));
            if (!blocks.Any(b => b.Slot == SlotIds.Work))
                errors.Add(new DataError(src, $"{name}: 근무 칸이 없습니다"));
        }

        static void ValidateSchedule(GameData data, List<DataError> errors)
        {
            const string src = "schedule.json";
            var s = data.Schedule;
            var slots = new HashSet<string>(SlotIds.All);

            if (!s.Variants.ContainsKey(s.DefaultVariant ?? ""))
                errors.Add(new DataError(src, $"defaultVariant '{s.DefaultVariant}'가 variants에 없습니다"));

            foreach (var pair in s.Variants)
                ValidateDayTable(pair.Key, pair.Value, slots, src, errors);

            // 직무 일과표 (02 2.4, 13.4): 있는 직무·변형이어야 하고, 표 자체는 변형 일과표와 같은 규칙.
            var jobIds = new HashSet<string>(data.Jobs.Select(j => j.Id));
            foreach (var job in s.Jobs)
            {
                if (!jobIds.Contains(job.Key)) errors.Add(new DataError(src, $"jobs: 직무 '{job.Key}'가 없습니다"));
                foreach (var pair in job.Value)
                {
                    if (!s.Variants.ContainsKey(pair.Key)) errors.Add(new DataError(src, $"jobs.{job.Key}: 변형 '{pair.Key}'가 variants에 없습니다"));
                    ValidateDayTable($"jobs.{job.Key}.{pair.Key}", pair.Value, slots, src, errors);
                }
            }

            if (s.TrainingHours < 0) errors.Add(new DataError(src, "trainingHours는 0 이상이어야 합니다"));
            if (!string.IsNullOrEmpty(s.LateSleeperTrait) && !data.Traits.Any(t => t.Id == s.LateSleeperTrait))
                errors.Add(new DataError(src, $"lateSleeperTrait '{s.LateSleeperTrait}'가 없습니다"));

            foreach (var input in SlotIds.All)
            {
                if (!s.Inputs.TryGetValue(input, out var table))
                {
                    errors.Add(new DataError(src, $"inputs.{input}가 없습니다"));
                    continue;
                }
                foreach (var slot in SlotIds.All)
                    if (!table.TryGetValue(slot, out var v) || v < 0f || v > 1f)
                        errors.Add(new DataError(src, $"inputs.{input}.{slot}는 0~1이어야 합니다"));
            }
        }

        static void ValidateState(GameData data, List<DataError> errors)
        {
            var needs = new HashSet<string>(NeedIds.All);
            UniqueIds("moodFactors.json", data.MoodFactors, m => m.Id, errors);

            foreach (var f in data.MoodFactors)
            {
                const string src = "moodFactors.json";
                if (f.DurationHours < 0) errors.Add(new DataError(src, $"{f.Id}: durationHours는 0 이상이어야 합니다"));
                if (f.MaxStacks < 1) errors.Add(new DataError(src, $"{f.Id}: maxStacks는 1 이상이어야 합니다"));
                if (!f.Stackable && f.MaxStacks != 1) errors.Add(new DataError(src, $"{f.Id}: 쌓이지 않는 요인의 maxStacks는 1이어야 합니다"));
                if (!string.IsNullOrEmpty(f.Need))
                {
                    if (!needs.Contains(f.Need)) errors.Add(new DataError(src, $"{f.Id}: 욕구 '{f.Need}'가 없습니다"));
                    if (f.Below <= 0 || f.Below > 100) errors.Add(new DataError(src, $"{f.Id}: below는 0~100이어야 합니다"));
                    if (f.DurationHours != 0) errors.Add(new DataError(src, $"{f.Id}: 욕구 조건형 요인은 지속 시간을 갖지 않습니다"));
                }
            }

            foreach (var t in data.Traits)
                CheckKeys("traits.json", t.Id, "needDecay", t.NeedDecay.Keys, needs, errors);

            var state = data.Balance?.State;
            if (state == null) return;
            foreach (var need in NeedIds.All)
                if (!state.NeedDecayPerHour.TryGetValue(need, out var rate) || rate < 0)
                    errors.Add(new DataError("balance.json", $"state.needDecayPerHour.{need}가 없거나 음수입니다"));
            foreach (var kv in state.SleepNeedDecayMultiplier)
                if (!NeedIds.All.Contains(kv.Key) || kv.Value < 0)
                    errors.Add(new DataError("balance.json", $"state.sleepNeedDecayMultiplier.{kv.Key}: 욕구 ID가 아니거나 음수입니다"));
            if (state.MoodMin >= state.MoodMax)
                errors.Add(new DataError("balance.json", "state.moodMin은 moodMax보다 작아야 합니다"));
        }

        static void ValidateBalance(BalanceDef balance, List<DataError> errors)
        {
            const string source = "balance.json";

            // 02 2.4: 1게임일은 45~90초 범위에서 조정한다.
            if (balance.SecondsPerGameDay < 45f || balance.SecondsPerGameDay > 360f)
                errors.Add(new DataError(source, $"secondsPerGameDay {balance.SecondsPerGameDay}는 45~360이어야 합니다"));

            var speeds = balance.SpeedMultipliers;
            if (speeds == null || speeds.Length == 0)
            {
                errors.Add(new DataError(source, "speedMultipliers가 비어 있습니다"));
            }
            else
            {
                for (int i = 0; i < speeds.Length; i++)
                {
                    if (speeds[i] <= 0)
                        errors.Add(new DataError(source, $"speedMultipliers[{i}]는 양수여야 합니다"));
                    else if (i > 0 && speeds[i] <= speeds[i - 1])
                        errors.Add(new DataError(source, "speedMultipliers는 오름차순이어야 합니다"));
                }
            }

            if (balance.StartHour < 0 || balance.StartHour > 23)
                errors.Add(new DataError(source, $"startHour {balance.StartHour}는 0~23이어야 합니다"));

            var m = balance.Movement;
            if (m == null || m.LifeSpeedBase <= 0f || m.LifeSpeedPerAgi < 0f)
                errors.Add(new DataError(source, "movement.lifeSpeedBase는 양수, lifeSpeedPerAgi는 0 이상이어야 합니다"));
            else if (m.DiagonalStepLength < 1f || m.DiagonalStepLength > 2f)
                errors.Add(new DataError(source, $"movement.diagonalStepLength {m.DiagonalStepLength}는 1~2여야 합니다"));

            var ai = balance.Ai;
            if (ai == null || ai.ScoreMax <= ai.ScoreMin)
                errors.Add(new DataError(source, "ai.scoreMax는 scoreMin보다 커야 합니다"));
            else if (ai.Momentum < 0f || ai.NoiseAmplitude < 0f || ai.NearTieMargin < 0f || ai.ReevaluateMinutes <= 0 || ai.TraceBufferSize <= 0)
                errors.Add(new DataError(source, "ai의 momentum·noiseAmplitude·nearTieMargin은 0 이상, reevaluateMinutes·traceBufferSize는 양수여야 합니다"));
            else if (ai.SkillInputMax <= 0f || ai.InterestInputs == null || ai.InterestInputs.Length != 3 || ai.InterestInputs.Any(v => v < 0f || v > 1f))
                errors.Add(new DataError(source, "ai.skillInputMax는 양수, interestInputs는 0~1 값 3개(없음·흥미·열정)여야 합니다"));

            var info = balance.Info; // 이유 문장 (12.10)
            if (info != null && (info.WhyMin < 0f || info.ConcedeMin < 0f || info.WhyAlsoRatio <= 0f || info.WhyAlsoRatio > 1f || info.WhyStrong <= 0f))
                errors.Add(new DataError(source, "info: whyMin·concedeMin은 0 이상, whyAlsoRatio는 0 초과 1 이하, whyStrong은 양수여야 합니다"));

            var rel = balance.Relations;
            if (rel == null || rel.DecayPerDay < 0f || rel.DecayStartDays < 0f || rel.ExitMargin < 0f || rel.StartingTemplatePairs < 0)
                errors.Add(new DataError(source, "relations: 감쇠·나오는 여유·템플릿 쌍 수는 0 이상이어야 합니다"));
            else
            {
                var labelIds = new HashSet<string>();
                foreach (var l in rel.Labels)
                {
                    if (!labelIds.Add(l.Id ?? "")) errors.Add(new DataError(source, $"relations.labels: '{l.Id}'가 중복됩니다"));
                    if (l.Affinity == null && l.Trust == null && l.Respect == null)
                        errors.Add(new DataError(source, $"relations.labels.{l.Id}: 축 조건이 하나는 있어야 합니다"));
                    foreach (var range in new[] { l.Affinity, l.Trust, l.Respect })
                        if (range != null && (range.Length != 2 || (range[0].HasValue && range[1].HasValue && range[0] > range[1])))
                            errors.Add(new DataError(source, $"relations.labels.{l.Id}: 범위는 [최소, 최대]여야 합니다"));
                    if (l.Importance < 1 || l.Importance > 5) errors.Add(new DataError(source, $"relations.labels.{l.Id}: importance는 1~5"));
                }
                foreach (var id in rel.CohesionLabels.Where(id => !labelIds.Contains(id)))
                    errors.Add(new DataError(source, $"relations.cohesionLabels: '{id}'는 라벨이 아닙니다"));
                foreach (var t in rel.Templates.Where(t => t.AToB == null || t.BToA == null))
                    errors.Add(new DataError(source, $"relations.templates.{t.Id}: aToB·bToA가 필요합니다"));
                if (rel.StartingTemplatePairs > 0 && rel.Templates.Count == 0)
                    errors.Add(new DataError(source, "relations: startingTemplatePairs가 있으면 templates가 필요합니다"));
            }

            var log = balance.Log;
            if (log == null || log.VolatileDays <= 0 || log.VolatileMax <= 0 || log.MaxCausesStored < log.CausesShown || log.CausesShown <= 0
                || log.MinShare < 0f || log.PlayerMinShare < 0f || log.PlayerMinShare > log.MinShare || log.LedgerMinDelta < 0f || log.HalfLifeDays <= 0f
                || log.PermanentImportance < 1 || log.PermanentImportance > 5)
                errors.Add(new DataError(source, "log: 보관 기간·한도·반감기는 양수, maxCausesStored ≥ causesShown, playerMinShare ≤ minShare, permanentImportance 1~5여야 합니다"));
            else if (log.LedgerSizes.Values.Any(v => v <= 0) || !log.LedgerSizes.ContainsKey("loyalty") || !log.LedgerSizes.ContainsKey("stress"))
                errors.Add(new DataError(source, "log.ledgerSizes: 크기는 양수, loyalty·stress가 있어야 합니다"));
            else if (!IsSorted(log.Thresholds.Stress, ascending: true) || !IsSorted(log.Thresholds.LoyaltyBelow, ascending: false) || log.Thresholds.Hysteresis < 0f)
                errors.Add(new DataError(source, "log.thresholds: stress는 오름차순, loyaltyBelow는 내림차순, hysteresis는 0 이상이어야 합니다"));

            var lord = balance.Lord; // 성주의 짬 (24.3, 24.11)
            if (lord == null || lord.AttentionMax < 1 || lord.AttentionStart < 0 || lord.AttentionStart > lord.AttentionMax ||
                lord.AttentionPerDay < 0 || lord.AttentionAfterWave < 0 || lord.AttentionHour < 0 || lord.AttentionHour > 23 ||
                lord.RefilledImportance < 1 || lord.RefilledImportance > 5 || lord.CancelledImportance < 1 || lord.CancelledImportance > 5 ||
                lord.HeldImportance < 2 || lord.HeldImportance > 5)
                errors.Add(new DataError(source, "lord: attentionMax ≥ 1, 0 ≤ attentionStart ≤ attentionMax, attentionPerDay·attentionAfterWave ≥ 0, attentionHour 0~23, 중요도 1~5(heldImportance는 피드에 보이게 2~5)여야 합니다"));

            var g = balance.Generation;
            if (g == null)
            {
                errors.Add(new DataError(source, "generation이 없습니다"));
                return;
            }

            if (g.StatMin < 1 || g.StatMax < g.StatMin)
                errors.Add(new DataError(source, "generation.statMin/statMax 범위가 잘못됐습니다"));
            foreach (var grade in FixedIds.PotentialGrades)
            {
                if (!g.PotentialGrowth.TryGetValue(grade, out var range) || range == null || range.Length != 2 || range[0] < 0 || range[1] < range[0])
                    errors.Add(new DataError(source, $"generation.potentialGrowth.{grade}는 [최소, 최대] 형식이어야 합니다"));
            }
            if (g.StartingResidents < 1)
                errors.Add(new DataError(source, "generation.startingResidents는 1 이상이어야 합니다"));
            if (g.ValuePointsTotal > g.ValueMax * FixedIds.Values.Count)
                errors.Add(new DataError(source, "generation.valuePointsTotal이 가치관 최대치 합보다 큽니다"));
        }

        static void ValidateCharacters(GameData data, List<DataError> errors)
        {
            var raceIds = UniqueIds("races.json", data.Races, r => r.Id, errors);
            var ageIds = UniqueIds("ages.json", data.Ages, a => a.Id, errors);
            var skillIds = UniqueIds("skills.json", data.Skills, s => s.Id, errors);
            var traitIds = UniqueIds("traits.json", data.Traits, t => t.Id, errors);
            UniqueIds("archetypes.json", data.Archetypes, a => a.Id, errors);
            UniqueIds("heroes.json", data.Heroes.Fields, f => f.Id, errors);
            var stats = new HashSet<string>(FixedIds.Stats);
            var values = new HashSet<string>(FixedIds.Values);
            var grades = new HashSet<string>(FixedIds.PotentialGrades);

            foreach (var race in data.Races)
            {
                CheckKeys("races.json", race.Id, "statModifiers", race.StatModifiers.Keys, stats, errors);
                CheckKeys("races.json", race.Id, "attitudes", race.Attitudes.Keys, raceIds, errors);
            }

            foreach (var age in data.Ages)
            {
                CheckKeys("ages.json", age.Id, "statModifiers", age.StatModifiers.Keys, stats, errors);
                CheckKeys("ages.json", age.Id, "potentialChances", age.PotentialChances.Keys, grades, errors);
                float sum = age.PotentialChances.Values.Sum();
                if (Math.Abs(sum - 1f) > 0.001f)
                    errors.Add(new DataError("ages.json", $"{age.Id}: potentialChances 합이 1이 아닙니다 ({sum})"));
            }

            var traitsById = data.Traits.Where(t => t.Id != null).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
            foreach (var trait in data.Traits)
            {
                if (!string.IsNullOrEmpty(trait.Opposite))
                {
                    if (!traitsById.TryGetValue(trait.Opposite, out var opposite))
                        errors.Add(new DataError("traits.json", $"{trait.Id}: opposite '{trait.Opposite}'가 없습니다"));
                    else if (opposite.Opposite != trait.Id)
                        errors.Add(new DataError("traits.json", $"{trait.Id}: opposite '{trait.Opposite}'가 서로를 가리키지 않습니다"));
                }

                CheckKeys("traits.json", trait.Id, "compat", trait.Compat.Keys, traitIds, errors);
                foreach (var pair in trait.Compat)
                {
                    if (traitsById.TryGetValue(pair.Key, out var other) &&
                        (!other.Compat.TryGetValue(trait.Id, out var back) || back != pair.Value))
                        errors.Add(new DataError("traits.json", $"{trait.Id} ↔ {pair.Key}: compat이 대칭이 아닙니다"));
                }

                foreach (var pair in trait.ActionMultipliers)
                    if (pair.Value < 0f)
                        errors.Add(new DataError("traits.json", $"{trait.Id}: actionMultipliers.{pair.Key}는 0 이상이어야 합니다"));
                if (trait.Recognition < 0f) // 인정 욕구 (24.11)
                    errors.Add(new DataError("traits.json", $"{trait.Id}: recognition은 0 이상이어야 합니다"));
            }

            var g = data.Balance?.Generation;
            foreach (var a in data.Archetypes)
            {
                const string src = "archetypes.json";
                if (!GenderIds.IsValid(a.Gender))
                    errors.Add(new DataError(src, $"{a.Id}: 성별에는 male, female, unspecified 중 하나가 필요합니다"));
                if (!raceIds.Contains(a.Race)) errors.Add(new DataError(src, $"{a.Id}: 종족 '{a.Race}'가 없습니다"));
                if (!ageIds.Contains(a.Age)) errors.Add(new DataError(src, $"{a.Id}: 나이대 '{a.Age}'가 없습니다"));

                if (!traitsById.TryGetValue(a.CoreTrait ?? "", out var core))
                    errors.Add(new DataError(src, $"{a.Id}: 핵심 특성 '{a.CoreTrait}'가 없습니다"));
                else if (!core.Generated)
                    errors.Add(new DataError(src, $"{a.Id}: 핵심 특성 '{a.CoreTrait}'는 런 중에 생기는 특성입니다"));

                foreach (var stat in FixedIds.Stats)
                {
                    if (!a.BaseStats.TryGetValue(stat, out var v))
                        errors.Add(new DataError(src, $"{a.Id}: baseStats.{stat}가 없습니다"));
                    else if (g != null && (v < g.StatMin || v > g.StatMax))
                        errors.Add(new DataError(src, $"{a.Id}: baseStats.{stat} {v}가 범위 밖입니다"));
                }
                CheckKeys(src, a.Id, "baseStats", a.BaseStats.Keys, stats, errors);
                CheckKeys(src, a.Id, "baseSkills", a.BaseSkills.Keys, skillIds, errors);
                CheckKeys(src, a.Id, "traitPool", a.TraitPool.Keys, traitIds, errors);
                CheckKeys(src, a.Id, "bannedTraits", a.BannedTraits, traitIds, errors);
                CheckKeys(src, a.Id, "valueBias", a.ValueBias.Keys, values, errors);
                foreach (var pair in a.BaseSkills)
                    if (pair.Value < 0 || pair.Value > 10)
                        errors.Add(new DataError(src, $"{a.Id}: baseSkills.{pair.Key} {pair.Value}는 0~10이어야 합니다"));
                if (g != null && a.ValueBias.Values.Sum() > g.ValuePointsTotal)
                    errors.Add(new DataError(src, $"{a.Id}: valueBias 합이 가치관 총합보다 큽니다"));
                if (!string.IsNullOrEmpty(a.Potential) && !grades.Contains(a.Potential))
                    errors.Add(new DataError(src, $"{a.Id}: 잠재력 '{a.Potential}'가 없습니다"));
            }

            foreach (var field in data.Heroes.Fields)
            {
                CheckKeys("heroes.json", field.Id, "skills", field.Skills, skillIds, errors);
                CheckKeys("heroes.json", field.Id, "stats", field.Stats, stats, errors);
                if (field.Skills.Count == 0) errors.Add(new DataError("heroes.json", $"{field.Id}: skills가 비어 있습니다"));
            }

            if (g != null && data.Archetypes.Count > 0 && data.Archetypes.Count < g.StartingResidents)
                errors.Add(new DataError("archetypes.json", $"원형이 {data.Archetypes.Count}명이라 시작 주민 {g.StartingResidents}명을 뽑을 수 없습니다"));
        }

        static HashSet<string> UniqueIds<T>(string source, IEnumerable<T> items, Func<T, string> id, List<DataError> errors)
        {
            var set = new HashSet<string>();
            foreach (var item in items)
            {
                var value = id(item);
                if (string.IsNullOrEmpty(value)) errors.Add(new DataError(source, "id가 비어 있는 항목이 있습니다"));
                else if (!set.Add(value)) errors.Add(new DataError(source, $"id '{value}'가 중복됩니다"));
            }
            return set;
        }

        static void CheckKeys(string source, string ownerId, string field, IEnumerable<string> keys, HashSet<string> known, List<DataError> errors)
        {
            foreach (var key in keys)
                if (!known.Contains(key))
                    errors.Add(new DataError(source, $"{ownerId}: {field}의 '{key}'가 없는 ID입니다"));
        }
    }
}
