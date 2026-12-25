using System;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.OnFoot;
using Downhill.World;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Networks a player on foot, the same way as NetworkCar: the owner sends input, the host simulates, and
    /// everyone else watches. The camera turns on the owner's machine, so looking round never lags. Each machine
    /// tumbles its own ragdoll, and they all stand up where the host's one ended.
    /// </summary>
    [RequireComponent(typeof(PlayerWalker))]
    public class NetworkWalker : NetworkBehaviour
    {
        [Tooltip("Send the direction at least this often even when nothing changed, seconds. Covers lost packets.")]
        public float inputResendInterval = 0.1f;

        public struct TumbleSync : INetworkSerializable, IEquatable<TumbleSync>
        {
            public bool limp;
            public float x, y, z;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref limp);
                s.SerializeValue(ref x);
                s.SerializeValue(ref y);
                s.SerializeValue(ref z);
            }

            public bool Equals(TumbleSync o) => limp == o.limp && x == o.x && y == o.y && z == o.z;
            public override bool Equals(object obj) => obj is TumbleSync o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(limp, x, y, z);
        }

        readonly NetworkVariable<NetworkObjectReference> carObject = new NetworkVariable<NetworkObjectReference>();
        readonly NetworkVariable<TumbleSync> tumble = new NetworkVariable<TumbleSync>();
        readonly NetworkVariable<ushort> emote = new NetworkVariable<ushort>(); // EmoteState.Packed
        readonly NetworkVariable<ushort> action = new NetworkVariable<ushort>(); // ActionState.Packed

        readonly NetworkVariable<ushort> mount = new NetworkVariable<ushort>(); // the animal they are on: its id plus 1. Or one of the three below
        readonly NetworkVariable<NetworkObjectReference> sled = new NetworkVariable<NetworkObjectReference>();
        const ushort OnSled = ushort.MaxValue, InCar = OnSled - 1, OnRoof = OnSled - 2; // which one is in sled
        readonly NetworkVariable<sbyte> lean = new NetworkVariable<sbyte>(); // a passenger's, in 1/127ths, or a sled rider's, from WeightMath.Pack
        readonly NetworkVariable<bool> grabbing = new NetworkVariable<bool>(); // the wheel
        readonly NetworkVariable<bool> roped = new NetworkVariable<bool>(); // holding on to a car's rope
        readonly NetworkVariable<NetworkObjectReference> ropeCar = new NetworkVariable<NetworkObjectReference>();
        readonly NetworkVariable<bool> stumbling = new NetworkVariable<bool>();

        PlayerWalker walker;
        bool linked;
        WalkInputState lastSent;
        float lastSendTime;
        ushort sendSequence, lastReceivedSequence;
        bool receivedAny;
        float silentFor; // on the host, seconds of its own time, so that a hitch there doesn't stop everyone

        void Awake() => walker = GetComponent<PlayerWalker>();

        /// <summary>Set on the host before spawning: the car they got out of.</summary>
        public NetworkObject CarBeforeSpawn { get; set; }

        public override void OnNetworkSpawn()
        {
            // The spawn message goes out after this, so everyone knows whose this is from the start. Any earlier
            // and Netcode warns that the variable doesn't belong to anything yet.
            if (IsServer) carObject.Value = CarBeforeSpawn;
            if (!IsServer)
            {
                walker.Simulate = false;
                tumble.OnValueChanged += OnTumble;
                OnTumble(default, tumble.Value);
            }
            else if (!IsOwner) walker.Hands.TellNoRoom = NoRoomRpc;
            Link();
        }

        public override void OnNetworkDespawn() => tumble.OnValueChanged -= OnTumble;

        /// <summary>Finds the car they came from, which may not have arrived here yet for someone who just joined.</summary>
        void Link()
        {
            if (linked || !carObject.Value.TryGet(out NetworkObject target) || !target.TryGetComponent(out CarBoarding boarding)) return;
            linked = true;
            walker.Car = boarding;
            if (target.TryGetComponent(out NetworkCar netCar)) netCar.OnFoot = walker;
            if (target.TryGetComponent(out CarPaint paint)) walker.Wear(paint);
            if (!IsServer) boarding.ShowOnFoot(walker);
            if (IsOwner) gameObject.AddComponent<LocalWalkerInput>().Begin(Send, SendEmote, SendHands);
        }

        void Update()
        {
            if (!IsSpawned) return;
            Link();
            if (IsServer) return;
            ShowMount();
            walker.Emotes.Show(emote.Value);
            walker.ShowAction(action.Value);
            walker.ShowStumble(stumbling.Value);
        }

        void SendEmote(Emote chosen)
        {
            if (!IsSpawned) return;
            if (IsServer) walker.RequestEmote(chosen);
            else SubmitEmoteRpc((byte)chosen);
        }

        // RequestEmote checks what was asked for, and that it isn't too soon after the last.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitEmoteRpc(byte chosen) => walker.RequestEmote((Emote)chosen);

        void SendHands(HandsAsk ask)
        {
            if (!IsSpawned) return;
            if (IsServer) walker.Hands.Ask(ask);
            else SubmitHandsRpc((byte)ask.what, ask.held, ask.aim);
        }

        // Ask checks all of it.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitHandsRpc(byte what, byte held, sbyte aim) => walker.Hands.Ask(new HandsAsk { what = (HandsDo)what, held = held, aim = aim });

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void NoRoomRpc() => walker.Hands.ShowNoRoom();

        // Checked every frame rather than on change: someone who just joined may not have built the mountain yet.
        void ShowMount()
        {
            Ridable on = null;
            if (mount.Value == OnSled) { if (sled.Value.TryGet(out NetworkObject o) && o.TryGetComponent(out LoosePart part) && part.Shown && part.Rideable) { on = part.Sled; part.Sled.ShowRemote(lean.Value); } }
            else if (mount.Value == InCar || mount.Value == OnRoof)
            {
                if (sled.Value.TryGet(out NetworkObject lift) && lift.TryGetComponent(out CarBoarding boarding))
                {
                    var seat = mount.Value == InCar ? boarding.Passenger : boarding.Roof;
                    seat.ShowRemote(lean.Value / 127f, grabbing.Value);
                    on = seat;
                }
            }
            else if (mount.Value > 0 && MountainLife.Current != null) on = MountainLife.Current.FindAnimal(mount.Value - 1);
            if (on != null) walker.Ride(on);
            else if (walker.Riding) walker.GetOff();

            CarController car = null;
            if (roped.Value && ropeCar.Value.TryGet(out NetworkObject towing)) towing.TryGetComponent(out car);
            walker.Rope.ShowRemote(car);
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            StopIfSilent();
            emote.Value = walker.Emotes.Packed;
            action.Value = walker.Actions.Packed;
            stumbling.Value = walker.Stumbling;
            Vector3 v = walker.ThrownAt;
            tumble.Value = walker.Limp ? new TumbleSync { limp = true, x = v.x, y = v.y, z = v.z } : default;
            bool riding = walker.Mount is Sled && walker.Mount != null;
            var seat = walker.Mount as CarSeat;
            lean.Value = seat != null ? (sbyte)Mathf.RoundToInt(seat.Lean * 127f) : riding ? WeightMath.Pack(((Sled)walker.Mount).Weight) : (sbyte)0;
            grabbing.Value = seat != null && seat.Grabbing;
            riding |= seat != null;
            mount.Value = seat != null ? seat.OnRoof ? OnRoof : InCar : riding ? OnSled : walker.Mount is Animal animal && animal != null ? (ushort)(animal.Id + 1) : (ushort)0;
            if (riding && walker.Mount.TryGetComponent(out NetworkObject its) && its.IsSpawned) sled.Value = its;
            else if (riding) mount.Value = 0;
            // A car whose player is leaving is despawned a moment before it is gone, and can't be referred to.
            bool held = walker.Rope.IsHeld && walker.Rope.Car.TryGetComponent(out NetworkObject car) && car.IsSpawned;
            roped.Value = held;
            if (held) ropeCar.Value = walker.Rope.Car.GetComponent<NetworkObject>();
        }

        void OnTumble(TumbleSync previous, TumbleSync now)
        {
            if (now.limp) walker.KnockDown(new Vector3(now.x, now.y, now.z));
            else walker.GetUp();
        }

        void Send(WalkInputState s)
        {
            if (!IsSpawned) return;
            if (IsServer) { walker.SetInput(s); return; }

            if (s.jumpPressed || s.usePressed) SubmitButtonsRpc(s.jumpPressed, s.usePressed);
            bool changed = s.moveX != lastSent.moveX || s.moveZ != lastSent.moveZ || s.sprint != lastSent.sprint || s.useHeld != lastSent.useHeld || s.menu != lastSent.menu || s.byWeight != lastSent.byWeight || s.facing != lastSent.facing;
            if (!WalkMath.ShouldSend(changed, Time.unscaledTime - lastSendTime, inputResendInterval)) return; // a change that has to wait still counts as one next frame
            SubmitMoveRpc(++sendSequence, s.moveX, s.moveZ, (byte)((s.sprint ? SprintHeld : 0) | (s.useHeld ? UseHeld : 0) | (s.menu ? InMenu : 0) | (s.byWeight ? ByWeight : 0)), s.facing);
            lastSent = s;
            lastSendTime = Time.unscaledTime;
        }

        const byte SprintHeld = 1, UseHeld = 2, InMenu = 4, ByWeight = 8;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        void SubmitMoveRpc(ushort sequence, float x, float z, byte held, byte facing)
        {
            // Drop packets older than the newest one seen (with wrap-around).
            if (receivedAny && (short)(sequence - lastReceivedSequence) <= 0) return;
            receivedAny = true;
            lastReceivedSequence = sequence;
            silentFor = 0f;
            lastSent = new WalkInputState { moveX = x, moveZ = z, sprint = (held & SprintHeld) != 0, useHeld = (held & UseHeld) != 0, menu = (held & InMenu) != 0, byWeight = (held & ByWeight) != 0, facing = facing };
            walker.SetInput(lastSent);
        }

        /// <summary>
        /// Someone whose connection drops would walk on until the host noticed. They stand still, facing the same way, until
        /// they are heard again. A throw they were charging up is off, so that it doesn't go off long after.
        /// </summary>
        void StopIfSilent()
        {
            if (IsOwner || !receivedAny) return;
            silentFor += Time.fixedDeltaTime;
            if (silentFor < WalkMath.SilentAfter) return;
            walker.Hands.CancelThrow();
            // As in a menu: they can't walk away from a teammate who takes their hand.
            var still = new WalkInputState { facing = lastSent.facing, menu = true };
            if (still.Equals(lastSent)) return;
            lastSent = still;
            walker.SetInput(lastSent);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitButtonsRpc(bool jump, bool use)
        {
            var s = lastSent; // on the host this is the newest direction received
            s.jumpPressed = jump;
            s.usePressed = use;
            walker.SetInput(s);
        }
    }
}
