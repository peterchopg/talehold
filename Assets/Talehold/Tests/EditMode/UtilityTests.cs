using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using UnityEngine;

namespace Talehold.Tests
{
    public class UtilityTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>입력 이름 → 값을 직접 정하는 입력원.</summary>
        sealed class FakeInputs : IInputSource
        {
            readonly Dictionary<string, float> _values;
            public FakeInputs(Dictionary<string, float> values) => _values = values;
            public float Get(ConsiderationDef c) => _values[c.Input];
        }

        static ConsiderationDef Cons(string curve, float? min = null, float? threshold = null, float? mid = null, float? k = null) =>
            new ConsiderationDef { Input = "self.stress", Curve = curve, Min = min, Threshold = threshold, Mid = mid, Steepness = k };

        static ActionDef Action(string id) => _data.Actions.Single(a => a.Id == id);

        /// <summary>노이즈 없는 채점기. 공식 검증용.</summary>
        static UtilityScorer NoNoiseScorer(float momentum = 8f) => new UtilityScorer(new GameData
        {
            Balance = new BalanceDef { Ai = new AiBalance { NoiseAmplitude = 0f, Momentum = momentum } },
            Traits = _data.Traits,
        });

        static Character Person(params string[] traits)
        {
            var c = new Character(new CharacterId(1), "t", "T", "human", "adult");
            c.Traits.AddRange(traits);
            return c;
        }

        static Pcg32 Ai(ulong seed = 1) => new Rng(seed)[RngStream.AI];

        // ---------- 곡선과 보정 (4.5, 4.3) ----------

        [Test]
        public void Curves_MatchSpecFormulas()
        {
            Assert.AreEqual(0.3f, Curves.Evaluate(Cons("linear"), 0.3f), 1e-5);
            Assert.AreEqual(0.25f, Curves.Evaluate(Cons("quadratic"), 0.5f), 1e-5);
            Assert.AreEqual(0.5f, Curves.Evaluate(Cons("sqrt"), 0.25f), 1e-5);
            Assert.AreEqual(0.7f, Curves.Evaluate(Cons("inverse"), 0.3f), 1e-5);
            Assert.AreEqual(0f, Curves.Evaluate(Cons("step", threshold: 0.4f), 0.39f));
            Assert.AreEqual(1f, Curves.Evaluate(Cons("step", threshold: 0.4f), 0.4f));
            Assert.AreEqual(0.5f, Curves.Evaluate(Cons("logistic", mid: 0.85f, k: 12f), 0.85f), 1e-5);
            Assert.AreEqual(1f / (1f + Mathf.Exp(-12f * (0.95f - 0.85f))), Curves.Evaluate(Cons("logistic", mid: 0.85f, k: 12f), 0.95f), 1e-5);
            Assert.AreEqual(0.6f, Curves.Evaluate(Cons("range", min: 0.6f), 0f), 1e-5);
            Assert.AreEqual(0.8f, Curves.Evaluate(Cons("range", min: 0.6f), 0.5f), 1e-5);
            Assert.AreEqual(1f, Curves.Evaluate(Cons("linear"), 1.7f), "입력은 0~1로 자른다");
        }

        [Test]
        public void Compensation_MatchesSpecFormula()
        {
            Assert.AreEqual(0.5f, Curves.Compensate(0.5f, 1), 1e-6, "고려 요소 1개면 그대로");
            Assert.AreEqual(0.625f, Curves.Compensate(0.5f, 2), 1e-6, "0.5 + 0.5 × 0.5 × 0.5");
            Assert.AreEqual(0.5f + 0.5f * (2f / 3f) * 0.5f, Curves.Compensate(0.5f, 3), 1e-6);
            Assert.AreEqual(1f, Curves.Compensate(1f, 4), 1e-6);
            Assert.AreEqual(0f, Curves.Compensate(0f, 4), 1e-6);
        }

        // ---------- 점수 공식 (4.3) ----------

        [Test]
        public void Score_EatMatchesHandCalculation()
        {
            var scorer = NoNoiseScorer();
            var inputs = new FakeInputs(new Dictionary<string, float> { ["self.need.hunger"] = 0.8f, ["schedule.meal"] = 1f });

            var plain = scorer.Score(Action("L3_Eat"), Person(), inputs, Ai(), false);
            float hunger = 0.8f + 0.2f * 0.5f * 0.8f; // linear 후 보정(n = 2)
            Assert.AreEqual(65f * hunger, plain.Score, 1e-3);

            var glutton = scorer.Score(Action("L3_Eat"), Person("glutton"), inputs, Ai(), false);
            Assert.AreEqual(65f * hunger * 1.3f, glutton.Score, 1e-3, "대식가 ×1.3 (traits.json)");

            var trait = glutton.Factors.Single(f => f.Kind == FactorKind.Trait);
            Assert.AreEqual("glutton", trait.Source);
            Assert.AreEqual(glutton.Score - plain.Score, trait.Delta, 1e-3, "곱셈 항목은 leave-one-out");
        }

        [Test]
        public void Score_AdditiveTermsAndClamp()
        {
            var scorer = NoNoiseScorer();
            var c = Person();
            c.Values[FixedIds.Values.ToList().IndexOf("survival")] = 3;
            var inputs = new FakeInputs(new Dictionary<string, float> { ["self.fear"] = 0f, ["self.hpRatio"] = 1f });

            var retreat = scorer.Score(Action("B6_Retreat"), c, inputs, Ai(), false);
            var value = retreat.Factors.Single(f => f.Kind == FactorKind.Value);
            Assert.AreEqual(12f, value.Delta, 1e-5, "생존 가치관 3단계 × 4");

            var current = scorer.Score(Action("B6_Retreat"), c, inputs, Ai(), true);
            Assert.AreEqual(retreat.Score + 8f, current.Score, 1e-4, "현재 행동이면 관성 +8");

            var extras = new[] { new ScoreFactor(FactorKind.Order, "order.job", 500f, null) };
            Assert.AreEqual(100f, scorer.Score(Action("B6_Retreat"), c, inputs, Ai(), false, extras).Score, "점수는 100에서 자른다");
            var negative = new[] { new ScoreFactor(FactorKind.Relation, "relation", -500f, null) };
            Assert.AreEqual(0f, scorer.Score(Action("B6_Retreat"), c, inputs, Ai(), false, negative).Score, "0에서 자른다");
        }

        [Test]
        public void Score_NoiseIsBoundedAndSeeded()
        {
            var scorer = new UtilityScorer(_data);
            var inputs = new FakeInputs(new Dictionary<string, float>());
            var wander = Action("L11_Wander"); // 기본 10, 고려 요소 없음

            var a = Ai(42);
            var b = Ai(42);
            for (int i = 0; i < 200; i++)
            {
                float sa = scorer.Score(wander, Person(), inputs, a, false).Score;
                float sb = scorer.Score(wander, Person(), inputs, b, false).Score;
                Assert.AreEqual(sa, sb, "같은 시드 같은 노이즈");
                Assert.That(sa, Is.InRange(10f - 3f, 10f + 3f));
            }
        }

        // ---------- 선택 (4.3) ----------

        static ActionScore S(string id, float score) => new ActionScore(id, null, score, new ScoreFactor[0]);

        [Test]
        public void Select_SortsByScoreThenIdDeterministically()
        {
            var sorted = UtilityScorer.Sort(new[] { S("L5_Rest", 40), S("L11_Wander", 60), S("L1_Work", 60), S("L3_Eat", 20) });
            CollectionAssert.AreEqual(new[] { "L11_Wander", "L1_Work", "L5_Rest", "L3_Eat" }, sorted.Select(s => s.ActionId),
                "동률이면 행동 ID 서수 오름차순");
        }

        [Test]
        public void Select_ClearWinnerDoesNotUseRandomness()
        {
            var scorer = new UtilityScorer(_data);
            var ai = Ai(7);
            var before = ai.Snapshot;
            var (chosen, runnerUp) = scorer.Select(new[] { S("L5_Rest", 40), S("L1_Work", 60) }, ai);
            Assert.AreEqual("L1_Work", chosen.ActionId);
            Assert.AreEqual("L5_Rest", runnerUp.ActionId);
            Assert.AreEqual(before, ai.Snapshot, "차이가 5점 이상이면 난수를 쓰지 않는다");
        }

        [Test]
        public void Select_NearTieIsProportionalAndSeeded()
        {
            var scorer = new UtilityScorer(_data);
            var candidates = new[] { S("L1_Work", 52), S("L5_Rest", 48) };
            var ai = Ai(3);
            int work = 0;
            const int trials = 4000;
            for (int i = 0; i < trials; i++)
                if (scorer.Select(candidates, ai).chosen.ActionId == "L1_Work") work++;
            Assert.AreEqual(52.0 / 100.0, work / (double)trials, 0.03, "점수 비례");

            var x = Ai(9);
            var y = Ai(9);
            for (int i = 0; i < 50; i++)
                Assert.AreEqual(scorer.Select(candidates, x).chosen.ActionId, scorer.Select(candidates, y).chosen.ActionId);
        }

        [Test]
        public void TraceBuffer_KeepsLatestN()
        {
            var buffer = new DecisionTraceBuffer(3);
            for (int t = 1; t <= 5; t++) buffer.Add(new DecisionTrace(t, new CharacterId(1), S("L11_Wander", 10), null));
            Assert.AreEqual(3, buffer.Count);
            Assert.AreEqual(3, buffer[0].Tick, "가장 오래된 것부터 밀려난다");
            Assert.AreEqual(5, buffer.Latest.Tick);
        }

        // ---------- 입력 (4.4) ----------

        [Test]
        public void CharacterInputs_NormalizeSelfAndSchedule()
        {
            var c = Person();
            c.Needs[0] = 20f;
            c.Fatigue = 30f;
            c.Mood = -50;
            c.Skills.Add(new SkillState("healing", 4) { Interest = InterestLevel.Passion });
            c.TrainingSkill = "healing";
            var inputs = new CharacterInputs(c, new Schedule(_data.Schedule), 9 * SimClock.MinutesPerHour, _data.Balance.Ai);

            Assert.AreEqual(0.8f, inputs.Get(new ConsiderationDef { Input = "self.need.hunger" }), 1e-5, "결핍도 = 1 − 욕구/100");
            Assert.AreEqual(0.3f, inputs.Get(new ConsiderationDef { Input = "self.fatigue" }), 1e-5);
            Assert.AreEqual(0.25f, inputs.Get(new ConsiderationDef { Input = "self.mood" }), 1e-5);
            Assert.AreEqual(1f, inputs.Get(new ConsiderationDef { Input = "schedule.work" }), "09시는 근무 칸");
            Assert.AreEqual(0.4f, inputs.Get(new ConsiderationDef { Input = "self.skill", Arg = "healing" }), 1e-5);
            Assert.AreEqual(1f, inputs.Get(new ConsiderationDef { Input = "self.interest", Arg = "training" }), "훈련 기술에 열정");
            Assert.Throws<NotSupportedException>(() => inputs.Get(new ConsiderationDef { Input = "self.fear" }));
        }

        // ---------- 데이터 (4.13) ----------

        [Test]
        public void Actions_LoadAllSpecActions()
        {
            CollectionAssert.AreEqual(
                new[]
                {
                    "L1_FarmTill", "L1_FarmPlant", "L1_FarmWater", "L1_FarmHarvest",
                    "L1_Work", "L2_Train", "L3_Eat", "L4_Sleep", "L5_Rest", "L6_Drink", "L7_Socialize", "L8_Help", "L9_GetTreatment",
                    "L10_Treat", "L11_Wander", "L12_Pray", "L13_Visit", "L14_Practice", "L15_Mourn", "L16_Haul", "L17_Vend", "L18_Shop", "X1_Binge", "X2_Withdraw", "X3_Outburst", "X4_Desert", "X5_Vent", "B1_Hold", "B2_Engage",
                    "B3_Ability", "B4_Rescue", "B5_TreatAlly", "B6_Retreat", "B7_Flee", "B8_Charge", "B9_Freeze", "B10_MoveZone",
                    "S1_SceneTalk", "S2_SceneListen", "S3_SceneComfort", "S4_SceneToast", "S5_SceneRaiseCup", "S6_SceneSing", "S7_SceneSingAlong", "S8_SceneConfront", "S9_SceneRetort", "S10_SceneSneakEat", "S11_SceneEatGift", "S12_SceneHandOver", "S13_SceneBrood", "S14_SceneShaken", "S15_SceneMourn", "S16_SceneWorry", "S17_SceneHurt", "S18_SceneDine", "S19_SceneAudience",
                },
                _data.Actions.Select(a => a.Id), "08 8.6 정식 행동 ID (M1·M2 제외), 농부의 밭 작업 L1_Farm*(13.5.1)이 맨 앞");
            Assert.AreEqual(25f, Action("B4_Rescue").RelationBonus["affinity"]);
        }

        [Test]
        public void ActionValidator_CatchesBadDefinitions()
        {
            var bad = new List<ActionDef>
            {
                new ActionDef
                {
                    Id = "L3_Eat", Category = "life", Base = 65, LabelKey = "action.eat",
                    Considerations = new List<ConsiderationDef>
                    {
                        new ConsiderationDef { Input = "self.hungerr", Curve = "linear" },
                        new ConsiderationDef { Input = "self.stress", Curve = "logistic", Mid = 0.8f },
                        new ConsiderationDef { Input = "self.interest", Curve = "linear" },
                        new ConsiderationDef { Input = "self.fatigue", Curve = "wobbly" },
                    },
                    RelationBonus = new Dictionary<string, float> { ["affinity"] = 5 },
                    MemoryBonus = new Dictionary<string, float> { ["SavedByy"] = 5 },
                },
                new ActionDef { Id = "L3_Eat", Category = "chores", Base = 150, LabelKey = "x" },
            };
            var data = new GameData { Balance = _data.Balance, Skills = _data.Skills, Traits = _data.Traits, Actions = bad };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);

            StringAssert.Contains("self.hungerr", all);
            StringAssert.Contains("logistic", all);
            StringAssert.Contains("arg", all);
            StringAssert.Contains("wobbly", all);
            StringAssert.Contains("대상이 없는 행동에 relationBonus", all);
            StringAssert.Contains("SavedByy", all);
            StringAssert.Contains("중복", all);
            StringAssert.Contains("chores", all);
            StringAssert.Contains("점수 범위", all);
            StringAssert.Contains("B7_Flee", all, "traits.json이 가리키는 행동이 없으면 오류");
        }
    }
}
