using System;
using System.Collections.Generic;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;
using Downhill.World;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    // Putting a stuck player back on the trail, on foot or with the car they drive. NetworkCar passes the request on,
    // UnstuckRules says when and where, and the host does the moving.
    public partial class NetworkRun
    {
        readonly Dictionary<int, float> unstuckAt = new Dictionary<int, float>(); // host only, by player, so that rejoining doesn't help
        static readonly Collider[] inTheWay = new Collider[32];

        /// <summary>The host's answer to this machine's player, and the seconds left if it was too soon.</summary>
        public event Action<UnstuckAnswer, int> Unstuck;

        /// <summary>On the host: this client's player asks to be put back on the trail.</summary>
        public static void Unstick(ulong client)
        {
            if (current == null || !current.IsServer) return;
            var answer = current.TryUnstick(current.Roster.PlayerOf(client), out float wait);
            current.UnstuckRpc((byte)answer, (byte)Mathf.CeilToInt(wait), current.RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void UnstuckRpc(byte answer, byte secondsLeft, RpcParams rpc) => Unstuck?.Invoke((UnstuckAnswer)answer, secondsLeft);

        UnstuckAnswer TryUnstick(int id, out float wait)
        {
            wait = 0f;
            if (Run == null || !onMountain || mountain.Layout == null || !cars.TryGetValue(id, out var its) || its.car == null || its.boarding == null) return UnstuckAnswer.NotHere;
            CarBoarding driven = its.boarding.Driving;
            PlayerWalker walker = its.Walker;
            MapPoint from = mountain.ToMap(its.PlayerPosition);
            if (driven == null && walker == null || !UnstuckRules.IsOn(mountain.Layout, from)) return UnstuckAnswer.NotHere;

            float since = unstuckAt.TryGetValue(id, out float last) ? Time.time - last : float.PositiveInfinity;
            var answer = UnstuckRules.Check(SpeedOf(driven, walker), since);
            if (answer == UnstuckAnswer.TooSoon) wait = UnstuckRules.Cooldown - since;
            if (answer != UnstuckAnswer.Done) return answer;

            // Level with the next camp but beside it, the nearest trail is inside it.
            double deepest = double.PositiveInfinity;
            if (OnTheRoad && FindZone(Run.state.stop, out var zone) && IsAnyoneOnTheWay(id, driven)) deepest = zone.StartZ - UnstuckRules.ShortOfCamp;
            if (!UnstuckRules.FindStation(mountain.Layout.Trail, from, deepest, out double station)) return UnstuckAnswer.NoRoom;
            for (int i = 0; i < UnstuckRules.Places && station >= 0; i++, station -= UnstuckRules.StepBack)
            {
                MapPoint p = mountain.Layout.Trail.PointAt(station);
                Vector3 ground = mountain.ToWorld(p, 0f);
                if (IsTruckNear(ground)) continue;
                if (driven == null)
                {
                    if (!IsClear(Physics.OverlapCapsuleNonAlloc(ground + Vector3.up * 0.4f, ground + Vector3.up * 1.4f, 0.3f, inTheWay, ~0, QueryTriggerInteraction.Ignore), walker.Body)) continue;
                    walker.Hands.SetDown(); // it stays where they were
                    MoveWalker(walker, ground + Vector3.up * 0.2f);
                }
                else
                {
                    var trail = mountain.Layout.Trail;
                    Vector3 ahead = mountain.ToWorld(trail.PointAt(Math.Min(station + 2, trail.Length)), 0f) - mountain.ToWorld(trail.PointAt(Math.Max(station - 2, 0)), 0f);
                    Quaternion facing = Quaternion.LookRotation(ahead);
                    // From 40 cm up, as the trail isn't quite flat.
                    if (!IsClear(Physics.OverlapBoxNonAlloc(ground + Vector3.up * 1.5f, new Vector3(1.1f, 1.1f, 2.8f), inTheWay, facing, ~0, QueryTriggerInteraction.Ignore), driven.Car.Body)) continue;
                    MoveCar(driven.Car, ground + Vector3.up * 1.2f, facing); // unties it from other cars first. Whoever rides in it comes along
                }
                unstuckAt[id] = Time.time;
                return UnstuckAnswer.Done;
            }
            return UnstuckAnswer.NoRoom;
        }

        static float SpeedOf(CarBoarding driven, PlayerWalker walker)
        {
            if (driven != null) return driven.Car.Velocity.magnitude;
            if (walker.Limp) return float.PositiveInfinity; // they get up by themselves
            var body = walker.Riding && walker.Mount != null ? walker.Mount.Body : walker.Body;
            return body.linearVelocity.magnitude;
        }

        /// <summary>The player, or anyone in the car with them, still has to reach the next stop.</summary>
        bool IsAnyoneOnTheWay(int id, CarBoarding driven)
        {
            var player = Run.state.FindPlayer(id);
            if (player == null || !player.arrived) return true;
            if (driven != null) foreach (var rider in driven.Riders) if (IsOnTheWay(rider)) return true;
            return false;
        }

        static bool IsTruckNear(Vector3 place)
        {
            var truck = MountainLife.Current != null ? MountainLife.Current.TruckOut : null;
            return truck != null && Vector3.Distance(truck.Position, place) < UnstuckRules.TruckGap;
        }

        /// <summary>Nothing but the ground and themselves among what was found.</summary>
        static bool IsClear(int count, Rigidbody self)
        {
            for (int i = 0; i < count; i++)
                if (!(inTheWay[i] is TerrainCollider) && inTheWay[i].attachedRigidbody != self) return false;
            return true;
        }
    }
}
