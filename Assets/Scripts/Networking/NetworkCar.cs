using System;
using System.Collections.Generic;
using Downhill.Animation;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Haptics;
using Downhill.OnFoot;
using Downhill.Radio;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using Downhill.Sound;
using Downhill.Towing;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Networks one car with the host simulating all physics.
    /// <list type="bullet">
    /// <item>The owner reads its keyboard and sends <see cref="CarInputState"/> to the host: axes unreliably and often, button presses reliably.</item>
    /// <item>The host drives the car and syncs back position (NetworkTransform), damage and the tow rope.</item>
    /// <item>Clients don't simulate their copy; they only show it.</item>
    /// </list>
    /// The host runs both towed cars together, so the rope can't fall out of sync between them.
    /// <para>
    /// A player owns the same car all game, and everything they send goes through it: input, voice, paint. When they
    /// drive someone else's car the host passes their input on to that one, so nothing has to change owner and
    /// two people can never both be steering. <see cref="CarBoarding"/> on the host decides who is in which car.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class NetworkCar : NetworkBehaviour
    {
        [Tooltip("Coloured per player so the crew can tell cars apart.")]
        public CarPaint paint;
        public Color[] playerColors =
        {
            new Color(0.75f, 0.15f, 0.12f), new Color(0.15f, 0.35f, 0.75f),
            new Color(0.2f, 0.6f, 0.25f), new Color(0.85f, 0.65f, 0.1f),
        };
        public Color unownedColor = new Color(0.45f, 0.3f, 0.18f); // rust, for the wreck

        /// <summary>Damage packed for the network. Changes rarely, so it costs almost nothing.</summary>
        public struct DamageSync : INetworkSerializable, IEquatable<DamageSync>
        {
            public float axleBend, steeringJam, brakeFade;
            public float loose0, loose1, loose2, loose3;
            public byte detachedMask;
            public byte loosePanels, tornPanels;
            public float windshield;
            public byte restores;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref axleBend);
                s.SerializeValue(ref steeringJam);
                s.SerializeValue(ref brakeFade);
                s.SerializeValue(ref loose0);
                s.SerializeValue(ref loose1);
                s.SerializeValue(ref loose2);
                s.SerializeValue(ref loose3);
                s.SerializeValue(ref detachedMask);
                s.SerializeValue(ref loosePanels);
                s.SerializeValue(ref tornPanels);
                s.SerializeValue(ref windshield);
                s.SerializeValue(ref restores);
            }

            public bool Equals(DamageSync o) =>
                axleBend == o.axleBend && steeringJam == o.steeringJam && brakeFade == o.brakeFade &&
                loose0 == o.loose0 && loose1 == o.loose1 && loose2 == o.loose2 && loose3 == o.loose3 &&
                detachedMask == o.detachedMask && loosePanels == o.loosePanels && tornPanels == o.tornPanels && windshield == o.windshield && restores == o.restores;

            public override bool Equals(object obj) => obj is DamageSync o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(axleBend, steeringJam, brakeFade, loose0, loose1, loose2, loose3, HashCode.Combine(detachedMask, loosePanels, tornPanels, windshield, restores));

            public static DamageSync From(CarDamageState d)
            {
                d.EnsureArrays();
                byte mask = 0;
                for (int i = 0; i < CarDamageState.WheelCount; i++) if (d.wheelDetached[i]) mask |= (byte)(1 << i);
                return new DamageSync
                {
                    axleBend = d.axleBend, steeringJam = d.steeringJam, brakeFade = d.brakeFade,
                    loose0 = d.wheelLoose[0], loose1 = d.wheelLoose[1], loose2 = d.wheelLoose[2], loose3 = d.wheelLoose[3],
                    detachedMask = mask,
                    loosePanels = (byte)d.loosePanels,
                    tornPanels = (byte)d.tornPanels,
                    windshield = d.windshield,
                    restores = d.restores,
                };
            }
        }

        readonly NetworkVariable<DamageSync> damage = new NetworkVariable<DamageSync>();
        readonly NetworkVariable<bool> towing = new NetworkVariable<bool>();
        readonly NetworkVariable<NetworkObjectReference> towTarget = new NetworkVariable<NetworkObjectReference>();
        readonly NetworkVariable<bool> towToFront = new NetworkVariable<bool>();
        // Steering, so clients can turn the wheels they see. 8 bits is plenty for a visual.
        readonly NetworkVariable<sbyte> steer = new NetworkVariable<sbyte>();

        // What the driver's foot does, as steer: the engine goes by it, which everyone hears and everyone aboard can read.
        readonly NetworkVariable<sbyte> pedal = new NetworkVariable<sbyte>();

        readonly NetworkVariable<byte> lamps = new NetworkVariable<byte>(); // Cars.Lamps: headlights, brake, reversing and the handbrake
        readonly NetworkVariable<byte> playerColor = new NetworkVariable<byte>(); // which of playerColors
        readonly NetworkVariable<ulong> paintJob = new NetworkVariable<ulong>(); // PaintJob.packed
        readonly NetworkVariable<ulong> playerLook = new NetworkVariable<ulong>(); // PlayerLook.packed
        readonly NetworkVariable<ulong> driver = new NetworkVariable<ulong>(Nobody); // the client driving this car
        readonly NetworkVariable<uint> build = new NetworkVariable<uint>(); // CarBuild.packed
        readonly NetworkVariable<byte> rocketState = new NetworkVariable<byte>(); // RocketState.packed
        readonly NetworkVariable<byte> hornState = new NetworkVariable<byte>(); // HornState.packed
        readonly NetworkVariable<bool> winchOut = new NetworkVariable<bool>();
        readonly NetworkVariable<Vector3> winchHook = new NetworkVariable<Vector3>();

        CarController car;
        CarLights lights;
        CarRadio radio;
        TowRope rope;
        CarHaptics haptics;
        CarBoarding boarding;
        CarFitter fitter;
        RocketMisfire rocket;
        Winch winch;
        CarHorn horn;
        CarReadings readings;

        const ulong Nobody = ulong.MaxValue;
        /// <summary>Every player's own car on this machine, by client.</summary>
        static readonly Dictionary<ulong, NetworkCar> ofPlayer = new Dictionary<ulong, NetworkCar>();

        /// <summary>The car of the player on this machine.</summary>
        static NetworkCar mine;
        float lastNearby = -10f;

        /// <summary>Set by NetworkWalker while this car's player is out of it.</summary>
        public PlayerWalker OnFoot { get; set; }

        // Owner side: what was last sent.
        CarInputState lastSent;
        float lastSendTime;
        ushort sendSequence;

        // Host side: newest axes received, so a late unreliable packet can't undo a newer one.
        ushort lastReceivedSequence;
        bool receivedAny;
        readonly InputWatch watch = new InputWatch();

        void Awake()
        {
            car = GetComponent<CarController>();
            lights = GetComponent<CarLights>();
            radio = GetComponent<CarRadio>();
            rope = GetComponent<TowRope>();
            haptics = GetComponent<CarHaptics>();
            boarding = GetComponent<CarBoarding>();
            fitter = GetComponent<CarFitter>();
            rocket = GetComponent<RocketMisfire>();
            winch = GetComponent<Winch>();
            horn = GetComponent<CarHorn>();
            readings = CarReadings.Of(car);
        }

        bool IsPlayers => NetworkObject.IsPlayerObject;

        public override void OnNetworkSpawn()
        {
            if (IsPlayers) ofPlayer[OwnerClientId] = this;
            if (IsServer) PlaceBody();
            if (IsServer && IsPlayers) car.Held = true;
            // Fill in state before the spawn goes out, so joiners see damage that already exists
            // (for example the wreck's missing wheel) as already there, not happening now.
            if (IsServer) damage.Value = DamageSync.From(car.damage);
            if (IsServer && IsPlayers) playerColor.Value = (byte)NetSession.ColorOf(OwnerClientId);
            if (IsServer && fitter != null)
            {
                build.Value = fitter.Build.packed;
                fitter.BrokeOff += SendModBrokeOff;
            }

            if (!IsServer)
            {
                car.Simulate = false;
                build.OnValueChanged += OnBuildChanged;
                OnBuildChanged(0, build.Value); // whatever was fitted before we joined
                damage.OnValueChanged += OnDamageChanged;
                ApplyDamage(damage.Value, initial: true);
                towing.OnValueChanged += OnTowChanged;
                towTarget.OnValueChanged += OnTowChanged;
                towToFront.OnValueChanged += OnTowChanged;
                ApplyTowVisual();
                lamps.OnValueChanged += OnLampsChanged;
                if (lights != null) lights.Lit = (Lamps)lamps.Value;
                rocketState.OnValueChanged += OnRocketChanged;
                if (rocket != null) rocket.ShowRemote(new RocketState(rocketState.Value), initial: true);
                hornState.OnValueChanged += OnHornChanged;
                if (horn != null) horn.ShowRemote(new HornState(hornState.Value), initial: true);
            }

            if (paint != null)
            {
                ShowColor(0, playerColor.Value);
                playerColor.OnValueChanged += ShowColor;
                paintJob.OnValueChanged += OnPaintChanged;
                playerLook.OnValueChanged += OnLookChanged;
                if (IsOwner && NetworkObject.IsPlayerObject)
                {
                    paint.Claim();
                    paint.Repainted += SendPaint;
                    SendPaint(paint.Job);
                    paint.Redressed += SendLook;
                    SendLook(paint.Look);
                }
                else
                {
                    paint.Job = new PaintJob(paintJob.Value);
                    paint.Look = new PlayerLook(playerLook.Value);
                }
            }

            // Nobody drives the wreck.
            if (TryGetComponent(out CarDriver seat)) seat.Occupied = IsPlayers;
            if (boarding != null && !IsPlayers) boarding.Wrecked = true;
            if (IsServer) driver.Value = DriverNow;
            if (boarding != null && IsServer)
            {
                boarding.GotOut += SpawnWalker;
                boarding.Remove = w => w.GetComponent<NetworkObject>().Despawn();
            }

            // Crashes and the rope happen on the host. Send their rumble to the player driving.
            if (haptics != null && IsServer && IsPlayers) haptics.ForwardToDriver = SendHapticPulse;

            if (IsOwner && NetworkObject.IsPlayerObject)
            {
                mine = this;
                if (radio != null) radio.Transmit = SendVoice;
                FollowDriven();
            }
            ShowDriver();
        }

        /// <summary>
        /// Netcode makes a player's car at the prefab's position, the world origin, and then moves its transform to
        /// the spawn point. The origin is far under the trail, so make sure the physics body has moved too.
        /// </summary>
        void PlaceBody()
        {
            Vector3 bodyWas = car.Body.position;
            car.Body.position = transform.position;
            car.Body.rotation = transform.rotation;
            Physics.SyncTransforms();
            // From just under the car's own colliders.
            bool ground = Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore);
            string report = $"{name} spawned at {transform.position}, body was at {bodyWas}, ground: {(ground ? $"{hit.collider.name} at {hit.point}" : "NONE")}";
            if (ground) Debug.Log(report, this);
            else Debug.LogError(report, this);
        }

        public override void OnNetworkDespawn()
        {
            damage.OnValueChanged -= OnDamageChanged;
            build.OnValueChanged -= OnBuildChanged;
            towing.OnValueChanged -= OnTowChanged;
            towTarget.OnValueChanged -= OnTowChanged;
            towToFront.OnValueChanged -= OnTowChanged;
            lamps.OnValueChanged -= OnLampsChanged;
            rocketState.OnValueChanged -= OnRocketChanged;
            hornState.OnValueChanged -= OnHornChanged;
            if (fitter != null) fitter.BrokeOff -= SendModBrokeOff;
            paintJob.OnValueChanged -= OnPaintChanged;
            playerColor.OnValueChanged -= ShowColor;
            playerLook.OnValueChanged -= OnLookChanged;
            if (paint != null)
            {
                paint.Repainted -= SendPaint;
                paint.Redressed -= SendLook;
            }
            if (boarding != null) boarding.GotOut -= SpawnWalker;
            if (radio != null) radio.Transmit = null;
            if (mine == this) mine = null;
            if (ofPlayer.TryGetValue(OwnerClientId, out var its) && its == this) ofPlayer.Remove(OwnerClientId);
            if (IsPlayers) ProximitySpeaker.Forget(OwnerClientId);
        }

        void OnLampsChanged(byte previous, byte current)
        {
            if (lights != null) lights.Lit = (Lamps)current;
        }

        /// <summary>Clients fit the same build so that the car looks right. The host does the driving.</summary>
        void OnBuildChanged(uint previous, uint current)
        {
            if (fitter != null) fitter.Build = new CarBuild(current);
        }

        void OnRocketChanged(byte previous, byte current)
        {
            if (rocket != null) rocket.ShowRemote(new RocketState(current), initial: false);
        }

        void OnHornChanged(byte previous, byte current)
        {
            if (horn != null) horn.ShowRemote(new HornState(current), initial: false);
        }

        void SendModBrokeOff(ModKind kind) => ModBrokeOffRpc((byte)kind);

        // The build says the mod is gone. This says it broke off just now, rather than being taken off at the garage.
        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        void ModBrokeOffRpc(byte kind)
        {
            if (fitter != null) fitter.ThrowOff((ModKind)kind);
        }

        /// <summary>Host side: the client driving this car.</summary>
        ulong DriverNow => IsPlayers && boarding != null && boarding.Driver != null && boarding.Driver.TryGetComponent(out NetworkCar theirs) && theirs.IsSpawned
            ? theirs.OwnerClientId : Nobody;

        /// <summary>
        /// Clients put whoever the host says in the seat. Checked every frame rather than on change, because the
        /// driver's own car may not have arrived here yet.
        /// </summary>
        void ShowDriver()
        {
            if (IsPlayers && boarding != null && !IsServer)
            {
                CarBoarding who = ofPlayer.TryGetValue(driver.Value, out var theirs) && theirs != null ? theirs.boarding : null;
                if (who != boarding.Driver && (who != null || driver.Value == Nobody)) boarding.SetDriver(who);
                else if (who == null && !car.Driverless && driver.Value == Nobody) boarding.SetDriver(null); // they left, and took their car
            }
            if (haptics != null) haptics.locallyDriven = IsPlayers && mine != null && (boarding != null ? boarding.Driver == mine.boarding : mine == this);
        }

        /// <summary>The car this player is driving, or null while they are on foot.</summary>
        public CarController Driven => boarding == null ? car : boarding.Driving != null ? boarding.Driving.Car : null;

        /// <summary>Has the camera watch the car we are driving. On foot it stays, and LocalWalkerInput borrows it.</summary>
        void FollowDriven()
        {
            var cam = FollowCamera.Current;
            if (cam != null && Driven != null && cam.target != Driven.Body) cam.SetTarget(Driven.Body);
        }

        void SpawnWalker(PlayerWalker walker)
        {
            walker.GetComponent<NetworkWalker>().CarBeforeSpawn = NetworkObject;
            walker.GetComponent<NetworkObject>().SpawnWithOwnership(OwnerClientId, destroyWithScene: true);
        }

        void ShowColor(byte previous, byte current)
        {
            if (paint != null) paint.Color = IsPlayers && playerColors.Length > 0 ? playerColors[current % playerColors.Length] : unownedColor;
        }

        /// <summary>Host only: gives every player's car the colour they have now, which a saved run may have changed.</summary>
        public static void RefreshColors()
        {
            foreach (var pair in ofPlayer) if (pair.Value != null && pair.Value.IsSpawned) pair.Value.playerColor.Value = (byte)NetSession.ColorOf(pair.Key);
        }

        void OnPaintChanged(ulong previous, ulong current)
        {
            // The owner already shows its latest choice, and an older one may still be on its way back.
            if (paint != null && !paint.IsMine) paint.Job = new PaintJob(current);
        }

        void SendPaint(PaintJob job)
        {
            if (IsServer) paintJob.Value = job.packed;
            else SubmitPaintRpc(job.packed);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitPaintRpc(ulong packed) => paintJob.Value = new PaintJob(packed).Checked().packed;

        void OnLookChanged(ulong previous, ulong current)
        {
            if (paint != null && !paint.IsMine) paint.Look = new PlayerLook(current);
        }

        void SendLook(PlayerLook look)
        {
            if (IsServer) playerLook.Value = look.packed;
            else SubmitLookRpc(look.packed);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitLookRpc(ulong packed) => playerLook.Value = new PlayerLook(packed).Checked().packed;

        void OnTowChanged<T>(T previous, T current) => ApplyTowVisual();

        void Update()
        {
            if (!IsSpawned) return;
            ShowDriver();
            // Only a player's own car: the host also owns the unowned wreck, and must not drive it.
            if (IsOwner && IsPlayers)
            {
                FollowDriven();
                SendInput();
            }
            if (IsServer && !IsOwner && watch.WentQuiet(Time.unscaledTime)) LetGo();
            if (!IsServer) car.CurrentSteer = steer.Value / 127f;
            if (!IsServer) readings.ShowRemote(pedal.Value / 127f);
            if (!IsServer && winch != null) winch.ShowRemote(winchOut.Value, winchHook.Value);
            // The towed car may not have spawned here yet when the rope state arrived.
            if (!IsServer && towing.Value && rope != null && !rope.IsAttached) ApplyTowVisual();
            UpdateVoice();
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;

            // Setting a NetworkVariable to an equal value sends nothing, so this is cheap.
            damage.Value = DamageSync.From(car.damage);
            if (lights != null) lamps.Value = (byte)lights.Lit;
            driver.Value = DriverNow;
            if (fitter != null) build.Value = fitter.Build.packed;
            if (rocket != null) rocketState.Value = rocket.State.packed;
            if (horn != null) hornState.Value = horn.State.packed;
            if (winch != null)
            {
                winchOut.Value = winch.IsOut;
                winchHook.Value = winch.Hook;
            }
            steer.Value = (sbyte)Mathf.RoundToInt(Mathf.Clamp(car.CurrentSteer, -1f, 1f) * 127f);
            pedal.Value = (sbyte)Mathf.RoundToInt(Mathf.Clamp(car.Input.throttle, -1f, 1f) * 127f);
            bool tied = rope != null && rope.IsAttached && rope.Towed != null && rope.Towed.TryGetComponent(out NetworkObject towed) && towed.IsSpawned;
            towing.Value = tied;
            if (tied)
            {
                towTarget.Value = rope.Towed.GetComponent<NetworkObject>();
                towToFront.Value = rope.TowedHitch == rope.Towed.frontHitch;
            }
        }

        // ---------- Input: owner to host ----------

        void SendInput()
        {
            if (Driven == null) // the NetworkWalker has the controls
            {
                if (radio != null) radio.Control(DriverControls.TalkHeld, onFoot: !HasCb);
                return;
            }
            CarInputState s = DriverControls.Read();
            if (radio != null) radio.Control(s.talk, onFoot: false);

            if (IsServer)
            {
                Driven.SetInput(s); // the host drives directly, no round trip
                return;
            }

            if (s.towPressed || s.resetPressed || s.lightsPressed || s.usePressed) SubmitButtonsRpc(s.towPressed, s.resetPressed, s.lightsPressed, s.usePressed);

            bool changed = s.throttle != lastSent.throttle || s.steer != lastSent.steer || s.handbrake != lastSent.handbrake || s.horn != lastSent.horn;
            if (InputWatch.ShouldSend(changed, Time.unscaledTime - lastSendTime)) // a change that has to wait still counts as one next frame
            {
                SubmitAxesRpc(++sendSequence, s.throttle, s.steer, (byte)((s.handbrake ? HandbrakeHeld : 0) | (s.horn ? HornHeld : 0) | (s.keySteering ? KeySteering : 0)));
                lastSent = s;
                lastSendTime = Time.unscaledTime;
            }
        }

        const byte HandbrakeHeld = 1, HornHeld = 2, KeySteering = 4;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        void SubmitAxesRpc(ushort sequence, float throttle, float steer, byte held)
        {
            // Drop packets older than the newest one seen (with wrap-around).
            if (receivedAny && (short)(sequence - lastReceivedSequence) <= 0) return;
            receivedAny = true;
            lastReceivedSequence = sequence;
            watch.Heard(Time.unscaledTime);

            if (Driven == null) return; // sent just before they got out
            Driven.SetInput(new CarInputState
            {
                throttle = Sanitize(throttle),
                steer = Sanitize(steer),
                handbrake = (held & HandbrakeHeld) != 0,
                horn = (held & HornHeld) != 0, keySteering = (held & KeySteering) != 0,
            });
        }

        /// <summary>
        /// Host side: this player's messages have stopped. As if they had let go of the pedals and the wheel, so the car
        /// coasts. Braking for them would spin a fast car, or drag on whoever is towing it, over a hiccup in the network. A
        /// handbrake they were holding stays on, or a car held on a slope would roll away. Their next message undoes it.
        /// </summary>
        void LetGo()
        {
            if (Driven != null) Driven.SetInput(new CarInputState { handbrake = Driven.Input.handbrake });
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitButtonsRpc(bool tow, bool reset, bool toggleLights, bool use)
        {
            if (Driven == null) return;
            CarInputState s = Driven.Input;
            s.towPressed = tow;
            s.resetPressed = reset;
            s.lightsPressed = toggleLights;
            s.usePressed = use;
            Driven.SetInput(s);
        }

        // ---------- Voice: speaker to host to whoever can hear ----------

        void SendVoice(ushort sequence, bool keyed, byte[] packet)
        {
            if (!IsSpawned) return;
            if (IsServer) RouteVoice(sequence, keyed, packet);
            else SubmitVoiceRpc(sequence, keyed, packet);
        }

        readonly VoiceLimit voiceLimit = new VoiceLimit(); // host only

        // Unreliable: voice that arrives late is no use.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        void SubmitVoiceRpc(ushort sequence, bool keyed, byte[] packet)
        {
            if (packet != null && packet.Length == RadioCodec.PacketBytes && voiceLimit.Allows(Time.unscaledTimeAsDouble)) RouteVoice(sequence, keyed, packet);
        }

        /// <summary>Host only. Each other player gets it over their CB, from nearby, or not at all.</summary>
        void RouteVoice(ushort sequence, bool keyed, byte[] packet)
        {
            foreach (var other in CarController.All)
            {
                if (other == car || !other.TryGetComponent(out NetworkCar listener) || !listener.IsSpawned || !listener.NetworkObject.IsPlayerObject) continue;
                VoiceRoute route = VoiceRules.Route(keyed, !HasCb, !listener.HasCb,
                    Vector3.Distance(VoicePoint, listener.VoicePoint), VoiceRules.Config, IsInCarWith(listener));
                if (route != VoiceRoute.None)
                    HearVoiceRpc(sequence, (byte)route, keyed && HasCb, packet, RpcTarget.Single(listener.OwnerClientId, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server, Delivery = RpcDelivery.Unreliable)]
        void HearVoiceRpc(ushort sequence, byte route, bool onCb, byte[] packet, RpcParams rpc)
        {
            if (radio == null) return;
            float gain = NetworkRun.VoiceGain(OwnerClientId); // muted or turned down on this machine
            if (gain <= 0f) return;
            if (route == (byte)VoiceRoute.Radio)
            {
                radio.Receive(OwnerClientId, sequence, packet, gain);
                return;
            }
            lastNearby = Time.unscaledTime;
            PlaceVoice();
            ProximitySpeaker.Instance.mixer.Push(OwnerClientId, sequence, packet, gain);
            radio.Overhear(onCb);
        }

        /// <summary>This player while out of the driver's seat, or null.</summary>
        PlayerWalker Walking => OnFoot != null || boarding == null ? OnFoot : boarding.Walker;
        /// <summary>Their place on someone's car as a passenger, or null.</summary>
        CarSeat RidingSeat => Driven == null && Walking != null && Walking.Mount is CarSeat seat && seat != null ? seat : null;
        /// <summary>They are inside a car, driving or not, so the talk button keys its CB.</summary>
        bool HasCb => Driven != null || RidingSeat is CarSeat seat && !seat.OnRoof;
        /// <summary>The car they are in or on, driving or not, or null while they are on foot.</summary>
        public CarController Aboard => Driven != null ? Driven : RidingSeat is CarSeat seat ? seat.Boarding.Car : null;
        bool IsInCarWith(NetworkCar other) => Aboard != null && Aboard == other.Aboard;

        /// <summary>This player's mouth: theirs on foot, or else their place in or on the car they are in.</summary>
        public Vector3 VoicePoint
        {
            get
            {
                // From the seat, as someone just sat down or teleported may still be on their way there here.
                if (RidingSeat is CarSeat seat) return seat.Saddle.position + Vector3.up * 0.64f;
                PlayerWalker walker = Walking;
                if (Driven == null && walker != null) return walker.Focus;
                return (Driven != null ? Driven : car).transform.position + Vector3.up * 1.3f;
            }
        }

        /// <summary>Keeps a nearby voice coming from where they are. Distance is from our player, direction from the camera, or from where our ears stayed while it watches someone.</summary>
        void PlaceVoice()
        {
            Transform ears = Ears.At;
            if (mine == null || ears == null) return;
            Vector3 at = VoicePoint;
            Vector3 seen = ears.InverseTransformPoint(at);
            VoiceRules.Stereo(VoiceRules.Loudness(Vector3.Distance(at, mine.VoicePoint), VoiceRules.Config), seen.x, seen.z,
                out float left, out float right);
            ProximitySpeaker.Instance.mixer.Place(OwnerClientId, left, right, IsInCarWith(mine));
        }

        void UpdateVoice()
        {
            if (radio == null || !NetworkObject.IsPlayerObject) return;
            if (OnFoot != null) OnFoot.Talking = radio.IsSpeaking;
            // A little past the last packet, while what's buffered plays out.
            if (Time.unscaledTime - lastNearby < 1f) PlaceVoice();
        }

        void SendHapticPulse(float low, float high, float seconds)
        {
            if (DriverNow == Nobody) return;
            HapticPulseRpc((byte)(Mathf.Clamp01(low) * 255f), (byte)(Mathf.Clamp01(high) * 255f), (byte)Mathf.Clamp(seconds * 100f, 1f, 255f),
                RpcTarget.Single(DriverNow, RpcTargetUse.Temp));
        }

        // Unreliable: a lost rumble isn't worth resending late.
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server, Delivery = RpcDelivery.Unreliable)]
        void HapticPulseRpc(byte low, byte high, byte centiseconds, RpcParams rpc)
        {
            if (haptics != null) haptics.PulseLocal(low / 255f, high / 255f, centiseconds / 100f);
        }

        static float Sanitize(float v) => float.IsNaN(v) ? 0f : Mathf.Clamp(v, -1f, 1f);

        // ---------- State: host to clients ----------

        // A player who rejoins gets a new car, which is given its old damage a moment after it appears.
        void OnDamageChanged(DamageSync previous, DamageSync current) => ApplyDamage(current, initial: current.restores != previous.restores);

        void ApplyDamage(DamageSync s, bool initial)
        {
            var d = car.damage;
            d.EnsureArrays();
            d.axleBend = s.axleBend;
            d.steeringJam = s.steeringJam;
            d.brakeFade = s.brakeFade;
            d.wheelLoose[0] = s.loose0;
            d.wheelLoose[1] = s.loose1;
            d.wheelLoose[2] = s.loose2;
            d.wheelLoose[3] = s.loose3;
            d.windshield = s.windshield;
            // The same for doors as for wheels below: gone before we joined, or torn off just now.
            var torn = (CarPanels)s.tornPanels;
            if (initial) d.tornPanels = torn;
            d.tornPanels &= torn;
            if (TryGetComponent(out CarDamage crash)) crash.TearOff(torn);
            d.loosePanels = (CarPanels)s.loosePanels;

            for (int i = 0; i < CarDamageState.WheelCount; i++)
            {
                bool gone = (s.detachedMask & (1 << i)) != 0;
                if (!gone) d.wheelDetached[i] = false; // repaired
                if (!gone || car.IsDetached(i)) continue;
                // Gone before we joined: just hide it. Gone just now: let it fly off.
                if (initial) car.HideWheel(i);
                else car.DetachWheel(i);
            }
        }

        void ApplyTowVisual()
        {
            if (rope == null) return;
            if (towing.Value && towTarget.Value.TryGet(out NetworkObject target) && target.TryGetComponent(out CarController other))
                rope.ShowRemote(other, towToFront.Value ? other.frontHitch : other.rearHitch);
            else
                rope.ShowRemote(null, null);
        }

        // ---------- Getting unstuck: see NetworkRun.Unstuck.cs ----------

        /// <summary>Asks the host to put this machine's player back on the trail, with the car they drive or on foot. NetworkRun.Unstuck has the answer.</summary>
        public static void AskToBeUnstuck()
        {
            if (mine != null && mine.IsSpawned) mine.SubmitUnstuckRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitUnstuckRpc() => NetworkRun.Unstick(OwnerClientId);
    }
}
