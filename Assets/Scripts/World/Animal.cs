using System.Collections.Generic;
using Downhill.Animation;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.World
{
    /// <summary>
    /// A goat, cow or pig on the mountain. On the host it is a real body, so cars shove it and it can carry a player,
    /// and AnimalMind says where it goes when nobody is on it. Everywhere else it only shows what the host sends.
    /// MountainLife makes it and runs it.
    /// </summary>
    [DefaultExecutionOrder(-20)] // in place before its rider
    public class Animal : Ridable
    {
        const float CastRadius = 0.12f, Stride = 0.3f; // as for PlayerWalker
        const float KnockedOver = 3.5f; // change in its speed that lays it out, m/s
        const float ThinkEvery = 0.2f;

        static readonly List<Animal> all = new List<Animal>();
        /// <summary>Every animal near enough to be there.</summary>
        public static IReadOnlyList<Animal> All => all;
        static PhysicsMaterial slippery;

        public int Id { get; private set; }
        public AnimalKind Kind { get; private set; }
        public AnimalSpec Spec { get; private set; }
        public override float HalfWidth => Spec.halfWidth;
        public override float Reach => Spec.reach;
        public override float Height => Spec.height;
        // A leg each side, holding on to its neck.
        public override Vector3 FootPoint => new Vector3(Spec.halfWidth + 0.08f, -0.42f, 0.1f);
        public override Vector3 HoldPoint => new Vector3(0f, 0.18f, 0.36f);
        /// <summary>Its legs' outlines, for finding how near someone is.</summary>
        public CapsuleCollider[] Shapes { get; private set; }
        public bool Dazed { get; private set; }
        /// <summary>It isn't where it started, so clients need telling.</summary>
        public bool Moved { get; private set; }
        /// <summary>Which of the run's cargo it is, if it broke out of a crate, or 0. Such a one is caught, not ridden.</summary>
        public int CargoId { get; private set; }
        /// <summary>Moving, or doing something worth telling clients about at once.</summary>
        public bool Busy => awake && (Rider != null || Dazed || panicking || Body.linearVelocity.sqrMagnitude > 0.01f);

        MountainLife life;
        AnimalMind mind;
        Temper temper;
        AnimalAnimator animator;
        Transform model;
        LifeTrack track;
        Vector3 up = Vector3.up; // the ground's, in the mountain's space
        float heading, noGroundUntil, thinkIn, tipped, steerX, steerZ, load;
        bool awake, panicking, jump, wasRidden, heardOf;

        public static Animal Make(MountainLife life, GameObject prefab, Transform parent, int id, AnimalKind kind, MapPoint at, ulong seed)
        {
            var go = new GameObject(kind.ToString());
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = life.Ground(at);
            var animal = go.AddComponent<Animal>();
            animal.SetUp(life, prefab, id, kind, at, seed);
            return animal;
        }

        /// <summary>Makes one that has just broken out of its crate here and is running off. On a client the host says where to.</summary>
        internal static Animal MakeRunaway(MountainLife life, GameObject prefab, Transform parent, int id, AnimalKind kind, Vector3 at, int cargoId)
        {
            var animal = Make(life, prefab, parent, id, kind, new MapPoint(at.x, at.z), (ulong)cargoId * 104729 + 1);
            animal.CargoId = cargoId;
            animal.transform.localPosition = at;
            float away = animal.heading * Mathf.Deg2Rad;
            animal.mind.Bolt(Mathf.Sin(away), Mathf.Cos(away));
            return animal;
        }

        void SetUp(MountainLife owner, GameObject prefab, int id, AnimalKind kind, MapPoint at, ulong seed)
        {
            life = owner;
            Id = id;
            Kind = kind;
            Spec = AnimalSpec.Of(kind);
            mind = new AnimalMind(Spec, at.X, at.Z, seed);
            temper = new Temper(Spec, seed + 1);
            heading = seed % 360;
            thinkIn = seed % 10 * ThinkEvery / 10f; // so they don't all think at once

            if (slippery == null) slippery = new PhysicsMaterial("Animal") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            Shapes = new CapsuleCollider[2];
            for (int i = 0; i < 2; i++)
            {
                var c = Shapes[i] = gameObject.AddComponent<CapsuleCollider>();
                c.radius = Spec.halfWidth;
                c.height = Spec.height;
                c.center = new Vector3(0f, Spec.height / 2f, i == 0 ? Spec.reach : -Spec.reach);
                c.sharedMaterial = slippery;
            }
            Body = GetComponent<Rigidbody>();
            Body.mass = Spec.weight;
            Body.constraints = RigidbodyConstraints.FreezeRotation;
            Body.isKinematic = true;

            Saddle = new GameObject("Saddle").transform;
            Saddle.SetParent(transform, false);
            Saddle.localPosition = new Vector3(0f, Spec.saddle + 0.07f, -0.05f);
            if (prefab != null)
            {
                model = Instantiate(prefab, transform).transform;
                animator = model.gameObject.AddComponent<AnimalAnimator>();
            }
            transform.localRotation = Facing();
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        Quaternion Facing()
        {
            Vector3 ahead = Vector3.ProjectOnPlane(Quaternion.Euler(0f, heading, 0f) * Vector3.forward, up);
            return Quaternion.LookRotation(ahead, up);
        }

        /// <summary>
        /// Near enough to a player for the host to run it, near enough to the camera to see, and near enough to see it move.
        /// </summary>
        public void SetNear(bool run, bool visible, bool close)
        {
            run |= Rider != null && !MountainLife.Remote;
            if (awake != run)
            {
                awake = run;
                // Held still when nobody is near, as with no friction it would slide off down the mountain.
                Body.isKinematic = !run;
                Body.interpolation = run ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            }
            if (gameObject.activeSelf != (run || visible)) gameObject.SetActive(run || visible);
            if (animator != null) animator.enabled = close;
        }

        // ---------- On the host ----------

        public override void Steer(float x, float z, bool jumpNow, float loadKg)
        {
            steerX = x;
            steerZ = z;
            jump |= jumpNow;
            load = loadKg;
        }

        public void Tick(float dt, List<AnimalMind.Threat> threats)
        {
            if (!awake) return;
            Moved = true;
            Vector3 at = life.ToMap(transform.position);
            bool ridden = Rider != null;
            if (wasRidden && !ridden) mind.Settle(at.x, at.z);
            wasRidden = ridden;

            Vector3 wanted = Vector3.zero;
            if (ridden && !mind.Dazed)
            {
                bool hop = temper.Step(dt);
                float push = Mathf.Min(1f, Mathf.Sqrt(steerX * steerX + steerZ * steerZ));
                jump |= hop && push > 0.3f;
                if (push > 0.1f && !temper.Balking)
                    wanted = Quaternion.Euler(0f, temper.Swerve * push, 0f) * new Vector3(steerX, 0f, steerZ) * Spec.SpeedWith(load);
                panicking = !Grounded;
            }
            else
            {
                jump = false;
                thinkIn -= dt;
                if (thinkIn <= 0f)
                {
                    thinkIn += ThinkEvery;
                    bool onTrail = life.Layout.SurfaceAt(at.x, at.z) == Surface.Trail;
                    mind.Think(ThinkEvery, at.x, at.z, threats, (x, z) =>
                    {
                        var ground = life.Layout.SurfaceAt(x, z);
                        return ground != Surface.Cliff && (mind.Fleeing || onTrail || ground != Surface.Trail);
                    });
                }
                wanted = life.transform.TransformDirection(new Vector3((float)mind.DirX, 0f, (float)mind.DirZ)) * mind.Speed;
                panicking = mind.Fleeing;
            }
            Dazed = mind.Dazed;
            Move(wanted, dt);
            jump = false;
        }

        void Move(Vector3 wanted, float dt)
        {
            float middle = Spec.height / 2f;
            // Starts inside its own shapes, which a cast ignores.
            bool hit = Physics.SphereCast(transform.position + Vector3.up * middle, CastRadius, Vector3.down, out var ground,
                middle - CastRadius + Stride, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore) && ground.normal.y > 0.5f;
            Grounded = hit && Time.time >= noGroundUntil;
            Vector3 normal = Grounded ? ground.normal : Vector3.up;
            up = Vector3.Slerp(up, life.transform.InverseTransformDirection(normal), 1f - Mathf.Exp(-8f * dt));

            if (wanted.sqrMagnitude > 0.01f)
            {
                float to = Quaternion.LookRotation(wanted).eulerAngles.y - life.transform.eulerAngles.y;
                float off = Mathf.Abs(Mathf.DeltaAngle(heading, to));
                heading = Mathf.MoveTowardsAngle(heading, to, Spec.turn * dt);
                // It goes the way it faces, and slows down to turn sharply.
                wanted = life.transform.rotation * Quaternion.Euler(0f, heading, 0f) * Vector3.forward * (wanted.magnitude * Mathf.Lerp(1f, 0.25f, off / 120f));
            }

            if (Grounded)
            {
                Vector3 velocity = Body.linearVelocity;
                Vector3 along = Vector3.ProjectOnPlane(wanted, normal).normalized * wanted.magnitude;
                Vector3 now = Vector3.ProjectOnPlane(velocity, normal);
                now = Vector3.MoveTowards(now, along, (Dazed ? 4f : Spec.acceleration) * dt);
                if (jump && !Dazed)
                {
                    now.y = Mathf.Max(now.y, 0f) + Spec.jump * CarryMath.Handling(Rider != null ? load : 0f).jump;
                    noGroundUntil = Time.time + 0.25f;
                }
                else
                {
                    float gap = Mathf.Max(0f, ground.distance - (middle - CastRadius) - 0.02f);
                    now += normal * Mathf.Min(0f, Vector3.Dot(velocity, normal)) - normal * Mathf.Min(gap / dt, 2f) * 0.5f;
                    now -= Vector3.ProjectOnPlane(Physics.gravity, normal) * dt; // nothing else holds it on a slope
                }
                Body.linearVelocity = now;
            }
            Body.MoveRotation(life.transform.rotation * Facing());
        }

        void OnCollisionEnter(Collision collision)
        {
            if (MountainLife.Remote || !awake || collision.contactCount == 0) return;
            float change = collision.impulse.magnitude / Body.mass;
            if (Rider != null && Rider.Hands.Held != null) Rider.Hands.Held.Knock(change);
            // Hit by something, or a very long drop.
            if (change < (collision.rigidbody != null ? KnockedOver : KnockedOver * 2.5f)) return;
            mind.Hit();
            Dazed = true;
            if (Rider != null) Rider.KnockDown(Body.linearVelocity + Vector3.up * 2f);
        }

        // ---------- Everywhere ----------

        public LifeEntry Report()
        {
            Vector3 p = transform.localPosition;
            return new LifeEntry
            {
                id = (ushort)Id, x = p.x, y = p.y, z = p.z, yaw = heading,
                state = (byte)((panicking ? LifeEntry.Panicking : 0) | (Dazed ? LifeEntry.Dazed : 0)),
            };
        }

        public void Hear(in LifeEntry e)
        {
            track.Hear(e, Time.time);
            heardOf = true;
            if (!gameObject.activeSelf) transform.localPosition = new Vector3(e.x, e.y, e.z); // or nobody would notice it come into sight
            panicking = (e.state & LifeEntry.Panicking) != 0;
            Dazed = (e.state & LifeEntry.Dazed) != 0;
        }

        void Update()
        {
            if (MountainLife.Remote && heardOf)
            {
                track.Step(Time.deltaTime);
                heading = track.yaw;
                var at = new Vector3(track.x, track.y, track.z);
                // Leans with the hill, which the host needn't send. Level in the air.
                Vector3 slope = at.y - life.Ground(new MapPoint(at.x, at.z)).y < 0.5f ? life.GroundNormal(new MapPoint(at.x, at.z)) : Vector3.up;
                up = Vector3.Slerp(up, slope, 1f - Mathf.Exp(-8f * Time.deltaTime));
                transform.localPosition = at;
                transform.localRotation = Facing();
            }
            if (animator != null) animator.Panicking = panicking || Dazed;
            if (model == null) return;
            float side = Mathf.MoveTowards(tipped, Dazed ? 1f : 0f, Time.deltaTime * 4f);
            if (side == tipped) return;
            tipped = side;
            float angle = Mathf.SmoothStep(0f, 1f, tipped);
            model.localRotation = Quaternion.Euler(0f, 0f, 90f * angle);
            model.localPosition = new Vector3(0f, Spec.halfWidth * angle, 0f); // its side is on the ground, not its middle
        }
    }
}
