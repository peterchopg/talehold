using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Strings = Talehold.Data.Text.Strings;

namespace Talehold.View.Info
{
    /// <summary>이유 문장의 종류 (12.10 한 줄 요약).</summary>
    public enum WhyKind
    {
        /// <summary>하는 일이 없다. 문장 없음.</summary>
        None,
        /// <summary>전투 결정. 문장 없이 요인 줄을 그대로 보인다 (11 Q92).</summary>
        Battle,
        /// <summary>기록이 지금 행동의 것이 아니고 맞는 상황도 없다. 중립 문장 한 줄.</summary>
        Unknown,
        /// <summary>본문 + 덧붙임.</summary>
        Main,
        /// <summary>태업 틀.</summary>
        Shirk,
        /// <summary>기록이 지금 행동의 것이 아니다. 지금 놓인 상황 한 문장 (12.10 상황 문장). 요인 줄이 없다.</summary>
        Situation,
    }

    /// <summary>문장을 만드는 데 필요한 것만 모은다. Sim 객체 없이 시험할 수 있다.</summary>
    public sealed class WhyContext
    {
        /// <summary>최근 결정 기록 (04 4.11). 없으면 null.</summary>
        public DecisionTrace Trace;
        /// <summary>기록의 고른 행동이 전투 범주인가.</summary>
        public bool BattleDecision;
        /// <summary>지금 행동 ID. 하는 일이 없으면 null.</summary>
        public string ActionId;
        /// <summary>지금 행동의 이름 (대비책).</summary>
        public string ActionName;
        public CharacterId? ActionTarget;
        public long ActionStartTick;
        /// <summary>아직 걸어가는 중 (수행 전).</summary>
        public bool Moving;
        /// <summary>결정 밖의 일(상호작용·성 밖 일·길 치우기·벌목 귀환)에 묶였다.</summary>
        public bool Bound;
        /// <summary>{0}: 지금 행동의 대상 이름.</summary>
        public string TargetName;
        /// <summary>{1}: 지금 행동의 장소 이름.</summary>
        public string PlaceName;
        /// <summary>상호작용에 묶였으면 그 상대 이름 (InteractionSystem.BoundPartner). 아니면 null.</summary>
        public string PartnerName;
        /// <summary>묶은 상호작용 사실에서 이 주민이 말을 건 쪽인가.</summary>
        public bool PartnerSpoke;
        /// <summary>결정 밖의 일 갈래 (DecisionSystem.OutsideWorkOf).</summary>
        public OutsideWork Outside;
        /// <summary>지금 행동이 장면 행동(범주 scene, 17.13)인가.</summary>
        public bool Scene;
        /// <summary>장면을 세운 스토리렛의 이름(why.story.{id}). 키가 없으면 null.</summary>
        public string StoryName;
        /// <summary>자리 행동이면(행동의 결정 사실이 어느 자리의 명령 사실, 24.4) 그 자리의 종류. 아니면 null (12.10 상황 표 4).</summary>
        public string OccasionKind;
        /// <summary>요인의 상대 이름(동기 요인의 대상 등). null을 돌려주면 대상 이름을 쓴다.</summary>
        public Func<ScoreFactor, string> SubjectName;
        /// <summary>대비책에 쓰는 요인 라벨. null이면 LabelKey 문구.</summary>
        public Func<ScoreFactor, string> Label;
    }

    /// <summary>문장 수치 (balance.info, 망설임은 ai.nearTieMargin).</summary>
    public sealed class WhyNumbers
    {
        public float WhyMin = 3f, ConcedeMin = 5f, AlsoRatio = 0.5f, Strong = 15f, TornMargin = 5f;

        public static WhyNumbers From(GameData data) => new WhyNumbers
        {
            WhyMin = data.Balance.Info.WhyMin,
            ConcedeMin = data.Balance.Info.ConcedeMin,
            AlsoRatio = data.Balance.Info.WhyAlsoRatio,
            Strong = data.Balance.Info.WhyStrong,
            TornMargin = data.Balance.Ai.NearTieMargin,
        };
    }

    /// <summary>만든 문장. Text = 본문 + (덧붙임).</summary>
    public sealed class WhyResult
    {
        public WhyKind Kind;
        public string Main;
        public string Also;
        public string Text;
        /// <summary>상황 문장의 갈래(문구 키 why.situation.{갈래}의 끝). 상황 문장이 아니면 null.</summary>
        public string Situation;
        /// <summary>
        /// 첫 문장: 본문(또는 상황·중립 문장) 하나. 덧붙임·망설임은 들지 않는다. 혼자 잘라 써도 뜻이 선다 (12.10).
        /// HUD 주민 카드(07 7.3)가 쓴다. 문장이 없으면 null.
        /// </summary>
        public string First => Main;
        /// <summary>문장에 쓴 요인 (쓴 차례).</summary>
        public readonly List<ScoreFactor> Used = new List<ScoreFactor>();
    }

    /// <summary>
    /// 지금 행동의 이유 문장 (12.10 한 줄 요약, 안 B). 순수 C#이고 Sim 상태는 읽기만 한다. 같은 입력이면 같은 문장이다.
    /// 무엇을 고르고 어떻게 잇는지는 이 클래스에만 둔다. 문구는 strings/ko/why.json, 수치는 balance.info.
    /// 코드는 행동·특성 ID로 가르지 않는다: 요인의 LabelKey와 행동 ID로 키를 만들 뿐이다.
    /// </summary>
    public static class WhySentence
    {
        /// <summary>정보창(ResidentInfo)이 쓰는 문맥: Sim 상태에서 필요한 것만 읽는다.</summary>
        public static WhyContext ContextOf(World world, GameData data, Character c)
        {
            var s = data.Strings;
            var ctx = new WhyContext { Trace = c.Traces?.Latest };
            if (ctx.Trace != null)
                ctx.BattleDecision = data.Actions.Find(a => a.Id == ctx.Trace.Chosen.ActionId)?.Category == ActionCategories.Battle;
            var action = c.Action;
            if (action != null)
            {
                ctx.ActionId = action.Def.Id;
                ctx.ActionName = ResidentInfo.ActionName(data, action.Def.Id);
                ctx.ActionTarget = action.Target;
                ctx.ActionStartTick = action.StartTick;
                ctx.Moving = !action.Performing;
                ctx.TargetName = action.Target.HasValue ? world.Characters.Get(action.Target.Value)?.Name : null;
                string place = LifeActionSystem.PlaceOf(world, action.Def.Exec, c, data);
                ctx.PlaceName = place != null && s.Has("why.place." + place) ? s.Get("why.place." + place)
                    : place != null && s.Has("place." + place) ? s.Get("place." + place) : s.Get("why.place.none");
                // 장면 행동 (17.13): 행동의 결정 사실이 그 스토리렛 사실이다. 이름 키가 있으면 쓴다 (12.10 상황 문장)
                if (action.Def.Category == ActionCategories.Scene)
                {
                    ctx.Scene = true;
                    var story = action.DecisionFact.IsValid ? world.Log.Get(action.DecisionFact) : null;
                    string nameKey = story?.SubType == null ? null : "why.story." + story.SubType;
                    ctx.StoryName = nameKey != null && s.Has(nameKey) ? s.Get(nameKey) : null;
                    ctx.OccasionKind = OccasionKindOf(world, action.DecisionFact);
                }
            }
            // 상호작용에 묶인 동안: 말을 건 쪽(행동이 상호작용)은 그 결정의 이유가 맞고, 말을 받은 쪽은 아니다.
            bool talking = c.BusyUntilTick > world.Clock.Tick && action?.Def.Exec?.Kind != ExecKinds.Interact;
            ctx.Outside = DecisionSystem.OutsideWorkOf(world, c);
            ctx.Bound = talking || DecisionSystem.OutsideDecision(world, c);
            var partner = Talehold.Sim.Social.InteractionSystem.BoundPartner(world, c, out bool spoke);
            if (partner.HasValue)
            {
                ctx.PartnerName = world.Characters.Get(partner.Value)?.Name;
                ctx.PartnerSpoke = spoke;
            }
            ctx.SubjectName = f => f.Kind == FactorKind.Motive && int.TryParse(f.Source, out int id)
                ? world.Characters.Get(new CharacterId(id))?.Name : null;
            ctx.Label = f => ResidentInfo.FactorLabel(data, f);
            return ctx;
        }

        /// <summary>그 결정 사실이 명령 사실인 자리의 종류 (12.10 상황 표 4). 없으면 null.</summary>
        static string OccasionKindOf(World world, EntryId decision)
        {
            if (!decision.IsValid || world.Occasions == null) return null;
            foreach (var r in world.Occasions.All)
                if (r.CommandFact == decision) return r.Kind;
            return null;
        }

        public static WhyResult Build(WhyContext ctx, Strings s, WhyNumbers n)
        {
            var r = new WhyResult();
            var t = ctx.Trace;
            if (t != null && ctx.BattleDecision) { r.Kind = WhyKind.Battle; return r; }
            // 하는 일이 없어도 묶인 상호작용·결정 밖의 일은 상황 문장으로 쓴다
            if (ctx.ActionId == null && ctx.PartnerName == null && ctx.Outside == OutsideWork.None) { r.Kind = WhyKind.None; return r; }
            if (!Matches(ctx))
            {
                if (Situation(ctx, s, r)) return r;
                r.Kind = WhyKind.Unknown;
                r.Main = r.Text = s.Get("why.frame.unknown");
                return r;
            }

            string chosenId = t.Chosen.ActionId;
            var pros = Positives(t.Chosen, n);
            ScoreFactor? lead = pros.Count > 0 ? pros[0] : Momentum(t.Chosen);
            string act = Act(ctx, s);

            if ((t.Flags & DecisionFlags.Refusal) != 0 && t.BestCompliant != null)
            {
                r.Kind = WhyKind.Shirk;
                var grievance = Grievance(t.BestCompliant, n);
                string reason = null;
                if (grievance.HasValue)
                {
                    reason = Pro(grievance.Value, t.BestCompliant.ActionId, ctx, s, n);
                    r.Used.Add(grievance.Value);
                }
                else if (lead.HasValue)
                {
                    reason = Pro(lead.Value, chosenId, ctx, s, n);
                    r.Used.Add(lead.Value);
                }
                r.Main = reason == null ? s.Get("why.frame.shirk.bare", act) : s.Get("why.frame.shirk", reason, act);
                if (grievance.HasValue && pros.Count > 0)
                {
                    r.Also = AlsoText(pros[0], chosenId, ctx, s);
                    if (r.Also != null) r.Used.Add(pros[0]);
                }
                return Done(r);
            }

            r.Kind = WhyKind.Main;
            var (con, conText) = Concession(t.Chosen, chosenId, ctx, s, n);
            // 양보절만 있고 이유가 문턱 아래뿐이면 가장 큰 양 요인을 이유로 쓴다("잘 시간은 아니지만 잠을 잔다"처럼 끊기지 않게).
            // 양 요인이 하나도 없으면 양보절도 버린다: "~지만"이 받칠 이유 없이 매달리지 않게 (12.10 이유 행)
            if (!lead.HasValue && conText != null)
            {
                lead = Largest(t.Chosen);
                if (!lead.HasValue) conText = null;
            }
            string why = null;
            if (lead.HasValue)
            {
                why = Pro(lead.Value, chosenId, ctx, s, n);
                r.Used.Add(lead.Value);
            }
            if (conText != null)
            {
                why = why == null ? conText : s.Get("why.frame.concede", conText, why);
                r.Used.Insert(0, con);
            }
            r.Main = why == null ? s.Get("why.frame.bare", act) : s.Get("why.frame.main", why, act);
            // 덧붙임: 둘째 이유부터 차례로, 첫째의 whyAlsoRatio 이상이고 덧붙임 문구가 있는 첫째
            for (int i = 1; i < pros.Count && r.Also == null && pros[i].Delta >= n.AlsoRatio * pros[0].Delta; i++)
            {
                r.Also = AlsoText(pros[i], chosenId, ctx, s);
                if (r.Also != null) r.Used.Add(pros[i]);
            }
            if (r.Also == null) r.Also = Torn(t, s, n);
            return Done(r);
        }

        /// <summary>요인 줄([자세히]·툴팁)을 붙이는 문장인가: 지금 행동의 결정 기록으로 만든 문장(본문·태업)과 전투 결정.</summary>
        public static bool HasDetail(WhyResult r) => r != null && (r.Kind == WhyKind.Main || r.Kind == WhyKind.Shirk || r.Kind == WhyKind.Battle);

        /// <summary>
        /// 상황 문장 (12.10 상황 표): 묶인 상호작용(받은 쪽·건 쪽) → 결정 밖의 일 갈래 → 장면 행동. 맞는 것이 없으면 false.
        /// 갈래는 Sim이 주는 값이고 문구는 why.situation.{갈래}를 이어 찾는다. 행동·스토리렛·상호작용 ID로 가르지 않는다.
        /// </summary>
        static bool Situation(WhyContext ctx, Strings s, WhyResult r)
        {
            string branch = null, text = null;
            if (ctx.PartnerName != null)
            {
                branch = ctx.PartnerSpoke ? "Talking" : "Listening";
                text = s.Get("why.situation." + branch, ctx.PartnerName);
            }
            else if (ctx.Outside != OutsideWork.None)
            {
                branch = ctx.Outside.ToString();
                text = s.Get("why.situation." + branch);
            }
            else if (ctx.Scene && ctx.OccasionKind != null && s.Has(OccasionKey(ctx)))
            {
                // 자리 행동 (12.10 상황 표 4): 가는 중이면 .go. 키는 종류를 이어 붙여 찾고, 없는 종류는 장면 줄로 간다
                branch = OccasionKey(ctx).Substring("why.situation.".Length);
                text = s.Get(OccasionKey(ctx));
            }
            else if (ctx.Scene && ctx.ActionId != null)
            {
                branch = ctx.StoryName != null ? "scene" : "scene.bare";
                text = s.Get("why.situation." + branch, ctx.StoryName ?? "", Act(ctx, s));
            }
            if (text == null) return false;
            r.Kind = WhyKind.Situation;
            r.Situation = branch;
            r.Main = r.Text = text;
            return true;
        }

        static string OccasionKey(WhyContext ctx) => "why.situation.occasion." + ctx.OccasionKind + (ctx.Moving ? ".go" : "");

        static WhyResult Done(WhyResult r)
        {
            r.Text = r.Also == null ? r.Main : r.Main + " " + r.Also;
            return r;
        }

        /// <summary>기록 확인 (12.10): 고른 행동·대상이 지금 것이고, 행동 시작 이후의 기록이고, 결정 밖의 일에 묶이지 않았다.</summary>
        static bool Matches(WhyContext ctx)
        {
            var t = ctx.Trace;
            return t != null && !ctx.Bound && t.Chosen.ActionId == ctx.ActionId
                   && Nullable.Equals(t.Chosen.Target, ctx.ActionTarget) && t.Tick >= ctx.ActionStartTick;
        }

        /// <summary>|delta| 내림차순, 같으면 LabelKey 서수 순 (결정론).</summary>
        static int ByWeight(ScoreFactor a, ScoreFactor b)
        {
            int c = Math.Abs(b.Delta).CompareTo(Math.Abs(a.Delta));
            return c != 0 ? c : string.CompareOrdinal(a.LabelKey, b.LabelKey);
        }

        /// <summary>이유가 될 수 있는 양 요인: delta ≥ whyMin. 변덕·기본·관성은 뺀다.</summary>
        static List<ScoreFactor> Positives(ActionScore score, WhyNumbers n)
        {
            var list = new List<ScoreFactor>();
            foreach (var f in score.Factors)
                if (f.LabelKey != null && f.Kind != FactorKind.Noise && f.Kind != FactorKind.Base && f.Kind != FactorKind.Momentum && f.Delta >= n.WhyMin)
                    list.Add(f);
            list.Sort(ByWeight);
            return list;
        }

        /// <summary>문턱과 상관없이 가장 큰 양 요인(관성 포함, 변덕·기본 제외). 없으면 null.</summary>
        static ScoreFactor? Largest(ActionScore score)
        {
            ScoreFactor? best = null;
            foreach (var f in score.Factors)
                if (f.LabelKey != null && f.Kind != FactorKind.Noise && f.Kind != FactorKind.Base && f.Delta > 0f
                    && (!best.HasValue || ByWeight(f, best.Value) < 0)) best = f;
            return best;
        }

        /// <summary>관성: 다른 이유가 문턱 아래일 때만 "하던 대로".</summary>
        static ScoreFactor? Momentum(ActionScore score)
        {
            foreach (var f in score.Factors)
                if (f.Kind == FactorKind.Momentum && f.Delta > 0f && f.LabelKey != null) return f;
            return null;
        }

        /// <summary>태업의 불만: 직무 후보의 명령 요인 가운데 delta ≤ −whyMin인 첫째.</summary>
        static ScoreFactor? Grievance(ActionScore work, WhyNumbers n)
        {
            var list = new List<ScoreFactor>();
            foreach (var f in work.Factors)
                if (f.LabelKey != null && f.Kind == FactorKind.Order && f.Delta <= -n.WhyMin) list.Add(f);
            if (list.Count == 0) return null;
            list.Sort(ByWeight);
            return list[0];
        }

        /// <summary>양보절: |delta| ≥ concedeMin인 음 요인 가운데 .con 문구가 있는 첫째. 없으면 생략.</summary>
        static (ScoreFactor factor, string text) Concession(ActionScore score, string actionId, WhyContext ctx, Strings s, WhyNumbers n)
        {
            var list = new List<ScoreFactor>();
            foreach (var f in score.Factors)
                if (f.LabelKey != null && f.Kind != FactorKind.Noise && f.Kind != FactorKind.Base && -f.Delta >= n.ConcedeMin) list.Add(f);
            list.Sort(ByWeight);
            foreach (var f in list)
            {
                string text = Piece(f, "con", actionId, Math.Abs(f.Delta) >= n.Strong, ctx, s);
                if (text != null) return (f, text);
            }
            return (default, null);
        }

        /// <summary>이유 연결형. 없으면 {LabelKey}.reason(동기 reasonKey), 그것도 없으면 "{라벨} 때문에".</summary>
        static string Pro(ScoreFactor f, string actionId, WhyContext ctx, Strings s, WhyNumbers n)
        {
            string text = Piece(f, "pro", actionId, Math.Abs(f.Delta) >= n.Strong, ctx, s);
            if (text != null) return text;
            string reason = f.LabelKey + ".reason";
            if (s.Has(reason)) return s.Get(reason, Subject(ctx, f), ctx.PlaceName ?? "");
            string label = ctx.Label != null ? ctx.Label(f) : s.Get(f.LabelKey);
            return s.Get("why.fallback.pro", label);
        }

        /// <summary>덧붙임 문장: .also, 없으면 .fact를 덧붙임 틀에, 둘 다 없으면 null.</summary>
        static string AlsoText(ScoreFactor f, string actionId, WhyContext ctx, Strings s)
        {
            string also = Piece(f, "also", actionId, false, ctx, s);
            if (also != null) return also;
            string fact = Piece(f, "fact", actionId, false, ctx, s);
            return fact == null ? null : s.Get("why.frame.also.fallback", fact);
        }

        /// <summary>망설임: 2위가 다른 행동이고 점수 차가 근소 차이 미만이면 2위의 .want. 문구가 없으면 null.</summary>
        static string Torn(DecisionTrace t, Strings s, WhyNumbers n)
        {
            var second = t.RunnerUp;
            if (second == null || second.ActionId == t.Chosen.ActionId) return null;
            if (Math.Abs(t.Chosen.Score - second.Score) >= n.TornMargin) return null;
            string key = "why.act." + second.ActionId + ".want";
            return s.Has(key) ? s.Get("why.frame.torn", s.Get(key)) : null;
        }

        /// <summary>행동 서술: 가는 중이면 .go(없으면 .do), 하는 중이면 .do. 없으면 행동 이름 대비책.</summary>
        static string Act(WhyContext ctx, Strings s)
        {
            string head = "why.act." + ctx.ActionId;
            string key = ctx.Moving && s.Has(head + ".go") ? head + ".go" : s.Has(head + ".do") ? head + ".do" : null;
            if (key == null) return s.Get(ctx.Moving ? "why.fallback.act.go" : "why.fallback.act", ctx.ActionName ?? ctx.ActionId);
            return s.Get(key, ctx.TargetName ?? "", ctx.PlaceName ?? "");
        }

        /// <summary>
        /// 요인 조각 찾기: why.{라벨}@{행동}.{꼴}(.strong) → why.{라벨}.{꼴}(.strong). 세다면 .strong을 먼저. 없으면 null.
        /// </summary>
        static string Piece(ScoreFactor f, string form, string actionId, bool strong, WhyContext ctx, Strings s)
        {
            string at = "why." + f.LabelKey + "@" + actionId + "." + form;
            string plain = "why." + f.LabelKey + "." + form;
            string key = strong && s.Has(at + ".strong") ? at + ".strong"
                : s.Has(at) ? at
                : strong && s.Has(plain + ".strong") ? plain + ".strong"
                : s.Has(plain) ? plain : null;
            return key == null ? null : s.Get(key, Subject(ctx, f), ctx.PlaceName ?? "");
        }

        static string Subject(WhyContext ctx, ScoreFactor f) => ctx.SubjectName?.Invoke(f) ?? ctx.TargetName ?? "";
    }
}
