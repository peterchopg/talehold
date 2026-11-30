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

        /// <summary>다시 뽑기 줄기 (22.6 구현 규칙). Draw가 Generation 스트림에서 떼어 낸다. AllResidents에는 없다.</summary>
        Pcg32 _rerollRng;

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
            roster._rerollRng = new Pcg32(Seed(rng), 1UL); // 다시 뽑기가 Generation 스트림을 더 쓰지 않게 (22.6)
            return roster;
        }

        /// <summary>index번 카드를 남은 원형 중 무작위로 바꾼다. 횟수가 없거나 남은 원형이 없으면 false.</summary>
        public bool Reroll(int index)
        {
            if (index < 0 || index >= _candidates.Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (_rerollRng == null || RerollsLeft <= 0 || _pool.Count <= _candidates.Count) return false;

            _candidates[index] = PickFromRemaining(_rerollRng);
            RerollsLeft--;
            return true;
        }

        /// <summary>
        /// 후보 순서대로 캐릭터를 만든다. ID도 이 순서로 발급된다.
        /// 카드 k번은 rng에서 떼어 낸 씨앗의 k번 줄기로 만든다: 다른 카드를 다시 뽑아도 이 사람은 그대로다 (22.6).
        /// </summary>
        public List<Character> CreateCharacters(CharacterGenerator generator, IdSequences ids, Pcg32 rng)
        {
            ulong seed = Seed(rng);
            var result = new List<Character>();
            for (int k = 0; k < _candidates.Count; k++)
                result.Add(generator.Generate(ids.NextCharacter(), _candidates[k], new Pcg32(seed, (ulong)k + 1UL)));
            return result;
        }

        static ulong Seed(Pcg32 rng) => ((ulong)rng.NextUInt() << 32) | rng.NextUInt();

        ArchetypeDef PickFromRemaining(Pcg32 rng)
        {
            var remaining = _pool.Where(a => !_candidates.Contains(a)).ToList();
            return remaining[rng.NextInt(remaining.Count)];
        }
    }
}
