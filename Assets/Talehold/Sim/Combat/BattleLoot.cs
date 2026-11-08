using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;

namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 약탈·파손 (06 6.10 구현 규칙). 전투가 시작할 때 재고 키별 양을 기억해 웨이브당 상한(50%)을 지킨다.
    /// 런에 붙지 않은 전투(경제 없음)에서는 약탈할 것이 없다.
    /// </summary>
    public sealed class BattleLoot
    {
        readonly BattleSim _battle;
        readonly SortedDictionary<string, int> _start = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly SortedDictionary<string, int> _lost = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly SortedDictionary<string, int> _raids = new SortedDictionary<string, int>(StringComparer.Ordinal);

        /// <summary>재고 키 → 이번 전투에서 빼앗긴 양.</summary>
        public IReadOnlyDictionary<string, int> Lost => _lost;
        /// <summary>시설 → 이번 전투에서 약탈당한 횟수.</summary>
        public IReadOnlyDictionary<string, int> Raids => _raids;

        internal BattleLoot(BattleSim battle)
        {
            _battle = battle;
            foreach (var f in battle.Balance.Loot.Facilities)
                foreach (var key in f.Stocks)
                    if (!_start.ContainsKey(key)) _start[key] = Amount(key);
        }

        LootBalance B => _battle.Balance.Loot;
        EconomyState Economy => _battle.World?.Economy;

        public int Amount(string key)
        {
            var eco = Economy;
            if (eco == null) return 0;
            Split(key, out var source, out var item);
            if (source == "stockpile") return item == ItemIds.Food ? eco.Stockpile.Food : eco.Stockpile.Material;
            return eco.Market.Stock(item);
        }

        /// <summary>이번 웨이브에 그 재고 키에서 더 빼앗을 수 있는 양.</summary>
        public int Remaining(string key)
        {
            _start.TryGetValue(key, out int start);
            _lost.TryGetValue(key, out int lost);
            int cap = (int)Math.Floor(start * B.WaveCap);
            return Math.Max(0, Math.Min(cap - lost, Amount(key)));
        }

        public bool Damaged(string facility) => _battle.World != null && _battle.World.DamagedFacilities.Contains(facility);

        public bool Lootable(LootFacilityDef f)
        {
            if (Damaged(f.Id) || !_battle.Map.Def.Workplaces.ContainsKey(f.Id)) return false;
            foreach (var key in f.Stocks) if (Remaining(key) > 0) return true;
            return false;
        }

        /// <summary>약탈 한 번: 재고 키마다 max(1, floor(양 × 10%))을 상한 안에서. damageAfter번째면 파손.</summary>
        internal void Raid(LootFacilityDef f)
        {
            foreach (var key in f.Stocks)
            {
                int take = Math.Min(Remaining(key), Math.Max(1, (int)Math.Floor(Amount(key) * B.Fraction)));
                if (take <= 0) continue;
                Remove(key, take);
                _lost.TryGetValue(key, out int lost);
                _lost[key] = lost + take;
            }
            _raids.TryGetValue(f.Id, out int n);
            _raids[f.Id] = ++n;
            if (n >= B.DamageAfter && _battle.World != null) _battle.World.DamagedFacilities.Add(f.Id);
        }

        void Remove(string key, int amount)
        {
            var eco = Economy;
            Split(key, out var source, out var item);
            if (source == "stockpile")
            {
                if (item == ItemIds.Food) eco.Stockpile.Food -= amount;
                else eco.Stockpile.Material -= amount;
            }
            else eco.Market.Remove(item, amount);
        }

        static void Split(string key, out string source, out string item)
        {
            int colon = key.IndexOf(':');
            source = key.Substring(0, colon);
            item = key.Substring(colon + 1);
        }
    }
}
