using System.Collections.Generic;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Rules.Garage;
using Downhill.World;
using UnityEngine;

namespace Downhill.Replay
{
    /// <summary>
    /// Copies how something looks and nothing else: new objects with only meshes and joints. There are no colliders,
    /// bodies, scripts or network objects to leave out, so a ghost can't touch the game.
    /// </summary>
    static class Ghost
    {
        /// <param name="copies">Filled with the copy of each part, by its original. Can be null.</param>
        public static Transform Copy(Transform from, Transform parent, Dictionary<Transform, Transform> copies = null, Transform leaveOut = null)
        {
            var to = new GameObject(from.name).transform;
            to.SetParent(parent, false);
            to.localPosition = from.localPosition;
            to.localRotation = from.localRotation;
            to.localScale = from.localScale;
            to.gameObject.SetActive(from.gameObject.activeSelf);
            if (copies != null) copies[from] = to;

            if (from.TryGetComponent(out MeshFilter mesh) && from.TryGetComponent(out MeshRenderer look) && look.enabled)
            {
                to.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var copy = to.gameObject.AddComponent<MeshRenderer>();
                copy.sharedMaterials = look.sharedMaterials;
                copy.shadowCastingMode = look.shadowCastingMode;
                var block = new MaterialPropertyBlock();
                for (int i = 0; i < copy.sharedMaterials.Length; i++)
                {
                    look.GetPropertyBlock(block, i);
                    if (!block.isEmpty) copy.SetPropertyBlock(block, i);
                }
            }
            if (from.TryGetComponent(out ModelJoint joint))
            {
                var copy = to.gameObject.AddComponent<ModelJoint>();
                (to.localPosition, to.localRotation) = (joint.RestPosition, joint.RestRotation);
                copy.CaptureRest();
                copy.axes = (ModelJoint.Axis[])joint.axes.Clone();
                if (copy.axes.Length > 0) copy.Set(copy.axes[0].value);
            }
            foreach (Transform child in from) if (child != leaveOut) Copy(child, to, copies, leaveOut);
            return to;
        }
    }

    /// <summary>The logging truck in a replay, laid along the trail the way LoggingTruck does.</summary>
    sealed class GhostTruck
    {
        readonly ReplayTruck truck;
        readonly TruckRoute route;
        readonly System.Func<double, double, Vector3> ground;
        readonly Transform tractor, trailer;
        readonly List<ModelJoint> axles = new List<ModelJoint>();

        /// <param name="ground">The place at an x and z of the mountain, in the parent's space.</param>
        public GhostTruck(ReplayTruck truck, TruckRoute route, MountainCatalogue catalogue, Transform parent, System.Func<double, double, Vector3> ground)
        {
            (this.truck, this.route, this.ground) = (truck, route, ground);
            tractor = Half(catalogue.truck, parent);
            trailer = Half(catalogue.trailer, parent);
        }

        Transform Half(GameObject model, Transform parent)
        {
            var half = new GameObject("Ghost truck").transform;
            half.SetParent(parent, false);
            if (model == null) return half;
            LoggingTruck.LightUp(Ghost.Copy(model.transform, half).gameObject);
            foreach (var joint in half.GetComponentsInChildren<ModelJoint>(true)) if (joint.name.StartsWith(LoggingTruck.Axle)) axles.Add(joint);
            return half;
        }

        public void Pose(float frame)
        {
            bool here = truck.TryStation(frame, out float station);
            foreach (var half in new[] { tractor, trailer }) if (half.gameObject.activeSelf != here) half.gameObject.SetActive(here);
            if (!here) return;
            Lay(tractor, station, station + TruckRoute.RearAxle);
            Lay(trailer, station + TruckRoute.RearAxle, station + TruckRoute.TrailerAxle);
            foreach (var axle in axles) axle.Set(-station / LoggingTruck.WheelRadius * Mathf.Rad2Deg); // it drives up the trail
        }

        void Lay(Transform half, double front, double back)
        {
            var (f, b) = (route.PointAt(front), route.PointAt(back));
            Vector3 from = ground(f.X, f.Z), to = ground(b.X, b.Z);
            half.localPosition = (from + to) / 2f;
            half.localRotation = Quaternion.LookRotation(from - to, Vector3.up);
        }
    }

    /// <summary>A car in a replay. Made from the car prefab and what the clip says, so its player may have left long ago.</summary>
    sealed class GhostCar
    {
        const float LooseSway = 0.075f; // swings in each of the clip's frames

        public readonly Transform Root;

        readonly ReplayCar car;
        readonly CarFitter prefab;
        readonly CarController numbers;
        readonly Dictionary<Transform, Transform> parts = new Dictionary<Transform, Transform>();
        readonly BodyStretch stretch;
        readonly Transform[] wheels = new Transform[4];
        readonly Vector3[] mounts = new Vector3[4];
        readonly float[] spin = new float[4];
        readonly List<(CarPanels flag, ModelJoint joint)> panels = new List<(CarPanels, ModelJoint)>();
        readonly PlayerAnimator driver;
        Transform steering, pedals;
        CarBuild build;
        float grip, radius, rest;
        Vector3 last;
        bool shown;

        public GhostCar(GameObject carPrefab, ReplayCar car, Transform parent)
        {
            this.car = car;
            prefab = carPrefab.GetComponent<CarFitter>();
            numbers = carPrefab.GetComponent<CarController>();
            Transform seated = carPrefab.TryGetComponent(out CarDriver seat) && seat.driver != null ? seat.driver.transform : null;
            Root = Ghost.Copy(carPrefab.transform, parent, parts, seated);
            Root.name = "Ghost car";
            Root.localScale = Vector3.one;
            Root.gameObject.SetActive(false);

            var leaveOut = new HashSet<Transform>();
            if (carPrefab.TryGetComponent(out CarBody body)) foreach (var loaner in body.loaners) if (loaner != null) leaveOut.Add(parts[loaner.transform]);
            for (int i = 0; i < wheels.Length; i++)
            {
                if (numbers.wheels[i].visual == null) continue;
                wheels[i] = parts[numbers.wheels[i].visual];
                leaveOut.Add(wheels[i]);
            }
            stretch = new BodyStretch(Root, leaveOut);
            foreach (var joint in Root.GetComponentsInChildren<ModelJoint>(true))
            {
                int panel = System.Array.IndexOf(PanelNames, joint.name);
                if (panel >= 0 && joint.axes.Length > 0) panels.Add(((CarPanels)(1 << panel), joint));
            }
            if (seated != null)
            {
                // The one thing with a script: it only moves its own joints.
                driver = Object.Instantiate(seated.gameObject, Root, false).GetComponent<PlayerAnimator>();
                foreach (var c in driver.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            }

            Fit(new CarBuild(car.build));
            var paint = Root.gameObject.AddComponent<CarPaint>(); // colours whatever is below it
            paint.Color = CarPaint.FromRgb(car.color);
            paint.Job = new PaintJob(car.paint);
            if (driver != null) driver.Dress(new PlayerLook(car.look).Checked(), CarPaint.FromRgb(car.driverColor));
        }

        // In the order of CarPanels' bits.
        static readonly string[] PanelNames = { "Door_L", "Door_R", "Bonnet", "Boot", "Bumper_F", "Bumper_R" };

        /// <summary>What CarFitter does, as far as it can be seen.</summary>
        void Fit(CarBuild to)
        {
            build = to.Checked(CarFitter.Config);
            var stock = new CarBuildStats { wheelbase = numbers.wheels[0].localPosition.z - numbers.wheels[2].localPosition.z, wheelRadius = numbers.wheelRadius };
            CarTuning.Read(numbers).WriteTo(stock);
            var stats = CarFitter.Config.Stats(build, stock);
            (radius, rest) = (stats.wheelRadius, stats.restLength);
            var shape = BodyShape.Of(build);
            grip = shape.grip;
            var map = build.Loaner != null ? default : new StretchMap(numbers.wheels[0].localPosition.z, numbers.wheels[2].localPosition.z, stats.wheelbase / stock.wheelbase, prefab.behindDoors);
            for (int i = 0; i < mounts.Length; i++)
            {
                mounts[i] = numbers.wheels[i].localPosition;
                mounts[i].z = build.Loaner == null ? map.Map(mounts[i].z) : i < 2 ? shape.axle : -shape.axle;
            }
            stretch.Apply(map);

            if (prefab.TryGetComponent(out CarBody body))
            {
                foreach (var part in body.own) Show(part, build.Loaner == null);
                for (int i = 0; i < body.loaners.Length; i++) Show(body.loaners[i], build.Loaner == (LoanerBody)i);
            }
            foreach (var m in prefab.modModels) Show(m.model, build.Has(m.kind));
            foreach (var wheel in prefab.stockWheels) Show(wheel, !build.Has(ModKind.BigTires));

            Transform seat = steering = pedals = null;
            foreach (var t in InUse())
            {
                if (t.name == "DriverSeat") seat = t;
                else if (t.name == "SteeringWheel") steering = t;
                else if (t.name == "Pedals") pedals = t;
            }
            if (driver == null) return;
            driver.Seat = seat;
            if (seat == null || steering == null || pedals == null) driver.gameObject.SetActive(false);
        }

        void Show(GameObject original, bool on)
        {
            if (original != null && parts.TryGetValue(original.transform, out var copy)) copy.gameObject.SetActive(on);
        }

        /// <summary>Parts that aren't on a body or mod it doesn't have.</summary>
        IEnumerable<Transform> InUse()
        {
            var open = new Stack<Transform>();
            open.Push(Root);
            while (open.Count > 0)
            {
                foreach (Transform child in open.Pop())
                {
                    if (!child.gameObject.activeSelf || driver != null && child == driver.transform) continue;
                    open.Push(child);
                    yield return child;
                }
            }
        }

        /// <summary>A copy of a part that came off it, in the space CrashRecorder's poses are in. Null if the car never had it.</summary>
        public Transform CopyPart(PartKind kind, int index, Transform parent)
        {
            var from = LoosePart.Find(prefab.gameObject, kind, index);
            if (from.Count == 0) return null;
            var holder = new GameObject("Ghost part").transform;
            holder.SetParent(parent, false);
            holder.gameObject.SetActive(false);
            foreach (var original in from)
            {
                if (!parts.TryGetValue(original.transform, out var part)) continue;
                Transform frame = kind == PartKind.Mod ? Root : part;
                var copy = Ghost.Copy(part, holder);
                Quaternion unturn = Quaternion.Inverse(frame.rotation);
                copy.localPosition = unturn * (part.position - frame.position);
                copy.localRotation = unturn * part.rotation;
                copy.gameObject.SetActive(true);
            }
            return holder;
        }

        /// <param name="frame">Of the clip.</param>
        /// <param name="groundAt">Height of the ground, in the same space as Root's parent.</param>
        public void Pose(float frame, System.Func<Vector3, float> groundAt)
        {
            bool here = car.TryPose(frame, out var pose);
            if (Root.gameObject.activeSelf != here) Root.gameObject.SetActive(here);
            if (!here) { shown = false; return; }
            int i = Mathf.Clamp(Mathf.FloorToInt(frame) - car.first, 0, car.state.Length - 1);
            if (new CarBuild(car.BuildAt(i)).Checked(CarFitter.Config) is var now && !now.Equals(build)) Fit(now);

            Root.localPosition = new Vector3(pose.at.X, pose.at.Y, pose.at.Z);
            Root.localRotation = new Quaternion(pose.turn.X, pose.turn.Y, pose.turn.Z, pose.turn.W);
            float rolled = shown ? Vector3.Dot(Root.localPosition - last, Root.localRotation * Vector3.forward) : 0f;
            last = Root.localPosition;
            shown = true;

            byte state = car.state[i];
            for (int w = 0; w < wheels.Length; w++)
            {
                if (wheels[w] == null) continue;
                bool on = (state & 1 << w) == 0;
                if (wheels[w].gameObject.activeSelf != on) wheels[w].gameObject.SetActive(on);
                Vector3 mount = Root.localPosition + Root.localRotation * mounts[w];
                float upright = (Root.localRotation * Vector3.up).y;
                float drop = upright > 0.3f ? Mathf.Clamp((mount.y - groundAt(mount)) / upright - radius, 0f, rest) : rest;
                spin[w] = Mathf.Repeat(spin[w] + rolled / radius * Mathf.Rad2Deg, 360f);
                wheels[w].localPosition = mounts[w] - Vector3.up * drop;
                wheels[w].localRotation = Quaternion.Euler(spin[w], 0f, 0f);
            }
            foreach (var (flag, joint) in panels)
            {
                bool gone = (car.torn[i] & (byte)flag) != 0;
                if (joint.gameObject.activeSelf == gone) joint.gameObject.SetActive(!gone);
                float open = (car.loose[i] & (byte)flag) == 0 ? 0f : 0.65f + 0.35f * Mathf.Sin((frame * LooseSway + (int)flag * 0.13f) * 2f * Mathf.PI);
                var axis = joint.axes[0];
                joint.Set(open * (Mathf.Abs(axis.low) > Mathf.Abs(axis.high) ? axis.low : axis.high));
            }
            SeatDriver((state & ReplayCar.Driven) != 0, (state & ReplayCar.InAir) != 0);
        }

        void SeatDriver(bool driven, bool inAir)
        {
            if (driver == null) return;
            driven &= driver.Seat != null && steering != null && pedals != null;
            if (driver.gameObject.activeSelf != driven) driver.gameObject.SetActive(driven);
            if (!driven) return;
            driver.Falling = inAir;
            driver.leftHand = steering.position - Root.right * grip;
            driver.rightHand = steering.position + Root.right * grip;
            Vector3 ankle = pedals.position + Root.up * 0.11f;
            driver.leftFoot = ankle - Root.right * 0.13f;
            driver.rightFoot = ankle + Root.right * 0.13f;
        }
    }
}
