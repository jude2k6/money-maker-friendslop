using System;
using System.Collections.Generic;
using Downhill.Rules.Economy;

namespace Downhill.Rules.Run
{
    /// <summary>What counts as a stunt, and how often one pays. What each pays is in EconomyConfig. ALL PLACEHOLDERS.</summary>
    [Serializable]
    public class StuntConfig
    {
        // Big air
        public float airSeconds = 1.1f;
        public float airMetres = 15f;
        /// <summary>Metres forward for each metre down. Anything steeper is falling off the mountain.</summary>
        public float airGlide = 1.5f;
        /// <summary>They have to be on their wheels and still driving this long after landing.</summary>
        public float landedSeconds = 1.5f;

        // Near misses
        public float nearSpeed = 14f;
        public float nearMetres = 0.7f;
        /// <summary>Nothing may be touched for this long before and after.</summary>
        public float cleanSeconds = 0.75f;

        // Rescues
        /// <summary>How far down the mountain the other player has to be brought.</summary>
        public float rescueMetres = 120f;

        // Against farming
        /// <summary>A stunt this close to where the same player was paid for one like it, on the same mountain, is worth nothing.</summary>
        public float sameSpotMetres = 40f;
        public float bigAirRest = 8f, nearMissRest = 6f, rescueRest = 30f;
        public int bigAirsPerStage = 4, nearMissesPerStage = 5, rescuesPerStage = 1;

        public float Rest(StyleMove move) => move == StyleMove.BigAir ? bigAirRest : move == StyleMove.NearMiss ? nearMissRest : rescueRest;
        public int PerStage(StyleMove move) => move == StyleMove.BigAir ? bigAirsPerStage : move == StyleMove.NearMiss ? nearMissesPerStage : rescuesPerStage;
    }

    /// <summary>One look at a player at the wheel, in the mountain's own space: y is up and z downhill, metres.</summary>
    public struct DriveSample
    {
        public int player;
        /// <summary>Which car they are in, so that swapping cars isn't a flight.</summary>
        public int car;
        public float x, y, z, speed;
        /// <summary>No wheel on the ground, and nothing else of the car touching anything.</summary>
        public bool airborne;
        /// <summary>The car is touching something that isn't the ground.</summary>
        public bool touching;
        /// <summary>Right way up, with wheels on the ground.</summary>
        public bool onWheels;
    }

    /// <summary>
    /// Decides on the host when driving earns a style bonus. It is told what everyone does each physics tick, and
    /// Take gives what they have earned. It knows nothing of money. Goes by player ids, so someone who leaves and
    /// comes back has the same limits. Make a new one for each mountain.
    /// </summary>
    public sealed class StuntJudge
    {
        public struct Stunt { public int player; public StyleMove move; }

        /// <summary>A place something was paid for. No more of these than the limits per stage allow.</summary>
        struct Spot { public StyleMove move; public float x, z; }

        sealed class Record
        {
            public readonly int[] paid = new int[3]; // this stage, by StyleMove
            public readonly float[] last = { float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity };
            public readonly List<Spot> spots = new List<Spot>();

            // Big air
            public bool seen, flying;
            public DriveSample before, takeOff;
            public float airTime, landedAt = float.PositiveInfinity;
            // Near misses
            public float touchedAt = float.NegativeInfinity, missedAt = float.PositiveInfinity, missX, missZ;
            // Being rescued
            public bool placed;
            public float deepest, carried;
            public int helper = CargoItem.Nobody;
        }

        readonly StuntConfig config;
        readonly Dictionary<int, Record> records = new Dictionary<int, Record>();
        readonly HashSet<(int, int)> rescued = new HashSet<(int, int)>(); // pairs, the lower id first
        readonly List<Stunt> earned = new List<Stunt>();
        float now;

        public StuntJudge(StuntConfig config = null) => this.config = config ?? new StuntConfig();

        Record Of(int player)
        {
            if (!records.TryGetValue(player, out var r)) records.Add(player, r = new Record());
            return r;
        }

        /// <summary>The limits per stage start again. Places and rescues are remembered for the whole mountain.</summary>
        public void NewStage()
        {
            foreach (var r in records.Values)
            {
                Array.Clear(r.paid, 0, r.paid.Length);
                Forget(r);
                r.placed = false;
                r.carried = 0f;
            }
        }

        /// <summary>Call once a tick, before telling it anything.</summary>
        public void Step(float seconds) => now += seconds;

        /// <summary>They aren't at the wheel, or their car is a wreck. Whatever they were in the middle of comes to nothing.</summary>
        public void NotDriving(int player) => Forget(Of(player));

        static void Forget(Record r)
        {
            r.seen = r.flying = false;
            r.landedAt = r.missedAt = float.PositiveInfinity;
        }

        public void Drive(DriveSample s, float dt)
        {
            var r = Of(s.player);
            float dx = s.x - r.before.x, dy = s.y - r.before.y, dz = s.z - r.before.z;
            float moved = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            // Put somewhere else: flipped upright, or fetched back to camp.
            if (r.seen && (r.before.car != s.car || moved > 1f + Math.Max(s.speed, r.before.speed) * dt * 2f)) Forget(r);
            if (!r.seen) { r.seen = true; r.before = s; r.flying = false; if (s.airborne) return; }

            if (s.touching)
            {
                r.touchedAt = now;
                r.missedAt = float.PositiveInfinity;
            }
            if (now - r.missedAt >= config.cleanSeconds)
            {
                r.missedAt = float.PositiveInfinity;
                Pay(s.player, r, StyleMove.NearMiss, r.missX, r.missZ);
            }

            // Only a flight seen from its take-off counts.
            if (s.airborne && !r.flying && !r.before.airborne)
            {
                r.flying = true;
                r.takeOff = r.before;
                r.airTime = 0f;
            }
            if (r.flying && s.airborne) r.airTime += dt;
            else if (r.flying)
            {
                r.flying = false;
                float x = s.x - r.takeOff.x, z = s.z - r.takeOff.z, along = (float)Math.Sqrt(x * x + z * z);
                if (r.airTime >= config.airSeconds && along >= config.airMetres && along >= (r.takeOff.y - s.y) * config.airGlide) r.landedAt = now;
            }
            if (now - r.landedAt >= config.landedSeconds && s.onWheels)
            {
                r.landedAt = float.PositiveInfinity;
                Pay(s.player, r, StyleMove.BigAir, r.takeOff.x, r.takeOff.z);
            }
            else if (now - r.landedAt > config.landedSeconds * 2f) r.landedAt = float.PositiveInfinity; // it ended on its roof
            r.before = s;
        }

        /// <summary>Whether a player is going fast enough for a near miss, so it is worth looking for one.</summary>
        public bool FastEnough(int player)
        {
            var r = Of(player);
            return r.seen && r.before.speed >= config.nearSpeed;
        }

        /// <summary>A driver has just gone past something solid without touching it.</summary>
        /// <param name="gap">Metres between it and the side of the car.</param>
        /// <returns>Whether it counts, so long as they touch nothing for a moment more.</returns>
        public bool Passed(int player, float gap)
        {
            var r = Of(player);
            if (!FastEnough(player) || !(gap <= config.nearMetres) || now - r.touchedAt < config.cleanSeconds) return false;
            if (!float.IsPositiveInfinity(r.missedAt) || !CanPay(r, StyleMove.NearMiss, r.before.x, r.before.z)) return false;
            r.missedAt = now;
            r.missX = r.before.x;
            r.missZ = r.before.z;
            return true;
        }

        /// <summary>
        /// Where a player is, and who is getting them down the mountain. Only ground they haven't covered on this
        /// stage counts, so going back and forth gets nobody anywhere.
        /// </summary>
        /// <param name="helper">
        /// Who has them in tow or aboard, or Nobody. The caller must see to it that they really are in trouble: on foot
        /// because their car is a wreck, or in one that has lost a wheel. Both cost far more than a rescue pays.
        /// </param>
        public void At(int player, float z, int helper)
        {
            var r = Of(player);
            float gained = r.placed ? Math.Max(0f, z - r.deepest) : 0f;
            r.deepest = r.placed ? Math.Max(r.deepest, z) : z;
            r.placed = true;
            if (helper == CargoItem.Nobody || helper == player) return; // a moment off the rope doesn't undo it
            if (helper != r.helper) { r.helper = helper; r.carried = 0f; }
            r.carried += Math.Min(gained, 5f); // more in one tick is being put somewhere
            if (r.carried < config.rescueMetres) return;
            r.carried = 0f;
            var pair = (Math.Min(player, helper), Math.Max(player, helper));
            if (rescued.Contains(pair)) return;
            var theirs = Of(helper);
            if (Pay(helper, theirs, StyleMove.Rescue, 0f, z)) rescued.Add(pair); // once a mountain, whoever saves whom
        }

        bool CanPay(Record r, StyleMove move, float x, float z)
        {
            if (r.paid[(int)move] >= config.PerStage(move) || now - r.last[(int)move] < config.Rest(move)) return false;
            if (move == StyleMove.Rescue) return true;
            foreach (var spot in r.spots)
                if (spot.move == move && (spot.x - x) * (spot.x - x) + (spot.z - z) * (spot.z - z) < config.sameSpotMetres * config.sameSpotMetres) return false;
            return true;
        }

        bool Pay(int player, Record r, StyleMove move, float x, float z)
        {
            if (!CanPay(r, move, x, z)) return false;
            r.paid[(int)move]++;
            r.last[(int)move] = now;
            if (move != StyleMove.Rescue) r.spots.Add(new Spot { move = move, x = x, z = z });
            earned.Add(new Stunt { player = player, move = move });
            return true;
        }

        /// <summary>One stunt that has been earned and not yet paid out.</summary>
        public bool Take(out Stunt stunt)
        {
            stunt = default;
            if (earned.Count == 0) return false;
            stunt = earned[0];
            earned.RemoveAt(0);
            return true;
        }
    }
}
