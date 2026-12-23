using System;
using System.Collections.Generic;
using System.Linq;

namespace Downhill.Rules.Economy
{
    [Serializable]
    public class Delivery
    {
        public int cargoId;
        public int playerId;
        /// <summary>Escort pay included.</summary>
        public int amount;
        /// <summary>How much of the amount is escort pay.</summary>
        public int escort;
    }

    [Serializable]
    public class PlayerPay
    {
        public int playerId;
        public int delivered;
        public int paid;
    }

    /// <summary>How one mountain worked out, ready to show to the crew.</summary>
    [Serializable]
    public class Settlement
    {
        public int cargoTotal;
        /// <summary>The part of cargoTotal that is escort pay.</summary>
        public int escortPay;
        public int timeBonus;
        public bool fullCrew;
        public int chippedIn;
        /// <summary>Everything that counts towards the quota.</summary>
        public int teamTotal;
        public int quota;
        public bool quotaMet;
        /// <summary>What is left after the boss takes the quota.</summary>
        public int surplus;
        public List<PlayerPay> pay = new List<PlayerPay>();
    }

    /// <summary>The team's takings on one mountain. Style bonuses never come here: they go straight to wallets.</summary>
    [Serializable]
    public class MountainLedger
    {
        public int quota;
        public List<Delivery> deliveries = new List<Delivery>();
        public int timeBonus;
        public bool fullCrew;
        /// <summary>Wallet money put towards the quota. Not earnings, so it isn't multiplied and earns no share.</summary>
        public int chippedIn;

        /// <summary>Credits a delivery. A two-car item is split evenly, with an odd dollar going to the carrier.</summary>
        /// <param name="escort">Escort pay on top, split the same way.</param>
        public void RecordDelivery(CargoItem item, int escort = 0)
        {
            int payout = item.Payout + escort;
            bool shared = item.partnerId != CargoItem.Nobody;
            int partnerCut = shared ? payout / 2 : 0, partnerEscort = shared ? escort / 2 : 0;
            deliveries.Add(new Delivery { cargoId = item.id, playerId = item.carrierId, amount = payout - partnerCut, escort = escort - partnerEscort });
            if (shared)
                deliveries.Add(new Delivery { cargoId = item.id, playerId = item.partnerId, amount = partnerCut, escort = partnerEscort });
        }

        public int DeliveredBy(int playerId) => Clamp(deliveries.Where(d => d.playerId == playerId).Sum(d => (long)d.amount));

        public int EscortTotal => Clamp(deliveries.Sum(d => (long)d.escort));

        public int CargoTotal => Clamp(deliveries.Sum(d => (long)d.amount));

        public int TeamTotal(EconomyConfig config)
        {
            long earned = (long)CargoTotal + timeBonus;
            if (fullCrew) earned = earned * config.fullCrewPercent / 100;
            return Clamp(earned + chippedIn);
        }

        public int Shortfall(EconomyConfig config) => Math.Max(0, quota - TeamTotal(config));

        /// <summary>
        /// Checks the quota, takes it off the top and splits the rest by share of cargo value delivered.
        /// If nobody delivered anything (the time bonus alone beat the quota), it is split evenly.
        /// Works out the pay but doesn't pay it.
        /// </summary>
        /// <param name="playerIds">Who can be paid, in an order that never changes: it settles ties.</param>
        public Settlement Settle(IReadOnlyList<int> playerIds, EconomyConfig config)
        {
            int total = TeamTotal(config);
            var result = new Settlement
            {
                cargoTotal = CargoTotal,
                escortPay = EscortTotal,
                timeBonus = timeBonus,
                fullCrew = fullCrew,
                chippedIn = chippedIn,
                teamTotal = total,
                quota = quota,
                quotaMet = total >= quota,
                surplus = Math.Max(0, total - quota),
            };

            var delivered = playerIds.Select(DeliveredBy).ToArray();
            var paid = Split(result.surplus, delivered);
            for (int i = 0; i < delivered.Length; i++)
                result.pay.Add(new PlayerPay { playerId = playerIds[i], delivered = delivered[i], paid = paid[i] });
            return result;
        }

        /// <summary>
        /// Splits an amount by weight so the parts add up exactly. Shares are rounded down, then the
        /// leftover dollars go one each to the largest lost fractions, earliest in the list on a tie.
        /// </summary>
        public static int[] Split(int amount, IReadOnlyList<int> weights)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (weights.Count == 0) throw new ArgumentException("Nobody to split between.", nameof(weights));

            long sum = weights.Sum(w => (long)w);
            if (sum == 0)
            {
                weights = Enumerable.Repeat(1, weights.Count).ToArray();
                sum = weights.Count;
            }
            var parts = weights.Select(w => (int)((long)amount * w / sum)).ToArray();
            int leftover = (int)(amount - parts.Sum(p => (long)p));
            // OrderByDescending is a stable sort, so ties keep the list order.
            foreach (int i in Enumerable.Range(0, parts.Length).OrderByDescending(i => (long)amount * weights[i] % sum).Take(leftover))
                parts[i]++;
            return parts;
        }

        static int Clamp(long amount) => (int)Math.Min(int.MaxValue, amount);
    }
}
