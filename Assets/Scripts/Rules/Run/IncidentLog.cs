using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Downhill.Rules.Economy;

namespace Downhill.Rules.Run
{
    /// <summary>What did it. Sent by number, so only add to the end.</summary>
    public enum Cause : byte
    {
        Unknown, Tree, Branches, Boulder, RollingRock, LoggingTruck, Goat, Cow, Pig,
        /// <summary>A car someone was driving. The blame says who.</summary>
        DrivenCar,
        EmptyCar,
        /// <summary>A player on foot. The blame says who.</summary>
        Walker,
        OtherCargo, LoosePart, CampProp, MapEdge, Ground, Fall, GoatRide, CowRide, PigRide, SledRide, LeftBehind, PlayerLeft,
    }

    /// <summary>What did something, and the player who was in charge of it, if the record says so.</summary>
    public readonly struct Blame : IEquatable<Blame>
    {
        public readonly Cause cause;
        public readonly int by;

        public Blame(Cause cause, int by = CargoItem.Nobody)
        {
            this.cause = cause;
            this.by = by;
        }

        public bool Equals(Blame o) => cause == o.cause && by == o.by;
        public override bool Equals(object obj) => obj is Blame o && Equals(o);
        public override int GetHashCode() => (int)cause * 397 ^ by;
    }

    public enum IncidentKind : byte { Damaged, Lost, CaughtAgain, NeverCaught, Wreck }

    /// <summary>One thing that went wrong, as the crew is told of it.</summary>
    [Serializable]
    public struct Incident
    {
        public IncidentKind kind;
        /// <summary>What it cost them. Nothing for a wreck, which has its bill at the garage.</summary>
        public int dollars;
        /// <summary>The kind of cargo. Empty for a wreck.</summary>
        public string typeId;
        /// <summary>Who had it last, and the other driver if it was on two cars. For a wreck, who was driving. Nobody if there was no one.</summary>
        public int holder, partner;
        /// <summary>For a wreck, whose car it was.</summary>
        public int owner;
        public Cause cause;
        public int by;
    }

    /// <summary>What went wrong on one mountain, the dearest first and wrecks after that.</summary>
    [Serializable]
    public class IncidentReport
    {
        /// <summary>0 for the first mountain, as in RunState.</summary>
        public int mountain;
        public List<Incident> incidents = new List<Incident>();
        /// <summary>Those that didn't fit.</summary>
        public int more;

        public byte[] Write()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(mountain);
            w.Write((byte)incidents.Count);
            foreach (var i in incidents)
            {
                w.Write((byte)i.kind);
                w.Write(i.dollars);
                w.Write(i.typeId);
                w.Write(i.holder);
                w.Write(i.partner);
                w.Write(i.owner);
                w.Write((byte)i.cause);
                w.Write(i.by);
            }
            w.Write(more);
            w.Flush();
            return stream.ToArray();
        }

        /// <summary>Null for no bytes, which is how no report is sent.</summary>
        public static IncidentReport Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            using var r = new BinaryReader(new MemoryStream(bytes));
            var report = new IncidentReport { mountain = r.ReadInt32() };
            for (int n = r.ReadByte(); n > 0; n--)
                report.incidents.Add(new Incident
                {
                    kind = (IncidentKind)r.ReadByte(), dollars = r.ReadInt32(), typeId = r.ReadString(), holder = r.ReadInt32(),
                    partner = r.ReadInt32(), owner = r.ReadInt32(), cause = (Cause)r.ReadByte(), by = r.ReadInt32(),
                });
            report.more = r.ReadInt32();
            return report;
        }
    }

    /// <summary>
    /// The host's record of what happened to the cargo and cars on one mountain, for the report at the end. It only
    /// ever says what it was told: whatever it wasn't has an unknown cause. What was lost comes from the ledger, so
    /// it always agrees with the payout. Make a new one for each mountain. It holds a fixed amount at most.
    /// </summary>
    public sealed class IncidentLog
    {
        public const int MostItems = 40, MostCauses = 8, MostWrecks = 12, ShownCargo = 6, ShownWrecks = 4;
        /// <summary>Something knocked loose that hits the ground within this many seconds was broken by whatever knocked it loose.</summary>
        public const float Tumbling = 10f;

        sealed class Item
        {
            public int id, value, holder, partner;
            public string typeId;
            public bool held;
            /// <summary>What shook it off whoever had it last. Null if they put it down, or still have it.</summary>
            public Blame? shaken;
            public float shakenAt;
            /// <summary>What broke its crate and let it run off. Null if nothing did.</summary>
            public Blame? bolted;
            public readonly List<(Blame blame, float dollars)> harm = new List<(Blame, float)>();
        }

        readonly int mountain;
        readonly List<Item> items = new List<Item>();
        readonly List<Incident> wrecks = new List<Incident>();

        /// <param name="mountain">0 for the first, as in RunState.</param>
        public IncidentLog(int mountain) => this.mountain = mountain;

        Item Find(int id) => items.Find(i => i.id == id);

        /// <summary>This player has this item, or these two do. Say so as often as you like.</summary>
        public void Held(CargoItem cargo, int holder, int partner = CargoItem.Nobody)
        {
            var item = Find(cargo.id);
            if (item == null)
            {
                if (items.Count >= MostItems) return;
                items.Add(item = new Item { id = cargo.id, value = cargo.value, typeId = cargo.typeId });
            }
            item.holder = holder;
            item.partner = partner;
            item.held = true;
            item.shaken = null;
        }

        /// <summary>Whoever had it has it no longer.</summary>
        /// <param name="shaken">What took it off them, or null if they put it down themselves.</param>
        public void LetGo(int id, Blame? shaken, float now)
        {
            var item = Find(id);
            if (item == null || !item.held) return; // a wreck has already said why
            item.held = false;
            item.shaken = shaken;
            item.shakenAt = now;
        }

        /// <param name="dollars">What the knock took off its worth.</param>
        public void Damaged(int id, Blame blame, float dollars, float now)
        {
            var item = Find(id);
            if (item == null || !(dollars > 0f)) return;
            blame = Root(item, blame, now);
            int at = item.harm.FindIndex(h => h.blame.Equals(blame));
            if (at >= 0) item.harm[at] = (blame, item.harm[at].dollars + dollars);
            else if (item.harm.Count < MostCauses) item.harm.Add((blame, dollars)); // else it is left over at the end, as unknown
        }

        static Blame Root(Item item, Blame blame, float now) =>
            (blame.cause == Cause.Ground || blame.cause == Cause.Fall) && !item.held && item.shaken is Blame first && now - item.shakenAt < Tumbling ? first : blame;

        /// <summary>Its crate broke and it ran off.</summary>
        public void Bolted(int id, Blame blame, float now)
        {
            var item = Find(id);
            if (item == null) return;
            item.bolted = Root(item, blame, now);
            item.held = false;
        }

        /// <summary>A car has been totalled, and everything its owner had with them is on the ground.</summary>
        /// <param name="driver">Who was at the wheel, or Nobody.</param>
        public void Wrecked(int owner, int driver, Blame blame, float now)
        {
            foreach (var item in items)
                if (item.held && (item.holder == owner || item.partner == owner)) LetGo(item.id, blame, now);
            if (wrecks.Count < MostWrecks)
                wrecks.Add(new Incident { kind = IncidentKind.Wreck, typeId = "", holder = driver, partner = CargoItem.Nobody, owner = owner, cause = blame.cause, by = blame.by });
        }

        /// <summary>The report, once the mountain is over and nothing more can be handed in.</summary>
        public IncidentReport Finish(MountainLedger ledger)
        {
            var all = new List<Incident>();
            foreach (var item in items)
            {
                var paid = ledger.deliveries.Where(d => d.cargoId == item.id).ToList();
                bool delivered = paid.Count > 0;
                int cost = item.value - paid.Sum(d => d.amount - d.escort);
                if (cost <= 0) continue;
                var blame = item.bolted ?? (delivered ? Worst(item, cost) : item.shaken ?? new Blame(Cause.LeftBehind));
                all.Add(new Incident
                {
                    kind = item.bolted != null ? delivered ? IncidentKind.CaughtAgain : IncidentKind.NeverCaught : delivered ? IncidentKind.Damaged : IncidentKind.Lost,
                    dollars = cost, typeId = item.typeId, holder = item.holder, partner = item.partner, owner = CargoItem.Nobody, cause = blame.cause, by = blame.by,
                });
            }
            return new IncidentReport
            {
                mountain = mountain,
                // A stable sort, so ties stay in the order they were taken.
                incidents = all.OrderByDescending(i => i.dollars).Take(ShownCargo).Concat(wrecks.Take(ShownWrecks)).ToList(),
                more = Math.Max(0, all.Count - ShownCargo) + Math.Max(0, wrecks.Count - ShownWrecks),
            };
        }

        /// <summary>What did the most harm. Harm nobody saw being done counts as something unknown.</summary>
        static Blame Worst(Item item, int cost)
        {
            float most = cost - item.harm.Where(h => h.blame.cause != Cause.Unknown).Sum(h => h.dollars);
            var worst = new Blame(Cause.Unknown);
            foreach (var (blame, dollars) in item.harm)
            {
                if (blame.cause == Cause.Unknown || dollars <= most) continue;
                most = dollars;
                worst = blame;
            }
            return worst;
        }
    }
}
