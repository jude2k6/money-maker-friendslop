using System;

namespace Downhill.Rules
{
    /// <summary>One player's money, in whole dollars. It can never go negative.</summary>
    [Serializable]
    public class Wallet
    {
        public int balance;

        public Wallet() { }
        public Wallet(int balance) => this.balance = Math.Max(0, balance);

        public bool CanAfford(int cost) => cost >= 0 && balance >= cost;

        public void Add(int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Use TrySpend to take money out.");
            balance = (int)Math.Min(int.MaxValue, (long)balance + amount);
        }

        /// <summary>Takes the cost if it can be paid in full. Otherwise changes nothing and returns false.</summary>
        public bool TrySpend(int cost)
        {
            if (!CanAfford(cost)) return false;
            balance -= cost;
            return true;
        }
    }
}
