using System;
using System.Collections.Generic;
using Downhill.Animation;
using Downhill.Cargo;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// A player out of their car. An upright capsule with real mass, so cars shove it, it can stand on a moving
    /// roof, and a hard enough knock turns it into a ragdoll until it gets up. The machine simulating the cars
    /// simulates this too. Everywhere else it only shows what the host sends.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(WalkerHands))]
    public class PlayerWalker : MonoBehaviour
    {
        [Tooltip("The player model, a child with a PlayerAnimator and a PlayerRagdoll. Can be missing.")]
        public PlayerAnimator model;

        [Header("Moving")]
        public float runSpeed = 4.8f;
        [Tooltip("With the sprint button held. Heavy cargo slows this down as much as running.")]
        public float sprintSpeed = 7f;
        public float acceleration = 30f;
        [Tooltip("Steering in the air, m/s^2. This, jumping, turning and staying upright all get worse with a load: see CarryMath.")]
        public float airAcceleration = 5f;
        public float jumpSpeed = 4.2f;
        [Tooltip("Steepest ground to stand on, degrees. Anything steeper is slid down.")]
        public float maxSlope = 50f;
        public float turnSpeed = 720f;

        [Header("Falling over")]
        [Tooltip("Change in speed that knocks them down, m/s. A car needs about half as much.")]
        public float knockDownSpeed = 7f;

        const float CastRadius = 0.25f, Stride = 0.25f; // how far below the feet still counts as standing
        const float LandingSpeed = 3.5f; // coming down faster than this is falling, until something stops them
        static readonly Collider[] near = new Collider[32];

        static readonly List<PlayerWalker> all = new List<PlayerWalker>();
        /// <summary>Everyone who is out of their car's driving seat.</summary>
        public static IReadOnlyList<PlayerWalker> All => all;

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        /// <summary>False on network clients, as for CarController.</summary>
        public bool Simulate { get; set; } = true;
        public Rigidbody Body { get; private set; }
        /// <summary>Their own car, whichever they got out of. On clients it is set once both have arrived.</summary>
        public CarBoarding Car { get; set; }
        public WalkerHands Hands { get; private set; }
        public bool Limp { get; private set; }
        /// <summary>How fast they were thrown when last knocked down.</summary>
        public Vector3 ThrownAt { get; private set; }
        public bool Grounded { get; private set; }
        /// <summary>What they are standing on, if it can move.</summary>
        public Rigidbody StandingOn => Grounded ? ground.rigidbody : null;
        /// <summary>What they carry weighs this much, kg. 0 with empty arms. Right on every machine, as are Grounded, Stumbling and OnIce.</summary>
        public float HeldKg => Hands.HeldKg;
        /// <summary>A knock has just nearly put them on the ground, so they are slow for a moment.</summary>
        public bool Stumbling { get; private set; }
        /// <summary>They stand on an iced-over mountain, where it is hard to get going and harder to stop.</summary>
        public bool OnIce => onIce && Grounded && !Limp && !Riding;
        /// <summary>Their voice can be heard, so their mouth moves.</summary>
        public bool Talking { get; set; }
        /// <summary>What a camera should look at.</summary>
        public Vector3 Focus => Limp && ragdoll != null && ragdoll.Hips != null
            ? ragdoll.Hips.position + Vector3.up * 0.4f
            : transform.position + Vector3.up * 1.3f;

        /// <summary>The animal, sled or car seat they are on, if any.</summary>
        public Ridable Mount { get; private set; }
        public bool Riding { get; private set; }
        /// <summary>The way they faced before they got on.</summary>
        public Vector3 Facing { get; private set; } = Vector3.forward;
        /// <summary>For being dragged behind a car.</summary>
        public RopeGrab Rope { get; private set; }
        public EmoteState Emotes { get; } = new EmoteState();

        CapsuleCollider capsule;
        PlayerRagdoll ragdoll;
        WalkInputState input;
        RaycastHit ground;
        bool onIce;
        JumpTimer jumping;
        float limpTime, noGroundUntil, offGround, stumbleLeft;
        CarPaint wardrobe;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            capsule = GetComponent<CapsuleCollider>();
            Hands = GetComponent<WalkerHands>();
            Rope = gameObject.AddComponent<RopeGrab>();
            gameObject.AddComponent<Sound.FootSounds>();
            if (model != null) ragdoll = model.GetComponent<PlayerRagdoll>();
        }

        // While limp the model isn't a child, so it has to be cleared up by hand.
        void OnDestroy()
        {
            if (wardrobe != null) wardrobe.Changed -= Redress;
            if (model != null && model.transform.parent != transform) Destroy(model.gameObject);
        }

        /// <summary>One-shot buttons are kept until the next physics tick reads them.</summary>
        public void SetInput(WalkInputState state)
        {
            WalkMath.Limit(ref state.moveX, ref state.moveZ);
            state.jumpPressed |= input.jumpPressed;
            state.usePressed |= input.usePressed;
            input = state;
        }

        /// <summary>Looks like the driver of this car, and changes when they do.</summary>
        public void Wear(CarPaint paint)
        {
            if (wardrobe != null) wardrobe.Changed -= Redress;
            wardrobe = paint;
            wardrobe.Changed += Redress;
            Redress();
        }

        void Redress()
        {
            if (model != null) model.Dress(wardrobe.Look, wardrobe.Color);
        }

        void FixedUpdate()
        {
            if (!Simulate) return;
            offGround = Grounded || Limp || Riding ? 0f : offGround + Time.fixedDeltaTime;
            Emotes.Tick(Time.fixedDeltaTime, EmoteBlocks());
            bool jump = input.jumpPressed, use = input.usePressed;
            input.jumpPressed = input.usePressed = false;
            stumbleLeft = Limp || Riding ? 0f : stumbleLeft - Time.fixedDeltaTime;
            Stumbling = stumbleLeft > 0f;
            if (Limp || Riding) jumping = default;
            if (Limp) { Tumble(); return; }
            if (Riding && Mount == null) { GetOff(); return; }
            if (use && Hands.Use()) return; // got in the car, or on or off something
            if (Riding)
            {
                Mount.Steer(input.moveX, input.moveZ, jump, HeldKg);
                SitOnMount();
                return;
            }

            FindGround();
            Move(jumping.Tick(jump, Grounded, Time.fixedDeltaTime), Time.fixedDeltaTime);
        }

        /// <summary>Asks to emote. Only where they are simulated, which is where it is decided.</summary>
        public void RequestEmote(Emote emote)
        {
            if (Simulate) Emotes.Request(emote, EmoteBlocks());
        }

        EmoteBlock EmoteBlocks()
        {
            var block = EmoteBlock.None;
            if (Limp) block |= EmoteBlock.Limp;
            if (Riding && Mount is CarSeat seat && seat != null)
            {
                // Leaning is no reason to stop, but a hand on the wheel is.
                if (seat.Grabbing) block |= EmoteBlock.Carrying;
                return block | EmoteBlock.Seated;
            }
            if (Riding) block |= EmoteBlock.Riding;
            if (Rope.IsHeld) block |= EmoteBlock.Dragged;
            if (Hands.Held != null) block |= EmoteBlock.Carrying;
            if (offGround > 0.2f) block |= EmoteBlock.Airborne; // not every bump
            // Against what they stand on, so riding on a roof isn't moving.
            bool sliding = !Body.isKinematic && Vector3.ProjectOnPlane(Body.linearVelocity - (Grounded ? GroundVelocity() : Vector3.zero), Vector3.up).sqrMagnitude > 1f;
            if (sliding || input.moveX * input.moveX + input.moveZ * input.moveZ > 0.01f || input.jumpPressed || input.usePressed)
                block |= EmoteBlock.Moving;
            return block;
        }

        void FindGround()
        {
            float middle = capsule.center.y;
            // Starts inside our own capsule, which a cast ignores.
            bool hit = Physics.SphereCast(transform.position + Vector3.up * middle, CastRadius, Vector3.down, out ground,
                middle - CastRadius + Stride, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore);
            Grounded = hit && Time.time >= noGroundUntil && Vector3.Angle(ground.normal, Vector3.up) <= maxSlope;
            // Leave a real landing to the physics. Catching them just above the ground would make every fall a soft one.
            if (Grounded && Simulate && Vector3.Dot(Body.linearVelocity - GroundVelocity(), ground.normal) < -Mathf.Min(LandingSpeed, KnockLimit * WalkMath.StumbleShare)) Grounded = false;
            // The same ground that is slippery for tyres.
            onIce = Grounded && CarController.Icy && CarController.SurfaceUnder?.Invoke(ground) != null;
        }

        /// <summary>The knock it takes to put them on the ground, with what they carry.</summary>
        float KnockLimit => knockDownSpeed * CarryMath.Handling(HeldKg).balance;

        Vector3 GroundVelocity() => ground.rigidbody != null ? ground.rigidbody.GetPointVelocity(ground.point) : Vector3.zero;

        void Move(bool jump, float dt)
        {
            var handling = CarryMath.Handling(HeldKg);
            float topSpeed = (input.sprint ? sprintSpeed : runSpeed) * handling.speed * (Stumbling ? WalkMath.StumbleSpeed : 1f);
            Vector3 wanted = new Vector3(input.moveX, 0f, input.moveZ) * topSpeed;
            Vector3 velocity = Body.linearVelocity;
            if (Grounded)
            {
                Vector3 carried = GroundVelocity();
                velocity -= carried;
                Vector3 alongSlope = Vector3.ProjectOnPlane(wanted, ground.normal).normalized * wanted.magnitude;
                // Dragged by a car they can lean against it, but not stop it.
                float grip = Rope.IsHeld ? SledMath.DraggedGrip : acceleration * handling.acceleration;
                if (OnIce) grip *= WalkMath.IceGrip(stopping: wanted.sqrMagnitude < 0.01f);
                Vector3 along = Vector3.MoveTowards(Vector3.ProjectOnPlane(velocity, ground.normal), alongSlope, grip * dt);
                if (Rope.IsHeld && along.magnitude > SledMath.TripSpeed) { KnockDown(Body.linearVelocity); return; }
                along = jump || wanted.sqrMagnitude < 0.01f ? StopLeaning(along) : LeanOnCar(along, wanted.normalized, carried, dt);
                if (jump)
                {
                    along.y = Mathf.Max(along.y, 0f) + jumpSpeed * handling.jump;
                    velocity = along;
                    noGroundUntil = Time.time + 0.2f;
                }
                else if (wanted.sqrMagnitude > 0.01f && !Rope.IsHeld && StepUp(wanted.normalized, wanted.magnitude * dt))
                {
                    velocity = Vector3.ProjectOnPlane(along, Vector3.up);
                }
                else
                {
                    // Follow the ground down over bumps rather than skipping off each one.
                    float gap = Mathf.Max(0f, ground.distance - (capsule.center.y - CastRadius) - 0.02f);
                    velocity = along - ground.normal * Mathf.Min(gap / dt, 3f);
                    // Cancels the pull downhill that this physics step is about to add. Nothing else would, without friction.
                    velocity -= Vector3.ProjectOnPlane(Physics.gravity, ground.normal) * dt;
                }
                velocity += carried;
            }
            else
            {
                StopLeaning(velocity);
                if (jump) // they have only just left the ground
                {
                    velocity.y = Mathf.Max(velocity.y, 0f) + jumpSpeed * handling.jump;
                    noGroundUntil = Time.time + 0.2f;
                }
                if (wanted.sqrMagnitude > 0.01f)
                {
                    Vector3 flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
                    // Steers, but never brakes someone thrown faster than they can walk. Nor does it take anyone past
                    // that speed, or hopping along with a piano would beat carrying it.
                    Vector3 steered = Vector3.ClampMagnitude(flat + wanted.normalized * (airAcceleration * handling.speed * dt), Mathf.Max(flat.magnitude, wanted.magnitude));
                    velocity += steered - flat;
                }
            }
            Body.linearVelocity = velocity;

            // In first person they face the way they look, as that is what they reach for.
            bool faces = WalkMath.TryFacing(input.facing, out float yaw);
            if (faces || wanted.sqrMagnitude > 0.01f)
                Body.MoveRotation(Quaternion.RotateTowards(Body.rotation, faces ? Quaternion.Euler(0f, yaw, 0f) : Quaternion.LookRotation(wanted), turnSpeed * handling.turn * dt));
        }

        // ---------- Pushing cars ----------

        CarController leaning, leantOn; // the car they walk into, and the last one
        CarPush lifting;        // the one they help back onto its wheels
        Vector3 leanWay;
        float leanFor, leantAt = -10f, nextPushShown;

        Vector3 StopLeaning(Vector3 along)
        {
            leaning = null;
            lifting = null;
            leanFor = 0f;
            return along;
        }

        /// <summary>
        /// Walking into a car pushes it, with free hands and only as hard as PushMath says. Walking alone would shove it with
        /// far more than that, and at a run, so they never move into a car faster than it moves away.
        /// </summary>
        /// <param name="along">How they would move, seen from what they stand on, which moves with <paramref name="carried"/>.</param>
        /// <returns>How they move instead.</returns>
        Vector3 LeanOnCar(Vector3 along, Vector3 way, Vector3 carried, float dt)
        {
            const float thin = 0.2f, touching = 0.1f;
            bool free = Hands.Held == null && !Rope.IsHeld && !Stumbling;
            Vector3 at = transform.position + Vector3.up;
            // A car that is on its way up has left their hands. Their feet stay where they are, so it can only fall back in front of them.
            if (lifting != null && lifting.IsRighting && free && Vector3.Dot(way, leanWay) > 0.5f)
            {
                leanFor += dt;
                if (lifting.Press(leanWay, at, PushEffort())) { ShowPush(); return Vector3.zero; }
            }
            lifting = null;

            float inFront = Hands.Held != null ? Mathf.Max(0f, Hands.HoldPoint(Hands.Held).z + Hands.Held.Box.size.z * 0.5f - capsule.radius) : 0f;
            float skin = capsule.radius - thin, look = skin + touching + inFront + Mathf.Max(0f, Vector3.Dot(along, way)) * dt;
            Vector3 feet = Body.position;
            if (!Physics.CapsuleCast(feet + Vector3.up * 0.45f, feet + Vector3.up * 1.3f, thin, way, out var hit, look, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore)
                || hit.rigidbody == null || hit.rigidbody == ground.rigidbody || !hit.rigidbody.TryGetComponent(out CarController car)) return StopLeaning(along);
            Vector3 into = Vector3.ProjectOnPlane(-hit.normal, Vector3.up);
            if (into.sqrMagnitude < 0.1f || Vector3.Dot(way, into = into.normalized) < 0.5f) return StopLeaning(along);

            float gap = hit.distance - skin - inFront;
            Vector3 slope = Vector3.ProjectOnPlane(into, ground.normal).normalized;
            float now = Vector3.Dot(along, slope), most = Mathf.Max(0f, Vector3.Dot(hit.rigidbody.GetPointVelocity(hit.point) - carried, into) + Mathf.Max(0f, gap) / dt);
            if (now > most) along -= slope * (now - most);

            if (!free || gap > touching) return StopLeaning(along);
            if (car != leaning) leanFor = 0f;
            (leaning, leantOn, leanWay, leantAt) = (car, car, into, Time.time);
            leanFor += dt;
            float effort = PushEffort();
            if (effort <= 0f) return along;
            var push = CarPush.On(car);
            ShowPush();
            if (!push.Press(into, hit.point, effort)) return along;
            lifting = push;
            return Vector3.zero;
        }

        float PushEffort() => PushMath.Effort(leanFor) * (OnIce ? WalkMath.IceGrip(stopping: false) : 1f);

        /// <summary>Started again before it ends for as long as they push, so that nobody has to be told when they stop.</summary>
        void ShowPush()
        {
            leantAt = Time.time;
            if (Time.time < nextPushShown) return;
            nextPushShown = Time.time + PlayerPose.PushSeconds * 0.6f;
            Act(PlayerMove.Push);
        }

        /// <summary>The car they have their hands on, going slowly: it may shove them but not knock them down.</summary>
        bool IsPushedGently(Collision collision) => leantOn != null && collision.rigidbody == leantOn.Body && Time.time - leantAt < 0.5f
            && collision.rigidbody.GetPointVelocity(collision.GetContact(0).point).magnitude < PushMath.Harmless;

        /// <summary>
        /// They have begun something that everyone should see. Only on the machine simulating them: whatever sends moves to the
        /// others has to do it from here.
        /// </summary>
        void Act(PlayerMove move)
        {
            if (model != null) model.Play(move);
        }

        /// <summary>
        /// Puts them on top of a low ledge they are walking into, which a round-bottomed capsule would only push against.
        /// Only for the scenery: anything loose gets pushed.
        /// </summary>
        /// <param name="way">The level direction they walk in.</param>
        bool StepUp(Vector3 way, float distance)
        {
            const float slim = 0.02f; // a little smaller than they are, so it doesn't start in what they already touch
            float radius = capsule.radius;
            Vector3 feet = Body.position, middle = feet + Vector3.up * (radius + slim);
            if (!Physics.SphereCast(middle, radius - slim, way, out var wall, distance + 0.05f + slim, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore)) return false;
            if (wall.rigidbody != null || Vector3.Angle(wall.normal, Vector3.up) <= maxSlope) return false;

            // From above, just past its edge. Inside something taller, the ray finds nothing this high.
            Vector3 over = wall.point + way * 0.06f;
            over.y = feet.y + WalkMath.StepHeight + 0.05f;
            if (!Physics.Raycast(over, Vector3.down, out var top, WalkMath.StepHeight + 0.05f, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore) || top.rigidbody != null) return false;
            float height = top.point.y - feet.y;
            if (!WalkMath.IsStep(height, Vector3.Angle(top.normal, Vector3.up), maxSlope)) return false;

            // Far enough over the edge to be standing on it.
            float ahead = Mathf.Max(0f, Vector3.Dot(wall.point - feet, way) - 0.1f);
            Vector3 to = feet + way * ahead + Vector3.up * (height + slim);
            if (Body.SweepTest(Vector3.up, out _, height + slim, QueryTriggerInteraction.Ignore)) return false; // what they carry needs room too
            int count = Physics.OverlapCapsuleNonAlloc(to + Vector3.up * radius, to + Vector3.up * (capsule.height - radius), radius - slim, near, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (near[i].attachedRigidbody != Body) return false;
            Body.position = to;
            return true;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!Simulate || Limp || collision.contactCount == 0) return;
            float change = collision.impulse.magnitude / Body.mass;
            if (change > 1.5f) Emotes.Stop();
            // Before they can be knocked over, because dropped cargo is safe for a moment.
            if (Hands.Held != null && Hands.IsHeldShape(collision.GetContact(0).thisCollider)) Hands.Held.Knock(change);
            if (IsPushedGently(collision)) return;
            // Landing on a moving roof is a landing, not being run over.
            bool fromTheSide = Mathf.Abs(collision.GetContact(0).normal.y) < 0.6f;
            float hitBy = fromTheSide && collision.rigidbody != null ? collision.rigidbody.linearVelocity.magnitude : 0f;
            if (WalkMath.KnocksDown(change, hitBy, KnockLimit)) KnockDown(Body.linearVelocity);
            else if (WalkMath.Stumbles(change, hitBy, KnockLimit)) stumbleLeft = WalkMath.StumbleSeconds;
        }

        /// <summary>Network clients: what the host says, for how they look.</summary>
        public void ShowStumble(bool on) => Stumbling = on;

        /// <summary>Goes limp, thrown at this speed. The host decides when they get up. Clients are told.</summary>
        public void KnockDown(Vector3 velocity)
        {
            if (Limp || ragdoll == null) return;
            Emotes.Stop();
            Rope.LetGo();
            if (Riding)
            {
                LeaveMount();
                transform.position += Vector3.up * HipHeight; // clear of the animal's back
            }
            if (Simulate) Hands.Drop(velocity);
            // Loose, so moving this object doesn't drag the tumbling body about.
            capsule.enabled = false;
            model.transform.SetParent(null, true);
            ragdoll.Go(velocity);
            if (!ragdoll.Limp) { Reattach(); return; }
            Limp = true;
            Grounded = false;
            ThrownAt = velocity;
            limpTime = 0f;
            if (Simulate) Body.isKinematic = true;
        }

        void Tumble()
        {
            limpTime += Time.fixedDeltaTime;
            // The body's place on the host is the one that counts.
            transform.position = ragdoll.Hips.position;
            if (!WalkMath.ShouldGetUp(limpTime, ragdoll.Hips.linearVelocity.magnitude)) return;
            if (RoomToStand()) GetUp();
            else if (limpTime > 8f && Car != null) MoveTo(Car.RescueSpot()); // stuck under something
        }

        /// <summary>Nothing above where they lie, such as a car that stopped on top of them.</summary>
        bool RoomToStand()
        {
            Vector3 at = ragdoll.Hips.position;
            int count = Physics.OverlapCapsuleNonAlloc(at + Vector3.up * 0.4f, at + Vector3.up * 1.2f, CastRadius, near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!near[i].transform.IsChildOf(model.transform)) return false;
            return true;
        }

        public void GetUp()
        {
            if (!Limp) return;
            Limp = false;
            ragdoll.GetUp(); // stands the model on the ground where it lies
            if (Simulate)
            {
                transform.SetPositionAndRotation(model.transform.position + Vector3.up * 0.02f, model.transform.rotation);
                Body.position = transform.position;
                Body.rotation = transform.rotation;
                Body.isKinematic = false;
                Body.linearVelocity = Vector3.zero;
            }
            Reattach();
        }

        void Reattach()
        {
            model.transform.SetParent(transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            capsule.enabled = true;
        }

        // ---------- Riding ----------

        // As well as in LateUpdate, so that cargo they hold finds them in the right place.
        void Update()
        {
            if (Riding && Mount != null) SitOnMount();
        }

        const float HipHeight = 0.66f;

        /// <summary>Climbs on an animal or a sled. The host decides; clients are told, and each sits them on its own copy of it.</summary>
        public void Ride(Ridable animal)
        {
            if (Limp || animal == null || Mount == animal || Simulate && animal.Rider != null) return;
            LeaveMount();
            Rope.LetGo();
            Facing = transform.forward;
            Mount = animal;
            Riding = true;
            animal.Rider = this;
            capsule.enabled = false; // the animal is what gets hit now
            Hands.Reshape();
            if (Simulate)
            {
                Body.isKinematic = true;
                Body.interpolation = RigidbodyInterpolation.None;
            }
            if (model != null) model.Seat = animal.Saddle;
            SitOnMount();
        }

        /// <summary>Gets off beside the animal, or behind it if there's no room.</summary>
        public void GetOff()
        {
            var animal = Mount;
            LeaveMount();
            if (!Simulate) return;
            if (animal == null)
            {
                transform.position = Body.position = transform.position + Vector3.up * 0.3f; // their feet may have been in the ground
                return;
            }
            Vector3 velocity = animal.Body.linearVelocity;
            float side = animal.HalfWidth + 0.45f, behind = animal.Reach + animal.HalfWidth + 0.5f;
            Vector3 to = animal.transform.position + Vector3.up * (animal.Height + 0.1f); // on its back, if nowhere else
            bool found = animal.FindExit(out Vector3 exit);
            if (found) to = exit;
            foreach (var spot in new[] { new Vector3(-side, 0f, 0f), new Vector3(side, 0f, 0f), new Vector3(0f, 0f, -behind) })
            {
                if (found) break;
                Vector3 above = animal.transform.TransformPoint(spot) + Vector3.up * 1.2f;
                if (!Physics.Raycast(above, Vector3.down, out var hit, 2.4f, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore)) continue;
                Vector3 feet = hit.point + Vector3.up * 0.05f;
                if (Physics.CheckCapsule(feet + Vector3.up * 0.4f, feet + Vector3.up * 1.3f, 0.27f, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore)) continue;
                to = feet;
                break;
            }
            transform.position = Body.position = to;
            Body.linearVelocity = velocity;
            if (velocity.magnitude >= animal.TumbleSpeed) KnockDown(velocity + Vector3.up * 2f);
        }

        /// <summary>Stops riding, wherever they are.</summary>
        void LeaveMount()
        {
            if (!Riding) return;
            Rope.LetGo(); // it was tied to what they sat on
            Riding = false;
            if (Mount != null && Mount.Rider == this) Mount.Rider = null;
            Mount = null;
            capsule.enabled = true;
            Hands.Reshape();
            float yaw = transform.eulerAngles.y;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f); // the animal may have been on a slope
            if (Simulate)
            {
                Body.rotation = transform.rotation;
                Body.isKinematic = false;
                Body.interpolation = RigidbodyInterpolation.Interpolate;
            }
            if (model == null) return;
            model.Seat = null;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
        }

        /// <summary>Moves with the animal, holding on to it or to what they carry.</summary>
        void SitOnMount()
        {
            Transform saddle = Mount.Saddle;
            transform.SetPositionAndRotation(saddle.position - saddle.up * HipHeight, saddle.rotation);
            if (model == null) return;
            Vector3 foot = Mount.FootPoint;
            model.leftFoot = saddle.TransformPoint(new Vector3(-foot.x, foot.y, foot.z));
            model.rightFoot = saddle.TransformPoint(foot);
            float reach = 0.13f;
            Vector3 hold = saddle.TransformPoint(Mount.HoldPoint);
            if (Hands.Held != null)
            {
                reach = Mathf.Min(0.3f, Hands.Held.Box.size.x * 0.5f);
                hold = transform.TransformPoint(Hands.HoldPoint(Hands.Held) + new Vector3(0f, Hands.Held.Box.size.y * 0.4f, -Hands.Held.Box.size.z * 0.3f));
            }
            model.leftHand = hold - saddle.right * reach;
            model.rightHand = hold + saddle.right * reach;
            model.leanRight = 0f;
            model.lookRight = 0f;
            model.leanForward = 8f;
            model.Falling = Simulate && !Mount.Grounded;
            Mount.Pose(model);
        }

        /// <summary>Puts them somewhere else, on their feet and still.</summary>
        public void MoveTo(Vector3 position)
        {
            GetUp();
            LeaveMount();
            Rope.LetGo();
            Emotes.Cancel();
            transform.position = Body.position = position;
            Body.linearVelocity = Vector3.zero;
        }

        void LateUpdate()
        {
            if (Riding && Mount == null) GetOff(); // its mountain was taken down
            if (Riding) SitOnMount();
            if (model != null)
            {
                model.Talking = Talking;
                model.Carrying = Hands.Held != null;
                model.HeldKg = HeldKg;
                model.Stumbling = Stumbling;
                model.Emote = Emotes.Current;
                model.EmoteSerial = Emotes.Serial;
            }
            if (model == null || Limp || Riding) { inHands = null; return; }
            if (!Simulate) FindGround();
            ShowGround();
            ShowHands();
        }

        // ---------- How they look on foot, on every machine ----------

        CarController platform; // the car they stand on, or jumped up from
        WorldCargo inHands;     // what is in their hands, or has just left them

        /// <summary>
        /// Tells the model what is under it. Not Grounded: here on the host that also depends on how fast they fall, and
        /// for clients it reaches too far down to see a jump with something heavy.
        /// </summary>
        void ShowGround()
        {
            const float lookDown = 3f;
            float middle = capsule.center.y;
            bool found = Physics.SphereCast(transform.position + Vector3.up * middle, CastRadius, Vector3.down, out var below,
                middle - CastRadius + lookDown, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore);
            model.Gap = found ? Mathf.Max(0f, below.distance - (middle - CastRadius)) : float.PositiveInfinity;
            model.TooSteep = found && model.Gap < Stride && Vector3.Angle(below.normal, Vector3.up) > maxSlope;
            model.OnIce = OnIce;
            model.Falling = false; // only for sitting: the model works it out by itself on foot

            // Standing on a moving car isn't running, and jumping on its roof isn't flying past it.
            var under = found && below.rigidbody != null ? below.collider.GetComponentInParent<CarController>() : null;
            if (Grounded || under != platform) platform = Grounded ? under : null;
            model.OnVehicle = platform != null;
            model.groundVelocity = platform != null ? platform.Velocity : Vector3.zero;
        }

        /// <summary>Tells the model where its hands go: on what it carries, picks up or puts down, or on a rope.</summary>
        void ShowHands()
        {
            if (Hands.Held != null) inHands = Hands.Held;
            else if (inHands != null && inHands.Leaving != Hands) inHands = null;
            model.reaching = false;
            if (inHands != null)
            {
                bool leaving = Hands.Held == null;
                Vector3 size = inHands.Box.size;
                // Measured the way they face, even while the item still turns: hands never have to change sides.
                var palm = PlayerPose.Grip(size.x, size.y, size.z, CarryMath.HoldHeight(size.y));
                Vector3 middle = inHands.ShownMiddle;
                Vector3 to = new Vector3(palm.X, palm.Y - size.y * 0.5f, palm.Z);
                model.leftHand = middle + transform.rotation * new Vector3(-to.x, to.y, to.z);
                model.rightHand = middle + transform.rotation * to;
                model.reaching = inHands.Moving;
                model.grip = leaving ? HandOver.LettingGo(inHands.Moved) : 1f;
                return;
            }
            model.grip = Rope.IsHeld ? 1f : 0f;
            model.leftHand = Rope.HeldAt - transform.right * 0.04f;
            model.rightHand = Rope.HeldAt + transform.right * 0.04f + transform.forward * 0.08f;
        }

        /// <summary>How fast what they stand on moves.</summary>
        internal Vector3 GroundMoves => platform != null ? platform.Velocity : Vector3.zero;

        /// <summary>Where their eyes are, for this machine's player in first person. Nothing should swing through there.</summary>
        internal bool SeesFromInside(out Vector3 eyes)
        {
            eyes = transform.position + Vector3.up * CameraRig.ViewMath.EyesAboveFeet + transform.forward * CameraRig.ViewMath.EyesAhead;
            return model != null && model.SeenFromInside;
        }
    }
}
