using Downhill.Rules.Economy;
using Downhill.Rules.Garage;

namespace Downhill.Rules.Run
{
    // Picking parts up off the mountain and out of wrecks. The caller checks that the player is close enough.
    public sealed partial class TeamRun
    {
        /// <summary>Whether they have room for a mod of any kind they find.</summary>
        public bool HasRoomForMod(int playerId) => garages[playerId].shed.Count < rules.ShedCapacity;

        public bool TryScavengeMod(int playerId, int modId) => IsHere(playerId) && rules.Scavenge(garages[playerId], modId) == GarageResult.Ok;

        public bool TryTakeSpare(int playerId, SparePart part) => IsHere(playerId) && rules.TakeSpare(garages[playerId], part) == GarageResult.Ok;

        /// <summary>What the player would get off this player's car, if it is a wreck lying on the mountain.</summary>
        public bool NextOnWreck(int playerId, int ownerId, out WreckPart part)
        {
            part = default;
            var owner = state.FindPlayer(ownerId);
            return IsHere(playerId) && owner != null && owner.ride == Ride.OnFoot && PlaceOf(ownerId) == GaragePlace.Mountain
                   && DamageInWorld(ownerId).totalled // a newcomer on foot has no wreck
                   && rules.NextOnWreck(garages[playerId], garages[ownerId], out part);
        }

        public bool TryStrip(int playerId, int ownerId) =>
            NextOnWreck(playerId, ownerId, out _) && rules.Strip(garages[playerId], garages[ownerId], PlaceOf(ownerId)) == GarageResult.Ok;

        /// <summary>Whether the car they are using has a gap that one of their spares would fill.</summary>
        public bool CanFitSpare(int playerId, out SparePart part)
        {
            part = default;
            return IsHere(playerId) && state.FindPlayer(playerId).ride != Ride.OnFoot && GarageRules.CanFitSpare(garages[playerId], DamageInWorld(playerId), out part);
        }

        public bool TryFitSpare(int playerId)
        {
            if (!CanFitSpare(playerId, out _) || rules.FitSpare(garages[playerId], DamageInWorld(playerId)) != GarageResult.Ok) return false;
            UpdateRepairs(); // the bill has just gone down
            return true;
        }

        bool IsHere(int playerId)
        {
            var player = state.FindPlayer(playerId);
            return player != null && player.connected && !state.IsOver;
        }
    }
}
