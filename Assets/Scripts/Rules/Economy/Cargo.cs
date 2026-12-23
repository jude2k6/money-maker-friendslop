using System;
using System.Collections.Generic;

namespace Downhill.Rules.Economy
{
    /// <summary>A kind of cargo. Never changes during a run.</summary>
    public sealed class CargoType
    {
        public readonly string id;
        public readonly string name;
        public readonly int value;
        /// <summary>Condition lost to an impact of severity 1.</summary>
        public readonly float fragility;
        public readonly float weightKg;
        /// <summary>Always bound for a stop at least two stages away.</summary>
        public readonly bool longHaul;
        /// <summary>Too big for one car: strapped between two, and both drivers share the credit.</summary>
        public readonly bool twoCar;
        /// <summary>An animal in a crate. If the crate breaks, it runs off.</summary>
        public readonly bool live;

        public CargoType(string id, string name, int value, float fragility, float weightKg, bool longHaul = false, bool twoCar = false, bool live = false)
        {
            this.id = id;
            this.name = name;
            this.value = value;
            this.fragility = fragility;
            this.weightKg = weightKg;
            this.longHaul = longHaul;
            this.twoCar = twoCar;
            this.live = live;
        }
    }

    public static class CargoCatalogue
    {
        // Placeholder numbers, except the $200 crate, which is the spec's example.
        // Dearer cargo is more fragile, or heavier and more awkward.
        public static readonly IReadOnlyList<CargoType> All = new[]
        {
            new CargoType("crate", "Crate", 200, 0.5f, 40f),
            new CargoType("fridge", "Fridge", 260, 0.5f, 110f),
            new CargoType("china", "Box of china", 320, 1.2f, 25f),
            new CargoType("log", "Log", 400, 0.2f, 300f, twoCar: true),
            new CargoType("sofa", "Sofa", 450, 0.6f, 90f, twoCar: true),
            new CargoType("piano", "Piano", 480, 0.7f, 250f, longHaul: true),
            new CargoType("wedding_cake", "Wedding cake", 550, 1.5f, 30f, longHaul: true),
            new CargoType("pig", "Crated pig", 300, 0.6f, 80f, live: true),
        };

        public static CargoType Get(string id)
        {
            foreach (var type in All)
                if (type.id == id) return type;
            throw new ArgumentException($"No cargo type '{id}'.", nameof(id));
        }
    }

    /// <summary>One piece of cargo, on a board, in a car, in someone's arms or loose on the mountain.</summary>
    [Serializable]
    public class CargoItem
    {
        public const int Nobody = -1;

        public int id;
        public string typeId;
        /// <summary>What it pays in perfect condition, long-haul bonus included.</summary>
        public int value;
        public float condition = 1f;
        /// <summary>1 and 2 are the camps, 3 is the base.</summary>
        public int destinationStop;
        public int carrierId = Nobody;
        /// <summary>The second driver of a two-car item.</summary>
        public int partnerId = Nobody;
        /// <summary>Live cargo whose crate has broken. It stays that way once caught, and can't break out twice.</summary>
        public bool uncrated;
        /// <summary>Live cargo running about loose. Nobody can carry it or hand it in until it is caught.</summary>
        public bool onTheRun;
        /// <summary>What is paid of its worth: less for a runaway that had to be caught.</summary>
        public int payPercent = 100;
        /// <summary>Time on the road since it was taken, and how much of it a teammate was near its carrier. Only the host counts.</summary>
        public float roadSeconds, escortSeconds;

        public CargoType Type => CargoCatalogue.Get(typeId);
        // Rounded, because 0.7f is slightly under 0.7 and $200 at 70% must pay $140.
        public int Payout => (int)Math.Round((double)value * condition * (payPercent / 100.0), MidpointRounding.AwayFromZero);

        public bool IsCarriedBy(int playerId) => playerId != Nobody && (carrierId == playerId || partnerId == playerId);

        /// <summary>Share of the way so far, 0 to 1, that it was escorted.</summary>
        public float EscortShare => roadSeconds > 0f ? Math.Min(1f, escortSeconds / roadSeconds) : 0f;

        /// <summary>What escort pay adds to it if it is handed in now.</summary>
        public int EscortPay(EconomyConfig config) => roadSeconds > 0f && EscortShare * 100f >= config.escortSharePercent
            ? (int)Math.Round((double)Payout * config.escortPercent / 100, MidpointRounding.AwayFromZero) : 0;

        /// <summary>Severity 0 is no hit and 1 is a hard crash. It can go above 1.</summary>
        public void ApplyImpact(float severity)
        {
            // Physics can produce NaN, which would otherwise stick to the condition for good.
            if (!(severity > 0f)) return;
            condition = Math.Max(0f, condition - Math.Min(severity, 1000f) * Type.fragility);
        }
    }

    public static class CargoBoard
    {
        /// <summary>The cargo on offer at a stop (0 is the top of the mountain). Ids count up from firstId.</summary>
        public static List<CargoItem> Generate(SeededRandom random, int stop, int firstId, EconomyConfig config)
        {
            if (stop < 0 || stop >= EconomyConfig.StagesPerMountain)
                throw new ArgumentOutOfRangeException(nameof(stop), "Only the top and the camps have a board.");

            var simple = new List<CargoType>();
            var allowed = new List<CargoType>();
            foreach (var type in CargoCatalogue.All)
            {
                if (type.longHaul && stop + 2 > EconomyConfig.StagesPerMountain) continue;
                allowed.Add(type);
                if (!type.longHaul && !type.twoCar) simple.Add(type);
            }

            var board = new List<CargoItem>();
            for (int i = 0; i < config.boardSize; i++)
            {
                // The first offer is always something one car can deliver at the next stop.
                var pool = i == 0 ? simple : allowed;
                var type = pool[random.Range(0, pool.Count)];
                int destination = type.longHaul ? random.Range(stop + 2, EconomyConfig.StagesPerMountain + 1) : stop + 1;
                int extraStages = destination - stop - 1;
                board.Add(new CargoItem
                {
                    id = firstId + i,
                    typeId = type.id,
                    destinationStop = destination,
                    value = type.value + type.value * config.longHaulPercentPerExtraStage * extraStages / 100,
                });
            }
            return board;
        }
    }
}
