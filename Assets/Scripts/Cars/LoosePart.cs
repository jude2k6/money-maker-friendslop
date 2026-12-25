using System;
using System.Collections.Generic;
using Downhill.Animation;
using Downhill.OnFoot;
using Downhill.Rules.Garage;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Downhill.Cars
{
    /// <summary>What kind of thing is lying about. Sent by number.</summary>
    public enum PartKind : byte { Wheel, Door, Mod, Ride }

    /// <summary>
    /// Something lying on the mountain that a player may want: a wheel, door or mod broken off a car, or something to
    /// ride. It can be picked up through ISalvage, and anything with a Sled on it that is flat enough can be ridden.
    /// The look is copied from the car it came off, so every machine can make the same one from its own copy of that car.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public class LoosePart : MonoBehaviour
    {
        public PartKind kind;
        [Tooltip("Which wheel, 0 or 1 for the left and right door, the ModKind, or the RideKind.")]
        public int index;
        [Tooltip("The models of things to ride, by RideKind.")]
        public GameObject[] rides = new GameObject[0];

        const float RollsFor = 5f; // seconds before a wheel lies down

        static readonly List<LoosePart> all = new List<LoosePart>();
        public static IReadOnlyList<LoosePart> All => all;

        /// <summary>False on network clients, as for CarController.</summary>
        public bool Simulate { get; set; } = true;
        /// <summary>The garage's id of a lost mod, once it is known. Host only.</summary>
        public int ModId { get; set; }
        /// <summary>It can be picked up. A mod the garage never heard of can't be.</summary>
        public bool Claimable { get; set; } = true;
        /// <summary>Someone has just taken it, or it was cleared away. It is only there until the end of the frame.</summary>
        public bool Gone { get; set; }
        /// <summary>Seconds since it came off or a player was last near.</summary>
        public float Alone { get; set; }
        public Rigidbody Body { get; private set; }
        /// <summary>The car it came off, on the machine that threw it. Null for a ride.</summary>
        public CarController From { get; internal set; }
        /// <summary>Holds the copied model, where the part would be in its own space or, for a mod, the car's. Null until it has one.</summary>
        public Transform Look { get; private set; }
        /// <summary>What to measure distances to.</summary>
        public Collider Shape => ball != null ? ball : box;
        public Vector3 Size => box.size;
        public Sled Sled { get; private set; }
        public bool Rideable => Sled != null && (kind == PartKind.Ride || kind == PartKind.Door);
        /// <summary>Its look has been made. On a client that waits for the car to arrive.</summary>
        public bool Shown { get; private set; }

        BoxCollider box;
        SphereCollider ball;
        float age;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            box = GetComponent<BoxCollider>();
            Sled = GetComponent<Sled>();
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        // Placed in a scene, or never told where it came from.
        void Start()
        {
            if (!Shown && kind == PartKind.Ride) Show(null);
        }

        void FixedUpdate()
        {
            age += Time.fixedDeltaTime;
            Alone += Time.fixedDeltaTime;
            if (ball == null || age < RollsFor) return;
            Destroy(ball);
            ball = null;
            box.enabled = true;
        }

        /// <summary>
        /// Makes it look like the part it is and sets its shape to match.
        /// </summary>
        /// <param name="car">The car it came off, or that car's prefab. Not needed for a ride.</param>
        /// <returns>Where the part is on the car now, for the machine that throws it. The default if there is nothing to show.</returns>
        public Pose Show(GameObject car)
        {
            Shown = true;
            name = $"{kind} {index}";
            var from = kind != PartKind.Ride ? Find(car, kind, index) : index < rides.Length && rides[index] != null ? new List<GameObject> { rides[index] } : new List<GameObject>();
            if (from.Count == 0) { box.size = Vector3.one * 0.5f; SetUpSled(); return new Pose(transform.position, transform.rotation); }

            // Mods are modelled in the car's space, and the rest in their own.
            Transform frame = kind == PartKind.Mod ? car.transform : from[0].transform;
            Vector3 frameAt = frame.position;
            Quaternion frameTurn = frame.rotation, unturn = Quaternion.Inverse(frameTurn);
            var look = Look = new GameObject("Look").transform;
            Bounds bounds = default;
            bool any = false;
            foreach (var part in from)
            {
                Transform was = part.transform;
                var copy = Instantiate(part, look, false);
                copy.transform.localPosition = unturn * (was.position - frameAt);
                copy.transform.localRotation = unturn * was.rotation;
                copy.transform.localScale = was.lossyScale;
                copy.SetActive(true);
                foreach (var c in copy.GetComponentsInChildren<Collider>(true))
                {
                    c.enabled = false; // Destroy waits for the end of the frame
                    Destroy(c); // Shape stands in for them
                }
                CopyColours(part, copy);
                foreach (var r in copy.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
                    Bounds b = filter.sharedMesh.bounds;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 sign = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                        Vector3 p = r.transform.TransformPoint(b.center + Vector3.Scale(b.extents, sign)); // look is still at the origin
                        if (any) bounds.Encapsulate(p);
                        else bounds = new Bounds(p, Vector3.zero);
                        any = true;
                    }
                }
            }
            if (!any) bounds = new Bounds(Vector3.zero, Vector3.one * 0.5f);

            // Its own space has the middle of its underside at the origin. A door also lies flat, longest side forwards.
            Quaternion turn = kind == PartKind.Door ? Quaternion.Inverse(LyingFlat(bounds.size)) : Quaternion.identity;
            Vector3 size = turn * bounds.size;
            size = Vector3.Max(new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)), Vector3.one * 0.08f); // a thin sheet would slip through the ground
            Vector3 offset = Vector3.up * size.y * 0.5f - turn * bounds.center;
            look.SetParent(transform, false);
            look.localPosition = offset;
            look.localRotation = turn;

            box.size = size;
            box.center = Vector3.up * size.y * 0.5f;
            if (kind == PartKind.Wheel)
            {
                // Rolls away, then lies down, or it would only stop at the bottom of the mountain.
                ball = gameObject.AddComponent<SphereCollider>();
                ball.center = box.center;
                ball.radius = size.y * 0.5f;
                box.size = size * 0.85f; // its corners would stick out of the ball, and so into the ground
                box.enabled = false;
            }
            SetUpSled();
            Quaternion facing = frameTurn * Quaternion.Inverse(turn);
            return new Pose(frameAt - facing * offset, facing);
        }

        void SetUpSled()
        {
            if (kind == PartKind.Ride) Body.mass = SledSpec.Of((RideKind)index).weight;
            if (Sled != null && Rideable) Sled.SetUp(kind == PartKind.Ride ? (RideKind)index : RideKind.CarDoor, box, Look);
        }

        /// <summary>From a flat thing's own axes to one that lies down: its thinnest side up and its longest forwards.</summary>
        static Quaternion LyingFlat(Vector3 size)
        {
            int thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            int a = (thin + 1) % 3, b = (thin + 2) % 3, wide = size[a] >= size[b] ? a : b;
            Vector3 up = Vector3.zero, ahead = Vector3.zero;
            up[thin] = 1f;
            ahead[wide] = 1f;
            return Quaternion.LookRotation(ahead, up);
        }

        /// <summary>Copies come without the colours set from code.</summary>
        static void CopyColours(GameObject part, GameObject copy)
        {
            var from = part.GetComponentsInChildren<Renderer>(true);
            var to = copy.GetComponentsInChildren<Renderer>(true);
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < to.Length; i++)
            for (int m = 0; m < to[i].sharedMaterials.Length; m++)
            {
                from[i].GetPropertyBlock(block, m);
                to[i].SetPropertyBlock(block, m);
            }
        }

        /// <summary>The objects on a car that make up a part. Also works on the prefab, for a car that has left since.</summary>
        internal static List<GameObject> Find(GameObject car, PartKind kind, int index)
        {
            var found = new List<GameObject>();
            if (car == null) return found;
            if (kind == PartKind.Wheel && car.TryGetComponent(out CarController c) && index >= 0 && index < c.wheels.Length && c.wheels[index].visual != null)
                found.Add(c.wheels[index].visual.gameObject);
            // Its own body's, whatever it drives now: loaners are in one piece.
            if (kind == PartKind.Door && CarParts.Of(car.transform, null).Panel(index == 0 ? CarPanels.LeftDoor : CarPanels.RightDoor) is ModelJoint door && door != null)
                found.Add(door.gameObject);
            if (kind == PartKind.Mod && car.TryGetComponent(out CarFitter fitter))
                foreach (var m in fitter.modModels)
                    if (m.kind == (ModKind)index && m.model != null) found.Add(m.model);
            return found;
        }

        /// <summary>In words, for the player.</summary>
        public string Describe()
        {
            switch (kind)
            {
                case PartKind.Wheel: return "wheel";
                case PartKind.Door: return "car door";
                case PartKind.Mod: return NameOf((ModKind)index);
                default: return SledSpec.Of((RideKind)index).name;
            }
        }

        public static string NameOf(ModKind mod)
        {
            foreach (var spec in CarFitter.Config.mods) if (spec.kind == mod) return spec.name.ToLowerInvariant();
            return "mod";
        }

        /// <summary>Puts it where the part was on the car, which it can't bump into.</summary>
        internal void Place(CarController car, Pose from, float kg)
        {
            foreach (var own in car.GetComponentsInChildren<Collider>())
            {
                Physics.IgnoreCollision(box, own);
                if (ball != null) Physics.IgnoreCollision(ball, own);
            }
            transform.SetPositionAndRotation(from.position, from.rotation);
            Body.position = from.position;
            Body.rotation = from.rotation;
            Body.mass = kg;
            Body.angularDamping = 0.5f;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    /// <summary>
    /// Breaks parts off a car. Alone each becomes a loose object at once. Online the host makes one that everyone sees,
    /// because someone may pick it up.
    /// </summary>
    static class Debris
    {
        /// <summary>Makes the empty part online. Null when there is no network, and gives null where the host will send one.</summary>
        public static Func<LoosePart> Make;
        /// <summary>Tells everyone about a part made by Make, once it is in place.</summary>
        public static Action<LoosePart, CarController> Send;

        /// <summary>Throws a copy of the part. The caller hides the original, which the car keeps for a repair.</summary>
        public static void Throw(CarController car, PartKind kind, int index, float kg, Vector3 velocity, Vector3? spin = null)
        {
            LoosePart part;
            if (Make != null) part = Make();
            else
            {
                part = new GameObject("Part", typeof(Rigidbody), typeof(BoxCollider), typeof(Sled)).AddComponent<LoosePart>();
                Offline(part);
            }
            if (part == null) return;
            part.kind = kind;
            part.index = index;
            part.From = car;
            part.Place(car, part.Show(car.gameObject), kg);
            if (Make != null) Send?.Invoke(part, car);
            // After spawning, which resets the body.
            part.Body.linearVelocity = velocity;
            part.Body.angularVelocity = spin ?? Random.insideUnitSphere * 4f;
        }

        static readonly List<Leftovers.Part> state = new List<Leftovers.Part>();
        static readonly List<LoosePart> mine = new List<LoosePart>();
        static readonly List<int> remove = new List<int>();

        /// <summary>With nobody to pick them up, a solo scene only has to keep the number down.</summary>
        static void Offline(LoosePart added)
        {
            Vector3 player = Camera.main != null ? Camera.main.transform.position : added.transform.position;
            Clear(at => Vector3.Distance(at, player), part => UnityEngine.Object.Destroy(part.gameObject));
        }

        /// <summary>Removes parts that have been left behind. See Leftovers.</summary>
        /// <param name="toPlayer">Metres from a place to the nearest player.</param>
        public static void Clear(Func<Vector3, float> toPlayer, Action<LoosePart> removePart)
        {
            state.Clear();
            mine.Clear();
            foreach (var part in LoosePart.All)
            {
                if (part.Gone || part.kind == PartKind.Ride || part.Sled != null && part.Sled.Rider != null) continue;
                float distance = toPlayer(part.transform.position);
                if (Leftovers.IsNear(distance)) part.Alone = 0f;
                mine.Add(part);
                state.Add(new Leftovers.Part { mod = part.kind == PartKind.Mod, distance = distance, alone = part.Alone });
            }
            Leftovers.Find(state, remove);
            foreach (int i in remove) removePart(mine[i]);
        }
    }
}
