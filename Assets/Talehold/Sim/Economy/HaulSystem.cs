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

        public int Capacity(World w, string item) => item == ItemIds.Material
            ? _b.MaterialCarry + (w.Timber?.MaterialBonus ?? 0)
            : _b.CarryAmount + (w.Timber?.FoodBonus ?? 0);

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

        /// <summary>지금 레벨에 창고 칸(store)이 있는 첫 시설과 그 칸 (20.4 3단계).</summary>
        public static (string facility, Tile tile)? StoreOf(World w)
        {
            if (w.Map?.Facilities == null) return null;
            foreach (var e in w.Map.Facilities.All)
            {
                var d = e.Level > 0 ? e.Def.Level(e.Level)?.Store : null;
                if (d != null && d.Length >= 2) return (e.Def.Id, new Tile(d[0] + e.Offset.X, d[1] + e.Offset.Y));
            }
            return null;
        }

        /// <summary>맨 앞 공사와 그 현장 자재 칸(현장 칸의 마지막). 자재를 기다리지 않는 공사면 null.</summary>
        public static (FacilityLevels.Construction site, Tile tile)? SiteDropOf(World w)
        {
            var queue = w.Map?.Facilities?.Queue;
            if (queue == null || queue.Count == 0 || queue[0].MaterialNeeded <= 0) return null;
            var spots = ConstructionSite.Spots(w.Map, queue[0]);
            if (spots.Count == 0) return null;
            return (queue[0], spots[spots.Count - 1]);
        }

        /// <summary>맨 앞 공사에 아직 아무도 가져오지 않는 자재(필요 − 받음 − 들고 오는 중).</summary>
        public static int MaterialToFetch(World w, Character exclude = null)
        {
            var site = SiteDropOf(w);
            if (!site.HasValue) return 0;
            // 들고 오는 중인 자재와, 창고로 집으러 가는 중인 사람의 몫(한 번에 드는 양)을 뺀다 — 여럿이 같은 자재를 가지러 몰리지 않게
            var store = StoreOf(w);
            int carry = w.Haul?.Capacity(w, ItemIds.Material) ?? 0;
            int carried = 0;
            foreach (var c in w.Characters.All)
            {
                if (c.Status != CharacterStatus.Active || c == exclude || w.TerrainWork?.Worker == c.Id) continue;
                if (c.Carrying?.Item == ItemIds.Material) carried += c.Carrying.Total;
                else if (c.Action != null && !c.Action.Completed && c.Action.HaulPhase == 0 && c.Action.Haul is HaulTask h
                         && store.HasValue && h.From == store.Value.facility) carried += carry;
            }
            return Math.Max(0, site.Value.site.MaterialNeeded - site.Value.site.MaterialDelivered - carried);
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
            if (c.Carrying?.Item == ItemIds.Material)
            {
                // 자재 짐: 맨 앞 공사 현장으로, 공사가 없으면 창고로 돌려놓는다 (20.4 3단계)
                var mf = new List<ScoreFactor> { new ScoreFactor(FactorKind.Consideration, "haul.cause.carrying", _b.CarryingBonus, c.Carrying.Item) };
                var to = SiteDropOf(w);
                if (to.HasValue) return (new HaulTask(null, c.Position, to.Value.site.Def.Id, to.Value.tile), mf);
                var back = StoreOf(w);
                return back.HasValue ? (new HaulTask(null, c.Position, back.Value.facility, back.Value.tile), mf) : (null, null);
            }
            var drop = DropoffOf(w);
            var (materialTask, materialFactors, materialScore) = PlanMaterial(w, c);
            if (!drop.HasValue) return materialTask.HasValue ? (materialTask, materialFactors) : (null, null);
            if (c.Carrying != null)
            {
                var f = new List<ScoreFactor> { new ScoreFactor(FactorKind.Consideration, "haul.cause.carrying", _b.CarryingBonus, c.Carrying.Item) };
                return (new HaulTask(null, c.Position, drop.Value.facility, drop.Value.tile), f);
            }
            int residents = w.Characters.All.Count(x => x.Status == CharacterStatus.Active);
            int food = w.Economy.Stockpile.Food + w.Economy.Market.Stock(ItemIds.Food);
            bool lowFood = food < Math.Max(1, residents * _data.Economy.MealsPerDay);
            bool farmer = w.Farm?.IsFarmer(c) == true;
            HaulTask? best = materialTask;
            List<ScoreFactor> bestFactors = materialFactors;
            float bestScore = materialTask.HasValue ? materialScore : float.MinValue;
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

        /// <summary>공사 자재 나르기 후보: 창고 칸 → 맨 앞 공사 현장 자재 칸. 점수 = 남은 비율 × siteNeed + 건설 직무 + 거리.</summary>
        (HaulTask? task, List<ScoreFactor> factors, float score) PlanMaterial(World w, Character c)
        {
            int fetch = MaterialToFetch(w, c);
            var store = StoreOf(w);
            var site = SiteDropOf(w);
            if (fetch <= 0 || !store.HasValue || !site.HasValue) return (null, null, 0f);
            int steps = Math.Abs(store.Value.tile.X - c.Position.X) + Math.Abs(store.Value.tile.Y - c.Position.Y);
            float need = fetch / (float)Math.Max(1, site.Value.site.MaterialNeeded) * _b.SiteNeed;
            float dist = -Math.Min(_b.DistanceCapTiles, Math.Max(0, steps)) * _b.DistanceWeight;
            var factors = new List<ScoreFactor>
            {
                new ScoreFactor(FactorKind.Consideration, "haul.cause.site", need, site.Value.site.Def.Id),
                new ScoreFactor(FactorKind.Consideration, "haul.cause.distance", dist, store.Value.tile.ToString()),
            };
            float score = need + dist;
            if (IsBuilder(c)) { factors.Add(new ScoreFactor(FactorKind.Consideration, "haul.cause.builder", _b.BuilderBonus, c.JobId)); score += _b.BuilderBonus; }
            return (new HaulTask(store.Value.facility, store.Value.tile, site.Value.site.Def.Id, site.Value.tile), factors, score);
        }

        /// <summary>건설 직무(jobs.json builds)인가.</summary>
        public bool IsBuilder(Character c)
        {
            if (c.JobId == null) return false;
            foreach (var j in _data.Jobs) if (j.Id == c.JobId) return j.Builds;
            return false;
        }

        /// <summary>더미의 오래된 덩이부터 최대 carryAmount를 집어 손에 든다(창고 칸이면 공사 자재). 집은 양(0이면 빈 더미).</summary>
        public int Take(World w, Character c, string facility)
        {
            var store = StoreOf(w);
            if (store.HasValue && store.Value.facility == facility)
            {
                int amount = Math.Min(Capacity(w, ItemIds.Material), MaterialToFetch(w, c));
                var site = SiteDropOf(w);
                if (amount <= 0 || !site.HasValue || c.Carrying != null) return 0;
                var load = new Cargo(ItemIds.Material);
                load.Lots.Add(new PileLot(Market.Fortress, amount, site.Value.site.OrderFact, w.Clock.Tick));
                c.Carrying = load;
                return amount;
            }
            if (!_piles.TryGetValue(facility, out var list) || list.Count == 0) return 0;
            var cargo = c.Carrying ?? new Cargo(ItemIds.Food);
            int want = Capacity(w, ItemIds.Food) - cargo.Total, taken = 0;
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
            if (cargo.Item == ItemIds.Material) { DeliverMaterial(w, c, cargo); return; }
            foreach (var lot in cargo.Lots) w.Economy.Market.Deposit(w, lot.Owner, cargo.Item, lot.Quantity);
            var causes = cargo.Lots.Where(l => l.Fact.Value != 0).Select(l => l.Fact).Distinct()
                .Select(f => new CauseCandidate(f, CauseKind.Trigger, 1f)).ToList();
            w.Log.Record(w.Clock.Tick, LogType.Economy, "Hauled", _b.HauledImportance, new[] { c.Id }, causes,
                textKey: "log.haul.Hauled", textArgs: new[] { c.Name, cargo.Total.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        }

        /// <summary>자재 짐: 현장 자재 칸에 섰으면 맨 앞 공사가 받고(남으면 창고로), 아니면 창고 자재로 돌려놓는다 (20.4 3단계).</summary>
        void DeliverMaterial(World w, Character c, Cargo cargo)
        {
            int total = cargo.Total;
            var site = SiteDropOf(w);
            int give = 0;
            if (site.HasValue && c.Position == site.Value.tile)
            {
                var s = site.Value.site;
                give = Math.Min(total, s.MaterialNeeded - s.MaterialDelivered);
                s.MaterialDelivered += give;
            }
            if (total > give) w.Economy.Stockpile.Material += total - give;
            if (give <= 0) return;
            w.Log.Record(w.Clock.Tick, LogType.Economy, "Hauled", _b.HauledImportance, new[] { c.Id },
                new[] { new CauseCandidate(site.Value.site.OrderFact, CauseKind.Trigger, 1f) },
                textKey: "log.haul.HauledMaterial", textArgs: new[] { c.Name, give.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        }
    }
}
