using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Replay;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using Downhill.World;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Records the run's crashes on the host, and once the run is over sends everyone the best one, so they all see the
    /// same. Someone who joins at that point gets it too. Sits beside NetworkRun. Only reads the cars. RunScreens shows
    /// the clip.
    /// </summary>
    [RequireComponent(typeof(NetworkRun), typeof(NetworkMountain))]
    public class NetworkCrashReplay : NetworkBehaviour
    {
        public class ClipSync : INetworkSerializable, IEquatable<ClipSync>
        {
            /// <summary>From ReplayCodec, at most about 12 kB. Empty when there is none.</summary>
            public byte[] clip = new byte[0];

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter => s.SerializeValue(ref clip);

            public bool Equals(ClipSync o) => o != null && clip.AsSpan().SequenceEqual(o.clip);
            public override bool Equals(object obj) => Equals(obj as ClipSync);
            public override int GetHashCode() => clip.Length;
        }

        public static readonly ReplayConfig Config = new ReplayConfig();

        readonly NetworkVariable<ClipSync> best = new NetworkVariable<ClipSync>(new ClipSync());

        /// <summary>The best crash of the run that has just ended, or null. The same on every machine.</summary>
        public CrashClip Clip { get; private set; }

        NetworkRun run;
        NetworkMountain mountain;

        // Host only.
        CrashRecorder recorder;
        readonly Dictionary<CarController, Action<float>> watched = new Dictionary<CarController, Action<float>>();
        TeamRun recording;
        float untilNext;
        bool idle = true;

        public override void OnNetworkSpawn()
        {
            run = GetComponent<NetworkRun>();
            mountain = GetComponent<NetworkMountain>();
            if (IsServer) recorder = new CrashRecorder(Config);
            best.OnValueChanged += OnBest;
            OnBest(null, best.Value);
        }

        public override void OnNetworkDespawn()
        {
            best.OnValueChanged -= OnBest;
            foreach (var car in watched.Keys.ToList()) Unwatch(car);
            recorder = null;
            Clip = null;
        }

        void OnBest(ClipSync before, ClipSync now) => Clip = ReplayCodec.Read(now.clip);

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || recorder == null) return;
            if (run.Run != recording)
            {
                recording = run.Run;
                recorder.Clear();
                if (best.Value.clip.Length > 0) best.Value = new ClipSync();
            }
            if (recording == null) return;

            // The crash that ends the run is often the best, so what has begun is seen through.
            if (run.DrivingDown || recorder.Busy && mountain.Layout != null) Record();
            else
            {
                if (!idle) recorder.Forget();
                idle = true;
                if (recording.state.IsOver && best.Value.clip.Length == 0 && recorder.Best != null) best.Value = new ClipSync { clip = ReplayCodec.Write(recorder.Best) };
            }
        }

        void Record()
        {
            idle = false;
            untilNext -= Time.fixedDeltaTime;
            if (untilNext > 0f) return;
            untilNext += 1f / Config.samplesPerSecond;

            recorder.Move(mountain.Layout.Seed, mountain.Layout.MountainNumber);
            foreach (var car in CarController.All) if (!watched.ContainsKey(car)) Watch(car);
            recorder.Begin();
            var space = mountain.Space;
            foreach (var car in CarController.All) recorder.Add(Sample(car, space));
            foreach (var part in LoosePart.All)
            {
                if (part.Gone || part.From == null || part.Look == null) continue;
                recorder.Add(new PartSample { part = part, car = part.From, kind = (byte)part.kind, index = (byte)part.index, pose = In(space, part.Look) });
            }
            var life = MountainLife.Current;
            if (life != null)
            {
                // After the parts, which matter more if there isn't room for all.
                foreach (var (number, rock) in life.RocksOut())
                    if (number <= byte.MaxValue) recorder.Add(new PartSample { part = rock, kind = ReplayPart.Rock, index = (byte)number, pose = In(space, rock) });
                if (life.TruckOut is LoggingTruck truck)
                {
                    Vector3 at = space.InverseTransformPoint(truck.Position);
                    recorder.AddTruck((float)truck.Station, new System.Numerics.Vector3(at.x, at.y, at.z));
                }
            }
            recorder.End();
        }

        CarSample Sample(CarController car, Transform space)
        {
            var d = car.damage;
            d.EnsureArrays();
            byte state = 0;
            for (int i = 0; i < CarDamageState.WheelCount; i++) if (d.wheelDetached[i]) state |= (byte)(1 << i);
            if (!car.Driverless) state |= ReplayCar.Driven;
            // A car on its roof has no wheels on the ground either.
            if (car.GroundedWheelCount == 0 && car.transform.up.y > 0f && car.Velocity.magnitude > 4f) state |= ReplayCar.InAir;

            car.TryGetComponent(out CarPaint paint);
            var driver = car.TryGetComponent(out CarBoarding boarding) && boarding.Driver != null && boarding.Driver.TryGetComponent(out CarPaint theirs) ? theirs : paint;
            var build = car.TryGetComponent(out CarFitter fitter) ? fitter.Build : default;
            var held = car.TryGetComponent(out CarAnimator animator) ? animator.HeldShut : CarPanels.None;
            return new CarSample
            {
                car = car, pose = In(space, car.transform), speed = car.Velocity.magnitude, state = state,
                player = car.TryGetComponent(out NetworkObject o) && o.IsPlayerObject ? run.Roster.PlayerOf(o.OwnerClientId) : -1,
                paint = paint != null ? paint.Job.packed : 0, color = paint != null ? Rgb(paint.Color) : 0,
                look = driver != null ? driver.Look.packed : 0, driverColor = driver != null ? Rgb(driver.Color) : 0,
                build = build.packed, body = build.Loaner is LoanerBody body ? (int)body : -1,
                loose = (byte)(d.loosePanels & ~held), torn = (byte)d.tornPanels,
            };
        }

        static int Rgb(Color32 c) => c.r << 16 | c.g << 8 | c.b;

        static ReplayPose In(Transform space, Transform thing)
        {
            Vector3 p = space.InverseTransformPoint(thing.position);
            Quaternion q = Quaternion.Inverse(space.rotation) * thing.rotation;
            return new ReplayPose { at = new System.Numerics.Vector3(p.x, p.y, p.z), turn = new System.Numerics.Quaternion(q.x, q.y, q.z, q.w) };
        }

        void Watch(CarController car)
        {
            foreach (var gone in watched.Keys.Where(c => c == null).ToList()) watched.Remove(gone);
            Action<float> onImpact = change => { if (!idle) recorder?.Hit(car, change); };
            watched[car] = onImpact;
            if (car.TryGetComponent(out CarDamage damage)) damage.Impact += onImpact;
        }

        void Unwatch(CarController car)
        {
            if (car != null && car.TryGetComponent(out CarDamage damage)) damage.Impact -= watched[car];
            watched.Remove(car);
        }
    }
}
