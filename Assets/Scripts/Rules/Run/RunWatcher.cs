using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// Works out what has happened in a run since the last look. The host and the clients each have one, since
    /// clients are only ever sent the run as it is now. The first look at a run is never news.
    /// </summary>
    public sealed class RunWatcher
    {
        public bool PhaseChanged { get; private set; }
        public readonly List<int> Arrived = new List<int>();
        public readonly List<int> Totalled = new List<int>();
        public readonly List<Delivery> Delivered = new List<Delivery>();

        bool any;
        ulong seed;
        RunPhase phase;
        int mountain, deliveries;
        readonly HashSet<int> onTheWay = new HashSet<int>(), inCars = new HashSet<int>();

        public void Look(TeamRun run)
        {
            PhaseChanged = false;
            Arrived.Clear();
            Totalled.Clear();
            Delivered.Clear();
            if (run == null) { any = false; return; }

            var s = run.state;
            if (any && s.seed == seed)
            {
                PhaseChanged = s.phase != phase;
                foreach (var p in s.players)
                {
                    if (p.connected && p.arrived && onTheWay.Contains(p.id)) Arrived.Add(p.id);
                    if (p.ride == Ride.OnFoot && inCars.Contains(p.id)) Totalled.Add(p.id);
                }
                // Each mountain starts a new ledger, as it sets off for the top.
                if (s.mountain != mountain || s.ledger.deliveries.Count < deliveries) deliveries = s.phase == RunPhase.Garage ? s.ledger.deliveries.Count : 0;
                Delivered.AddRange(s.ledger.deliveries.Skip(deliveries));
            }

            any = true;
            seed = s.seed;
            phase = s.phase;
            mountain = s.mountain;
            deliveries = s.ledger.deliveries.Count;
            onTheWay.Clear();
            inCars.Clear();
            foreach (var p in s.players)
            {
                if (!p.arrived) onTheWay.Add(p.id);
                if (p.ride != Ride.OnFoot) inCars.Add(p.id);
            }
        }
    }
}
