using System.Collections.Generic;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Cargo
{
    /// <summary>
    /// A piece of cargo in the world: loose on the ground, in someone's arms, or stowed on a car. Loose, it is an
    /// ordinary physics object. Held, its physics is off and it follows whatever holds it. It isn't made a child of
    /// the holder, because network objects can't be moved about like that freely. The machine simulating the cars
    /// decides everything. Everywhere else NetworkCargo says who holds it.
    /// </summary>
    [DefaultExecutionOrder(-50)] // in place before RattleAnimator looks at how it moved
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public class WorldCargo : MonoBehaviour
    {
        [Tooltip("What it is, what it's worth and the state it's in.")]
        public CargoItem item = new CargoItem();
        [Tooltip("Seconds after a damaging knock before another one counts, so one crash isn't several.")]
        public float hitCooldown = 0.25f;

        static readonly List<WorldCargo> all = new List<WorldCargo>();
        /// <summary>Every piece of cargo in the scene.</summary>
        public static IReadOnlyList<WorldCargo> All => all;

        /// <summary>False on network clients, as for CarController.</summary>
        public bool Simulate { get; set; } = true;
        public Rigidbody Body { get; private set; }
        public BoxCollider Box { get; private set; }
        public CargoType Type { get; private set; }

        /// <summary>Whose arms it is in, if anyone's.</summary>
        public WalkerHands Carrier { get; private set; }
        /// <summary>The car it is stowed on, if any, and where on it.</summary>
        public CarCargo Car { get; private set; }
        public int Slot { get; private set; }
        public bool IsLoose { get; private set; } = true;
        /// <summary>It was thrown, dropped or knocked away rather than put down, so nobody's hands follow it to the ground.</summary>
        public bool LetFall { get; private set; }
        /// <summary>How many quarters it is turned to the right from the way its holder faces, 0 to 3. Loose, it is what it was when they let go.</summary>
        public int Turn { get; private set; }
        /// <summary>For cargo that needs two cars, and null for the rest. Strapped on, it is still loose.</summary>
        public CargoStraps Straps { get; private set; }

        Pose held; // where its holder last had it
        Vector3 home;
        Quaternion homeRotation;
        float safeUntil;
        Collider[] thrower; // who let go of it just now. They don't touch until it is clear of them

        // Its look on the way into or out of someone's hands. Everything above is already where it is going.
        struct Look { public Transform part; public Vector3 at; public Quaternion turn; }
        Look[] looks;
        Transform frame;       // what the move is measured in: whoever or whatever holds it now, or null for the world
        Vector3 fromMiddle, person, drift;
        Quaternion fromTurn;
        float moveTime = HandOver.Seconds;
        Vector3 shownMiddle;
        Quaternion shownTurn;
        int shownFrame = -10;

        /// <summary>It is shown on its way to where it really is.</summary>
        public bool Moving => moveTime < HandOver.Seconds;
        /// <summary>That is only from being turned in someone's arms.</summary>
        public bool Turning { get; private set; }
        /// <summary>How much of the way it has gone, 0 to 1.</summary>
        public float Moved => HandOver.Share(moveTime);
        /// <summary>Whose hands it is shown leaving, for as long as that takes.</summary>
        public WalkerHands Leaving { get; private set; }
        /// <summary>The middle of it as it is shown. Only for looks: the item itself is at its transform.</summary>
        public Vector3 ShownMiddle => Moving && Time.frameCount - shownFrame <= 1 ? shownMiddle : transform.TransformPoint(Box.center);

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            Box = GetComponent<BoxCollider>();
            Type = CargoCatalogue.Get(item.typeId);
            Body.mass = Type.weightKg;
            home = transform.position;
            homeRotation = transform.rotation;
            if (Type.twoCar) Straps = gameObject.AddComponent<CargoStraps>();

            // Nothing that can be bumped into may move with the look.
            var found = new List<Look>();
            foreach (Transform part in transform)
                if (part.GetComponentInChildren<Collider>(true) == null) found.Add(new Look { part = part, at = part.localPosition, turn = part.localRotation });
            looks = found.ToArray();
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);
        void OnDestroy() => LeaveHolder();

        /// <param name="alreadyThere">It has been held since before this machine first saw it, so nobody is picking it up now.</param>
        public void PutInHands(WalkerHands hands, bool alreadyThere = false, int turn = 0) => SetHolder(hands, null, 0, !alreadyThere, turn);
        public void PutOnCar(CarCargo car, int slot, bool alreadyThere = false, int turn = 0) => SetHolder(null, car, slot, !alreadyThere, turn);

        /// <summary>Its size as whoever holds it sees it: x is across and z is away from them.</summary>
        public Vector3 HeldSize => SizeAt(Turn);
        public Vector3 SizeAt(int turn) => ThrowMath.Sideways(turn) ? new Vector3(Box.size.z, Box.size.y, Box.size.x) : Box.size;

        /// <summary>Turns it round in someone's arms, to this many quarters.</summary>
        public void TurnTo(int turn)
        {
            turn &= 3;
            if (Carrier == null || turn == Turn) return;
            Turn = turn;
            Carrier.Reshape();
            Follow();
            StartMove(Carrier, true);
            Turning = Moving;
        }

        /// <summary>Lets go of it where it is, moving at this speed.</summary>
        /// <param name="gently">It is being put down.</param>
        public void Release(Vector3 velocity, bool gently = true)
        {
            Follow(); // the holder may have moved since the last frame
            LetGo(transform.position, transform.rotation, velocity, gently);
        }

        /// <summary>
        /// Lets go of it from someone's arms at this speed, to land as hard as it lands. False, and they keep it, if there is no room for it:
        /// where they hold it, or a little higher, it must be clear of everything, with nothing between it and them. Nor may
        /// it be about to hit their own car.
        /// </summary>
        /// <param name="chest">The middle of them, which is never in the ground.</param>
        public bool TryLetFly(Vector3 velocity, PlayerWalker walker, Vector3 chest)
        {
            if (!Simulate || Carrier == null || Carrier.gameObject != walker.gameObject) return false;
            Follow();
            Physics.SyncTransforms();
            const float step = 0.1f, highest = 0.5f; // going uphill, the bottom of a big item can be in the ground
            for (float up = 0f; up <= highest + 0.01f; up += step)
            {
                Vector3 middle = transform.TransformPoint(Box.center) + Vector3.up * up;
                if (Blocked(chest, middle, walker.Body) || Overlaps(middle, transform.rotation, walker.Body)) continue;
                if (walker.Car != null && WouldHit(walker.Car.Car, middle, velocity)) return false;

                LetGo(transform.position + Vector3.up * up, transform.rotation, velocity, false);
                safeUntil = 0f; // nothing has hurt it yet
                thrower = walker.GetComponentsInChildren<Collider>();
                Ignore(true);
                return true;
            }
            return false;
        }

        /// <summary>Let go of here, it would run into this car straight away.</summary>
        bool WouldHit(CarController car, Vector3 middle, Vector3 velocity)
        {
            Vector3 way = (velocity - car.Velocity) * ThrowMath.FirstMoment;
            if (way.sqrMagnitude < 0.0001f) return false;
            int count = Physics.BoxCastNonAlloc(middle, Box.size * 0.45f, way.normalized, hits, transform.rotation, way.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (hits[i].rigidbody == car.Body) return true;
            return false;
        }

        void Ignore(bool on)
        {
            // Unity forgets by itself about a collider that is switched off.
            foreach (var shape in thrower)
                if (shape != null && shape.enabled && shape.gameObject.activeInHierarchy && Box.enabled) Physics.IgnoreCollision(Box, shape, on);
        }

        bool TouchesThrower()
        {
            foreach (var shape in thrower)
                if (shape != null && shape.enabled && !shape.isTrigger
                    && Physics.ComputePenetration(Box, Body.position, Body.rotation, shape, shape.transform.position, shape.transform.rotation, out _, out _)) return true;
            return false;
        }

        /// <summary>
        /// Lets go of it after a crash or a fall. Held cargo's own collider is off, so it may be in the ground (under a car
        /// on its roof) or in whatever hit its holder. Then it is let go above the holder instead: a body that starts
        /// under the terrain falls for ever.
        /// </summary>
        /// <param name="from">The middle of the holder, which is never in the ground.</param>
        public void ReleaseClear(Vector3 velocity, Rigidbody holder, Vector3 from)
        {
            Follow();
            Physics.SyncTransforms(); // something else may just have been let go too
            Vector3 middle = transform.TransformPoint(Box.center);
            if (!Blocked(from, middle, holder) && !Overlaps(middle, transform.rotation, holder))
            {
                LetGo(transform.position, transform.rotation, velocity, false);
                return;
            }
            Quaternion level = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Vector3 foot = from + Vector3.up * 1.7f;
            for (int i = 0; i < 3 && Overlaps(foot + Vector3.up * Box.size.y * 0.5f, level, holder); i++) foot += Vector3.up * Box.size.y;
            LetGo(foot - level * Foot, level, velocity, false);
        }

        static readonly RaycastHit[] hits = new RaycastHit[16];
        static readonly Collider[] near = new Collider[16];

        static bool Blocked(Vector3 from, Vector3 to, Rigidbody holder)
        {
            int count = Physics.RaycastNonAlloc(from, to - from, hits, Vector3.Distance(from, to), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (hits[i].rigidbody != holder) return true;
            return false;
        }

        bool Overlaps(Vector3 middle, Quaternion rotation, Rigidbody holder)
        {
            int count = Physics.OverlapBoxNonAlloc(middle, Box.size * 0.45f, near, rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (near[i].attachedRigidbody != holder) return true;
            return false;
        }

        /// <summary>Lets go of it somewhere else.</summary>
        public void Release(Vector3 position, Quaternion rotation, Vector3 velocity) => LetGo(position, rotation, velocity, true);

        /// <param name="gently">It is put down rather than lost, so it can be seen going there.</param>
        void LetGo(Vector3 position, Quaternion rotation, Vector3 velocity, bool gently)
        {
            SetHolder(null, null, 0, gently, Turn);
            transform.SetPositionAndRotation(position, rotation);
            if (!Simulate) return;
            Body.position = position;
            Body.rotation = rotation;
            Body.linearVelocity = velocity;
            Body.angularVelocity = Vector3.zero;
            safeUntil = Time.time + hitCooldown; // a crash that threw it off has already hurt it
        }

        void SetHolder(WalkerHands hands, CarCargo car, int slot, bool gently, int turn)
        {
            var before = Carrier;
            if (thrower != null) Ignore(false);
            thrower = null;
            LeaveHolder();
            if (Straps != null) Straps.ReleaseAll();
            Carrier = hands;
            Car = car;
            Slot = slot;
            IsLoose = hands == null && car == null;
            LetFall = IsLoose && !gently;
            Turn = turn & 3;
            if (hands != null) hands.Held = this;
            if (car != null) car.Put(slot, this);

            Box.enabled = IsLoose; // or it would shove whoever holds it. In someone's arms, WalkerHands stands in for it
            if (Simulate)
            {
                Body.isKinematic = !IsLoose;
                Body.interpolation = IsLoose ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            }
            Follow();
            StartMove(before, gently);
        }

        void LeaveHolder()
        {
            // On a client the next item can arrive before this one has left.
            if (Carrier != null && Carrier.Held == this) Carrier.Held = null;
            if (Car != null) Car.Take(Slot, this);
        }

        void LateUpdate()
        {
            // The holder left the game, or their car did.
            if (!IsLoose && Carrier == null && Car == null && Simulate) LetGo(transform.position, transform.rotation, Vector3.zero, false);
            Follow();
            ShowMove();
        }

        /// <summary>Shows it going from where it was last seen to where it now is, if it went into or out of someone's hands.</summary>
        void StartMove(WalkerHands before, bool gently)
        {
            var hands = Carrier != null ? Carrier : before;
            bool seen = Time.frameCount - shownFrame <= 2; // or it has only just appeared
            // On clients losing it to a fall looks like putting it down, except that they lie on the ground.
            if (hands == null || !gently || !seen || !hands.TryGetComponent(out PlayerWalker walker) || walker.Limp) { EndMove(); return; }
            frame = Carrier != null ? Carrier.transform : Car != null ? Car.transform : null;
            fromMiddle = ToFrame(shownMiddle);
            fromTurn = frame != null ? Quaternion.Inverse(frame.rotation) * shownTurn : shownTurn;
            person = ToFrame(hands.transform.position);
            drift = frame == null ? walker.GroundMoves : Vector3.zero;
            Leaving = Carrier == null ? before : null;
            moveTime = 0f;
            Turning = false;
        }

        Vector3 ToFrame(Vector3 world) => frame != null ? frame.InverseTransformPoint(world) : world;

        void ShowMove()
        {
            Vector3 middle = transform.TransformPoint(Box.center);
            Quaternion turn = transform.rotation;
            if (Moving)
            {
                moveTime += Time.deltaTime;
                Vector3 carried = drift * moveTime, to = ToFrame(middle) - carried;
                float share = Moved;
                HandOver.Between(fromMiddle.x - person.x, fromMiddle.y - person.y, fromMiddle.z - person.z, to.x - person.x, to.y - person.y, to.z - person.z, share, out float x, out float y, out float z);
                Vector3 at = person + new Vector3(x, y, z) + carried;
                Vector3 shown = frame != null ? frame.TransformPoint(at) : at;
                Quaternion shownWay = Quaternion.Slerp(frame != null ? frame.rotation * fromTurn : fromTurn, turn, share);
                if (Moving && (shown - middle).sqrMagnitude < HandOver.Farthest * HandOver.Farthest && !InTheirFace(shown, shownWay))
                {
                    middle = shown;
                    turn = shownWay;
                    Quaternion off = Quaternion.Inverse(transform.rotation) * turn;
                    Vector3 to0 = transform.InverseTransformPoint(middle);
                    foreach (var look in looks)
                        if (look.part != null) look.part.SetLocalPositionAndRotation(to0 + off * (look.at - Box.center), off * look.turn);
                }
                else EndMove();
            }
            shownMiddle = middle;
            shownTurn = turn;
            shownFrame = Time.frameCount;
        }

        /// <summary>The player on this machine looks through their own eyes, and it would go through them.</summary>
        bool InTheirFace(Vector3 middle, Quaternion turn)
        {
            var hands = Carrier != null ? Carrier : Leaving;
            if (hands == null || !hands.TryGetComponent(out PlayerWalker walker) || !walker.SeesFromInside(out Vector3 eyes)) return false;
            Vector3 p = Quaternion.Inverse(turn) * (eyes - middle), half = Box.size * 0.5f + Vector3.one * 0.1f;
            return Mathf.Abs(p.x) < half.x && Mathf.Abs(p.y) < half.y && Mathf.Abs(p.z) < half.z;
        }

        /// <summary>Its look is back on the item itself.</summary>
        void EndMove()
        {
            Leaving = null;
            Turning = false;
            moveTime = HandOver.Seconds;
            foreach (var look in looks)
                if (look.part != null) look.part.SetLocalPositionAndRotation(look.at, look.turn);
        }

        void Follow()
        {
            if (Carrier != null) Stand(Carrier.transform, Carrier.HoldPoint(this));
            else if (Car != null) Stand(Car.transform, Car.StowPoint(Slot, this));
            // On a client whose holder has just left the game. The host's word on where it fell comes a moment later, and
            // until then NetworkTransform would put it back where it was picked up.
            else if (!IsLoose && !Simulate) transform.SetPositionAndRotation(held.position, held.rotation);
        }

        void Stand(Transform holder, Vector3 localPoint)
        {
            Quaternion rotation = holder.rotation * Quaternion.Euler(0f, 90f * Turn, 0f);
            held = new Pose(holder.TransformPoint(localPoint) - rotation * Foot, rotation);
            transform.SetPositionAndRotation(held.position, held.rotation);
        }

        /// <summary>The middle of its underside, in its own space.</summary>
        public Vector3 Foot => Box.center + Vector3.down * Box.size.y * 0.5f;

        void FixedUpdate()
        {
            // Off the edge of the world, and well below any ravine. There's no other way to get it back.
            if (Simulate && IsLoose && transform.position.y < -100f) Release(home, homeRotation, Vector3.zero);
            if (thrower == null || TouchesThrower()) return;
            Ignore(false);
            thrower = null;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Simulate && IsLoose) Knock(collision.impulse.magnitude / Body.mass);
        }

        /// <summary>Damages it if the knock, a change in speed in m/s, is hard enough.</summary>
        public void Knock(float changeInSpeed)
        {
            if (Time.time < safeUntil) return;
            float severity = CargoImpact.Severity(changeInSpeed, stowed: Car != null);
            if (severity <= 0f) return;
            safeUntil = Time.time + hitCooldown;
            item.ApplyImpact(severity);
        }

        public string Describe()
        {
            string bound = item.destinationStop == 0 ? "" // not part of a run
                : item.destinationStop == EconomyConfig.StagesPerMountain ? ", for the base" : $", for camp {item.destinationStop}";
            return $"{RunText.Name(item)} ({item.condition:P0}{bound})";
        }
    }
}
