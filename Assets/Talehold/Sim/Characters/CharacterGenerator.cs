using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 원형 + 변이로 캐릭터를 만든다 (docs/spec/03-characters.md 3.4, 3.7).
    /// 난수는 호출자가 넘긴 Generation 스트림만 쓴다. 단계 순서를 바꾸면 같은 시드의 결과가 바뀐다.
    /// </summary>
    public sealed class CharacterGenerator
    {
        readonly GameData _data;
        readonly GenerationBalance _g;
        readonly LogBalance _log;
        readonly Dictionary<string, RaceDef> _races;
        readonly Dictionary<string, AgeDef> _ages;
        readonly Dictionary<string, TraitDef> _traits;

        public CharacterGenerator(GameData data)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _g = data.Balance.Generation;
            _log = data.Balance.Log;
            _races = data.Races.ToDictionary(r => r.Id);
            _ages = data.Ages.ToDictionary(a => a.Id);
            _traits = data.Traits.ToDictionary(t => t.Id);
        }

        public Character Generate(CharacterId id, ArchetypeDef archetype, Pcg32 rng)
        {
            var race = _races[archetype.Race];
            var age = _ages[archetype.Age];
            var c = new Character(id, archetype.Id, archetype.Name, race.Id, age.Id, _log) { JobId = archetype.DefaultJob };

            RollStats(c, archetype, race, age, rng);
            RollSkills(c, archetype, rng);
            RollTraits(c, archetype, rng);
            RollInterests(c, rng);
            RollValues(c, archetype, rng);
            RollPotential(c, archetype, age, rng);
            RollLoyalty(c, rng);
            return c;
        }

        // 1. 능력치: 원형 기본값 ±지터 + 종족·나이대 보정, 범위 제한
        void RollStats(Character c, ArchetypeDef a, RaceDef race, AgeDef age, Pcg32 rng)
        {
            for (int i = 0; i < StatBlock.Count; i++)
            {
                var stat = (StatId)i;
                string sid = StatBlock.IdOf(stat);
                int v = a.BaseStats[sid] + rng.Range(-_g.StatJitter, _g.StatJitter + 1);
                v += Get(race.StatModifiers, sid) + Get(age.StatModifiers, sid);
                c.Stats[stat] = Clamp(v, _g.StatMin, _g.StatMax);
            }
        }

        // 2. 기술: 원형 그대로 + 하나를 골라 +1 (가중치 = 레벨 + 1)
        void RollSkills(Character c, ArchetypeDef a, Pcg32 rng)
        {
            foreach (var def in _data.Skills)
                c.Skills.Add(new SkillState(def.Id, Get(a.BaseSkills, def.Id)));

            int pick = PickWeighted(rng, c.Skills.Select(s => s.Level + 1).ToList());
            c.Skills[pick].Level = Math.Min(10, c.Skills[pick].Level + 1);
        }

        // 3. 특성: 핵심 + 추가 1~2개. 상반·금지·중복 특성은 후보에서 뺀다.
        void RollTraits(Character c, ArchetypeDef a, Pcg32 rng)
        {
            c.Traits.Add(a.CoreTrait);
            int extra = 1 + (rng.Chance(_g.SecondExtraTraitChance) ? 1 : 0);

            for (int n = 0; n < extra; n++)
            {
                var candidates = new List<TraitDef>();
                var weights = new List<int>();
                foreach (var t in _data.Traits)
                {
                    if (!t.Generated || c.HasTrait(t.Id) || a.BannedTraits.Contains(t.Id)) continue;
                    if (c.Traits.Any(owned => _traits[owned].Opposite == t.Id)) continue;
                    candidates.Add(t);
                    weights.Add(1 + Get(a.TraitPool, t.Id));
                }
                if (candidates.Count == 0) break;
                c.Traits.Add(candidates[PickWeighted(rng, weights)].Id);
            }
        }

        // 4. 관심사: 열정 1개, 흥미 2개 (가중치 = 레벨 + 1)
        void RollInterests(Character c, Pcg32 rng)
        {
            AssignInterest(c, rng, InterestLevel.Passion, _g.PassionCount);
            AssignInterest(c, rng, InterestLevel.Interest, _g.InterestCount);
        }

        static void AssignInterest(Character c, Pcg32 rng, InterestLevel level, int count)
        {
            for (int n = 0; n < count; n++)
            {
                var open = c.Skills.Where(s => s.Interest == InterestLevel.None).ToList();
                if (open.Count == 0) return;
                open[PickWeighted(rng, open.Select(s => s.Level + 1).ToList())].Interest = level;
            }
        }

        // 5. 가치관: 원형 편향을 먼저 넣고, 남은 점수를 최대치 미만인 가치관에 하나씩 무작위로
        void RollValues(Character c, ArchetypeDef a, Pcg32 rng)
        {
            int used = 0;
            for (int i = 0; i < FixedIds.Values.Count; i++)
            {
                c.Values[i] = Math.Min(_g.ValueMax, Get(a.ValueBias, FixedIds.Values[i]));
                used += c.Values[i];
            }

            for (int remaining = _g.ValuePointsTotal - used; remaining > 0; remaining--)
            {
                var open = Enumerable.Range(0, c.Values.Length).Where(i => c.Values[i] < _g.ValueMax).ToList();
                if (open.Count == 0) break;
                c.Values[open[rng.NextInt(open.Count)]]++;
            }
        }

        // 6. 잠재력: 등급 → 능력치별 성장 여지. 비범은 대표 분야 능력치 보너스와 총합 하한.
        void RollPotential(Character c, ArchetypeDef a, AgeDef age, Pcg32 rng)
        {
            c.Potential = string.IsNullOrEmpty(a.Potential) ? RollGrade(age, rng) : ParseGrade(a.Potential);
            string gradeId = FixedIds.PotentialGrades[(int)c.Potential];
            int[] range = _g.PotentialGrowth[gradeId];

            var bonusStats = new HashSet<StatId>();
            if (c.Potential == PotentialGrade.Exceptional)
            {
                var field = RepresentativeField(c);
                if (field != null)
                    foreach (var sid in field.Stats) bonusStats.Add(StatBlock.Parse(sid));
            }

            for (int i = 0; i < StatBlock.Count; i++)
            {
                var stat = (StatId)i;
                int growth = rng.Range(range[0], range[1] + 1);
                if (bonusStats.Contains(stat)) growth += _g.ExceptionalFieldBonus;
                c.PotentialStats[stat] = Math.Min(_g.StatMax, c.Stats[stat] + growth);
            }

            if (c.Potential == PotentialGrade.Exceptional) RaiseToMinimumTotal(c);
        }

        PotentialGrade RollGrade(AgeDef age, Pcg32 rng)
        {
            double roll = rng.NextDouble();
            double acc = 0;
            for (int i = 0; i < FixedIds.PotentialGrades.Count; i++)
            {
                acc += Get(age.PotentialChances, FixedIds.PotentialGrades[i]);
                if (roll < acc) return (PotentialGrade)i;
            }
            return PotentialGrade.Normal;
        }

        // 잠재 총합이 하한보다 낮으면, 여지가 가장 큰 능력치부터 1씩 올린다 (동률이면 능력치 순서).
        void RaiseToMinimumTotal(Character c)
        {
            while (c.PotentialStats.Total < _g.ExceptionalMinPotentialTotal)
            {
                int best = -1, bestRoom = 0;
                for (int i = 0; i < StatBlock.Count; i++)
                {
                    int room = _g.StatMax - c.PotentialStats[(StatId)i];
                    if (room > bestRoom) { best = i; bestRoom = room; }
                }
                if (best < 0) return;
                c.PotentialStats[(StatId)best]++;
            }
        }

        // 7. 충성: 기본 ± 지터 + 질서 가치관 보정
        void RollLoyalty(Character c, Pcg32 rng)
        {
            int loyalty = _g.LoyaltyBase + rng.Range(-_g.LoyaltyJitter, _g.LoyaltyJitter + 1)
                          + c.ValueOf("order") * _g.LoyaltyPerOrder;
            c.LoyaltyTrack.SetInitial(Clamp(loyalty, 0, 100)); // 런 생성 때의 초기값 (12.6 변화 아님)
        }

        /// <summary>대표 분야: 분야 기술 레벨 최고 → 관심도 → heroes.json 순서 (03 3.13).</summary>
        public HeroFieldDef RepresentativeField(Character c)
        {
            HeroFieldDef best = null;
            int bestLevel = -1, bestInterest = -1;
            foreach (var field in _data.Heroes.Fields)
            {
                SkillState top = null;
                foreach (var sid in field.Skills)
                {
                    var s = c.Skill(sid);
                    if (s != null && (top == null || s.Level > top.Level || (s.Level == top.Level && s.Interest > top.Interest)))
                        top = s;
                }
                if (top == null) continue;
                if (top.Level > bestLevel || (top.Level == bestLevel && (int)top.Interest > bestInterest))
                {
                    best = field;
                    bestLevel = top.Level;
                    bestInterest = (int)top.Interest;
                }
            }
            return best;
        }

        static PotentialGrade ParseGrade(string id)
        {
            for (int i = 0; i < FixedIds.PotentialGrades.Count; i++)
                if (FixedIds.PotentialGrades[i] == id) return (PotentialGrade)i;
            throw new ArgumentException($"Unknown potential grade '{id}'", nameof(id));
        }

        /// <summary>가중치 비례 선택. 가중치 합이 0이면 첫 번째.</summary>
        internal static int PickWeighted(Pcg32 rng, IReadOnlyList<int> weights)
        {
            int sum = 0;
            foreach (var w in weights) sum += Math.Max(0, w);
            if (sum == 0) return 0;
            int r = rng.NextInt(sum);
            for (int i = 0; i < weights.Count; i++)
            {
                r -= Math.Max(0, weights[i]);
                if (r < 0) return i;
            }
            return weights.Count - 1;
        }

        static int Get(Dictionary<string, int> map, string key) => map != null && map.TryGetValue(key, out var v) ? v : 0;
        static float Get(Dictionary<string, float> map, string key) => map != null && map.TryGetValue(key, out var v) ? v : 0f;
        static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }
}
