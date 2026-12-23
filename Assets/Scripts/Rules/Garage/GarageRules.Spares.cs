using System;

namespace Downhill.Rules.Garage
{
    /// <summary>What someone can get off a wreck with one pull.</summary>
    public struct WreckPart
    {
        /// <summary>The mod's id, or 0 if this is a wheel or a door.</summary>
        public int modId;
        public ModKind mod;
        public SparePart spare;
    }

    // Wheels and doors from the mountain. They save the price of a missing one, and can't be sold.
    public sealed partial class GarageRules
    {
        public bool HasRoomForSpare(PlayerGarage player, SparePart part) =>
            Enum.IsDefined(typeof(SparePart), part) && player.spares[(int)part] < config.mostSpares;

        /// <summary>Picks up a wheel or door. The caller checks that it was there and takes it out of the world.</summary>
        public GarageResult TakeSpare(PlayerGarage player, SparePart part)
        {
            if (!Enum.IsDefined(typeof(SparePart), part)) return GarageResult.InvalidRequest;
            if (!HasRoomForSpare(player, part)) return GarageResult.NoRoomForSpare;
            player.spares[(int)part]++;
            return GarageResult.Ok;
        }

        /// <summary>Hands a spare to a teammate, between stages.</summary>
        public GarageResult GiveSpare(PlayerGarage from, PlayerGarage to, SparePart part, GaragePlace place)
        {
            if (place == GaragePlace.Mountain) return GarageResult.NotAllowedHere;
            if (from == to || !Enum.IsDefined(typeof(SparePart), part) || from.spares[(int)part] <= 0) return GarageResult.InvalidRequest;
            var result = TakeSpare(to, part);
            if (result == GarageResult.Ok) from.spares[(int)part]--;
            return result;
        }

        /// <summary>Which of the player's spares this car has a gap for, wheels first. A totalled car needs more than that.</summary>
        public static bool CanFitSpare(PlayerGarage player, CarDamageSummary car, out SparePart part)
        {
            part = SparePart.Wheel;
            if (car.totalled) return false;
            if (player.spares[(int)part] > 0 && Array.IndexOf(car.wheelDetached, true) >= 0) return true;
            part = SparePart.Door;
            return player.spares[(int)part] > 0 && car.tornPanels != 0;
        }

        /// <summary>Puts a spare wheel or door where one is missing, anywhere and for nothing. It goes on loose.</summary>
        public GarageResult FitSpare(PlayerGarage player, CarDamageSummary car)
        {
            if (!CanFitSpare(player, car, out var part)) return GarageResult.InvalidRequest;
            player.spares[(int)part]--;
            if (part == SparePart.Wheel)
            {
                int wheel = Array.IndexOf(car.wheelDetached, true);
                car.wheelDetached[wheel] = false;
                car.wheelLoose[wheel] = config.spareLooseness;
            }
            else car.tornPanels &= (byte)(car.tornPanels - 1); // it stays in loosePanels, hanging
            return GarageResult.Ok;
        }

        /// <summary>
        /// The next thing this player would get off a wreck: its mods, then wheels, then doors. Skips what they have
        /// no room for. The wreck is whichever car the owner had, theirs or a loaner.
        /// </summary>
        public bool NextOnWreck(PlayerGarage player, PlayerGarage owner, out WreckPart part)
        {
            part = default;
            var wreck = owner.hasLoaner ? owner.loanerDamage : owner.damage;
            if (!wreck.totalled) return false;
            if (!owner.hasLoaner && owner.fitted.Count > 0 && !ShedFull(player))
            {
                part.modId = owner.fitted[0].id;
                part.mod = owner.fitted[0].kind;
                return true;
            }
            if (Array.IndexOf(wreck.wheelDetached, false) >= 0 && HasRoomForSpare(player, SparePart.Wheel)) return true;
            part.spare = SparePart.Door;
            return !owner.hasLoaner // those have no doors
                   && (wreck.tornPanels & Doors) != Doors && HasRoomForSpare(player, SparePart.Door);
        }

        const byte Doors = 3; // CarPanels.LeftDoor and RightDoor

        /// <summary>Takes the next thing off a wreck, anyone's. Its owner doesn't get it back.</summary>
        public GarageResult Strip(PlayerGarage player, PlayerGarage owner, GaragePlace ownerPlace)
        {
            if (ownerPlace != GaragePlace.Mountain) return GarageResult.NotAllowedHere;
            if (!NextOnWreck(player, owner, out var part)) return GarageResult.InvalidRequest;
            if (part.modId != 0) return StripWreck(player, owner, part.modId, ownerPlace);
            var result = TakeSpare(player, part.spare);
            if (result != GarageResult.Ok) return result;
            var wreck = owner.hasLoaner ? owner.loanerDamage : owner.damage;
            if (part.spare == SparePart.Wheel)
            {
                int wheel = Array.IndexOf(wreck.wheelDetached, false);
                wreck.wheelDetached[wheel] = true;
                wreck.wheelLoose[wheel] = 1f;
            }
            else
            {
                byte door = (wreck.tornPanels & 1) == 0 ? (byte)1 : (byte)2;
                wreck.tornPanels |= door;
                wreck.loosePanels |= door;
                wreck.doorLoose = Math.Max(wreck.doorLoose, config.spareLooseness);
            }
            return result;
        }
    }
}
