using System;
using System.Collections.Generic;
using System.Linq;

namespace Downhill.Rules.Garage
{
    /// <summary>One line on the repair bill.</summary>
    public struct RepairLine
    {
        public RepairPart part;
        public int price;
        /// <summary>Damage left afterwards, 0..1. Always 0 at the base.</summary>
        public float severityAfter;
    }

    public sealed class RepairQuote
    {
        public GarageResult result;
        public List<RepairLine> lines = new List<RepairLine>();
        public int total;
    }

    /// <summary>What one player puts toward a repair.</summary>
    public struct RepairShare
    {
        public Wallet wallet;
        public int amount;

        public RepairShare(Wallet wallet, int amount)
        {
            this.wallet = wallet;
            this.amount = amount;
        }
    }

    public sealed partial class GarageRules
    {
        static readonly RepairPart[] AllParts = (RepairPart[])Enum.GetValues(typeof(RepairPart));

        /// <summary>
        /// The bill for the player's own car. Pass the parts to fix, or null for all of them; parts with
        /// nothing to fix here are left off.
        /// </summary>
        public RepairQuote QuoteRepair(PlayerGarage player, GaragePlace place, ICollection<RepairPart> parts = null)
        {
            var quote = new RepairQuote { result = CheckOwnCar(player, place) };
            if (quote.result != GarageResult.Ok) return quote;

            bool camp = place == GaragePlace.Camp;
            foreach (var part in AllParts)
            {
                if (parts != null && !parts.Contains(part)) continue;
                float before = player.damage.Severity(part);
                // A floor rather than a share of the damage, so repeat visits can't add up to a full repair.
                float after = camp ? Math.Min(before, config.campDamageLeft) : 0f;
                bool missing = player.damage.IsMissing(part);
                if (before <= after && !missing) continue;

                double price = (double)PartPrice(part) * (before - after) + player.damage.MissingCount(part) * (part == RepairPart.Door ? config.missingDoorPrice : config.missingWheelPrice);
                if (camp) price *= config.campMarkup;
                quote.lines.Add(new RepairLine { part = part, price = RoundUp(price), severityAfter = after });
            }
            quote.total = quote.lines.Sum(l => l.price);
            if (quote.lines.Count == 0) quote.result = GarageResult.NothingToRepair;
            return quote;
        }

        /// <summary>
        /// Repairs the player's own car, paid by one or more wallets. The shares must add up to exactly the
        /// quoted total and every wallet must cover its share, or nobody pays and nothing is fixed.
        /// Once the car has no damage left, the loaner goes back.
        /// </summary>
        public GarageResult Repair(PlayerGarage player, GaragePlace place, IReadOnlyList<RepairShare> shares, ICollection<RepairPart> parts = null)
        {
            var quote = QuoteRepair(player, place, parts);
            // Someone who walked away from an undamaged car still has to be able to hand the loaner back.
            bool onlyReturning = quote.result == GarageResult.NothingToRepair && player.hasLoaner && IsFixed(player.damage);
            if (quote.result != GarageResult.Ok && !onlyReturning) return quote.result;

            if (shares.Any(s => s.wallet == null || s.amount < 0)) return GarageResult.InvalidRequest;
            if (shares.Sum(s => (long)s.amount) != quote.total) return GarageResult.SharesDontMatchPrice;
            // Grouped, so listing one wallet twice can't pass the check with money it doesn't have.
            var bills = shares.GroupBy(s => s.wallet).Select(g => new RepairShare(g.Key, g.Sum(s => s.amount))).ToList();
            if (bills.Any(b => !b.wallet.CanAfford(b.amount))) return GarageResult.CannotAfford;

            foreach (var bill in bills) bill.wallet.TrySpend(bill.amount);
            foreach (var line in quote.lines) player.damage.Repair(line.part, line.severityAfter);
            if (player.hasLoaner && IsFixed(player.damage))
            {
                player.hasLoaner = false;
                player.loanerDamage = new CarDamageSummary();
            }
            return GarageResult.Ok;
        }

        static bool IsFixed(CarDamageSummary damage) => AllParts.All(p => damage.Severity(p) <= 0f);

        int PartPrice(RepairPart part)
        {
            switch (part)
            {
                case RepairPart.Axle: return config.axlePrice;
                case RepairPart.Steering: return config.steeringPrice;
                case RepairPart.Brakes: return config.brakesPrice;
                case RepairPart.Windshield: return config.windshieldPrice;
                case RepairPart.Door: return config.doorPrice;
                case RepairPart.Totalled: return config.totalledPrice;
                default: return config.looseWheelPrice;
            }
        }

        /// <summary>Up, and at least $1, so splitting a repair never beats paying once. Ignores float noise.</summary>
        static int RoundUp(double price) => Math.Max(1, (int)Math.Ceiling(price - 0.001));
    }
}
