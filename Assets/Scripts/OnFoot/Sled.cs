using System.Collections.Generic;
using Downhill.Animation;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Makes something ridable that shouldn't be: a shopping cart, a sled, a tea tray, a car door. It goes where the hill
    /// takes it, and the rider steers by shifting their weight on it: to a side to turn, forwards to tuck in or paddle, and
    /// back to put their feet down and brake. WeightMath has the sums for that. SledMath has the numbers and
    /// the friction, so while someone rides it the physics material has none. Only the machine simulating it moves it.
    /// A trolley also shimmies, tips over and rolls away empty, which TrolleyMath has the sums for.
    /// </summary>
    [DefaultExecutionOrder(-20)] // in place before its rider
    public class Sled : Ridable
    {
        const float RiderKg = 75f, HopSpeed = 2.5f, MaxSpeed = 40f;
        const float Clearance = 0.04f; // how far its runners hold it off the ground, metres
        const float Lands = 1.5f; // coming down faster than this is a landing, m/s, which is left to the physics engine or it would be a soft one
        static PhysicsMaterial slippery;
        static readonly RaycastHit[] hits = new RaycastHit[16];

        public RideKind Kind { get; private set; }

        SledSpec spec;
        BoxCollider box;
        Transform look;
        Vector3 lookAt;
        PhysicsMaterial resting;
        readonly CapsuleCollider[] runners = new CapsuleCollider[2];
        CapsuleCollider torso;
        Vector3 before; // its speed before the physics step, so after a crash still how fast it was going
        Vector3 beforeHit; // and before it ran into the tree it is still up against, which takes a few steps to stop it
        float hitUntil;
        float restingWeight, toRight, toFront, load, tipped, tilt, noGroundUntil;
        bool ridden, jump;

        // Only a trolley's. It stands where it was put until someone has been in it or something knocks it: then it is loose.
        const float OverSpin = 3f, OverSpeed = 2f; // how it goes over at least, radians a second, and throws its rider out, m/s
        const float LeanFollows = 12f; // shares a second of what its lean is still off by, on top of what it lies along the ground with
        TrolleyState trolley;
        bool loose, goingOver;
        float rolled, standing; // seconds since it was let go, and since it last moved
        readonly Dictionary<PlayerWalker, float> spares = new Dictionary<PlayerWalker, float>(); // who it can't knock over, and until when

        public override float HalfWidth => box.size.x * 0.5f;
        public override float Reach => box.size.z * 0.5f;
        public override float Height => box.size.y;
        public override float TumbleSpeed => SledMath.BailSpeed;
        bool IsCart => spec != null && Kind == RideKind.ShoppingCart; // wheels and mods have a Sled too, which is never set up
        // Legs out in front, holding on to the edges. In a cart they are in the basket.
        public override Vector3 FootPoint => IsCart ? new Vector3(0.14f, 0f, 0.4f) : new Vector3(0.13f, -0.02f, 0.62f);
        public override Vector3 HoldPoint => IsCart ? new Vector3(0f, 0.35f, 0.25f) : new Vector3(0f, 0.12f, 0.4f);

        void Awake() => Body = GetComponent<Rigidbody>();

        /// <summary>Called by LoosePart once the shape is known. Up is Y and it goes along Z.</summary>
        public void SetUp(RideKind kind, BoxCollider shape, Transform model)
        {
            look = model;
            if (look != null) lookAt = look.localPosition;
            Kind = kind;
            spec = SledSpec.Of(kind);
            box = shape;
            if (Saddle != null) return;
            Saddle = new GameObject("Saddle").transform;
            Saddle.SetParent(transform, false);
            Saddle.localPosition = new Vector3(0f, IsCart ? 0.6f : Mathf.Min(box.size.y, 0.3f) + 0.1f, IsCart ? -0.1f : -box.size.z * 0.2f);
        }

        public override bool ByWeight => true;

        /// <summary>Where the rider has their weight. On clients to a seventh, and without how fast that turns it.</summary>
        public RideWeight Weight => weight;
        RideWeight weight;

        /// <summary>Network clients: what the host says about the rider's weight.</summary>
        public void ShowRemote(sbyte packed) => weight = WeightMath.Unpack(packed);

        /// <param name="x">Where they want their weight: to the right of the middle, and <paramref name="z"/> ahead of it.</param>
        public override void Steer(float x, float z, bool jumpNow, float loadKg)
        {
            toRight = x;
            toFront = z;
            jump |= jumpNow;
            load = loadKg;
        }

        /// <summary>It is a trolley rolling, or about to, with nobody in it.</summary>
        public bool Loose => loose;
        /// <summary>Network clients: what the host says about that, for how it looks.</summary>
        public void ShowLoose(bool on) => loose = on;

        /// <summary>Grip of what it is on, 0..1, by the same rules as a bare tyre.</summary>
        static float GripOn(in RaycastHit ground) => CarController.SurfaceUnder?.Invoke(ground) is Rules.Mountain.Surface surface ? SurfaceGrip.On(surface, 1f, CarController.Icy) : 1f;

        /// <summary>On its runners it would be seen to float.</summary>
        void Update()
        {
            if (look != null) look.localPosition = lookAt + Vector3.down * (Rider != null || loose ? Clearance : 0f);
        }

        void FixedUpdate()
        {
            if (spec == null || Body.isKinematic) return; // a client's copy, which the host moves
            if (ridden != (Rider != null)) SetRidden(Rider != null);
            float dt = Time.fixedDeltaTime;
            if (loose) RollAway(dt);
            if (Time.time < hitUntil) HitTree();
            if (!ridden) return;

            Body.mass = spec.weight + RiderKg + load;
            const float above = 0.5f, radius = 0.15f;
            // Leaning, the middle of a trolley's underside is off the ground.
            float lifted = IsCart ? HalfWidth * Mathf.Sin(Mathf.Abs(trolley.lean)) : 0f;
            bool hit = FindGround(transform.position + Vector3.up * above, radius, above - radius + 0.2f + lifted, out var ground) && ground.normal.y > 0.35f;
            bool landed = !Grounded;
            Grounded = hit && Time.time >= noGroundUntil;

            Vector3 normal = Grounded ? ground.normal : Vector3.up;
            Vector3 ahead = Vector3.ProjectOnPlane(transform.forward, normal).normalized;
            Vector3 right = Vector3.Cross(normal, ahead), velocity = Body.linearVelocity, g = Physics.gravity;
            Vector3 carried = Grounded && ground.rigidbody != null && !ground.rigidbody.isKinematic ? ground.rigidbody.GetPointVelocity(ground.point) : Vector3.zero;
            velocity -= carried;

            WeightMath.Shift(spec, ref weight, toRight, toFront, Vector3.Dot(velocity, ahead), dt);
            Vector3 rope = Rider.Rope.Pull;
            float surface = Grounded ? GripOn(ground) : 1f;
            float off = Mathf.Atan2(-Vector3.Dot(velocity, right), Vector3.Dot(velocity, ahead));
            float turning = WeightMath.Turn(spec, ref weight, velocity.magnitude, off, Vector3.Dot(g, right), Vector3.Dot(g, ahead), Mathf.Max(0f, -Vector3.Dot(g, normal)),
                Vector3.Dot(rope, right), Vector3.Dot(rope, ahead), dt, surface);
            float wasTilted = tilt;
            tilt = Grounded ? spec.tilt * weight.side : 0f;

            // Lies along the ground, tilted a little by their weight, or levels out slowly in the air.
            Body.angularVelocity = Grounded
                ? normal * turning + Vector3.Cross(transform.up, normal + right * tilt) * 8f
                : Vector3.MoveTowards(Body.angularVelocity, Vector3.Cross(transform.up, Vector3.up) * 2f + Vector3.up * (turning * 0.5f), 6f * dt);

            if (Grounded && ahead.sqrMagnitude > 0.5f)
            {
                float along = Vector3.Dot(velocity, ahead), across = Vector3.Dot(velocity, right), rise = Vector3.Dot(velocity, normal);
                float pullAlong = Vector3.Dot(g, ahead), pullAcross = Vector3.Dot(g, right), press = Mathf.Max(0f, -Vector3.Dot(g, normal));
                if (IsCart)
                {
                    // However it came down is how it leans now.
                    if (landed) trolley.lean = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(Vector3.Dot(transform.up, right), -1f, 1f)), -0.8f * TrolleyMath.Lost, 0.8f * TrolleyMath.Lost);
                    float shakes = TrolleyMath.Ride(spec, ref trolley, ref along, ref across, pullAlong, pullAcross, press, weight,
                        TrolleyMath.HalfTrack(box.size.x), TrolleyMath.CentreHeight(spec.weight, box.size.y, Saddle.localPosition.y, RiderKg, load), dt, surface);
                    Vector3 leaning = normal * Mathf.Cos(trolley.lean) + right * Mathf.Sin(trolley.lean);
                    Body.angularVelocity = normal * (turning + shakes) + Vector3.Cross(transform.up, leaning) * 8f - ahead * trolley.leanRate;
                    // Sideways it has to follow more closely, as the ground pushes it back upright all the while.
                    Body.angularVelocity += ahead * (Vector3.Dot(Vector3.Cross(transform.up, leaning), ahead) * LeanFollows);
                    // It turns about the wheels on one side, not its middle, or they would go into the ground.
                    if (rise > -Lands && trolley.lean * trolley.leanRate > 0f) rise = Mathf.Max(rise, HalfWidth * Mathf.Cos(trolley.lean) * Mathf.Abs(trolley.leanRate));
                }
                else
                {
                    SledMath.Slide(spec, ref along, ref across, pullAlong, pullAcross, press, weight.Tuck, weight.Brake, dt, WeightMath.Grip(spec, weight), surface: surface);
                    // The side going down lifts the middle, as below for a trolley.
                    if (rise > -Lands && Mathf.Abs(tilt) > Mathf.Abs(wasTilted)) rise = Mathf.Max(rise, HalfWidth * Mathf.Abs(tilt - wasTilted) / dt);
                }
                velocity = ahead * along + right * across + normal * rise;
                if (jump)
                {
                    velocity += Vector3.up * (HopSpeed * CarryMath.Handling(load).jump);
                    noGroundUntil = Time.time + 0.25f;
                }
                Body.linearVelocity = Vector3.ClampMagnitude(velocity + carried, MaxSpeed);
                if (IsCart && Mathf.Abs(trolley.lean) > TrolleyMath.Lost) { GoOver(ahead, right); return; }
            }
            else if (IsCart) TrolleyMath.Fly(ref trolley, dt);
            jump = false;
            before = Body.linearVelocity;

            // Upside down, or on its side for too long.
            tipped = transform.up.y < 0.3f ? tipped + dt : 0f;
            if (tipped > 0.4f) Rider.KnockDown(Body.linearVelocity);
        }

        /// <summary>
        /// Too far over to save. The rider is thrown out on the low side, and from here the physics engine lays it down. It
        /// lies there until someone gets in again, which stands it up.
        /// </summary>
        void GoOver(Vector3 ahead, Vector3 right)
        {
            float way = Mathf.Sign(trolley.lean);
            Body.angularVelocity = ahead * (-way * Mathf.Max(OverSpin, Mathf.Abs(trolley.leanRate)));
            goingOver = true;
            Rider.KnockDown(Body.linearVelocity + right * (way * OverSpeed) + Vector3.up);
            if (Rider != null) Rider.GetOff(); // a player without a ragdoll can't be thrown
            goingOver = false;
        }

        /// <summary>One step of an empty trolley on its way down. It only steers and slows it, so what it hits is up to the physics engine.</summary>
        void RollAway(float dt)
        {
            rolled += dt;
            before = Body.linearVelocity;
            const float above = 0.5f, radius = 0.15f;
            Grounded = FindGround(transform.position + Vector3.up * above, radius, above - radius + 0.2f, out var ground) && ground.normal.y > 0.35f;
            Vector3 carried = Grounded && ground.rigidbody != null && !ground.rigidbody.isKinematic ? ground.rigidbody.GetPointVelocity(ground.point) : Vector3.zero;
            Vector3 velocity = Body.linearVelocity - carried;
            // From the last step, after anything in its way has had its say.
            bool stands = velocity.sqrMagnitude < TrolleyMath.Standing * TrolleyMath.Standing && Body.angularVelocity.sqrMagnitude < 0.01f;
            standing = stands ? standing + dt : 0f;
            bool knockedOver = Vector3.Dot(transform.up, Grounded ? ground.normal : Vector3.up) < 0.8f;
            if (knockedOver || standing >= TrolleyMath.RestsAfter || rolled >= TrolleyMath.GivesUpAfter) { SetLoose(false); return; }
            if (!Grounded) return;

            Vector3 normal = ground.normal, ahead = Vector3.ProjectOnPlane(transform.forward, normal).normalized, right = Vector3.Cross(normal, ahead), g = Physics.gravity;
            float along = Vector3.Dot(velocity, ahead), across = Vector3.Dot(velocity, right), off = Vector3.Dot(velocity, normal);
            float turn = TrolleyMath.Roll(ref along, ref across, Vector3.Dot(g, ahead), Vector3.Dot(g, right), Mathf.Max(0f, -Vector3.Dot(g, normal)), rolled, dt, GripOn(ground));
            Body.linearVelocity = Vector3.ClampMagnitude(ahead * along + right * across + normal * off + carried, MaxSpeed);
            before = Body.linearVelocity;
            // Turning is ours. Rocking over bumps, and being knocked over, is the physics engine's.
            Body.angularVelocity = Vector3.ProjectOnPlane(Body.angularVelocity, normal) + normal * turn;
        }

        /// <summary>Lets an empty trolley go, or leaves it standing or lying on its own friction, where the physics engine can put it to sleep.</summary>
        void SetLoose(bool on)
        {
            if (loose == on) return;
            loose = on;
            rolled = standing = 0f;
            before = Body.linearVelocity;
            Grounded = false;
            SetSliding(on);
        }

        /// <summary>Whether it is rolling into someone on foot, whom it touches with this normal towards them, hard enough to knock them over.</summary>
        /// <param name="closing">How fast they came together, m/s, before they touched.</param>
        /// <param name="spared">It may not even make them stumble: they have only just left it, or it has just had them.</param>
        internal bool Bowls(PlayerWalker who, Vector3 towards, float closing, out Vector3 thrown, out bool spared)
        {
            thrown = default;
            spared = false;
            if (!IsCart || !loose || Rider != null || Body.isKinematic) return false;
            spared = spares.TryGetValue(who, out float until) && Time.time < until;
            if (spared || !TrolleyMath.KnocksOver(Vector3.Dot(before, towards), closing)) return false;
            spares[who] = Time.time + TrolleyMath.SparesHit;
            thrown = before * TrolleyMath.ThrowsOn + Vector3.up * 2f;
            return true;
        }

        // At once, not at the next step: its shape for the rider would fling them if they are still in it.
        protected override void OnRiderLeft(PlayerWalker who)
        {
            spares.Clear(); // from its last trip
            if (who != null) spares[who] = Time.time + TrolleyMath.SparesRider;
            if (ridden) SetRidden(false);
        }

        /// <summary>
        /// The nearest thing below that isn't this. A plain cast finds a low ride's own top, or its runners, and then it
        /// slides on itself: always on the ground, even in the air, with nothing to slow it down.
        /// </summary>
        bool FindGround(Vector3 from, float radius, float reach, out RaycastHit ground)
        {
            ground = default;
            int count = Physics.SphereCastNonAlloc(from, radius, Vector3.down, hits, reach, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                // At no distance it was already touching, and there is no telling where.
                if (hits[i].rigidbody == Body || hits[i].distance <= 0f || found && hits[i].distance >= ground.distance) continue;
                ground = hits[i];
                found = true;
            }
            // On an edge, such as the end of a ramp, the ball's normal points out over it, and following that round is a somersault.
            Vector3 back = new Vector3(-ground.normal.x, 0f, -ground.normal.z);
            if (found && back.sqrMagnitude > 0.0001f && ground.collider.Raycast(new Ray(ground.point + back.normalized * 0.02f + Vector3.up * 0.1f, Vector3.down), out var top, 0.3f)) ground.normal = top.normal;
            return found;
        }

        void SetRidden(bool on)
        {
            SetLoose(false); // back to how it stood, as what follows remembers that
            ridden = on;
            trolley = default;
            tipped = hitUntil = 0f;
            jump = false;
            toRight = toFront = tilt = 0f;
            weight = default;
            if (on)
            {
                restingWeight = Body.mass;
                RightItself();
            }
            else
            {
                Body.mass = restingWeight;
                Grounded = false;
            }
            SetSliding(on);
            // Their own capsule is off while they ride, and a car's bumper passes clean over a tray. On the layer
            // that casts leave out, so that the camera and whoever gets off don't find it.
            if (torso == null)
            {
                torso = new GameObject("Torso") { layer = WalkerHands.HeldLayer }.AddComponent<CapsuleCollider>();
                torso.transform.SetParent(Saddle, false);
                torso.radius = 0.2f;
                torso.height = 0.9f;
                torso.center = Vector3.up * 0.45f;
                torso.sharedMaterial = slippery;
            }
            torso.enabled = on;
            if (!on && IsCart && !goingOver) SetLoose(true);
        }

        /// <summary>Whether SledMath has its friction, or the physics engine.</summary>
        void SetSliding(bool on)
        {
            if (slippery == null) slippery = new PhysicsMaterial("Sled") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            if (on) resting = box.sharedMaterial;
            box.sharedMaterial = on ? slippery : resting;
            Body.collisionDetectionMode = on ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete;
            // Rounded runners don't catch on the edges of the ground's triangles as a flat box does.
            for (int i = 0; i < runners.Length; i++)
            {
                if (runners[i] == null)
                {
                    var r = runners[i] = gameObject.AddComponent<CapsuleCollider>();
                    r.direction = 2;
                    r.radius = Mathf.Min(0.1f, box.size.x * 0.25f);
                    r.height = Mathf.Max(box.size.z, r.radius * 2f);
                    r.center = new Vector3((i == 0 ? -1f : 1f) * (box.size.x * 0.5f - r.radius), r.radius - Clearance, 0f);
                    r.sharedMaterial = slippery;
                }
                runners[i].enabled = on;
            }
        }

        /// <summary>The rider's body goes where their weight is, and their feet go down to brake. From Weight alone, so every machine shows the same.</summary>
        public override void Pose(PlayerAnimator model)
        {
            const float leansRight = 28f, leansForward = 22f, leansBack = 20f; // degrees, besides sitting a little forwards
            model.leanRight = weight.side * leansRight;
            // Someone looking out of these eyes would have their own chest in the picture.
            if (!model.SeenFromInside || weight.along < 0f) model.leanForward += weight.along * (weight.along > 0f ? leansForward : leansBack);
            if (IsCart || weight.Brake <= 0f) return; // in a cart their legs are in the basket
            // Heels on the ground beside it. Its origin is the middle of its underside.
            Vector3 heel = transform.InverseTransformPoint(Saddle.position) + new Vector3(HalfWidth + 0.08f, 0f, 0.4f);
            heel.y = 0.08f;
            model.rightFoot = Vector3.Lerp(model.rightFoot, transform.TransformPoint(heel), weight.Brake);
            heel.x = -heel.x;
            model.leftFoot = Vector3.Lerp(model.leftFoot, transform.TransformPoint(heel), weight.Brake);
        }

        /// <summary>They pick it up and sit down on it the right way up, facing the way they were.</summary>
        void RightItself()
        {
            Vector3 from = transform.TransformPoint(box.center) + Vector3.up * 0.5f;
            bool hit = FindGround(from, 0.02f, 2f, out var ground);
            Vector3 normal = hit ? ground.normal : Vector3.up, ahead = Vector3.ProjectOnPlane(Rider.Facing, normal);
            if (ahead.sqrMagnitude < 0.01f) ahead = Vector3.ProjectOnPlane(transform.forward, normal);
            Quaternion facing = ahead.sqrMagnitude < 0.01f ? transform.rotation : Quaternion.LookRotation(ahead, normal);
            Vector3 at = (hit ? ground.point : transform.position) + normal * 0.08f;
            transform.SetPositionAndRotation(at, facing);
            Body.position = at;
            Body.rotation = facing;
            Body.linearVelocity = Vector3.ClampMagnitude(Body.linearVelocity, 3f);
            Body.angularVelocity = Vector3.zero;
        }

        /// <summary>
        /// Two stages' terrains meet here. The physics engine takes the end of the next one for a step, even on level ground, so
        /// at speed crossing it counted as a hard landing. This gives the slope that is really there.
        /// </summary>
        static bool OnSeam(Collision collision, out Vector3 normal)
        {
            normal = default;
            if (!(collision.collider is TerrainCollider ground)) return false;
            Vector3 at = collision.GetContact(0).point, from = ground.transform.position;
            float length = ground.terrainData.size.z;
            if (!SledMath.AtSeam(at.z - from.z, length)) return false;
            at.z = from.z + Mathf.Clamp(at.z - from.z, 0.02f, length - 0.02f); // the contact can be just outside it
            if (!ground.Raycast(new Ray(at + Vector3.up * 0.5f, Vector3.down), out var hit, 1f)) return false;
            normal = hit.normal;
            return true;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount == 0) return;
            float change = collision.impulse.magnitude / Body.mass;
            if (IsCart && !ridden && Rider == null && !Body.isKinematic && collision.rigidbody != null && change >= TrolleyMath.SetOffBy && transform.up.y > 0.7f) SetLoose(true);
            if (!ridden || Rider == null) return;
            if (collision.rigidbody == null && !(collision.collider is TerrainCollider) && collision.GetContact(0).normal.y < SledMath.LandsOn)
            {
                if (Rider.Hands.Held != null) Rider.Hands.Held.Knock(change);
                if (Time.time >= hitUntil)
                {
                    beforeHit = before;
                    hitUntil = Time.time + SledMath.HitLasts;
                }
                HitTree();
                return;
            }
            Vector3 normal = collision.GetContact(0).normal;
            if (OnSeam(collision, out Vector3 level))
            {
                normal = level;
                Body.linearVelocity = before - level * Mathf.Min(0f, Vector3.Dot(before, level)); // and it gets no kick upwards
            }
            bool landing = collision.rigidbody == null && normal.y >= SledMath.LandsOn;
            if (landing) change = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal)); // all of it: each runner only feels its own share
            if (Rider.Hands.Held != null) Rider.Hands.Held.Knock(change);
            var knock = landing ? SledMath.Lands(spec, change) : SledMath.Hits(spec, change);
            // It stops at a bank and they don't. Hit by a car, they go with it.
            Knocked(knock, before.sqrMagnitude > Body.linearVelocity.sqrMagnitude ? before : Body.linearVelocity);
        }

        /// <summary>
        /// It has run into something that doesn't give: a tree, a rock, a wall. What counts is the speed it has lost since it
        /// touched, whichever parts of it did, and however many steps that took.
        /// </summary>
        void HitTree()
        {
            Vector3 now = Body.linearVelocity;
            Knocked(SledMath.Hits(spec, SledMath.Lost(beforeHit.x, beforeHit.z, now.x, now.z)), beforeHit); // it stops and they don't
        }

        void Knocked(RideKnock knock, Vector3 thrown)
        {
            if (knock == RideKnock.Throws) Rider.KnockDown(thrown + Vector3.up * 2f);
            else if (knock == RideKnock.Drops) Rider.Hands.Drop(thrown);
        }
    }
}
