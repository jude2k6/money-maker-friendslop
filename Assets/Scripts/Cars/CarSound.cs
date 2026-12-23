using Downhill.Cargo;
using Downhill.Controls;
using Downhill.Haptics;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;
using Downhill.Sound;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// What a car sounds like: its engine, tyres, suspension, everything that is broken or hanging off it, its rope, its
    /// cargo and its horn. Every machine works it out for every car, from how the car moves and what state it is in. The
    /// horn and a snapping rope come from CarHorn. The sums are in EngineSound and CarNoise, and SoundStage plays it all.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarSound : MonoBehaviour
    {
        const float SteamTime = 40f, LookEvery = 0.2f;

        CarController car;
        CarDamage damage;
        CarBoarding boarding;
        CarHaptics haptics;
        CarBody body;
        CarAnimator animator;
        CarCargo cargo;
        CarHorn horn;
        TowRope rope;

        EngineKind kind;
        EngineSound engine;
        readonly JoltWatch jolts = new JoltWatch();
        SoundLoop smooth, strained, clatter, steam, roll, slide, grind, loose, load, creak, honk;
        SoundLoop[] all;

        DamageHeard before;
        bool wasWrecked, wasJammed;
        int snaps;
        float steamLeft, heldFor, settledAt;
        Vector3 lastVelocity;
        float push, acceleration, shake, sideways, tension;
        readonly float[] compression = new float[CarDamageState.WheelCount], still = new float[CarDamageState.WheelCount];
        float nextKnock, nextSlam, lastCrash, lastCrashTime = -1f;
        float nextLook;
        Surface ground;
        bool icy, loaded;
        CargoStuff stuff;

        void Awake()
        {
            car = GetComponent<CarController>();
            damage = GetComponent<CarDamage>();
            boarding = GetComponent<CarBoarding>();
            haptics = GetComponent<CarHaptics>();
            body = GetComponent<CarBody>();
            animator = GetComponent<CarAnimator>();
            cargo = GetComponent<CarCargo>();
            horn = GetComponent<CarHorn>();
            rope = GetComponent<TowRope>();
            engine = new EngineSound((ulong)Random.Range(1, int.MaxValue));
            OnBodyChanged();
        }

        void Start()
        {
            // Made after CarFitter has listed the parts of the body, as this isn't one.
            var at = new GameObject("Sounds");
            at.transform.SetParent(transform, false);
            at.transform.localPosition = Vector3.up * 0.7f;
            SoundLoop Loop(SoundBus bus, float far, float importance) => new SoundLoop(at, bus, 12f, far, importance);
            all = new[]
            {
                smooth = Loop(SoundBus.Engines, 120f, 1.5f), strained = Loop(SoundBus.Engines, 140f, 1.5f), clatter = Loop(SoundBus.Engines, 60f, 1.1f),
                steam = Loop(SoundBus.World, 35f, 0.8f),
                roll = Loop(SoundBus.World, 60f, 1f), slide = Loop(SoundBus.World, 80f, 1.2f), grind = Loop(SoundBus.World, 90f, 1.5f),
                loose = Loop(SoundBus.World, 45f, 0.7f), load = Loop(SoundBus.World, 45f, 0.9f), creak = Loop(SoundBus.World, 45f, 1.2f),
                honk = Loop(SoundBus.Horns, 220f, 3f),
            };
            if (isActiveAndEnabled) foreach (var loop in all) SoundStage.Add(loop);
            Settle();
        }

        void OnEnable()
        {
            if (damage != null) damage.Impact += OnImpact;
            if (animator != null) animator.Slammed += OnSlammed;
            if (body != null) body.Changed += OnBodyChanged;
            if (all == null) return; // Start does the rest
            foreach (var loop in all) SoundStage.Add(loop);
            Settle();
        }

        void OnDisable()
        {
            if (damage != null) damage.Impact -= OnImpact;
            if (animator != null) animator.Slammed -= OnSlammed;
            if (body != null) body.Changed -= OnBodyChanged;
            if (all != null) foreach (var loop in all) SoundStage.Remove(loop);
        }

        void OnBodyChanged()
        {
            kind = EngineKind.Of(body != null ? body.Loaner : null);
            engine.Reset();
            settledAt = Time.time + 0.5f; // it is about to be given that body's damage
        }

        /// <summary>Takes the car as it is, without a noise for what happened before we saw it.</summary>
        void Settle()
        {
            car.damage.EnsureArrays();
            before = DamageHeard.Of(car.damage);
            wasWrecked = boarding != null && boarding.Wrecked;
            snaps = horn != null ? horn.State.Snaps : 0;
            wasJammed = horn != null && horn.State.Jammed;
            settledAt = Time.time + 0.5f;
            lastVelocity = car.Velocity;
            jolts.Reset();
            for (int i = 0; i < compression.Length; i++) compression[i] = car.wheels[i].compression;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (all == null || dt <= 0f) return;
            if (Time.time >= nextLook) Look();
            HearDamage();
            Vector3 velocity = car.Velocity;
            float speed = velocity.magnitude, onGround = car.GroundedWheelCount / (float)CarDamageState.WheelCount;
            float wear = CarNoise.EngineWear(car.damage);
            Suspension(dt, speed);
            Engine(dt, velocity, wear);
            Road(dt, velocity, speed, onGround);
            Rope(dt);
            Load();
            Horn(dt, wear);
        }

        /// <summary>What it is standing on and carrying, which needn't be looked up every frame.</summary>
        void Look()
        {
            nextLook = Time.time + LookEvery;
            for (int i = 0; i < car.wheels.Length; i++)
            {
                if (!car.wheels[i].grounded || car.IsDetached(i)) continue;
                var under = CarController.SurfaceUnder?.Invoke(car.wheels[i].hit);
                ground = under ?? Surface.Trail;
                icy = under != null && CarController.Icy;
                break;
            }
            loaded = false;
            float most = 0f;
            for (int i = 0; cargo != null && i < cargo.slots.Length; i++)
            {
                var item = cargo.At(i);
                if (item == null || item.Type.weightKg <= most) continue;
                most = item.Type.weightKg;
                stuff = CarNoise.StuffOf(item.item.typeId, item.item.uncrated);
                loaded = true;
            }
        }

        // ---------- Things that happen ----------

        void Shot(SoundId id, float loudness, float far, float pitch = 1f) => SoundStage.Play(id, transform, loudness, far, pitch);

        /// <summary>Small cars sound small.</summary>
        float Size => Mathf.Clamp(Mathf.Pow(1200f / Mathf.Max(100f, car.emptyMass), 0.25f), 0.85f, 1.25f);

        /// <summary>Only on the machine simulating the car. The others go by its damage and how it moves.</summary>
        void OnImpact(float changeInSpeed) => Crash(changeInSpeed);

        void Crash(float changeInSpeed)
        {
            float loud = CarNoise.CrashLoudness(changeInSpeed);
            // One crash is several knocks, and may be noticed twice: in how the car moves and then in its damage.
            if (loud < 0.05f || Time.time - lastCrashTime < 0.3f && loud < lastCrash * 1.3f) return;
            lastCrash = loud;
            lastCrashTime = Time.time;
            Shot(changeInSpeed >= 7f ? SoundId.CrashHeavy : SoundId.CrashLight, loud, 90f + 90f * loud, Size);
            if (loaded && loud > 0.25f) Shot(SoundId.ThumpWood + (int)stuff, loud * 0.7f, 70f);
        }

        void HearDamage()
        {
            var now = DamageHeard.Of(car.damage);
            var news = Time.time < settledAt ? default : now.Since(before);
            before = now;
            if (news.glass > 0.02f) Shot(SoundId.Glass, 0.35f + 0.65f * Mathf.Clamp01(news.glass * 2f), 90f);
            if (news.wheelOff) Shot(SoundId.WheelOff, 0.9f, 120f);
            if (news.torn) Shot(SoundId.CrashLight, 0.7f, 90f, 1.2f);
            else if (news.sprung) Shot(SoundId.PanelBang, 0.7f, 80f);

            if (!car.Simulate)
            {
                Vector3 p = transform.position;
                float jolt = jolts.Step(Time.deltaTime, new System.Numerics.Vector3(p.x, p.y, p.z));
                if (news.severity > 0f) Crash(CarNoise.SpeedOf(news.severity, damage != null ? damage.damageMultiplier : 1f));
                // Lag can look like a knock, so one that broke nothing is never loud.
                else if (jolt > 0f) Crash(Mathf.Min(jolt, 2.5f));
            }

            bool wrecked = boarding != null && boarding.Wrecked;
            if (wrecked && !wasWrecked) steamLeft = SteamTime;
            wasWrecked = wrecked;
        }

        void OnSlammed(float speed)
        {
            if (Time.time < nextSlam || speed < 0.9f) return;
            nextSlam = Time.time + 0.09f;
            Shot(SoundId.PanelBang, 0.45f * Mathf.Clamp01(speed / 7f), 60f, Random.Range(0.9f, 1.15f));
        }

        // ---------- Things that go on ----------

        void Suspension(float dt, float speed)
        {
            float moved = 0f, hardest = 0f;
            for (int i = 0; i < compression.Length; i++)
            {
                float now = car.wheels[i].compression;
                still[i] += dt;
                if (now == compression[i]) continue; // physics hasn't run since the last frame
                float change = (now - compression[i]) / Mathf.Max(still[i], 0.005f);
                compression[i] = now;
                still[i] = 0f;
                if (car.IsDetached(i)) continue;
                moved += Mathf.Abs(change);
                hardest = Mathf.Max(hardest, CarNoise.KnockLoudness(change, car.damage.wheelLoose[i]));
            }
            shake = Mathf.Lerp(shake, Mathf.Clamp01(moved * 0.09f) * Mathf.Clamp01(speed / 4f), 1f - Mathf.Exp(-(moved * 0.09f > shake ? 14f : 5f) * dt));
            if (hardest < 0.06f || Time.time < nextKnock) return;
            nextKnock = Time.time + 0.13f;
            Shot(SoundId.Knock, hardest, 60f, Size);
            if (loaded && hardest > 0.3f) Shot(SoundId.ThumpWood + (int)stuff, hardest * 0.5f, 50f);
        }

        void Engine(float dt, Vector3 velocity, float wear)
        {
            float forward = car.ForwardSpeed, uphill = transform.forward.y;
            float blend = 1f - Mathf.Exp(-6f * dt);
            acceleration = Mathf.Lerp(acceleration, Mathf.Clamp(Vector3.Dot(velocity - lastVelocity, transform.forward) / dt, -40f, 40f), blend);
            lastVelocity = velocity;

            float mass = car.Body.mass, weight = mass / Mathf.Max(1f, car.emptyMass);
            float pace = forward >= 0f ? forward / car.maxSpeed : -forward / car.maxReverseSpeed / kind.gears;
            bool grounded = car.GroundedWheelCount > 0;
            float asked;
            if (car.Simulate || haptics != null && haptics.locallyDriven)
            {
                float throttle = car.Simulate ? car.Input.throttle : DriverControls.Read().throttle;
                asked = throttle < 0f && forward > 1f || throttle > 0f && forward < -1f ? 0f : Mathf.Abs(throttle);
                if (!grounded) pace = Mathf.Max(pace, asked); // nothing to hold it back
            }
            else asked = !grounded || Mathf.Abs(forward) < 0.5f ? 0f
                : EngineSound.GuessPush(acceleration, uphill, forward, pace, car.rollingResistance, car.motorForce / mass);
            push = Mathf.Lerp(push, asked * car.EnginePower, 1f - Mathf.Exp(-8f * dt));

            engine.Step(dt, kind, new EngineWork
            {
                running = !car.Driverless && !wasWrecked,
                pace = pace, push = push, wear = wear,
                labour = EngineSound.Labour(forward >= 0f ? uphill : -uphill, weight, tension),
                tone = car.motorForce / mass / 7.5f, // the stock car's
            });
            smooth.Set(kind.smooth, engine.Smooth, engine.Pitch);
            strained.Set(kind.strained, engine.Strained, engine.Pitch);
            clatter.Set(SoundId.Clatter, engine.Clatter, 0.8f + 1.6f * engine.Revs);
            if (engine.Started) Shot(SoundId.Starter, 0.45f, 70f, Size * (1f - 0.2f * wear));
            if (engine.Stopped) Shot(SoundId.Stall, 0.45f, 70f, Size);
            if (engine.Backfired) Shot(SoundId.Backfire, 0.75f, 160f, Size);

            steamLeft = Mathf.Max(0f, steamLeft - dt);
            steam.Set(SoundId.Steam, 0.4f * Mathf.Clamp01(steamLeft / (SteamTime * 0.6f)));
        }

        void Road(float dt, Vector3 velocity, float speed, float onGround)
        {
            float forward = Mathf.Abs(car.ForwardSpeed);
            // The same wobble as the wheel you can see.
            float wobble = 0f;
            int gone = 0;
            for (int i = 0; i < CarDamageState.WheelCount; i++)
            {
                if (car.IsDetached(i)) gone++;
                else wobble = Mathf.Max(wobble, car.damage.wheelLoose[i]);
            }
            float throb = 1f + 0.6f * wobble * Mathf.Sin(Time.time * (6f + forward * 0.8f));
            roll.Set(CarNoise.Rolling(ground, icy), CarNoise.RollLoudness(speed, onGround) * throb * Mathf.Clamp(car.wheelRadius / 0.35f, 0.8f, 1.4f),
                (0.75f + 0.5f * Mathf.Clamp01(speed / 30f)) * 0.35f / Mathf.Max(0.2f, car.wheelRadius));

            sideways = Mathf.Lerp(sideways, Mathf.Abs(Vector3.Dot(velocity, transform.right)), 1f - Mathf.Exp(-12f * dt));
            float sliding = CarNoise.SlideLoudness(sideways, onGround);
            slide.Set(CarNoise.Sliding(ground, icy), sliding, 0.85f + 0.3f * sliding);

            bool onItsRoof = onGround == 0f && transform.up.y < 0.3f && Mathf.Abs(velocity.y) < 4f;
            grind.Set(SoundId.Grind, CarNoise.GrindLoudness(speed, gone, onGround > 0f, onItsRoof), 0.7f + 0.5f * Mathf.Clamp01(speed / 20f));

            float rattling = Mathf.Max(kind.looseness, CarNoise.Looseness(car.damage));
            loose.Set(kind.loose, 0.55f * rattling * shake, 0.9f + 0.25f * shake);
        }

        void Rope(float dt)
        {
            float now = rope != null && rope.IsAttached ? rope.Tension01 : 0f;
            float working = Mathf.Clamp01(Mathf.Abs(now - tension) / dt * 0.4f);
            tension = Mathf.Lerp(tension, now, 1f - Mathf.Exp(-10f * dt));
            creak.Set(SoundId.RopeCreak, tension * (0.22f + 0.3f * working + 0.2f * shake), 0.75f + 0.5f * tension);
            if (horn == null || horn.State.Snaps == snaps) return;
            snaps = horn.State.Snaps;
            Shot(SoundId.RopeSnap, 1f, 140f);
        }

        void Load() => load.Set(SoundId.RattleWood + (int)stuff, loaded ? 0.5f * shake : 0f, 0.9f + 0.2f * shake);

        void Horn(float dt, float wear)
        {
            if (horn == null) return;
            bool jammed = horn.State.Jammed;
            if (wasJammed && !jammed) Shot(SoundId.HornDies, 0.7f, 120f, Size);
            wasJammed = jammed;
            heldFor = horn.Sounding ? heldFor + dt : 0f;
            float loud = horn.Sounding ? 0.75f * HornSound.Held(heldFor) : 0f, pitch = 1f - 0.08f * wear;
            if (jammed)
            {
                HornSound.Stuck(horn.StuckFor, horn.Pressed, CarHorn.Config, out loud, out pitch);
                loud *= 0.75f;
            }
            honk.Set(kind.horn, loud, pitch);
        }
    }
}
