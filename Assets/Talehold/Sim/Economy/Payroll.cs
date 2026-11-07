using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Economy
{
    /// <summary>밀린 급여 기록 (13.8).</summary>
    public sealed class WageArrears
    {
        public CharacterId Who { get; }
        public int Amount { get; internal set; }
        public int SinceDay { get; }
        /// <summary>"급여가 밀리기 시작함" 사실. 기분 요인·충성 변화의 출처.</summary>
        public EntryId StartFact { get; }

        internal WageArrears(CharacterId who, int amount, int sinceDay, EntryId startFact)
        {
            Who = who;
            Amount = amount;
            SinceDay = sinceDay;
            StartFact = startFact;
        }
    }

    /// <summary>
    /// 급여 (13.8, 매일 payHour). 순서: 금고 부족 사실 → 밀린 급여 상환(오래된 것부터) → 오늘 급여(모자라면 비율, floor)
    /// → 새로 밀리면 기록·사실 → 밀린 일수 단계의 기분·충성 → 하루 지급액 사실로 금고 장부에 − → 부족 상태 해제 검사.
    /// </summary>
    public sealed class Payroll
    {
        readonly GameData _data;
        readonly EconomyDef _def;
        readonly Dictionary<string, MoodFactorDef> _moods;

        public Payroll(GameData data)
        {
            _data = data;
            _def = data.Economy;
            _moods = data.MoodFactors.ToDictionary(m => m.Id);
        }

        public int WageOf(Character c)
        {
            if (c.Status != CharacterStatus.Active && c.Status != CharacterStatus.Away) return 0;
            return _data.Job(c.JobId ?? JobKinds.None)?.Wage ?? 0;
        }

        public void Run(World world)
        {
            var econ = world.Economy;
            if (econ == null) return;
            long now = world.Clock.Tick;
            int day = world.Clock.Day;
            var treasury = econ.Treasury;

            var employed = world.Characters.All.Where(c => WageOf(c) > 0).ToList(); // ID 순
            int todayTotal = employed.Sum(WageOf);
            int arrearsTotal = econ.Arrears.Sum(a => a.Amount);

            // ① 금고 부족 (경로 D): 원인 = 금고 장부의 상위 지출 기여자.
            if (treasury.Balance < arrearsTotal + todayTotal && !econ.TreasuryLowActive)
            {
                var causes = treasury.Ledger.TopContributors(3, -1, now).Select(x => new CauseCandidate(x.entry, CauseKind.Condition, x.share));
                var low = world.Log.Record(now, LogType.Threshold, "TreasuryLow", 3, null, causes, textKey: "log.economy.TreasuryLow");
                econ.TreasuryLowActive = true;
                econ.TreasuryLowFact = low.Id;
            }

            int paid = 0;

            // ② 밀린 급여: 가장 오래된 것부터, 동률이면 ID 순.
            foreach (var rec in econ.Arrears.OrderBy(a => a.SinceDay).ThenBy(a => a.Who.Value).ToList())
            {
                var who = world.Characters.Get(rec.Who);
                if (who == null || (who.Status != CharacterStatus.Active && who.Status != CharacterStatus.Away))
                {
                    econ.Arrears.Remove(rec); // 사망·이탈: 기록을 닫는다 (인생 기록 표시는 W4)
                    continue;
                }
                int pay = Math.Min(rec.Amount, treasury.Balance);
                if (pay > 0 && Silver.Transfer(treasury, who.Wallet, pay))
                {
                    rec.Amount -= pay;
                    paid += pay;
                }
                if (rec.Amount == 0) Close(world, who, rec);
            }

            // ③ 오늘 급여: 모자라면 오늘 대상자에게 같은 비율로 (각자 floor, 남는 은화는 금고에).
            int available = treasury.Balance;
            foreach (var c in employed)
            {
                int wage = WageOf(c);
                int give = available >= todayTotal ? wage : (int)Math.Floor(wage * (double)available / todayTotal);
                if (give > 0 && Silver.Transfer(treasury, c.Wallet, give)) paid += give;
                else give = 0;
                if (give < wage) AddArrears(world, c, wage - give, day, now);
            }

            // ④ 열린 기록마다 밀린 일수 단계의 효과.
            foreach (var rec in econ.Arrears.OrderBy(a => a.Who.Value))
                ApplyStage(world, world.Characters.Get(rec.Who), rec, day, now);

            // ⑤ 하루 지급액을 사실 하나로 금고 장부에 (지출이라 −).
            if (paid > 0)
            {
                var fact = world.Log.Record(now, LogType.Economy, "DailyPayroll", 1, null, textKey: "log.economy.DailyPayroll", textArgs: paid.ToString());
                treasury.Ledger.Add(fact.Id, -paid, now);
            }

            // ⑥ 내일 급여를 낼 수 있으면 부족 상태를 푼다(다음에 다시 부족해지면 새 사실).
            if (treasury.Balance >= todayTotal) econ.TreasuryLowActive = false;
        }

        void AddArrears(World world, Character c, int amount, int day, long now)
        {
            var econ = world.Economy;
            var rec = econ.Arrears.Find(a => a.Who == c.Id);
            if (rec != null)
            {
                rec.Amount += amount;
                return;
            }
            var causes = econ.TreasuryLowFact.IsValid ? new[] { new CauseCandidate(econ.TreasuryLowFact, CauseKind.Condition, 1f) } : null;
            var start = world.Log.Record(now, LogType.Threshold, "WageArrearsStarted", 3, new[] { c.Id }, causes,
                textKey: "log.economy.WageArrearsStarted", textArgs: c.Name);
            econ.Arrears.Add(new WageArrears(c.Id, amount, day, start.Id));
            if (!econ.FirstArrearsDay.HasValue) econ.FirstArrearsDay = day;
        }

        void ApplyStage(World world, Character c, WageArrears rec, int day, long now)
        {
            if (c == null) return;
            int late = day - rec.SinceDay + 1;
            ArrearsStageDef stage = null;
            foreach (var s in _def.Arrears)
                if (late >= s.FromDay) stage = s;
            if (stage == null) return;

            foreach (var s in _def.Arrears)
                if (s != stage) c.MoodFactors.Remove(s.MoodFactor);
            if (_moods.TryGetValue(stage.MoodFactor, out var mood)) c.MoodFactors.Add(mood, now, 1f, 0, rec.StartFact);
            if (stage.LoyaltyPerDay != 0f) c.LoyaltyTrack.Change(rec.StartFact, stage.LoyaltyPerDay, now);
        }

        void Close(World world, Character c, WageArrears rec)
        {
            long now = world.Clock.Tick;
            world.Economy.Arrears.Remove(rec);
            foreach (var s in _def.Arrears) c.MoodFactors.Remove(s.MoodFactor);
            if (_moods.TryGetValue(_def.ArrearsPaidMoodFactor, out var paid)) c.MoodFactors.Add(paid, now, 1f, 0, rec.StartFact);
            world.Log.Record(now, LogType.StateChange, "ArrearsPaid", 3, new[] { c.Id },
                new[] { new CauseCandidate(rec.StartFact, CauseKind.Trigger, 1f) }, textKey: "log.economy.ArrearsPaid", textArgs: c.Name);
        }
    }
}
