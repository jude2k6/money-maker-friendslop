using System.Collections.Generic;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.World
{
    /// <summary>
    /// The logging truck, laid along the trail by TruckRoute. It can't be pushed: cars bounce off it. One number
    /// places all of it, so the host sends only that. MountainLife runs it.
    /// </summary>
    public class LoggingTruck : MonoBehaviour
    {
        /// <summary>The parts of the models that turn, by the start of their names.</summary>
        public const string Axle = "Axle_";
        public const float WheelRadius = 0.5f;

        MountainLife life;
        TruckRoute route;
        Rigidbody tractor, trailer;
        readonly List<ModelJoint> axles = new List<ModelJoint>();
        AudioSource horn;
        float spin;

        public double Station { get; private set; }

        public static LoggingTruck Make(MountainLife life, MountainCatalogue catalogue, Transform parent, TruckRoute route, bool lights)
        {
            var go = new GameObject("LoggingTruck");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var truck = go.AddComponent<LoggingTruck>();
            truck.life = life;
            truck.route = route;
            truck.tractor = truck.Half(catalogue.truck, "Tractor",
                (new Vector3(0f, 1.2f, 0.15f), new Vector3(2.4f, 1.2f, 5.9f)), (new Vector3(0f, 2.4f, 0.7f), new Vector3(2.2f, 1.3f, 1.5f)));
            truck.trailer = truck.Half(catalogue.trailer, "Trailer",
                (new Vector3(0f, 2.2f, -0.7f), new Vector3(2.3f, 1.9f, 9.8f)), (new Vector3(0f, 0.75f, -3.95f), new Vector3(2.3f, 1f, 2.2f)));
            if (lights) truck.AddBeams();
            truck.horn = life.AddSound(truck.tractor.gameObject, life.Horn, 250f);
            return truck;
        }

        Rigidbody Half(GameObject prefab, string name, params (Vector3 center, Vector3 size)[] boxes)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            foreach (var (center, size) in boxes)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = center;
                box.size = size;
            }
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            if (prefab == null) return body;
            var model = Instantiate(prefab, go.transform);
            foreach (var joint in model.GetComponentsInChildren<ModelJoint>(true)) if (joint.name.StartsWith(Axle)) axles.Add(joint);
            LightUp(model);
            return body;
        }

        /// <summary>Its lamps are always on, so it is seen coming.</summary>
        public static void LightUp(GameObject model)
        {
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                Glow.Set(r, new Color(1.6f, 1.5f, 1.1f), Glow.Headlight);
                Glow.Set(r, new Color(1.2f, 0.08f, 0.05f), Glow.Taillight);
            }
        }

        /// <summary>Where its cab is.</summary>
        public Vector3 Position => tractor.transform.position;

        void AddBeams()
        {
            foreach (var t in tractor.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("LightPoint_")) continue;
                var beam = t.gameObject.AddComponent<Light>();
                beam.type = LightType.Spot;
                beam.range = 60f;
                beam.spotAngle = 60f;
                beam.intensity = 150f; // compare CarLights
                beam.color = new Color(1f, 0.93f, 0.75f);
            }
        }

        /// <summary>Puts it on the trail or takes it away.</summary>
        public void Show(bool there, double station)
        {
            if (gameObject.activeSelf == there) return;
            gameObject.SetActive(there);
            if (!there) return;
            foreach (var body in new[] { tractor, trailer }) body.interpolation = RigidbodyInterpolation.None; // or it would glide there
            Station = station;
            Place(false);
            if (MountainLife.Remote) return;
            foreach (var body in new[] { tractor, trailer }) body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        /// <param name="drive">In a physics tick on the host, so that it pushes what it meets.</param>
        public void MoveTo(double station, bool drive)
        {
            float moved = (float)(Station - station);
            Station = station;
            Place(drive);
            spin += moved / WheelRadius * Mathf.Rad2Deg;
            foreach (var axle in axles) axle.Set(spin);
        }

        public void Honk(bool on) => MountainLife.Play(horn, on, 1f);

        void Place(bool drive)
        {
            Lay(tractor, Station, Station + TruckRoute.RearAxle, drive);
            Lay(trailer, Station + TruckRoute.RearAxle, Station + TruckRoute.TrailerAxle, drive);
        }

        /// <summary>Stands one half with its two ends on the trail at these stations. The models are centred between them.</summary>
        void Lay(Rigidbody half, double front, double back, bool drive)
        {
            Vector3 a = life.transform.TransformPoint(life.Ground(route.PointAt(front))), b = life.transform.TransformPoint(life.Ground(route.PointAt(back)));
            Vector3 middle = (a + b) / 2f;
            Quaternion facing = Quaternion.LookRotation(a - b, Vector3.up);
            if (drive)
            {
                half.MovePosition(middle);
                half.MoveRotation(facing);
            }
            else half.transform.SetPositionAndRotation(middle, facing);
        }
    }
}
