using System;
using Talehold.Data;
using Talehold.Sim.Log;

namespace Talehold.Sim.Economy
{
    /// <summary>은화 계좌 (금고·지갑, 13.2). 잔액은 정수이고 음수가 될 수 없다. 이동은 Silver를 거친다.</summary>
    public class Account
    {
        public string Name { get; }
        public int Balance { get; private set; }

        public Account(string name, int initial = 0)
        {
            if (initial < 0) throw new ArgumentOutOfRangeException(nameof(initial));
            Name = name;
            Balance = initial;
        }

        public event Action<int> BalanceChanged;

        internal void Add(int amount)
        {
            Balance += amount;
            if (amount != 0) BalanceChanged?.Invoke(amount);
        }

        internal void Take(int amount)
        {
            if (amount > Balance) throw new InvalidOperationException($"{Name}: 잔액 {Balance} < {amount}");
            Balance -= amount;
            if (amount != 0) BalanceChanged?.Invoke(-amount);
        }

        public override string ToString() => $"{Name} {Balance}";
    }

    /// <summary>요새 금고. 기여 장부가 붙는다 (13.11, 12.6 크기 treasury).</summary>
    public sealed class Treasury : Account
    {
        public ContributionLedger Ledger { get; }

        public Treasury(int initial, LogBalance log) : base("treasury", initial)
        {
            Ledger = new ContributionLedger(log.LedgerSizes.TryGetValue("treasury", out var n) ? n : 12, log);
        }
    }

    /// <summary>
    /// 은화 이동 (13.3, 13.15 단계 1). 내부 이동(Transfer)은 총량을 바꾸지 않는다.
    /// 외부에서 들어오고 나가는 돈(런 시작 자금, 노획, 상인)만 Mint·Burn.
    /// </summary>
    public static class Silver
    {
        /// <summary>잔액이 모자라거나 amount가 0 이하이면 옮기지 않고 false.</summary>
        public static bool Transfer(Account from, Account to, int amount)
        {
            if (amount <= 0 || from == to || from.Balance < amount) return false;
            from.Take(amount);
            to.Add(amount);
            return true;
        }

        public static void Mint(Account to, int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            to.Add(amount);
        }

        public static bool Burn(Account from, int amount)
        {
            if (amount < 0 || from.Balance < amount) return false;
            from.Take(amount);
            return true;
        }
    }
}
