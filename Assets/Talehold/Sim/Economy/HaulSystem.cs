using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;

namespace Talehold.Sim.Economy
{
    /// <summary>더미 한 덩이 (20.4 2단계): 주인·양·생긴 사실·틱.</summary>
    public sealed class PileLot
    {
        public CharacterId Owner { get; }
        public int Quantity { get; internal set; }
        public EntryId Fact { get; }
        public long Tick { get; }
        public PileLot(CharacterId owner, int quantity, EntryId fact, long tick) { Owner = owner; Quantity = quantity; Fact = fact; Tick = tick; }
    }

    /// <summary>손에 든 짐 (20.4 2단계): 품목과 더미에서 집은 덩이들.</summary>
    public sealed class Cargo
    {
        public string Item { get; }
        public List<PileLot> Lots { get; } = new List<PileLot>();
        public int Total => Lots.Sum(l => l.Quantity);
        public Cargo(string item) { Item = item; }
    }

    /// <summary>나르기 한 번: 어느 시설 더미에서 어느 시설로.</summary>
    public readonly struct HaulTask
    {
        public readonly string From, To;
        public readonly Tile Pile, Dropoff;
        public HaulTask(string from, Tile pile, string to, Tile dropoff) { From = from; Pile = pile; To = to; Dropoff = dropoff; }
    }

    /// <summary>
    /// 산출 더미와 나르기 (20.4 2단계). 더미는 시설 레벨의 pile에 있고, 짐은 dropoff가 있는 시설로 간다.
    /// 더미 상태(덩이 목록)는 시설 ID별로 이 시스템이 가진다.
    /// </summary>
    public sealed class HaulSystem
    {
        readonly GameData _data;
        readonly HaulBalance _b;
        readonly Dictionary<string, List<PileLot>> _piles = new Dictionary<string, List<PileLot>>(StringComparer.Ordinal);

        public HaulSystem(GameData data) { _data = data; _b = data.Balance.Haul; }

        /// <summary>시설 ID 순 더미 (해시·보기용).</summary>
        public IEnumerable<(string facility, IReadOnlyList<PileLot> lots)> Piles =>
            _piles.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (p.Key, (IReadOnlyList<PileLot>)p.Value));

        public int Total(string facility) => _piles.TryGetValue(facility, out var l) ? l.Sum(x => x.Quantity) : 0;

        /// <summary>지금 레벨의 더미 정의와 칸(시설 이동 반영). 없으면 null.</summary>
        public static (PileDef def, Tile tile)? PileOf(World w, string facility)
        {
            var e = w.Map?.Facilities?.Find(facility);
            var def = e?.Def.Level(e.Level)?.Pile;
            if (def?.Pos == null || def.Pos.Length < 2) return null;
            return (def, new Tile(def.Pos[0] + e.Offset.X, def.Pos[1] + e.Offset.Y));
        }

        /// <summary>지금 레벨에 내려놓는 곳이 있는 첫 시설(시설 목록 순)과 그 칸.</summary>
        public static (string facility, Tile tile)? DropoffOf(World w)
        {
            if (w.Map?.Facilities == null) return null;
            foreach (var e in w.Map.Facilities.All)
            {
                var d = e.Def.Level(e.Level)?.Dropoff;
                if (d != null && d.Length >= 2) return (e.Def.Id, new Tile(d[0] + e.Offset.X, d[1] + e.Offset.Y));
            }
            return null;
        }

        public bool Full(World w, string facility)
        {
            var p = PileOf(w, facility);
            return p.HasValue && Total(facility) >= p.Value.def.Capacity;
        }

        /// <summary>생산물을 더미에 쌓는다. 더미가 없는 시설이면 false(부른 쪽이 곧장 입고).</summary>
        public bool Add(World w, string facility, CharacterId owner, int quantity, EntryId fact)
        {
            if (quantity <= 0 || !PileOf(w, facility).HasValue) return false;
            if (!_piles.TryGetValue(facility, out var list)) _piles[facility] = list = new List<PileLot>();
            list.Add(new PileLot(owner, quantity, fact, w.Clock.Tick));
            return true;
        }

        /// <summary>
        /// 나르기 계획: 짐을 들었으면 내려놓는 곳으로, 아니면 걸어서 닿는 가장 높은 점수의 더미로.
        /// 점수 요인 = 더미 양 비율·식량 부족·농부·거리·짐 든 사람.
        /// </summary>
        public (HaulTask? task, List<ScoreFactor> factors) Plan(World w, Character c)
        {
            var drop = DropoffOf(w);
            if (!drop.HasValue) return (null, null);
            if (c.Carrying != null)
            {
                var f = new List<ScoreFactor> { new ScoreFactor(FactorKind.Consideration, "haul.cause.carrying", _b.CarryingBonus, c.Carrying.Item) };
                return (new HaulTask(null, c.Position, drop.Value.facility, drop.Value.tile), f);
            }
            int residents = w.Characters.All.Count(x => x.Status == CharacterStatus.Active);
            int food = w.Economy.Stockpile.Food + w.Economy.Market.Stock(ItemIds.Food);
            bool lowFood = food < Math.Max(1, residents * _data.Economy.MealsPerDay);
            bool farmer = w.Farm?.IsFarmer(c) == true;
            HaulTask? best = null;
            List<ScoreFactor> bestFactors = null;
            float bestScore = float.MinValue;
            foreach (var (facility, lots) in Piles)
            {
                int total = lots.Sum(l => l.Quantity);
                var pile = PileOf(w, facility);
                if (total <= 0 || !pile.HasValue) continue;
                // 거리는 맨해튼 칸 수(결정마다 길 찾기를 하지 않는다). 걸어서 닿지 않으면 시작할 때 걷기가 실패해 끝난다.
                int steps = Math.Abs(pile.Value.tile.X - c.Position.X) + Math.Abs(pile.Value.tile.Y - c.Position.Y);
                float fill = Math.Min(1f, total / (float)Math.Max(1, pile.Value.def.Capacity)) * _b.PileWeight;
                float dist = -Math.Min(_b.DistanceCapTiles, Math.Max(0, steps)) * _b.DistanceWeight;
                var factors = new List<ScoreFactor>
                {
                    new ScoreFactor(FactorKind.Consideration, "haul.cause.pile", fill, facility),
                    new ScoreFactor(FactorKind.Consideration, "haul.cause.distance", dist, pile.Value.tile.ToString()),
                };
                float score = fill + dist;
                if (lowFood) { factors.Add(new ScoreFactor(FactorKind.Consideration, "haul.cause.needFood", _b.NeedFood, ItemIds.Food)); score += _b.NeedFood; }
                if (farmer) { factors.Add(new ScoreFactor(FactorKind.Consideration, "haul.cause.farmer", _b.FarmerBonus, c.JobId)); score += _b.FarmerBonus; }
                if (score <= bestScore) continue;
                bestScore = score;
                best = new HaulTask(facility, pile.Value.tile, drop.Value.facility, drop.Value.tile);
                bestFactors = factors;
            }
            return (best, bestFactors);
        }

        /// <summary>더미의 오래된 덩이부터 최대 carryAmount를 집어 손에 든다. 집은 양(0이면 빈 더미).</summary>
        public int Take(World w, Character c, string facility)
        {
            if (!_piles.TryGetValue(facility, out var list) || list.Count == 0) return 0;
            var cargo = c.Carrying ?? new Cargo(ItemIds.Food);
            int want = _b.CarryAmount - cargo.Total, taken = 0;
            while (want > 0 && list.Count > 0)
            {
                var lot = list[0];
                int take = Math.Min(want, lot.Quantity);
                cargo.Lots.Add(new PileLot(lot.Owner, take, lot.Fact, lot.Tick));
                lot.Quantity -= take;
                if (lot.Quantity <= 0) list.RemoveAt(0);
                want -= take;
                taken += take;
            }
            if (cargo.Total > 0) c.Carrying = cargo;
            return taken;
        }

        /// <summary>
        /// 든 짐을 시장에 덩이마다 원래 주인 이름으로 입고하고 Hauled 사실을 남긴다(원인 = 덩이들의 수확 사실).
        /// </summary>
        public void Deliver(World w, Character c)
        {
            var cargo = c.Carrying;
            c.Carrying = null;
            if (cargo == null || cargo.Total <= 0) return;
            foreach (var lot in cargo.Lots) w.Economy.Market.Deposit(w, lot.Owner, cargo.Item, lot.Quantity);
            var causes = cargo.Lots.Where(l => l.Fact.Value != 0).Select(l => l.Fact).Distinct()
                .Select(f => new CauseCandidate(f, CauseKind.Trigger, 1f)).ToList();
            w.Log.Record(w.Clock.Tick, LogType.Economy, "Hauled", _b.HauledImportance, new[] { c.Id }, causes,
                textKey: "log.haul.Hauled", textArgs: new[] { c.Name, cargo.Total.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        }
    }
}
