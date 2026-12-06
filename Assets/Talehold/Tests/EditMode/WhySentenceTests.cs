using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Talehold.Sim.AI;
using Talehold.Sim.Core;
using Talehold.View.Info;
using Strings = Talehold.Data.Text.Strings;

namespace Talehold.Tests
{
    /// <summary>
    /// 12.10 이유 문장 (12.13 단계 9). 문구와 결정 기록은 인라인으로 만든다: 실제 why.json 문구가 바뀌어도 규칙 시험은 흔들리지 않는다.
    /// </summary>
    public class WhySentenceTests
    {
        const string Hunger = "input.self.need.hunger";
        const string Meal = "input.schedule.meal";
        const string Fatigue = "input.self.fatigue";
        const string Recreation = "input.self.need.recreation";

        static Strings S(params (string key, string text)[] extra)
        {
            var d = new Dictionary<string, string>
            {
                ["why.frame.main"] = "{0} {1}.",
                ["why.frame.bare"] = "{0}.",
                ["why.frame.concede"] = "{0}, {1}",
                ["why.frame.also.fallback"] = "게다가 {0}.",
                ["why.frame.torn"] = "{0} 마음도 없지 않다.",
                ["why.frame.shirk"] = "{0} 맡은 일 대신 {1}.",
                ["why.frame.shirk.bare"] = "맡은 일 대신 {0}.",
                ["why.frame.unknown"] = "까닭은 아직 알 수 없다.",
                ["why.fallback.pro"] = "{0} 때문에",
                ["why.fallback.act"] = "{0:을/를} 한다",
                ["why.fallback.act.go"] = "{0:을/를} 하러 간다",
                ["why.act.L3_Eat.go"] = "{1}으로 밥을 먹으러 간다",
                ["why.act.L3_Eat.do"] = "밥을 먹는다",
                ["why.act.L3_Eat.want"] = "밥을 먹고 싶은",
                ["why.act.L5_Rest.do"] = "자리에 앉아 쉰다",
                ["why.act.L5_Rest.want"] = "가만히 앉아 쉬고 싶은",
                ["why.act.L7_Socialize.do"] = "{0:와/과} 이야기를 나눈다",
                ["why.act.L1_Work.do"] = "{1}에서 일한다",
                ["why." + Hunger + ".pro"] = "배가 고파서",
                ["why." + Hunger + ".pro.strong"] = "배가 몹시 고파서",
                ["why." + Hunger + ".also"] = "배도 고프다.",
                ["why." + Meal + ".pro"] = "식사 시간이라",
                ["why." + Meal + ".also"] = "마침 식사 시간이기도 하다.",
                ["why." + Fatigue + ".con"] = "몸이 무겁지만",
                ["why." + Recreation + ".pro"] = "여유가 그리워서",
                ["why." + Recreation + ".also"] = "여유도 그립다.",
                ["why.ai.momentum.pro"] = "하던 대로",
                ["why." + Grievance.Misfit + ".pro"] = "못하는 일이라",
                ["input.self.interest"] = "흥미",
                ["why.situation.Listening"] = "{0}의 말을 듣고 있다.",
                ["why.situation.Talking"] = "{0:와/과} 이야기를 나누고 있다.",
                ["why.situation.scene"] = "{0} 일로 {1}.",
                ["why.situation.scene.bare"] = "{1}.",
                ["why.situation.OutdoorTask"] = "성주가 맡긴 성 밖 일을 하고 있다.",
                ["why.situation.TimberReturn"] = "벤 나무를 지고 돌아오고 있다.",
                ["why.act.S4_SceneToast.do"] = "{0:와/과} 잔을 부딪친다",
            };
            foreach (var (key, text) in extra) d[key] = text;
            return new Strings(d);
        }

        static WhyNumbers N() => new WhyNumbers { WhyMin = 3f, ConcedeMin = 5f, AlsoRatio = 0.5f, Strong = 15f, TornMargin = 5f };

        static ScoreFactor F(string label, float delta, FactorKind kind = FactorKind.Consideration) => new ScoreFactor(kind, label, delta, label);

        static ActionScore A(string id, float score, params ScoreFactor[] factors) => new ActionScore(id, null, score, factors.ToList());

        static DecisionTrace T(ActionScore chosen, ActionScore runnerUp = null, long tick = 10) =>
            new DecisionTrace(tick, new CharacterId(1), chosen, runnerUp);

        static WhyContext Ctx(DecisionTrace t, string actionId = null, bool moving = false) => new WhyContext
        {
            Trace = t,
            ActionId = actionId ?? t?.Chosen.ActionId,
            ActionTarget = t?.Chosen.Target,
            ActionStartTick = 5,
            Moving = moving,
            PlaceName = "식당",
        };

        static WhyResult Build(WhyContext ctx, Strings s = null) => WhySentence.Build(ctx, s ?? S(), N());

        [Test]
        public void WhySentence_TopPositiveFactor_LeadsTheSentence()
        {
            var r = Build(Ctx(T(A("L3_Eat", 40f, F(Meal, 2.9f), F(Hunger, 12f)))));
            Assert.AreEqual(WhyKind.Main, r.Kind);
            Assert.AreEqual("배가 고파서 밥을 먹는다.", r.Text, "whyMin 아래 요인은 이유가 되지 않는다");
            Assert.AreEqual(Hunger, r.Used.Single().LabelKey);

            var going = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f))), moving: true));
            Assert.AreEqual("배가 고파서 식당으로 밥을 먹으러 간다.", going.Text, "가는 중이면 .go, 장소는 {1}");

            var strong = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 15f)))));
            Assert.AreEqual("배가 몹시 고파서 밥을 먹는다.", strong.Text, "|delta| ≥ whyStrong이면 .strong");
        }

        [Test]
        public void WhySentence_SecondFactorAboveRatio_AddsAlsoSentence()
        {
            var r = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f), F(Meal, 6f)))));
            Assert.AreEqual("배가 고파서 밥을 먹는다. 마침 식사 시간이기도 하다.", r.Text);
            Assert.AreEqual("마침 식사 시간이기도 하다.", r.Also);

            var below = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f), F(Meal, 5.9f)))));
            Assert.AreEqual("배가 고파서 밥을 먹는다.", below.Text, "첫째의 whyAlsoRatio 미만이면 덧붙이지 않는다");

            // 둘째에 덧붙임 문구가 없으면 셋째로 넘어간다
            var skip = Build(Ctx(T(A("L3_Eat", 40f, F(Recreation, 14f), F("input.self.interest", 10f), F(Hunger, 8f)))));
            Assert.AreEqual("여유가 그리워서 밥을 먹는다. 배도 고프다.", skip.Text);
        }

        [Test]
        public void WhySentence_NegativeAboveConcedeMin_AddsConcessionFirst()
        {
            var r = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f), F(Fatigue, -5f)))));
            Assert.AreEqual("몸이 무겁지만, 배가 고파서 밥을 먹는다.", r.Text);
            Assert.AreEqual(Fatigue, r.Used[0].LabelKey, "양보절이 이유 앞");

            var weak = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f), F(Fatigue, -4.9f)))));
            Assert.AreEqual("배가 고파서 밥을 먹는다.", weak.Text, "concedeMin 미만은 생략");

            var noCon = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f), F(Meal, -9f)))));
            Assert.AreEqual("배가 고파서 밥을 먹는다.", noCon.Text, ".con 문구가 없는 요인은 양보절이 되지 않는다");

            var leadless = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 2f), F(Fatigue, -6f)))));
            Assert.AreEqual("몸이 무겁지만, 배가 고파서 밥을 먹는다.", leadless.Text, "양보절만 남으면 가장 큰 양 요인을 이유로 쓴다");
        }

        [Test]
        public void WhySentence_ConcessionWithoutAnyPositive_DropsConcession()
        {
            // 12.10 이유 행: 받칠 양 요인이 하나도 없으면 "~지만"을 매달지 않는다
            var r = Build(Ctx(T(A("L3_Eat", 40f, F(Fatigue, -6f), F(Hunger, -2f), F("ai.noise", 2f, FactorKind.Noise)))));
            Assert.AreEqual("밥을 먹는다.", r.Text);
            Assert.AreEqual(0, r.Used.Count, "쓴 요인이 없다");
        }

        [Test]
        public void WhySentence_NoiseAndMomentum_NeverLeadWhenOthersPass()
        {
            var r = Build(Ctx(T(A("L3_Eat", 40f, F("ai.noise", 20f, FactorKind.Noise), F("ai.momentum", 15f, FactorKind.Momentum), F(Hunger, 4f)))));
            Assert.AreEqual("배가 고파서 밥을 먹는다.", r.Text);

            var momentum = Build(Ctx(T(A("L3_Eat", 40f, F("ai.noise", 20f, FactorKind.Noise), F("ai.momentum", 15f, FactorKind.Momentum), F(Hunger, 2f)))));
            Assert.AreEqual("하던 대로 밥을 먹는다.", momentum.Text, "다른 이유가 문턱 아래면 관성");

            var noise = Build(Ctx(T(A("L3_Eat", 40f, F("ai.noise", 20f, FactorKind.Noise), F("base", 30f, FactorKind.Base)))));
            Assert.AreEqual("밥을 먹는다.", noise.Text, "변덕·기본만 있으면 이유 없이 행동만");
        }

        [Test]
        public void WhySentence_NearTieRunnerUp_AddsTornSentence()
        {
            var near = Build(Ctx(T(A("L3_Eat", 50f, F(Hunger, 12f)), A("L5_Rest", 45.1f))));
            Assert.AreEqual("배가 고파서 밥을 먹는다. 가만히 앉아 쉬고 싶은 마음도 없지 않다.", near.Text);

            var far = Build(Ctx(T(A("L3_Eat", 50f, F(Hunger, 12f)), A("L5_Rest", 45f))));
            Assert.AreEqual("배가 고파서 밥을 먹는다.", far.Text, "차가 근소 차이 이상이면 망설임 없음");

            var same = Build(Ctx(T(A("L3_Eat", 50f, F(Hunger, 12f)), A("L3_Eat", 49f))));
            Assert.AreEqual("배가 고파서 밥을 먹는다.", same.Text, "2위가 같은 행동이면 망설임 없음");

            var also = Build(Ctx(T(A("L3_Eat", 50f, F(Hunger, 12f), F(Meal, 8f)), A("L5_Rest", 49f))));
            Assert.AreEqual("배가 고파서 밥을 먹는다. 마침 식사 시간이기도 하다.", also.Text, "덧붙임이 있으면 망설임은 쓰지 않는다 (최대 두 문장)");
        }

        [Test]
        public void WhySentence_Refusal_UsesGrievanceFromCompliant()
        {
            var work = A("L1_Work", 30f, F("ai.order", 14f, FactorKind.Order), F(Grievance.Misfit, -12f, FactorKind.Order));
            var t = T(A("L5_Rest", 33f, F(Recreation, 10f)), work);
            t.BestCompliant = work;
            t.Flags = DecisionFlags.Refusal;
            var r = Build(Ctx(t));
            Assert.AreEqual(WhyKind.Shirk, r.Kind);
            Assert.AreEqual("못하는 일이라 맡은 일 대신 자리에 앉아 쉰다. 여유도 그립다.", r.Text);
            Assert.AreEqual(Grievance.Misfit, r.Used[0].LabelKey, "이유는 직무 후보의 불만");

            var plain = T(A("L5_Rest", 33f, F(Recreation, 10f)), work);
            plain.BestCompliant = A("L1_Work", 30f, F("ai.order", 14f, FactorKind.Order));
            plain.Flags = DecisionFlags.Refusal;
            Assert.AreEqual("여유가 그리워서 맡은 일 대신 자리에 앉아 쉰다.", Build(Ctx(plain)).Text, "불만이 문턱 아래면 고른 행동의 이유");

            var noWork = T(A("L5_Rest", 33f, F(Recreation, 10f)));
            noWork.Flags = DecisionFlags.Refusal;
            Assert.AreEqual(WhyKind.Main, Build(Ctx(noWork)).Kind, "직무 후보 기록이 없으면 보통 문장");
        }

        [Test]
        public void WhySentence_SceneAction_ShowsNeutralNotPastReason()
        {
            var t = T(A("L3_Eat", 40f, F(Hunger, 12f)));
            var r = Build(Ctx(t, actionId: "S1_SceneTalk"));
            Assert.AreEqual(WhyKind.Unknown, r.Kind);
            Assert.AreEqual("까닭은 아직 알 수 없다.", r.Text);
            StringAssert.DoesNotContain("배가", r.Text, "지난 결정의 이유를 장면 행동에 붙이지 않는다");
        }

        [Test]
        public void WhySentence_TraceForOtherAction_ShowsNeutral()
        {
            var t = new DecisionTrace(10, new CharacterId(1), new ActionScore("L7_Socialize", new CharacterId(2), 40f, new[] { F(Hunger, 12f) }), null);

            var otherTarget = Ctx(t);
            otherTarget.ActionTarget = new CharacterId(3);
            Assert.AreEqual(WhyKind.Unknown, Build(otherTarget).Kind, "대상이 다르면 다른 결정");

            var older = Ctx(t);
            older.ActionStartTick = 11;
            Assert.AreEqual(WhyKind.Unknown, Build(older).Kind, "행동 시작 전의 기록");

            var bound = Ctx(t);
            bound.Bound = true;
            Assert.AreEqual(WhyKind.Unknown, Build(bound).Kind, "결정 밖의 일에 묶였다");

            Assert.AreEqual(WhyKind.Unknown, Build(Ctx(null, actionId: "L3_Eat")).Kind, "기록이 없다");
            Assert.AreEqual(WhyKind.None, Build(new WhyContext { Trace = t }).Kind, "하는 일이 없으면 문장 없음");

            var battle = Ctx(t);
            battle.BattleDecision = true;
            var b = Build(battle);
            Assert.AreEqual(WhyKind.Battle, b.Kind);
            Assert.IsNull(b.Text, "전투 결정은 문장을 만들지 않는다 (11 Q92)");
        }

        [Test]
        public void WhySentence_MissingKey_FallsBackToLabel()
        {
            var r = Build(Ctx(T(A("L3_Eat", 40f, F("input.self.interest", 10f)))));
            Assert.AreEqual("흥미 때문에 밥을 먹는다.", r.Text, "why 키가 없으면 라벨 대비책");

            var unknownAction = Ctx(T(A("L99_Stroll", 40f, F(Hunger, 12f))));
            unknownAction.ActionName = "산책";
            Assert.AreEqual("배가 고파서 산책을 한다.", Build(unknownAction).Text, "행동 문구가 없으면 이름 대비책");

            var labelled = Ctx(T(A("L3_Eat", 40f, F("input.self.interest", 10f))));
            labelled.Label = f => "일솜씨";
            Assert.AreEqual("일솜씨 때문에 밥을 먹는다.", Build(labelled).Text, "정보창 라벨이 있으면 그것을 쓴다");
        }

        [Test]
        public void WhySentence_SameTrace_SameSentence()
        {
            var a = Build(Ctx(T(A("L3_Eat", 40f, F(Meal, 7f), F(Hunger, 12f), F(Fatigue, -6f)))));
            var b = Build(Ctx(T(A("L3_Eat", 40f, F(Fatigue, -6f), F(Hunger, 12f), F(Meal, 7f)))));
            Assert.AreEqual(a.Text, b.Text, "요인 순서와 상관없이 같은 문장");
            Assert.AreEqual(a.Text, Build(Ctx(T(A("L3_Eat", 40f, F(Meal, 7f), F(Hunger, 12f), F(Fatigue, -6f))))).Text);

            // 같은 세기면 LabelKey 서수 순: input.schedule.meal < input.self.need.hunger
            var tie = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 10f), F(Meal, 10f)))));
            Assert.AreEqual("식사 시간이라 밥을 먹는다. 배도 고프다.", tie.Text);
        }

        // ---------- 상황 문장 (12.10 상황 표) ----------

        [Test]
        public void WhySentence_BoundListener_SaysListeningTo()
        {
            // 남이 건 말을 받는 중: 지난 결정(식사)의 이유 대신 상대 이름을 넣은 상황 문장
            var ctx = Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f))), actionId: "L5_Rest");
            ctx.Bound = true;
            ctx.PartnerName = "브론";
            var r = Build(ctx);
            Assert.AreEqual(WhyKind.Situation, r.Kind);
            Assert.AreEqual("Listening", r.Situation);
            Assert.AreEqual("브론의 말을 듣고 있다.", r.Text);
            StringAssert.DoesNotContain("배가", r.Text, "지난 결정의 이유를 쓰지 않는다");

            var idle = Ctx(null);
            idle.PartnerName = "브론";
            Assert.AreEqual("브론의 말을 듣고 있다.", Build(idle).Text, "하던 일이 없어도 묶였으면 상황 문장");
        }

        [Test]
        public void WhySentence_BoundSpeakerWithoutRecord_SaysTalkingWith()
        {
            // 자기가 건 상호작용에 묶였는데 기록이 맞지 않는다(기록 없음): 건 쪽 문장, 조사는 받침에 맞춘다 (07 7.12)
            var ctx = Ctx(null, actionId: "L7_Socialize");
            ctx.PartnerName = "미라";
            ctx.PartnerSpoke = true;
            var r = Build(ctx);
            Assert.AreEqual(WhyKind.Situation, r.Kind);
            Assert.AreEqual("Talking", r.Situation);
            Assert.AreEqual("미라와 이야기를 나누고 있다.", r.Text);
            ctx.PartnerName = "이안";
            Assert.AreEqual("이안과 이야기를 나누고 있다.", Build(ctx).Text);

            // 기록이 지금 행동의 것이면 상대가 있어도 본문 문장이다 (말을 건 쪽의 결정 이유가 맞다)
            var t = new DecisionTrace(10, new CharacterId(1), new ActionScore("L7_Socialize", new CharacterId(2), 40f, new[] { F(Hunger, 12f) }), null);
            var matched = Ctx(t);
            matched.PartnerName = "미라";
            matched.PartnerSpoke = true;
            matched.TargetName = "미라";
            Assert.AreEqual(WhyKind.Main, Build(matched).Kind);
        }

        [Test]
        public void WhySentence_SceneAction_UsesSituationFrame()
        {
            // 장면 행동 (17.13): 사건 이름 키가 있으면 "{사건} 일로 {행동}.", 없으면 행동 서술만
            var t = T(A("L3_Eat", 40f, F(Hunger, 12f)));
            var ctx = Ctx(t, actionId: "S4_SceneToast");
            ctx.Scene = true;
            ctx.TargetName = "토르";
            var bare = Build(ctx);
            Assert.AreEqual(WhyKind.Situation, bare.Kind);
            Assert.AreEqual("scene.bare", bare.Situation);
            Assert.AreEqual("토르와 잔을 부딪친다.", bare.Text);

            ctx.StoryName = "승전";
            var named = Build(ctx);
            Assert.AreEqual("scene", named.Situation);
            Assert.AreEqual("승전 일로 토르와 잔을 부딪친다.", named.Text);
            StringAssert.DoesNotContain("배가", named.Text, "지난 결정의 이유를 장면 행동에 붙이지 않는다");
        }

        [Test]
        public void WhySentence_OutsideWork_UsesSituationKey()
        {
            // 결정 밖의 일: 갈래 이름으로 why.situation.{갈래}를 찾는다
            var ctx = Ctx(T(A("L1_Work", 40f, F(Hunger, 12f))));
            ctx.Bound = true;
            ctx.Outside = OutsideWork.OutdoorTask;
            var r = Build(ctx);
            Assert.AreEqual(WhyKind.Situation, r.Kind);
            Assert.AreEqual("OutdoorTask", r.Situation);
            Assert.AreEqual("성주가 맡긴 성 밖 일을 하고 있다.", r.Text);

            var carry = Ctx(null);
            carry.Outside = OutsideWork.TimberReturn;
            Assert.AreEqual("벤 나무를 지고 돌아오고 있다.", Build(carry).Text, "하는 일이 없어도 결정 밖의 일이면 상황 문장");

            // 상호작용 상대가 있으면 그쪽이 먼저다 (12.10 상황 표 차례)
            ctx.PartnerName = "브론";
            Assert.AreEqual("Listening", Build(ctx).Situation);
        }

        [Test]
        public void WhySentence_NoRecord_NeutralSentence()
        {
            // 맞는 상황이 없으면(불러온 직후 기록 없음 등) 중립 문장
            var r = Build(Ctx(null, actionId: "L3_Eat"));
            Assert.AreEqual(WhyKind.Unknown, r.Kind);
            Assert.AreEqual("까닭은 아직 알 수 없다.", r.Text);
            Assert.IsNull(r.Situation);
            Assert.AreEqual(WhyKind.None, Build(Ctx(null)).Kind, "하는 일도 묶임도 없으면 문장 없음");
        }

        [Test]
        public void WhySentence_Situation_HasNoDetailToggle()
        {
            // 상황 문장은 보일 요인이 없다: 덧붙임·쓴 요인 없음, [자세히]를 붙이지 않는다
            var ctx = Ctx(T(A("L3_Eat", 50f, F(Hunger, 12f), F(Meal, 8f)), A("L5_Rest", 49f)), actionId: "L5_Rest");
            ctx.PartnerName = "브론";
            var r = Build(ctx);
            Assert.AreEqual(WhyKind.Situation, r.Kind);
            Assert.IsNull(r.Also);
            Assert.AreEqual(0, r.Used.Count);
            Assert.IsFalse(WhySentence.HasDetail(r), "상황 문장에는 [자세히]가 없다");
            Assert.IsFalse(WhySentence.HasDetail(Build(Ctx(null, actionId: "L3_Eat"))), "중립 문장도 없다");
            Assert.IsTrue(WhySentence.HasDetail(Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f)))))), "본문 문장은 있다");
        }

        [Test]
        public void WhySentence_FirstSentence_StandsAlone()
        {
            // 12.10: 첫 문장은 본문만. 덧붙임·망설임이 들지 않고 혼자 문장으로 끝난다
            var also = Build(Ctx(T(A("L3_Eat", 40f, F(Hunger, 12f), F(Meal, 6f)))));
            Assert.AreEqual("배가 고파서 밥을 먹는다.", also.First);
            Assert.AreNotEqual(also.Text, also.First, "전체 문장에는 덧붙임이 있다");

            var torn = Build(Ctx(T(A("L3_Eat", 50f, F(Hunger, 12f)), A("L5_Rest", 45.1f))));
            Assert.AreEqual("배가 고파서 밥을 먹는다.", torn.First, "망설임 없음");

            var listen = Ctx(null, actionId: "L5_Rest");
            listen.PartnerName = "브론";
            Assert.AreEqual("브론의 말을 듣고 있다.", Build(listen).First, "상황 문장도 첫 문장");
            Assert.IsNull(Build(Ctx(null)).First, "문장이 없으면 null");
            foreach (var r in new[] { also, torn })
            {
                StringAssert.EndsWith(".", r.First);
                StringAssert.DoesNotContain("‹", r.First);
                StringAssert.DoesNotContain("마음도 없지 않다", r.First);
            }
        }

        [Test]
        public void WhySentence_Josa_PicksByFinalConsonant()
        {
            var t = new DecisionTrace(10, new CharacterId(1), new ActionScore("L7_Socialize", new CharacterId(2), 40f, new[] { F(Hunger, 12f) }), null);
            var ctx = Ctx(t);
            ctx.TargetName = "미라";
            Assert.AreEqual("배가 고파서 미라와 이야기를 나눈다.", Build(ctx).Text);
            ctx.TargetName = "이안";
            Assert.AreEqual("배가 고파서 이안과 이야기를 나눈다.", Build(ctx).Text);

            var fallback = Ctx(T(A("L99_Stroll", 40f)));
            fallback.ActionName = "나들이";
            Assert.AreEqual("나들이를 한다.", Build(fallback).Text);
        }
    }
}
