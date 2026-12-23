using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;

namespace Downhill.Rules.Run
{
    /// <summary>What one player has promised towards a repair. It stays in their wallet until the repair is done.</summary>
    [Serializable]
    public class RepairPledge
    {
        public int playerId;
        public int amount;
    }

    /// <summary>A repair that several players are paying for between them. At most one per car.</summary>
    [Serializable]
    public class RepairJob
    {
        public int ownerId;
        /// <summary>A bit for each RepairPart, or 0 for everything.</summary>
        public int parts;
        public List<RepairPledge> pledges = new List<RepairPledge>();

        public int Pledged => pledges.Sum(p => p.amount);
        public int PledgedBy(int playerId) => pledges.Where(p => p.playerId == playerId).Sum(p => p.amount);
    }

    public sealed partial class TeamRun
    {
        /// <summary>Repairs waiting for enough pledges. Each is done, and paid for, the moment it is covered.</summary>
        public readonly List<RepairJob> repairs = new List<RepairJob>();

        public RepairJob FindRepair(int ownerId) => repairs.Find(j => j.ownerId == ownerId);

        /// <summary>What the job costs now. It moves if the car is damaged further.</summary>
        public RepairQuote QuoteRepair(RepairJob job) => rules.QuoteRepair(garages[job.ownerId], PlaceOf(job.ownerId), Parts(job.parts));

        /// <summary>Dollars still to be pledged.</summary>
        public int MissingFrom(RepairJob job) => Math.Max(0, QuoteRepair(job).total - job.Pledged);

        /// <summary>
        /// Whoever asks pays for all of the parts they picked, on their own car or a teammate's. To share the bill,
        /// see Pledge. Either way nobody can spend someone else's money.
        /// </summary>
        GarageResult Repair(RunPlayer payer, int ownerId, GaragePlace place, ICollection<RepairPart> parts)
        {
            int total = rules.QuoteRepair(garages[ownerId], place, parts).total;
            return PayFor(ownerId, place, parts, new[] { new RepairShare(payer.wallet, total) });
        }

        GarageResult PayFor(int ownerId, GaragePlace place, ICollection<RepairPart> parts, IReadOnlyList<RepairShare> shares)
        {
            var owner = garages[ownerId];
            bool hadLoaner = owner.hasLoaner;
            var result = rules.Repair(owner, place, shares, parts);
            if (hadLoaner && !owner.hasLoaner) MustWork(state.TryReturnLoaner(ownerId));
            if (result != GarageResult.Ok) return result;
            foreach (var share in shares)
            {
                var payer = state.players.Find(p => p.wallet == share.wallet);
                if (payer != null && payer.id != ownerId) tallies[payer.id].helped += share.amount;
            }
            return result;
        }

        /// <summary>
        /// Promises up to this much towards one repair, instead of whatever they promised it before. 0 takes the
        /// promise back. Never holds more than is missing. The first pledge decides which parts are being fixed,
        /// and that can't change under anyone else who has pledged.
        /// </summary>
        GarageResult Pledge(RunPlayer payer, int ownerId, GaragePlace place, int amount, int parts)
        {
            if (amount < 0) return GarageResult.InvalidRequest;
            var job = FindRepair(ownerId);
            var mine = job?.pledges.Find(p => p.playerId == payer.id);
            if (amount == 0)
            {
                if (mine == null) return GarageResult.InvalidRequest;
                job.pledges.Remove(mine);
                return GarageResult.Ok;
            }

            bool othersIn = job != null && job.pledges.Any(p => p != mine);
            if (othersIn && job.parts != parts) return GarageResult.InvalidRequest;
            var quote = rules.QuoteRepair(garages[ownerId], place, Parts(parts));
            if (quote.result != GarageResult.Ok) return quote.result;
            int others = othersIn ? job.pledges.Where(p => p != mine).Sum(p => p.amount) : 0;
            // Two players may cover the last of it at once. The later one just pays less.
            amount = Math.Min(amount, Math.Max(0, quote.total - others));
            int elsewhere = repairs.Where(j => j != job).Sum(j => j.PledgedBy(payer.id));
            if (!payer.wallet.CanAfford(amount + elsewhere)) return GarageResult.CannotAfford;

            if (job == null) repairs.Add(job = new RepairJob { ownerId = ownerId });
            job.parts = parts;
            if (mine == null) job.pledges.Add(mine = new RepairPledge { playerId = payer.id });
            mine.amount = amount;
            return GarageResult.Ok;
        }

        /// <summary>
        /// Does the repairs that are covered, and drops pledges that no longer count: from players who left or have
        /// spent the money since, or for a car that has been fixed or driven off. Needed after anything changes.
        /// </summary>
        void UpdateRepairs()
        {
            for (int i = repairs.Count - 1; i >= 0; i--)
            {
                var job = repairs[i];
                var gone = job.pledges.Where(p => p.amount <= 0 || !Together(p.playerId, job.ownerId)
                    || !state.FindPlayer(p.playerId).wallet.CanAfford(repairs.Sum(j => j.PledgedBy(p.playerId)))).ToList();
                job.pledges.RemoveAll(gone.Contains);
                var quote = QuoteRepair(job);
                if (job.pledges.Count == 0 || quote.result != GarageResult.Ok) { repairs.RemoveAt(i); continue; }
                if (job.Pledged < quote.total) continue;

                // The price may have dropped since, so the last to pledge pay less or nothing.
                int left = quote.total;
                var shares = new List<RepairShare>();
                foreach (var pledge in job.pledges)
                {
                    int share = Math.Min(left, pledge.amount);
                    left -= share;
                    shares.Add(new RepairShare(state.FindPlayer(pledge.playerId).wallet, share));
                }
                repairs.RemoveAt(i);
                if (PayFor(job.ownerId, PlaceOf(job.ownerId), Parts(job.parts), shares) != GarageResult.Ok)
                    throw new InvalidOperationException("A repair that was covered couldn't be paid for.");
                // Paying only spends money that was already promised here, so the other jobs' pledges still hold.
            }
        }
    }
}
