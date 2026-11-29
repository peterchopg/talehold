using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Economy
{
    /// <summary>그날의 좌판 주인 한 명 (13.6 장터 단계 15).</summary>
    public sealed class StallOwner
    {
        /// <summary>노점의 맵 가구 번호(자리의 FurnitureIndex).</summary>
        public int Furniture { get; }
        public CharacterId Owner { get; }
        /// <summary>정할 때 맡겨 둔 물건 수.</summary>
        public int Stock { get; }
        /// <summary>좌판 주인이 된 사실 (뒤 사건의 근거, 12).</summary>
        public EntryId Fact { get; }

        internal StallOwner(int furniture, CharacterId owner, int stock, EntryId fact)
        {
            Furniture = furniture;
            Owner = owner;
            Stock = stock;
            Fact = fact;
        }
    }

    /// <summary>
    /// 좌판 주인과 저녁 장 (13.6 장터 단계 15). 매일 stalls.chooseHour에 시장에 맡겨 둔 노점 품목(stalls.items)이 많은 생업 주민 순
    /// (동률이면 ID 순, 0개는 빠진다)으로 노점 수만큼 좌판 주인을 정한다. 노점은 맵 가구 순서.
    /// 거래 규칙은 바꾸지 않는다: 좌판 주인이 서 있지 않아도 시장은 판다.
    /// </summary>
    public sealed class MarketStalls
    {
        readonly StallsDef _def;
        readonly Func<string, string> _jobKind;
        readonly List<StallOwner> _owners = new List<StallOwner>();

        public MarketStalls(StallsDef def, Func<string, string> jobKind)
        {
            _def = def ?? new StallsDef();
            _jobKind = jobKind;
        }

        public StallsDef Def => _def;
        /// <summary>오늘 좌판 주인 (노점 가구 번호 순).</summary>
        public IReadOnlyList<StallOwner> Owners => _owners;
        /// <summary>마지막으로 정한 틱. 아직이면 −1.</summary>
        public long ChosenTick { get; private set; } = -1;

        /// <summary>맵의 노점: 장터 장소에 상인(Vending) 자리가 있는 가구 번호, 오름차순.</summary>
        public List<int> Stalls(World world)
        {
            var list = new List<int>();
            var seats = world.Map?.Seats;
            if (seats == null) return list;
            foreach (var s in seats.All)
                if (s.FurnitureIndex >= 0 && s.Serves(_def.Place, nameof(Activity.Vending)) && !list.Contains(s.FurnitureIndex))
                    list.Add(s.FurnitureIndex);
            list.Sort();
            return list;
        }

        /// <summary>좌판 주인을 정한다 (매일 chooseHour). 시장이 부서졌으면 아무도 서지 않는다.</summary>
        public void Choose(World world)
        {
            _owners.Clear();
            ChosenTick = world.Clock.Tick;
            if (world.Economy == null || world.DamagedFacilities.Contains(_def.Place)) return;
            var stalls = Stalls(world);
            if (stalls.Count == 0) return;
            var market = world.Economy.Market;
            var ranked = world.Characters.Present()
                .Where(c => c.Status == CharacterStatus.Active && _jobKind?.Invoke(c.JobId ?? JobKinds.None) == JobKinds.Livelihood)
                .Select(c => (c, stock: _def.Items.Sum(item => market.StockOf(c.Id, item))))
                .Where(x => x.stock > 0)
                .OrderByDescending(x => x.stock).ThenBy(x => x.c.Id.Value)
                .Take(stalls.Count)
                .ToList();
            for (int i = 0; i < ranked.Count; i++)
            {
                var (c, stock) = ranked[i];
                var fact = world.Log.Record(world.Clock.Tick, LogType.Economy, "StallOwner", 1, new[] { c.Id },
                    textKey: "log.market.StallOwner", textArgs: new[] { c.Name, stock.ToString() });
                _owners.Add(new StallOwner(stalls[i], c.Id, stock, fact.Id));
            }
        }

        /// <summary>who가 오늘 맡은 노점의 가구 번호. 아니면 null.</summary>
        public int? StallOf(CharacterId who)
        {
            foreach (var o in _owners) if (o.Owner == who) return o.Furniture;
            return null;
        }

        /// <summary>지금이 저녁 장인가: 오늘 정한 좌판 주인이 있고 [eveningFrom, eveningTo) 시.</summary>
        public bool Evening(World world)
        {
            if (ChosenTick < 0 || ChosenTick / SimClock.MinutesPerDay != world.Clock.Tick / SimClock.MinutesPerDay) return false;
            int m = world.Clock.MinuteOfDay;
            return m >= _def.EveningFrom * 60 && m < _def.EveningTo * 60;
        }

        /// <summary>상인 마차 자리 (13.6 장터 단계 16): 지금 레벨의 merchant 칸(시설 이동 반영). 없으면 null.</summary>
        public Tile? MerchantSpot(World world)
        {
            var e = world.Map?.Facilities?.Find(_def.Place);
            var m = e == null || e.Level <= 0 ? null : e.Def.Level(e.Level)?.Merchant;
            if (m == null || m.Length < 2) return null;
            return new Tile(m[0] + e.Offset.X, m[1] + e.Offset.Y);
        }

        /// <summary>gate self.stallOwner: 오늘 좌판 주인이고 지금 저녁 장.</summary>
        public bool Vending(World world, CharacterId who) => Evening(world) && StallOf(who).HasValue;
    }
}
