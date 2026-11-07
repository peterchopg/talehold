using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using UnityEngine;

namespace Talehold.Tests
{
    public class DslTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>경로 → (값, 출처). "boom"을 읽으면 예외: 짧은 평가 확인용.</summary>
        sealed class FakeContext : IDslContext
        {
            public readonly Dictionary<string, (DslValue value, SourceRef source)> Paths = new Dictionary<string, (DslValue, SourceRef)>();
            public readonly List<string> Read = new List<string>();

            public DslValue Resolve(IReadOnlyList<string> path, List<SourceRef> sources)
            {
                string key = string.Join(".", path);
                Read.Add(key);
                if (key == "boom") throw new InvalidOperationException("평가되면 안 되는 항");
                var (value, source) = Paths[key];
                if (source.Type != SourceType.None) sources.Add(source);
                return value;
            }

            public DslValue Call(string name, IReadOnlyList<DslValue> args, string member, List<SourceRef> sources)
            {
                Read.Add(name);
                if (name == "relation" && member == "affinity") return DslValue.Of(args[0].Entity * 10.0 + args[1].Entity);
                if (name == "count") return DslValue.Of(args[0].Text.Length);
                throw new InvalidOperationException(name);
            }

            public FakeContext Set(string path, DslValue v, SourceType type = SourceType.None, int key = 0)
            {
                Paths[path] = (v, new SourceRef(type, 1, key));
                return this;
            }
        }

        // ---------- 파서 ----------

        [Test]
        public void Parse_PrecedenceNotThenComparisonThenAndThenOr()
        {
            var e = (DslBinary)DslParser.Parse("a || b && !c");
            Assert.AreEqual(DslOp.Or, e.Op);
            var and = (DslBinary)e.Right;
            Assert.AreEqual(DslOp.And, and.Op);
            Assert.IsInstanceOf<DslNot>(and.Right);

            var cmp = (DslBinary)DslParser.Parse("!x == y");
            Assert.AreEqual(DslOp.Eq, cmp.Op, "!는 바로 뒤 값에만 붙는다: (!x) == y");
            Assert.IsInstanceOf<DslNot>(cmp.Left);
            Assert.IsInstanceOf<DslNot>(DslParser.Parse("!(x == y)"));
            Assert.IsTrue(DslVocabulary.ForActionGates(_data).CheckCondition(DslParser.Parse("!self.stress >= 70")).Count > 0,
                "!를 숫자에 붙이는 실수는 로드 시 잡힌다");
        }

        [Test]
        public void Parse_LiteralsPathsAndCalls()
        {
            var e = (DslBinary)DslParser.Parse("self.skill.healing >= -1.5");
            Assert.AreEqual(new[] { "self", "skill", "healing" }, ((DslPath)e.Left).Segments.ToArray());
            Assert.AreEqual(-1.5, ((DslLiteral)e.Right).Number);

            var call = (DslCall)((DslBinary)DslParser.Parse("relation(a, b).affinity >= 40")).Left;
            Assert.AreEqual("relation", call.Name);
            Assert.AreEqual(2, call.Args.Count);
            Assert.AreEqual("affinity", call.Member);

            Assert.AreEqual("talkable", ((DslLiteral)((DslCall)DslParser.Parse("count('talkable')")).Args[0]).Text);
            Assert.IsTrue(((DslLiteral)DslParser.Parse("true")).Bool);
        }

        [TestCase("")]
        [TestCase("'unclosed")]
        [TestCase("a < b < c")]
        [TestCase("a &&")]
        [TestCase("a b")]
        [TestCase("self.")]
        [TestCase("(a")]
        [TestCase("a # b")]
        [TestCase("f(a).x.y")]
        public void Parse_RejectsMalformed(string source)
        {
            Assert.Throws<DslParseException>(() => DslParser.Parse(source));
        }

        // ---------- 어휘 (04 4.13) ----------

        [Test]
        public void Vocabulary_AllActionGatesInDataAreValid()
        {
            foreach (var a in _data.Actions)
                Assert.AreEqual(a.Gate.Count, a.ParsedGate.Count, $"{a.Id}의 gate가 모두 파싱·검사를 통과해야 한다");
            Assert.Greater(_data.Actions.Sum(a => a.ParsedGate.Count), 20);
        }

        [TestCase("self.mana > 3", "알 수 없는 경로")]
        [TestCase("self.skill.alchemy >= 1", "skill 'alchemy'")]
        [TestCase("self.stress >= 'high'", "숫자")]
        [TestCase("self.job", "참/거짓이어야")]
        [TestCase("self.job == 3", "같은지 비교")]
        [TestCase("count('ghosts') >= 1", "ghosts")]
        [TestCase("facilityOpen() ", "인자")]
        [TestCase("teleport('x')", "알 수 없는 함수")]
        [TestCase("self.treated && self.stress", "&&")]
        public void Vocabulary_ReportsProblems(string source, string expected)
        {
            var problems = DslVocabulary.ForActionGates(_data).CheckCondition(DslParser.Parse(source));
            Assert.IsTrue(problems.Any(p => p.Contains(expected)), $"{source} → {string.Join(" | ", problems)}");
        }

        [Test]
        public void Validator_ReportsBadGateWithActionId()
        {
            var actions = new List<ActionDef>
            {
                new ActionDef { Id = "L5_Rest", Category = "life", Base = 45, LabelKey = "action.rest", Gate = new List<string> { "self.stress >= 70", "self.mana > 1" } },
                new ActionDef { Id = "L11_Wander", Category = "life", Base = 10, LabelKey = "action.wander", Gate = new List<string> { "self.stress >= (70" } },
            };
            var data = new GameData { Balance = _data.Balance, Skills = _data.Skills, Actions = actions };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.Message.StartsWith("L5_Rest") && e.Message.Contains("self.mana")), string.Join("\n", errors));
            Assert.IsTrue(errors.Any(e => e.Message.StartsWith("L11_Wander") && e.Message.Contains("위치")), string.Join("\n", errors));
            Assert.IsEmpty(actions[0].ParsedGate, "하나라도 틀리면 파싱 결과를 쓰지 않는다");
        }

        // ---------- 평가와 출처 (05 5.7) ----------

        static bool Test(string source, IDslContext ctx, List<SourceRef> sources = null) =>
            DslEvaluator.Test(DslParser.Parse(source), ctx, sources);

        [Test]
        public void Eval_ComparisonsAndLogic()
        {
            var ctx = new FakeContext()
                .Set("self.stress", DslValue.Of(75))
                .Set("self.job", DslValue.Of("smith"))
                .Set("self.treated", DslValue.Of(false))
                .Set("a", DslValue.OfEntity(3))
                .Set("b", DslValue.OfEntity(4));

            Assert.IsTrue(Test("self.stress >= 70", ctx));
            Assert.IsFalse(Test("self.stress < 70", ctx));
            Assert.IsTrue(Test("self.job != 'none' && !self.treated", ctx));
            Assert.IsTrue(Test("self.job == 'farmer' || self.stress > 74.5", ctx));
            Assert.IsTrue(Test("relation(a, b).affinity == 34", ctx));
            Assert.IsTrue(Test("count('abc') >= 3", ctx));
        }

        [Test]
        public void Eval_ShortCircuitsLeftToRight()
        {
            var ctx = new FakeContext().Set("t", DslValue.Of(true)).Set("f", DslValue.Of(false));
            Assert.IsFalse(Test("f && boom", ctx), "&&는 왼쪽이 거짓이면 멈춘다");
            Assert.IsTrue(Test("t || boom", ctx), "||는 왼쪽이 참이면 멈춘다");
            Assert.IsFalse(ctx.Read.Contains("boom"));
        }

        [Test]
        public void Eval_SourcesFollowSpecRules()
        {
            var ctx = new FakeContext()
                .Set("stress", DslValue.Of(80), SourceType.Ledger, 1)
                .Set("loyalty", DslValue.Of(20), SourceType.Ledger, 2)
                .Set("brave", DslValue.Of(false), SourceType.Trait, 3);

            var and = new List<SourceRef>();
            Assert.IsTrue(Test("stress >= 70 && loyalty < 30", ctx, and));
            CollectionAssert.AreEqual(new[] { 1, 2 }, and.Select(s => s.Key), "&&: 양쪽 합");

            var or = new List<SourceRef>();
            Assert.IsTrue(Test("stress < 10 || loyalty < 30", ctx, or));
            CollectionAssert.AreEqual(new[] { 2 }, or.Select(s => s.Key), "||: 참이 된 쪽만");

            var not = new List<SourceRef>();
            Assert.IsTrue(Test("!brave", ctx, not));
            CollectionAssert.AreEqual(new[] { 3 }, not.Select(s => s.Key), "!: 안쪽 출처 그대로");

            var none = new List<SourceRef>();
            Assert.IsFalse(Test("stress >= 70 && loyalty > 50", ctx, none));
            Assert.IsEmpty(none, "거짓이면 출처 없음");

            var all = new List<SourceRef>();
            var gates = new[] { DslParser.Parse("stress >= 70"), DslParser.Parse("stress >= 75") };
            Assert.IsTrue(DslEvaluator.AllTrue(gates, ctx, all));
            Assert.AreEqual(1, all.Count, "같은 출처는 한 번만");
        }

        [Test]
        public void Eval_TypeMismatchIsAnErrorNotFalse()
        {
            var ctx = new FakeContext().Set("job", DslValue.Of("smith")).Set("n", DslValue.Of(3));
            Assert.Throws<DslEvaluationException>(() => Test("job > 3", ctx));
            Assert.Throws<DslEvaluationException>(() => Test("job == n", ctx));
            Assert.Throws<DslEvaluationException>(() => Test("n", ctx), "조건식 결과가 참/거짓이 아님");
            Assert.Throws<DslEvaluationException>(() => Test("!n", ctx));
        }
    }
}
