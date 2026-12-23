using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.World;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    // Parts lying on the mountain: what broke off cars, and things to ride. The host makes them, clears them away and
    // says who gets them. The run's own record of lost mods, spares and wrecks is what counts. A part in the world only
    // shows it, and is gone the moment someone has it.
    public partial class NetworkRun : ISalvage
    {
        /// <summary>Set by NetSession before spawning. Without one, broken off parts aren't seen.</summary>
        public GameObject PartPrefab { get; set; }

        const float PassedBy = 60f; // metres above the last camp, where nobody comes back for a sled

        TeamRun partsOf; // the run and mountain that everything lying about belongs to
        int partsMountain, sledStages;
        bool partsUp;

        void StartSalvage()
        {
            WalkerHands.Salvage = this;
            Debris.Make = IsServer ? MakePart : (System.Func<LoosePart>)(() => null);
            Debris.Send = SendPart;
        }

        void StopSalvage()
        {
            if (!ReferenceEquals(WalkerHands.Salvage, this)) return;
            WalkerHands.Salvage = null;
            Debris.Make = null;
            Debris.Send = null;
        }

        LoosePart MakePart() => PartPrefab != null ? Instantiate(PartPrefab).GetComponent<LoosePart>() : null;

        static void SendPart(LoosePart part, CarController car)
        {
            part.GetComponent<NetworkLoosePart>().Car = car.GetComponent<NetworkObject>();
            part.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
        }

        void RemovePart(LoosePart part)
        {
            part.Gone = true;
            if (part.ModId != 0 && Run != null) Run.rules.ForgetLostMod(part.ModId);
            if (part.TryGetComponent(out NetworkObject o) && o.IsSpawned) o.Despawn();
            else Destroy(part.gameObject);
        }

        /// <summary>Called with each check, after the damage has been read.</summary>
        void CheckSalvage()
        {
            int mountainNumber = Run != null ? Run.state.mountain : 0;
            if (partsOf != Run || partsMountain != mountainNumber || partsUp != onMountain)
            {
                partsOf = Run;
                partsMountain = mountainNumber;
                partsUp = onMountain;
                sledStages = 0;
                foreach (var part in LoosePart.All.ToList()) if (!part.Gone) RemovePart(part);
            }
            LinkMods();
            PutOutSleds();

            var players = cars.Values.Where(its => its.car != null).Select(its => its.PlayerPosition).ToList();
            if (Run == null) players = CarController.All.Select(car => car.transform.position).ToList();
            float ToPlayer(Vector3 at) => players.Count == 0 ? 0f : players.Min(p => Vector3.Distance(p, at));
            Debris.Clear(ToPlayer, RemovePart);

            StopZone last = default;
            bool climbed = Run != null && Run.state.stop > 1 && FindZone(Run.state.stop - 1, out last);
            foreach (var part in LoosePart.All.ToList())
            {
                if (part.Gone || part.Sled != null && part.Sled.Rider != null) continue;
                // Off the edge of the world, or a sled on a stage that is over.
                if (part.transform.position.y < -100f
                    || climbed && part.kind == PartKind.Ride && mountain.ToMap(part.transform.position).Z < last.StartZ - PassedBy
                       && !Leftovers.IsNear(ToPlayer(part.transform.position))) RemovePart(part);
            }
        }

        /// <summary>Finds each loose mod in the garage's list, and takes away those it no longer has there.</summary>
        void LinkMods()
        {
            if (Run == null) return;
            var lost = Run.garage.lostMods;
            foreach (var part in LoosePart.All.ToList())
            {
                if (part.Gone || part.kind != PartKind.Mod) continue;
                if (part.ModId != 0)
                {
                    if (lost.All(m => m.id != part.ModId)) RemovePart(part);
                    continue;
                }
                var mod = lost.Find(m => m.kind == (ModKind)part.index && LoosePart.All.All(p => p.Gone || p.ModId != m.id));
                if (mod != null) part.ModId = mod.id;
                part.Claimable = mod != null;
            }
        }

        /// <summary>Lays out things to ride on each stage as the team sets off down it.</summary>
        void PutOutSleds()
        {
            if (!onMountain || PartPrefab == null || !OnTheRoad || mountain.Layout == null) return;
            for (; sledStages < Run.state.stop && sledStages < mountain.StagesReady; sledStages++)
            {
                foreach (var spot in SledSpots.For(mountain.Layout, mountain.Layout.Stages[sledStages]))
                {
                    var part = MakePart();
                    part.kind = PartKind.Ride;
                    part.index = (int)spot.kind;
                    Vector3 at = mountain.ToWorld(spot.at, 0.15f);
                    Quaternion facing = mountain.Downhill * Quaternion.Euler(0f, spot.yaw, 0f);
                    if (Physics.Raycast(at + Vector3.up, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                        facing = Quaternion.FromToRotation(Vector3.up, hit.normal) * facing;
                    part.transform.SetPositionAndRotation(at, facing);
                    part.Show(null);
                    part.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
                }
            }
        }

        // ---------- What a player on foot can do with them ----------

        int PlayerOf(PlayerWalker walker) => walker.Car != null ? PlayerOf(walker.Car.Car) : PlayerRoster.Nobody;

        /// <summary>Works on every machine, unlike PlayerWith.</summary>
        int PlayerOf(CarController car)
        {
            if (Run == null || car == null) return PlayerRoster.Nobody;
            foreach (var player in Run.state.players) if (CarOf(player.id) == car) return player.id;
            return PlayerRoster.Nobody;
        }

        public bool CanTake(PlayerWalker walker, LoosePart part)
        {
            int id = PlayerOf(walker);
            if (id == PlayerRoster.Nobody || part.Gone || !part.Claimable || Run.state.IsOver) return false;
            switch (part.kind)
            {
                case PartKind.Wheel: return Run.rules.HasRoomForSpare(Run.garages[id], SparePart.Wheel);
                case PartKind.Door: return Run.rules.HasRoomForSpare(Run.garages[id], SparePart.Door);
                case PartKind.Mod: return Run.HasRoomForMod(id);
                default: return false;
            }
        }

        public void Take(PlayerWalker walker, LoosePart part)
        {
            if (!IsServer || !CanTake(walker, part)) return;
            int id = PlayerOf(walker);
            bool taken = Change(() =>
            {
                if (part.kind != PartKind.Mod) return Run.TryTakeSpare(id, part.kind == PartKind.Wheel ? SparePart.Wheel : SparePart.Door);
                LinkMods(); // it may have come off since the last check
                return !part.Gone && part.ModId != 0 && Run.TryScavengeMod(id, part.ModId);
            });
            if (taken && !part.Gone) RemovePart(part);
        }

        public string NextOnWreck(PlayerWalker walker, CarController wreck)
        {
            int id = PlayerOf(walker), owner = PlayerOf(wreck);
            if (id == PlayerRoster.Nobody || owner == PlayerRoster.Nobody || !Run.NextOnWreck(id, owner, out var part)) return null;
            return part.modId != 0 ? LoosePart.NameOf(part.mod) : NameOf(part.spare);
        }

        public void Strip(PlayerWalker walker, CarController wreck)
        {
            int id = PlayerOf(walker), owner = PlayerOf(wreck);
            if (IsServer && id != PlayerRoster.Nobody && owner != PlayerRoster.Nobody) Change(() => Run.TryStrip(id, owner));
        }

        public string SpareToFit(PlayerWalker walker)
        {
            int id = PlayerOf(walker);
            return id != PlayerRoster.Nobody && Run.CanFitSpare(id, out var part) ? NameOf(part) : null;
        }

        public void FitSpare(PlayerWalker walker)
        {
            int id = PlayerOf(walker);
            if (IsServer && id != PlayerRoster.Nobody) Change(() => Run.TryFitSpare(id));
        }

        static string NameOf(SparePart part) => part == SparePart.Wheel ? "wheel" : "door";
    }
}
