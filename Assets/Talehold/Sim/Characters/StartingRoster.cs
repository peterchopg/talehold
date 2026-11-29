using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 런 준비 화면의 시작 주민 후보 (03 3.4 "시작 주민 선택", 07 7.2).
    /// 원형 풀에서 N명을 뽑고, 정해진 횟수까지 한 명씩 다시 뽑을 수 있다.
    /// </summary>
    public sealed class StartingRoster
    {
        readonly List<ArchetypeDef> _pool;
        readonly List<ArchetypeDef> _candidates = new List<ArchetypeDef>();

        public IReadOnlyList<ArchetypeDef> Candidates => _candidates;
        public int RerollsLeft { get; private set; }

        StartingRoster(IEnumerable<ArchetypeDef> pool, int rerolls)
        {
            _pool = pool.ToList();
            RerollsLeft = rerolls;
        }

        public static StartingRoster AllResidents(GameData data)
        {
            var roster = new StartingRoster(data.Archetypes, 0);
            var groups = data.Archetypes.GroupBy(a => a.Race)
                .OrderBy(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal);
            var rounds = groups.SelectMany(group => group.OrderBy(a => a.Id, StringComparer.Ordinal)
                .Select((archetype, index) => new { archetype, index })).OrderBy(item => item.index);
            roster._candidates.AddRange(rounds.Select(item => item.archetype));
            return roster;
        }

        public static StartingRoster Draw(GameData data, Pcg32 rng)
        {
            var g = data.Balance.Generation;
            if (data.Archetypes.Count < g.StartingResidents)
                throw new InvalidOperationException("원형 수가 시작 주민 수보다 적습니다");

            var roster = new StartingRoster(data.Archetypes, g.StartingRerolls);
            for (int i = 0; i < g.StartingResidents; i++)
                roster._candidates.Add(roster.PickFromRemaining(rng));
            return roster;
        }

        /// <summary>index번 카드를 남은 원형 중 무작위로 바꾼다. 횟수가 없거나 남은 원형이 없으면 false.</summary>
        public bool Reroll(int index, Pcg32 rng)
        {
            if (index < 0 || index >= _candidates.Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (RerollsLeft <= 0 || _pool.Count <= _candidates.Count) return false;

            _candidates[index] = PickFromRemaining(rng);
            RerollsLeft--;
            return true;
        }

        /// <summary>후보 순서대로 캐릭터를 만든다. ID도 이 순서로 발급된다.</summary>
        public List<Character> CreateCharacters(CharacterGenerator generator, IdSequences ids, Pcg32 rng)
        {
            var result = new List<Character>();
            foreach (var archetype in _candidates)
                result.Add(generator.Generate(ids.NextCharacter(), archetype, rng));
            return result;
        }

        ArchetypeDef PickFromRemaining(Pcg32 rng)
        {
            var remaining = _pool.Where(a => !_candidates.Contains(a)).ToList();
            return remaining[rng.NextInt(remaining.Count)];
        }
    }
}
