using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Economy;

namespace Talehold.Sim.AI
{
    /// <summary>고려 요소 입력값(0~1)을 주는 쪽. 상황마다(생활·전투·가정 상황 4.12) 다른 구현을 쓴다.</summary>
    public interface IInputSource
    {
        float Get(ConsiderationDef consideration);

        /// <summary>그 입력의 출처 (04 4.11): 장부가 있는 값은 Ledger, 욕구·일과는 Need, 모르면 None.</summary>
        SourceRef SourceOf(ConsiderationDef consideration) => SourceRef.None;
    }

    /// <summary>
    /// Utility 점수 공식(04 4.3)과 선택 규칙.
    ///   Score = clamp(Base × Π Comp(Curve(input)) × Π 특성 배수 + 가치관 + 관계 + 기억 + 명령 압력 + 관성 + 노이즈, 0, 100)
    /// 관계·기억·명령 압력은 그 시스템이 계산해 extras로 넘긴다. 노이즈는 행동마다 한 번 AI 스트림에서 뽑는다.
    /// </summary>
    public sealed class UtilityScorer
    {
        readonly AiBalance _b;
        readonly Dictionary<string, TraitDef> _traits;

        public AiBalance Balance => _b;

        public UtilityScorer(GameData data)
        {
            _b = data.Balance.Ai;
            _traits = data.Traits.ToDictionary(t => t.Id);
        }

        /// <param name="isCurrent">지금 하고 있는 행동이면 관성 보너스를 준다.</param>
        /// <param name="extras">관계·기억·명령 압력처럼 다른 시스템이 계산한 가산 항목.</param>
        public ActionScore Score(ActionDef action, Character c, IInputSource inputs, Pcg32 ai, bool isCurrent,
            IReadOnlyList<ScoreFactor> extras = null, CharacterId? target = null, FarmTask? farmTask = null)
        {
            // 곱셈 항목. 각 고려 요소의 "평소 수준(기준 입력)이었다면" 값도 같이 구해 둔다 (04 4.11).
            int n = action.Considerations.Count;
            var comps = new float[n];
            var reference = new float[n];
            for (int i = 0; i < n; i++)
            {
                var cons = action.Considerations[i];
                comps[i] = Curves.Compensate(Curves.Evaluate(cons, inputs.Get(cons)), n);
                reference[i] = Curves.Compensate(Curves.Evaluate(cons, _b.FactorReferenceInput), n);
            }

            var traitMults = new List<(string trait, int index, float mult)>();
            for (int ti = 0; ti < c.Traits.Count; ti++)
                if (_traits.TryGetValue(c.Traits[ti], out var def) && def.ActionMultipliers.TryGetValue(action.Id, out var m))
                    traitMults.Add((c.Traits[ti], ti, m));

            // 가산 항목
            var additive = new List<ScoreFactor>();
            foreach (var key in action.ValueBonus.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                float v = action.ValueBonus[key] * c.ValueOf(key);
                if (v != 0f) additive.Add(new ScoreFactor(FactorKind.Value, "value." + key, v, key));
            }
            if (extras != null) additive.AddRange(extras);
            if (isCurrent) additive.Add(new ScoreFactor(FactorKind.Momentum, "ai.momentum", _b.Momentum, action.Id));
            float noise = (float)((ai.NextDouble() * 2.0 - 1.0) * _b.NoiseAmplitude);
            additive.Add(new ScoreFactor(FactorKind.Noise, "ai.noise", noise, null));

            float addSum = 0f;
            foreach (var f in additive) addSum += f.Delta;

            // referenceComp: 이 고려 요소를 기준 입력 값으로 바꾼다. skipTrait: 이 특성 배수를 1로 바꾼다.
            float Final(int referenceComp, int skipTrait)
            {
                float product = action.Base;
                for (int i = 0; i < n; i++) product *= i == referenceComp ? reference[i] : comps[i];
                for (int i = 0; i < traitMults.Count; i++) if (i != skipTrait) product *= traitMults[i].mult;
                return Clamp(product + addSum);
            }

            float score = Final(-1, -1);

            // 요인 분해 (04 4.11): 고려 요소는 "평소였다면"과의 차이, 특성 배수는 1이었다면과의 차이, 가산 항목은 값 그대로.
            var factors = new List<ScoreFactor>();
            for (int i = 0; i < n; i++)
            {
                var cons = action.Considerations[i];
                factors.Add(new ScoreFactor(FactorKind.Consideration, "input." + cons.Input, score - Final(i, -1), cons.Input, inputs.SourceOf(cons)));
            }
            for (int i = 0; i < traitMults.Count; i++)
            {
                var (trait, index, _) = traitMults[i];
                factors.Add(new ScoreFactor(FactorKind.Trait, "trait." + trait, score - Final(-1, i), trait,
                    new SourceRef(SourceType.Trait, c.Id.Value, index)));
            }
            factors.AddRange(additive);

            return new ActionScore(action.Id, target, score, factors, farmTask);
        }

        /// <summary>
        /// 선택 (04 4.3): 점수 내림차순(동률이면 행동 ID 오름차순). 1·2위 차이가 근소 차이 미만이면
        /// 두 행동 중 점수 비례로 AI 스트림에서 고른다. 무작위성은 이 구간에서만 쓴다.
        /// </summary>
        public (ActionScore chosen, ActionScore runnerUp) Select(IReadOnlyList<ActionScore> scores, Pcg32 ai)
        {
            if (scores == null || scores.Count == 0) throw new ArgumentException("후보가 없습니다", nameof(scores));
            var sorted = Sort(scores);
            if (sorted.Count == 1) return (sorted[0], null);

            var first = sorted[0];
            var second = sorted[1];
            if (first.Score - second.Score >= _b.NearTieMargin) return (first, second);

            float total = first.Score + second.Score;
            if (total <= 0f) return (first, second);
            bool pickSecond = ai.NextDouble() * total >= first.Score;
            return pickSecond ? (second, first) : (first, second);
        }

        /// <summary>점수 내림차순, 동률이면 행동 ID → 대상 ID 오름차순 (결정론).</summary>
        public static List<ActionScore> Sort(IEnumerable<ActionScore> scores) =>
            scores.OrderByDescending(s => s.Score)
                .ThenBy(s => s.ActionId, StringComparer.Ordinal)
                .ThenBy(s => s.Target.HasValue ? s.Target.Value.Value : 0)
                .ToList();

        float Clamp(float v) => v < _b.ScoreMin ? _b.ScoreMin : v > _b.ScoreMax ? _b.ScoreMax : v;
    }
}
