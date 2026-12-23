using System;
using System.Collections.Generic;

namespace Downhill.Rules.Garage
{
    /// <summary>
    /// Mods, the parts shed and loaner cars. Runs on the host. Every request is checked in full before
    /// anything changes, so a refused one leaves wallets, cars and sheds as they were.
    /// Repairs are in GarageRules.Repairs.cs.
    /// </summary>
    public sealed partial class GarageRules
    {
        readonly GarageConfig config;
        readonly RunGarage run;

        public GarageRules(GarageConfig config, RunGarage run)
        {
            this.config = config;
            this.run = run;
        }

        /// <summary>How the car the player is driving now behaves. The stock car passed in isn't changed.</summary>
        public CarBuildStats Stats(PlayerGarage player, CarBuildStats stock)
        {
            if (!player.hasLoaner) return config.Stats(CarBuild.Of(player), stock);
            var stats = stock.Copy();
            config.ApplyLoaner(player.loanerBody, stats);
            return stats;
        }

        // ---------- At the garage ----------

        public GarageResult ChangeWheelbase(PlayerGarage player, Wallet wallet, Wheelbase wheelbase, GaragePlace place)
        {
            if (place != GaragePlace.Base) return GarageResult.NotAllowedHere;
            if (!Enum.IsDefined(typeof(Wheelbase), wheelbase) || wheelbase == player.wheelbase) return GarageResult.InvalidRequest;
            if (!wallet.TrySpend(config.wheelbasePrice)) return GarageResult.CannotAfford;
            player.wheelbase = wheelbase;
            return GarageResult.Ok;
        }

        /// <summary>Buys a new mod into the shed. Fitting it is a separate, free step.</summary>
        public GarageResult Buy(PlayerGarage player, Wallet wallet, ModKind kind, GaragePlace place)
        {
            if (place != GaragePlace.Base) return GarageResult.NotAllowedHere;
            var spec = config.Find(kind);
            if (spec == null) return GarageResult.NoSuchMod;
            if (spec.cursed && run.cursedModAppeared) return GarageResult.CursedModAlreadyAppeared;
            if (ShedFull(player)) return GarageResult.ShedFull;
            if (!wallet.TrySpend(spec.price)) return GarageResult.CannotAfford;
            player.shed.Add(NewMod(spec, 1f));
            return GarageResult.Ok;
        }

        /// <summary>Sells a mod from the shed or straight off the player's own car.</summary>
        public GarageResult Sell(PlayerGarage player, Wallet wallet, int modId, GaragePlace place)
        {
            if (place != GaragePlace.Base) return GarageResult.NotAllowedHere;
            var from = player.shed.Exists(m => m.id == modId) ? player.shed : player.fitted;
            var mod = Find(from, modId);
            if (mod == null) return GarageResult.NoSuchMod;
            from.Remove(mod);
            wallet.Add(SellPrice(mod));
            return GarageResult.Ok;
        }

        public int SellPrice(ModInstance mod) =>
            (int)Math.Round(config.Find(mod.kind).price * config.sellBackFraction * CarDamageSummary.Clamp01(mod.condition));

        /// <summary>
        /// Fits a mod from the shed. To swap, pass the fitted mod it replaces: that one takes the place
        /// left in the shed, so a swap works even when the shed is full.
        /// </summary>
        public GarageResult Fit(PlayerGarage player, int modId, GaragePlace place, int? replaceModId = null)
        {
            var blocked = CheckOwnCar(player, place);
            if (blocked != GarageResult.Ok) return blocked;
            var mod = Find(player.shed, modId);
            var replaced = replaceModId.HasValue ? Find(player.fitted, replaceModId.Value) : null;
            if (mod == null || (replaceModId.HasValue && replaced == null)) return GarageResult.NoSuchMod;
            if (place == GaragePlace.Camp && !mod.scavenged) return GarageResult.NotScavenged;
            if (player.fitted.Exists(m => m != replaced && m.kind == mod.kind)) return GarageResult.DuplicateMod;
            if (replaced == null && player.fitted.Count >= config.modSlots) return GarageResult.NoFreeSlot;

            player.shed.Remove(mod);
            if (replaced != null)
            {
                player.fitted.Remove(replaced);
                player.shed.Add(replaced);
            }
            player.fitted.Add(mod);
            return GarageResult.Ok;
        }

        /// <summary>Takes a mod off the car and puts it in the shed.</summary>
        public GarageResult Remove(PlayerGarage player, int modId, GaragePlace place)
        {
            var blocked = CheckOwnCar(player, place);
            if (blocked != GarageResult.Ok) return blocked;
            var mod = Find(player.fitted, modId);
            if (mod == null) return GarageResult.NoSuchMod;
            if (place == GaragePlace.Camp && !mod.scavenged) return GarageResult.NotScavenged;
            if (ShedFull(player)) return GarageResult.ShedFull;
            player.fitted.Remove(mod);
            player.shed.Add(mod);
            return GarageResult.Ok;
        }

        /// <summary>Hands a scavenged mod from one player's shed to another's, between stages.</summary>
        public GarageResult Give(PlayerGarage from, PlayerGarage to, int modId, GaragePlace place)
        {
            if (place == GaragePlace.Mountain) return GarageResult.NotAllowedHere;
            if (from == to) return GarageResult.InvalidRequest;
            var mod = Find(from.shed, modId);
            if (mod == null) return GarageResult.NoSuchMod;
            if (!mod.scavenged) return GarageResult.NotScavenged;
            if (ShedFull(to)) return GarageResult.ShedFull;
            from.shed.Remove(mod);
            to.shed.Add(mod);
            return GarageResult.Ok;
        }

        // ---------- On the mountain ----------

        /// <summary>Whether a hit wrecks the car for good.</summary>
        /// <param name="changeInSpeed">In m/s.</param>
        /// <param name="damageMultiplier">CarDamage's, so a roll cage protects and a stripped interior doesn't.</param>
        public static bool HitTotals(GarageConfig config, float changeInSpeed, float damageMultiplier) =>
            changeInSpeed * damageMultiplier >= config.totalledByHit; // false for NaN

        /// <summary>Whether losing a wheel leaves too few to drive on.</summary>
        public static bool WheelLossTotals(GarageConfig config, int wheelsGone) => wheelsGone >= config.totalledByWheelsLost;

        /// <summary>Wears a fitted mod down after a hit. Condition can only fall.</summary>
        public GarageResult WearMod(PlayerGarage player, int modId, float wear)
        {
            var mod = player.hasLoaner ? null : Find(player.fitted, modId);
            if (mod == null) return GarageResult.NoSuchMod;
            mod.condition = CarDamageSummary.Clamp01(mod.condition - CarDamageSummary.Clamp01(wear));
            return GarageResult.Ok;
        }

        /// <summary>A crash breaks a mod off the car. It lies on the mountain until someone picks it up.</summary>
        public GarageResult LoseMod(PlayerGarage player, int modId)
        {
            var mod = player.hasLoaner ? null : Find(player.fitted, modId);
            if (mod == null) return GarageResult.NoSuchMod;
            player.fitted.Remove(mod);
            run.lostMods.Add(mod);
            return GarageResult.Ok;
        }

        /// <summary>The same by kind, for the world, which knows what is on a car but not the ids. A car never has two of a kind.</summary>
        public GarageResult LoseMod(PlayerGarage player, ModKind kind)
        {
            var mod = player.fitted.Find(m => m.kind == kind);
            return mod == null ? GarageResult.NoSuchMod : LoseMod(player, mod.id);
        }

        /// <summary>Puts a mod on the mountain that no player owned, such as one on a roadside wreck.</summary>
        public GarageResult SpawnLostMod(ModKind kind, float condition)
        {
            var spec = config.Find(kind);
            if (spec == null) return GarageResult.NoSuchMod;
            if (spec.cursed && run.cursedModAppeared) return GarageResult.CursedModAlreadyAppeared;
            run.lostMods.Add(NewMod(spec, condition));
            return GarageResult.Ok;
        }

        /// <summary>Picks up a mod lying on the mountain. The caller checks that the player is close enough.</summary>
        public GarageResult Scavenge(PlayerGarage player, int modId) => Take(player, run.lostMods, modId);

        /// <summary>Pulls a mod off a totalled car, anyone's. Its owner doesn't get it back.</summary>
        public GarageResult StripWreck(PlayerGarage player, PlayerGarage owner, int modId, GaragePlace place)
        {
            // Once the owner has a loaner their wreck is on its way to the base, safe from teammates.
            if (place != GaragePlace.Mountain || !owner.damage.totalled || owner.hasLoaner) return GarageResult.NotAllowedHere;
            return Take(player, owner.fitted, modId);
        }

        /// <summary>A lost mod that nobody can get to any more. False if it had already been picked up.</summary>
        public bool ForgetLostMod(int modId) => run.lostMods.RemoveAll(m => m.id == modId) > 0;

        /// <summary>Call when the team moves on to the next mountain: whatever nobody picked up is gone.</summary>
        public void LeaveMountain() => run.lostMods.Clear();

        // ---------- Loaners ----------

        /// <summary>
        /// Gives a free random loaner to a player who arrived on foot or can't pay for what this place
        /// could repair. Their own car keeps its mods and damage. Arriving on foot again gets a new one.
        /// </summary>
        public GarageResult IssueLoaner(PlayerGarage player, Wallet wallet, bool arrivedOnFoot, GaragePlace place, SeededRandom random)
        {
            if (place == GaragePlace.Mountain) return GarageResult.NotAllowedHere;
            bool cantPay = !player.hasLoaner && !wallet.CanAfford(QuoteRepair(player, place).total);
            // A wreck counts at a camp too, though a camp has no quote for it.
            bool wrecked = !player.hasLoaner && player.damage.totalled && place == GaragePlace.Camp;
            if (!arrivedOnFoot && !cantPay && !wrecked) return GarageResult.NotEligibleForLoaner;
            var bodies = (LoanerBody[])Enum.GetValues(typeof(LoanerBody));
            player.hasLoaner = true;
            player.loanerBody = bodies[random.Range(0, bodies.Length)];
            player.loanerDamage = new CarDamageSummary();
            return GarageResult.Ok;
        }

        // ---------- Helpers ----------

        /// <summary>The base always has the player's own car; a camp only has it if they drove it there.</summary>
        static GarageResult CheckOwnCar(PlayerGarage player, GaragePlace place)
        {
            if (place == GaragePlace.Base) return GarageResult.Ok;
            if (place != GaragePlace.Camp) return GarageResult.NotAllowedHere;
            return player.hasLoaner || player.damage.totalled ? GarageResult.OwnCarNotHere : GarageResult.Ok;
        }

        GarageResult Take(PlayerGarage player, List<ModInstance> from, int modId)
        {
            var mod = Find(from, modId);
            if (mod == null) return GarageResult.NoSuchMod;
            if (ShedFull(player)) return GarageResult.ShedFull;
            from.Remove(mod);
            mod.scavenged = true;
            player.shed.Add(mod);
            return GarageResult.Ok;
        }

        ModInstance NewMod(ModSpec spec, float condition)
        {
            if (spec.cursed) run.cursedModAppeared = true;
            return new ModInstance { id = ++run.lastModId, kind = spec.kind, condition = CarDamageSummary.Clamp01(condition) };
        }

        public int ShedCapacity => config.shedCapacity;

        bool ShedFull(PlayerGarage player) => player.shed.Count >= config.shedCapacity;

        static ModInstance Find(List<ModInstance> mods, int id) => mods.Find(m => m.id == id);
    }
}
