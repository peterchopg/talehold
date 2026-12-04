using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    /// <summary>A completed workshop or farm output placed on the market.</summary>
    public sealed class ProductionDeposited : SimEvent
    {
        public CharacterId Worker { get; }
        public string Workplace { get; }
        public string Item { get; }
        public Tile At { get; }

        public ProductionDeposited(CharacterId worker, string workplace, string item, Tile at)
        {
            Worker = worker;
            Workplace = workplace;
            Item = item;
            At = at;
        }
    }

    /// <summary>
    /// 생산 (13.5, 틱 4단계 행동 진행의 결과 처리). 생업 주민이 Working인 동안 분마다 진행도를 쌓고,
    /// Working에서 벗어나는 순간(근무 구간 끝) 정수만큼 확정해 시장에 위탁한다.
    /// 시간당 산출 = 기본 × (기술 계수 또는 능력치 계수) × 효율(시설 계수 포함) × 계절 계수 × 인원 계수(16.8).
    /// </summary>
    public sealed class ProductionSystem : ITickSystem
    {
        readonly GameData _data;
        readonly ProductionDef _p;
        readonly int _mealsPerDay;
        readonly Dictionary<string, JobDef> _jobs;
        readonly Social.PassiveInteractionSystem _collab;

        /// <param name="collaboration">협업 계수(05 5.4)를 줄 시스템. null이면 계수 1.</param>
        public ProductionSystem(GameData data, Social.PassiveInteractionSystem collaboration = null)
        {
            _collab = collaboration;
            _data = data;
            _p = data.Economy.Production;
            _mealsPerDay = data.Economy.MealsPerDay;
            _jobs = data.Jobs.ToDictionary(j => j.Id);
        }

        // 직무별 지금 일하는 사람 수 (인원 계수 n, 16.8). 틱마다 다시 센다. 찾아보기만 하고 순회하지 않는다.
        readonly Dictionary<string, int> _crew = new Dictionary<string, int>(StringComparer.Ordinal);

        public void Tick(World world)
        {
            if (world.Run.Phase != RunPhase.Life || world.Economy == null) return;
            var searching = world.Timber?.Advance(world);
            CountCrews(world);
            foreach (var c in world.Characters.Present())
            {
                if (c.Status != CharacterStatus.Active) continue;
                var job = OutputJob(world, c);
                if (job == null) continue;
                if (searching == c.Id || world.Outdoor?.WorkOf(c.Id) != null || world.TerrainWork?.Worker == c.Id) continue;

                int testTicks = world.Options.TestWorkTicks;
                if (testTicks > 0 && c.Activity == Activity.Working && !c.Move.Moving)
                {
                    c.ProductionProgress = Math.Min(1f, c.ProductionProgress + 1f / testTicks);
                    if (c.ProductionProgress >= 1f - 0.000001f)
                    {
                        c.ProductionProgress = 1f;
                        Deliver(world, c, job);
                    }
                    continue;
                }

                if (testTicks == 0 && c.Activity == Activity.Working)
                    c.ProductionProgress += RatePerHour(world, c, job) / SimClock.MinutesPerHour;
                else if (c.ProductionProgress >= 1f)
                    Deliver(world, c, job);
            }
        }

        public JobDef OutputJob(World world, Character c)
        {
            if (!_jobs.TryGetValue(c.JobId ?? JobKinds.None, out var job) || job.Output == null || job.Output.RequiresOrder) return null;
            if (world.Outdoor != null && job.SearchesTimber) return null;
            if (world.Farm != null && job.Workplace == world.Farm.Place) return null;
            return world.Map?.Facilities.Pending(job.Workplace)?.IsMove == true ? null : job;
        }

        void CountCrews(World world)
        {
            _crew.Clear();
            foreach (var c in world.Characters.Present())
            {
                if (!Working(c) || world.TerrainWork?.Worker == c.Id) continue;
                string job = c.JobId ?? JobKinds.None;
                _crew.TryGetValue(job, out int n);
                _crew[job] = n + 1;
            }
        }

        static bool Working(Character c) => c.Status == CharacterStatus.Active && c.Activity == Activity.Working && !c.Move.Moving;

        /// <summary>인원 계수 (16.8): 1 + collab × (1 − 1/n). n = 같은 직무로 지금 일하는 사람 수(자기 포함, 최소 1).</summary>
        public float CrewFactor(World world, Character c)
        {
            int n = 0;
            if (Working(c)) _crew.TryGetValue(c.JobId ?? JobKinds.None, out n);
            if (n < 1) n = 1;
            return CrewMultiplier(n);
        }

        float CrewMultiplier(int n) => 1f + _data.Balance.Facilities.Collab * (1f - 1f / Math.Max(1, n));

        /// <summary>시설 계수 (16.8): 작업장 시설의 지금 레벨 effects.facility. 시설이 아니거나 값이 없으면 1.</summary>
        public static float FacilityFactor(World world, JobDef job)
        {
            var entry = world.Map?.Facilities?.Find(job.Workplace);
            var level = entry?.Def.Level(entry.Level);
            return level != null && level.Effects.TryGetValue(FacilityEffects.Facility, out var f) ? f : 1f;
        }

        /// <summary>피로 계수 (03 피로, 13.5 2026-12-01): 피로가 fatigueFrom 이상이면 fatigueFactor, 아니면 1.</summary>
        public static float FatigueFactor(ProductionDef p, Character c) => c.Fatigue >= p.FatigueFrom ? p.FatigueFactor : 1f;

        /// <summary>13.5 시간당 산출 (16.8 인원 계수·시설 계수 포함).</summary>
        public float RatePerHour(World world, Character c, JobDef job) =>
            RateFactors(world, c, job, CrewFactor(world, c)).Rate;

        /// <summary>보기에서 읽는 현재 속도. 틱의 인원 캐시를 변경하지 않는다.</summary>
        public (float Rate, float Ability, float Mood, float Facility, float Collaboration, float Fatigue, float Season, float Adapt, float Crew)
            CurrentRate(World world, Character c, JobDef job) =>
            RateFactors(world, c, job, CrewMultiplier(Working(c) ? world.Characters.Present().Count(o => o.JobId == c.JobId && Working(o)) : 1));

        (float Rate, float Ability, float Mood, float Facility, float Collaboration, float Fatigue, float Season, float Adapt, float Crew)
            RateFactors(World world, Character c, JobDef job, float crew)
        {
            var o = job.Output;
            float factor = o.StatFactor != null
                ? o.StatFactor.Base + c.Stats[StatBlock.Parse(o.StatFactor.Stat)] * o.StatFactor.PerPoint
                : _p.SkillFactorBase + (c.Skill(job.Skill)?.Level ?? 0) * _p.SkillFactorPerLevel;
            // 효율 = 기분 계수 × 시설 계수(16.8) × 협업 계수(05 5.4) × 피로 계수(13.5 2026-12-01), 범위 제한.
            float collab = _collab?.CollaborationFactor(world, c) ?? 1f;
            float mood = 1f + c.Mood / _p.MoodDivisor;
            float facility = FacilityFactor(world, job);
            float fatigue = FatigueFactor(_p, c);
            float efficiency = Clamp(mood * facility * collab * fatigue, _p.EfficiencyMin, _p.EfficiencyMax);
            float season = o.Seasonal ? SeasonFactor(world.Clock.Day) : 1f;
            // 직무를 바꾼 직후 적응 (13.4).
            var jc = _data.Economy.JobChange;
            float adapt = c.JobChangedTick >= 0 && world.Clock.Tick - c.JobChangedTick < (long)jc.AdaptHours * SimClock.MinutesPerHour
                ? jc.AdaptProductionFactor : 1f;
            return (o.PerHour * factor * efficiency * season * adapt * crew, factor, mood, facility, collab, fatigue, season, adapt, crew);
        }

        /// <summary>미납 생산분 한 개도 납품할 수 없을 때 먼저 막히는 조건.</summary>
        public string DeliveryBlock(World world, Character c, JobDef job)
        {
            var o = job.Output;
            var econ = world.Economy;
            if (o.StockCap > 0 && econ.SalesCounter(o.Item).Stock(o.Item) >= o.StockCap) return "hud.work.stock_full";
            if (o.Input == null || (int)Math.Floor(c.InputCredit / o.InputPerOutput + 1e-4f) > 0) return null;
            int need = (int)Math.Ceiling(o.InputPerOutput - c.InputCredit - 1e-4f);
            if (econ.Market.Stock(o.Input) + (o.AlternateInput == null ? 0 : econ.Market.Stock(o.AlternateInput)) < need) return "hud.work.input_short";
            return PlanIngredients(world, c, o, need, _p.InputReserveDays, _mealsPerDay, false) < need ? "hud.work.input_money" : null;
        }

        public float SeasonFactor(int day)
        {
            foreach (var s in _p.Seasons)
                if (day >= s.FromDay && day <= s.ToDay) return s.Factor;
            return _p.Seasons.Count > 0 ? _p.Seasons[_p.Seasons.Count - 1].Factor : 1f; // 마지막 구간 뒤는 마지막 계수
        }

        /// <summary>정수만큼 확정해 위탁한다. 가공품은 재고 상한·재료·지갑이 허락하는 만큼만, 남는 진행도는 넘긴다.</summary>
        void Deliver(World world, Character c, JobDef job)
        {
            var o = job.Output;
            var econ = world.Economy;
            int units = (int)Math.Floor(c.ProductionProgress);

            if (o.StockCap > 0) units = Math.Min(units, Math.Max(0, o.StockCap - econ.SalesCounter(o.Item).Stock(o.Item)));

            if (o.Input != null && units > 0)
            {
                // 필요한 재료 = units × 재료 비율 − 이미 사 둔 몫. 모자란 만큼 자기 지갑으로 산다.
                float need = units * o.InputPerOutput - c.InputCredit;
                if (need > 0f) BuyInput(world, c, o, need, _p.InputReserveDays, _mealsPerDay);
                units = Math.Min(units, (int)Math.Floor(c.InputCredit / o.InputPerOutput + 1e-4f));
                c.InputCredit -= units * o.InputPerOutput;
            }

            if (units <= 0) return; // 진행도는 남겨 두고 다음 구간에 다시 시도
            c.ProductionProgress -= units;
            econ.SalesCounter(o.Item).Deposit(world, c.Id, o.Item, units);
            world.Raise(new ProductionDeposited(c.Id, job.Workplace, o.Item, c.Position));
        }

        /// <summary>생활비를 남기고(13.5: 지갑 − 하루 생활비 × reserveDays) 살 수 있는 재료 수.</summary>
        static int PlanIngredients(World world, Character c, JobOutputDef output, int wanted, float reserveDays, int mealsPerDay, bool buy)
        {
            var eco = world.Economy;
            int reserve = (int)Math.Ceiling(reserveDays * mealsPerDay * eco.Price(world, ItemIds.Meal));
            int budget = Math.Max(0, c.Wallet.Balance - reserve);
            int filled = 0;
            void Take(string item)
            {
                if (item == null || filled >= wanted || eco.Market.Stock(item) == 0) return;
                int price = eco.Price(world, item);
                int count = Math.Min(wanted - filled, Math.Min(eco.Market.Stock(item), budget / price));
                if (buy && count > 0) count = eco.Buy(world, c.Wallet, item, count).Quantity;
                filled += count;
                budget -= price * count;
            }
            // Use the cheaper ingredient first. At the same price, cook with fresh fruit.
            bool fruitFirst = output.AlternateInput != null && eco.Price(world, output.AlternateInput) <= eco.Price(world, output.Input);
            Take(fruitFirst ? output.AlternateInput : output.Input);
            Take(fruitFirst ? output.Input : output.AlternateInput);
            return filled;
        }

        static int BuyInput(World world, Character c, JobOutputDef o, float need, float reserveDays, int mealsPerDay)
        {
            int bought = PlanIngredients(world, c, o, (int)Math.Ceiling(need - 1e-4f), reserveDays, mealsPerDay, true);
            c.InputCredit += bought;
            return bought;
        }

        /// <summary>가공 직무의 재료(13.6 장보기). 재료가 없는 직무면 null.</summary>
        static JobOutputDef InputJob(GameData data, Character c)
        {
            var o = data.Job(c.JobId ?? JobKinds.None)?.Output;
            return o?.Input == null ? null : o;
        }

        /// <summary>
        /// gate self.needsInput (13.6 장보기 단계 15): 재료 몫이 한 시간치보다 적고, 산출이 재고 상한 전이고,
        /// 시장에 재료가 있고, 생활비를 남기고 1개 이상 살 수 있다.
        /// </summary>
        public static bool NeedsInput(World world, GameData data, Character c)
        {
            var o = InputJob(data, c);
            var econ = world.Economy;
            if (o == null || econ == null) return false;
            if (c.InputCredit >= o.PerHour * o.InputPerOutput) return false;
            if (o.StockCap > 0 && econ.SalesCounter(o.Item).Stock(o.Item) >= o.StockCap) return false;
            return PlanIngredients(world, c, o, 1, data.Economy.Production.InputReserveDays, data.Economy.MealsPerDay, false) > 0;
        }

        /// <summary>
        /// 재료 장보기 완료 (L18, 13.6 장보기): stalls.shopInputHours시간치 산출(재고 상한까지 남은 자리만큼)에 드는 재료에서
        /// 재료 몫을 뺀 만큼 산다. 산출 확정 때의 구매처럼 팔 자리가 없는 몫은 사지 않는다. 산 수.
        /// </summary>
        public static int ShopInput(World world, GameData data, Character c)
        {
            var o = InputJob(data, c);
            if (o == null || world.Economy == null) return 0;
            float units = o.PerHour * data.Economy.Stalls.ShopInputHours;
            if (o.StockCap > 0) units = Math.Min(units, Math.Max(0, o.StockCap - world.Economy.SalesCounter(o.Item).Stock(o.Item)));
            float need = units * o.InputPerOutput - c.InputCredit;
            return need > 0f ? BuyInput(world, c, o, need, data.Economy.Production.InputReserveDays, data.Economy.MealsPerDay) : 0;
        }

        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    }
}
