using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Makes something ridable that shouldn't be: a shopping cart, a sled, a tea tray, a car door. It goes where the hill
    /// takes it, and the rider can turn it, paddle, and put their feet down to brake. SledMath has the numbers and
    /// the friction, so while someone rides it the physics material has none. Only the machine simulating it moves it.
    /// </summary>
    [DefaultExecutionOrder(-20)] // in place before its rider
    public class Sled : Ridable
    {
        const float RiderKg = 75f, HopSpeed = 2.5f, MaxSpeed = 40f;
        static PhysicsMaterial slippery;

        public RideKind Kind { get; private set; }

        SledSpec spec;
        BoxCollider box;
        PhysicsMaterial resting;
        readonly CapsuleCollider[] runners = new CapsuleCollider[2];
        float restingWeight, steerX, steerZ, load, tipped, noGroundUntil;
        bool ridden, jump;

        public override float HalfWidth => box.size.x * 0.5f;
        public override float Reach => box.size.z * 0.5f;
        public override float Height => box.size.y;
        bool IsCart => Kind == RideKind.ShoppingCart;
        // Legs out in front, holding on to the edges. In a cart they are in the basket.
        public override Vector3 FootPoint => IsCart ? new Vector3(0.14f, 0f, 0.4f) : new Vector3(0.13f, -0.02f, 0.62f);
        public override Vector3 HoldPoint => IsCart ? new Vector3(0f, 0.35f, 0.25f) : new Vector3(0f, 0.12f, 0.4f);

        void Awake() => Body = GetComponent<Rigidbody>();

        /// <summary>Called by LoosePart once the shape is known. Up is Y and it goes along Z.</summary>
        public void SetUp(RideKind kind, BoxCollider shape)
        {
            Kind = kind;
            spec = SledSpec.Of(kind);
            box = shape;
            if (Saddle != null) return;
            Saddle = new GameObject("Saddle").transform;
            Saddle.SetParent(transform, false);
            Saddle.localPosition = new Vector3(0f, IsCart ? 0.6f : Mathf.Min(box.size.y, 0.3f) + 0.1f, IsCart ? -0.1f : -box.size.z * 0.2f);
        }

        public override void Steer(float x, float z, bool jumpNow, float loadKg)
        {
            steerX = x;
            steerZ = z;
            jump |= jumpNow;
            load = loadKg;
        }

        void FixedUpdate()
        {
            if (spec == null || Body.isKinematic) return; // a client's copy, which the host moves
            if (ridden != (Rider != null)) SetRidden(Rider != null);
            if (!ridden) return;

            float dt = Time.fixedDeltaTime;
            Body.mass = spec.weight + RiderKg + load;
            // From above the ground, inside its own shape, which a cast ignores.
            const float above = 0.5f, radius = 0.15f;
            bool hit = Physics.SphereCast(transform.position + Vector3.up * above, radius, Vector3.down, out var ground,
                above - radius + 0.2f, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore) && ground.normal.y > 0.35f;
            Grounded = hit && Time.time >= noGroundUntil;

            Vector3 normal = Grounded ? ground.normal : Vector3.up;
            Vector3 ahead = Vector3.ProjectOnPlane(transform.forward, normal).normalized;
            Vector3 push = new Vector3(steerX, 0f, steerZ);
            SledMath.Controls(Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward, Vector3.up), push, Vector3.up), Mathf.Min(1f, push.magnitude),
                out float steer, out float paddle, out float brake);

            // Lies along the ground, or levels out slowly in the air.
            Body.angularVelocity = Grounded
                ? normal * (steer * spec.turn) + Vector3.Cross(transform.up, normal) * 8f
                : Vector3.MoveTowards(Body.angularVelocity, Vector3.Cross(transform.up, Vector3.up) * 2f + Vector3.up * (steer * spec.turn * 0.5f), 6f * dt);

            if (Grounded && ahead.sqrMagnitude > 0.5f)
            {
                Vector3 right = Vector3.Cross(normal, ahead), velocity = Body.linearVelocity, g = Physics.gravity;
                Vector3 carried = ground.rigidbody != null && !ground.rigidbody.isKinematic ? ground.rigidbody.GetPointVelocity(ground.point) : Vector3.zero;
                velocity -= carried;
                float along = Vector3.Dot(velocity, ahead), across = Vector3.Dot(velocity, right), off = Vector3.Dot(velocity, normal);
                SledMath.Slide(spec, ref along, ref across, Vector3.Dot(g, ahead), Vector3.Dot(g, right), Mathf.Max(0f, -Vector3.Dot(g, normal)), paddle, brake, dt);
                velocity = ahead * along + right * across + normal * off;
                if (jump)
                {
                    velocity += Vector3.up * (HopSpeed * CarryMath.Handling(load).jump);
                    noGroundUntil = Time.time + 0.25f;
                }
                Body.linearVelocity = Vector3.ClampMagnitude(velocity + carried, MaxSpeed);
            }
            jump = false;

            // Upside down, or on its side for too long.
            tipped = transform.up.y < 0.3f ? tipped + dt : 0f;
            if (tipped > 0.4f) Rider.KnockDown(Body.linearVelocity);
        }

        void SetRidden(bool on)
        {
            ridden = on;
            tipped = 0f;
            jump = false;
            steerX = steerZ = 0f;
            if (slippery == null) slippery = new PhysicsMaterial("Sled") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            if (on)
            {
                restingWeight = Body.mass;
                resting = box.sharedMaterial;
                RightItself();
            }
            else
            {
                Body.mass = restingWeight;
                Grounded = false;
            }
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
                    r.center = new Vector3((i == 0 ? -1f : 1f) * (box.size.x * 0.5f - r.radius), r.radius - 0.04f, 0f);
                    r.sharedMaterial = slippery;
                }
                runners[i].enabled = on;
            }
        }

        /// <summary>They pick it up and sit down on it the right way up, facing the way they were.</summary>
        void RightItself()
        {
            Vector3 from = transform.TransformPoint(box.center) + Vector3.up * 0.5f;
            bool hit = Physics.Raycast(from, Vector3.down, out var ground, 2f, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore) && ground.rigidbody != Body;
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

        void OnCollisionEnter(Collision collision)
        {
            if (!ridden || Rider == null || collision.contactCount == 0) return;
            float change = collision.impulse.magnitude / Body.mass;
            if (Rider.Hands.Held != null) Rider.Hands.Held.Knock(change);
            if (change >= spec.throwsAt) Rider.KnockDown(Body.linearVelocity + Vector3.up * 2f);
            else if (change >= spec.dropsAt) Rider.Hands.Drop(Body.linearVelocity);
        }
    }
}
