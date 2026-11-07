using System;
using System.Collections.Generic;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 런의 모든 캐릭터. 항상 CharacterId 오름차순으로 순회한다 (CLAUDE.md 규칙 4).
    /// 이탈한 캐릭터도 지우지 않는다 (03 3.17).
    /// </summary>
    public sealed class CharacterRegistry
    {
        readonly List<Character> _all = new List<Character>();

        public IReadOnlyList<Character> All => _all;

        public void Add(Character character)
        {
            if (character == null) throw new ArgumentNullException(nameof(character));
            if (_all.Count > 0 && character.Id.CompareTo(_all[_all.Count - 1].Id) <= 0)
                throw new InvalidOperationException("캐릭터는 ID 오름차순으로 추가해야 합니다");
            _all.Add(character);
        }

        public Character Get(CharacterId id)
        {
            foreach (var c in _all)
                if (c.Id == id) return c;
            return null;
        }

        /// <summary>요새에 있는(또는 성 밖 근무 중인) 캐릭터만.</summary>
        public IEnumerable<Character> Present()
        {
            foreach (var c in _all)
                if (c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away)
                    yield return c;
        }
    }
}
