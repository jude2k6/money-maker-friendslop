using System.Collections.Generic;
using Downhill.CameraRig;
using Downhill.OnFoot;
using Downhill.Replay;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;
using Downhill.Settings;
using Downhill.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Downhill.Cars
{
    /// <summary>
    /// The dust cars throw up, the marks their wheels leave and the smoke of a battered engine. Every machine works it
    /// all out for every car, from how the car moves and what state it is in, so nothing is sent. The sums are in
    /// WheelTracks and EngineSmoke. All cars share two particle systems and one mesh, each with a fixed limit, so four
    /// cars never cost more than that. Only for looks.
    /// Creates itself when the first scene loads, as SoundStage does, so cars and scenes needn't be built again for it.
    /// </summary>
    [DefaultExecutionOrder(200)] // once the cars have found the ground and the camera has moved
    public class DriveEffects : MonoBehaviour
    {
        /// <summary>
        /// See-through and unlit, tinted by its vertices. In Resources, because a build only keeps the see-through version
        /// of the shader if a material in it uses that, and no scene or prefab refers to this one.
        /// </summary>
        public const string MaterialPath = "Effects/Puff";

        // Placeholders. Puffs a second from one wheel at most, and how many there can be at once.
        const float DustRate = 13f;
        const int MostDust = 360, MostSmoke = 160;
        const float SeenFrom = 140f; // metres from the camera
        const float LookEvery = 0.1f;
        const float SettleTime = 1f; // after a car was put somewhere else, while its speed on a client is nonsense
        const float TooFast = 70f; // m/s: being moved, not driving
        const float Quickness = 8f; // a second, for noticing braking and turning
        const float MarkWidth = 0.19f;
        const float OldNews = 5f; // seconds. A car found to be wrecked this soon after it was first seen was so already

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap");
        static DriveEffects instance;

        sealed class WheelState
        {
            public TrackLine line;
            public SkidMarks.Edge edge;
            public float along, strength, owed, nextLook;
            public Surface surface;
            public bool icy;
        }

        sealed class CarState
        {
            public CarLights lights;
            public CarReadings readings;
            public CarBoarding boarding;
            public CarBody body;
            public CarFitter fitter;
            public readonly WheelState[] wheels = new WheelState[CarDamageState.WheelCount];
            public LoanerBody? loaner;
            public Vector3 lastPosition, trailing, lastForward; // trailing: its velocity, smoothed
            public float change, downhill, turning, settledAt, owedSmoke, metAt, wreckedAt = float.NegativeInfinity;
            public bool wasWrecked;
            public int seen; // the frame it was last there
        }

        readonly Dictionary<CarController, CarState> cars = new Dictionary<CarController, CarState>();
        readonly List<CarController> gone = new List<CarController>();
        Material puffs, tracks;
        Texture2D puffPicture, trackPicture;
        ParticleSystem dust, smoke;
        SkidMarks marks;
        float shownDaylight = -1f, share = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("DriveEffects");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DriveEffects>();
        }

        void Awake()
        {
            var source = Resources.Load<Material>(MaterialPath);
            if (source == null)
            {
                Debug.LogError($"There is no Resources/{MaterialPath}, so there is no dust, smoke or skid marks.", this);
                enabled = false;
                return;
            }
            puffPicture = Picture("Puff", 64, TextureWrapMode.Clamp, (x, y) =>
            {
                // A round blot with a ragged edge.
                float far = new Vector2(x - 0.5f, y - 0.5f).magnitude * 2f + 0.45f * (Mathf.PerlinNoise(x * 5f + 3f, y * 5f + 8f) - 0.5f);
                return Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(far)) * (0.7f + 0.3f * Mathf.PerlinNoise(x * 9f + 40f, y * 9f));
            });
            // Soft along both sides, and uneven. Rows are alike at both ends, so that it repeats.
            trackPicture = Picture("Track", 32, TextureWrapMode.Repeat, (x, y) =>
                Mathf.Clamp01(Mathf.Min(x, 1f - x) * 5f) * (0.8f + 0.2f * Mathf.Sin(y * 4f * Mathf.PI) * Mathf.Sin(x * 6f * Mathf.PI)));
            puffs = Copy(source, puffPicture, 0);
            tracks = Copy(source, trackPicture, -30); // on the ground, so before the storm's sky, its wall and any dust
            dust = Puffs("Dust", MostDust, 0.35f);
            smoke = Puffs("Smoke", MostSmoke, 0.3f);
        }

        void OnDestroy()
        {
            marks?.Destroy();
            foreach (var made in new Object[] { puffs, tracks, puffPicture, trackPicture }) if (made != null) Destroy(made);
            if (instance == this) instance = null;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var quality = GraphicsQuality.Look;
            share = quality.puffShare;
            if (marks == null || marks.Pieces != quality.skidPieces)
            {
                marks?.Destroy();
                marks = new SkidMarks(quality.skidPieces, tracks, transform);
                foreach (var state in cars.Values) EndLines(state);
            }
            Light();

            var cam = Camera.main;
            // The game is out of sight during a replay.
            bool watched = cam != null && CrashTheatre.OnScreen == null;
            var all = CarController.All;
            for (int i = 0; i < all.Count; i++)
            {
                var car = all[i];
                if (!cars.TryGetValue(car, out var state)) cars[car] = state = Meet(car);
                state.seen = Time.frameCount;
                Follow(car, state, dt, watched && Vector3.Distance(cam.transform.position, car.transform.position) < SeenFrom);
            }
            if (cars.Count > all.Count) Forget();
            marks.Draw();
        }

        /// <summary>These don't take part in the lighting, so they go dark along with the mountain.</summary>
        void Light()
        {
            float now = MountainWeather.Daylight;
            if (now == shownDaylight) return;
            shownDaylight = now;
            var color = new Color(now, now, now, 1f);
            puffs.SetColor(BaseColor, color);
            tracks.SetColor(BaseColor, color);
        }

        // ---------- Cars ----------

        /// <summary>Takes a car as it is, so nothing that happened before we saw it shows as happening now.</summary>
        static CarState Meet(CarController car)
        {
            var state = new CarState { lights = car.GetComponent<CarLights>(), readings = CarReadings.Of(car), boarding = car.GetComponent<CarBoarding>(), body = car.GetComponent<CarBody>(), fitter = car.GetComponent<CarFitter>() };
            for (int i = 0; i < state.wheels.Length; i++) state.wheels[i] = new WheelState();
            state.wasWrecked = state.boarding != null && state.boarding.Wrecked;
            state.loaner = state.body != null ? state.body.Loaner : null;
            state.metAt = Time.time;
            Settle(car, state);
            return state;
        }

        /// <summary>It is somewhere else now, or something else.</summary>
        static void Settle(CarController car, CarState state)
        {
            state.settledAt = Time.time + SettleTime;
            state.lastPosition = car.transform.position;
            state.lastForward = car.transform.forward;
            state.trailing = car.Velocity;
            state.change = state.turning = 0f;
            EndLines(state);
        }

        static void EndLines(CarState state)
        {
            foreach (var wheel in state.wheels) wheel.line.End();
        }

        /// <summary>Cars that were taken away. A destroyed one is still a key.</summary>
        void Forget()
        {
            gone.Clear();
            foreach (var pair in cars) if (pair.Value.seen != Time.frameCount) gone.Add(pair.Key);
            foreach (var car in gone) cars.Remove(car);
        }

        void Follow(CarController car, CarState state, float dt, bool inSight)
        {
            Vector3 position = car.transform.position, velocity = car.Velocity;
            var loaner = state.body != null ? state.body.Loaner : null;
            bool swapped = loaner != state.loaner;
            state.loaner = loaner;
            if (swapped) state.wreckedAt = float.NegativeInfinity; // the smoke went with the old one
            if (swapped || TrackLine.Jumped(Plain(state.lastPosition), Plain(position), dt, Time.fixedDeltaTime)) Settle(car, state);
            state.lastPosition = position;

            Feel(car, state, velocity, dt);
            Smoke(car, state, velocity, dt, inSight);

            float speed = velocity.magnitude;
            if (Time.time < state.settledAt || !(speed < TooFast)) { EndLines(state); return; }
            var lamps = state.lights != null ? state.lights.Lit : Lamps.None;
            bool brakeLamps = (lamps & Lamps.Brake) != 0;
            WheelTracks.Effort(state.change, state.downhill, car.Body.mass, car.brakeForce, car.motorForce, brakeLamps, out float braking, out float driving);
            if (car.Driverless) driving = 0f; // towed or pushed
            for (int i = 0; i < state.wheels.Length && i < car.wheels.Length; i++)
                Roll(car, i, state, velocity, new WheelWork { speed = speed, braking = braking, driving = driving, rear = i >= 2, driven = car.wheels[i].driven, handbrake = (lamps & Lamps.Handbrake) != 0 }, dt, inSight);
        }

        /// <summary>How its speed changes and how it turns. A client has to work both out from where the car is.</summary>
        static void Feel(CarController car, CarState state, Vector3 velocity, float dt)
        {
            Vector3 way = velocity.sqrMagnitude > 0.25f ? velocity.normalized : Vector3.zero;
            float blend = 1f - Mathf.Exp(-Quickness * dt);
            // From how far it is ahead of its smoothed self. From one frame to the next it changes in steps, or not at all.
            state.trailing = Vector3.Lerp(state.trailing, velocity, blend);
            state.change = Vector3.Dot(velocity - state.trailing, way) * Quickness;
            state.downhill = Mathf.Lerp(state.downhill, Vector3.Dot(Physics.gravity, way), blend);

            Vector3 up = car.transform.up, forward = car.transform.forward;
            float turn = Vector3.SignedAngle(state.lastForward, forward, up) * Mathf.Deg2Rad / dt;
            state.lastForward = forward;
            state.turning = car.Simulate ? Vector3.Dot(car.Body.angularVelocity, up) : Mathf.Lerp(state.turning, Mathf.Clamp(turn, -10f, 10f), blend);
        }

        // ---------- Wheels ----------

        void Roll(CarController car, int i, CarState state, Vector3 velocity, WheelWork work, float dt, bool inSight)
        {
            var wheel = car.wheels[i];
            var its = state.wheels[i];
            // Only the ground itself: a ramp is planks, and anything else may move away from under the mark. The
            // collider is null if what it stood on has gone since.
            var ground = wheel.grounded && !car.IsDetached(i) ? wheel.hit.collider as TerrainCollider : null;
            if (ground == null || work.speed <= WheelTracks.Crawl)
            {
                its.line.End();
                its.owed = its.strength = its.nextLook = 0f;
                return;
            }
            if (Time.time >= its.nextLook)
            {
                its.nextLook = Time.time + LookEvery;
                var under = CarController.SurfaceUnder?.Invoke(wheel.hit); // null on a slope that isn't the mountain's
                its.surface = under ?? Surface.Trail;
                its.icy = under != null && CarController.Icy;
            }

            Vector3 point = wheel.hit.point, normal = wheel.hit.normal;
            Vector3 moves = Vector3.ProjectOnPlane(velocity + Vector3.Cross(car.transform.up * state.turning, point - car.transform.position), normal);
            Vector3 across = Vector3.Cross(normal, Vector3.ProjectOnPlane(car.WheelForward(i), normal)).normalized;
            work.sideways = Vector3.Dot(moves, across);

            float strength = WheelTracks.MarkFrom(work, its.surface, its.icy);
            its.strength = Mathf.Lerp(its.strength, strength, 1f - Mathf.Exp(-15f * dt));
            Mark(its, ground, point, normal, moves, car.wheelRadius, dt);

            float thrown = inSight ? WheelTracks.DustFrom(work, its.surface, its.icy) : 0f;
            int count = PuffRate.Take(ref its.owed, DustRate * share * thrown, dt);
            if (count > 0) Puff(its, point, normal, moves, thrown, count);
        }

        void Mark(WheelState its, Collider ground, Vector3 point, Vector3 normal, Vector3 moves, float radius, float dt)
        {
            var step = its.line.Step(dt, Time.fixedDeltaTime, Plain(point), its.strength);
            if (step == TrackStep.None) return;
            if (step == TrackStep.Begin) its.along = 0f;
            else its.along += Vector3.Distance(point, (its.edge.left + its.edge.right) * 0.5f);
            var edge = SkidMarks.EdgeAt(point, normal, moves, MarkWidth * radius / 0.35f, its.along);
            if (step == TrackStep.Draw)
            {
                var look = WheelTracks.Mark(its.surface, its.icy);
                marks.Lay(its.edge, edge, new Color(look.r, look.g, look.b), its.strength, ground);
            }
            its.edge = edge;
        }

        void Puff(WheelState its, Vector3 point, Vector3 normal, Vector3 moves, float amount, int count)
        {
            var look = WheelTracks.Dust(its.surface, its.icy);
            float bigger = 1f / Mathf.Sqrt(Mathf.Max(0.1f, share)), shade = Random.Range(0.9f, 1.08f);
            for (int n = 0; n < count; n++)
                dust.Emit(new ParticleSystem.EmitParams
                {
                    position = point + normal * 0.15f + Random.insideUnitSphere * 0.15f,
                    // Dragged along a little, thrown up and outwards.
                    velocity = moves * Random.Range(0.08f, 0.22f) + normal * Random.Range(0.5f, 1.3f) + Random.insideUnitSphere * 0.6f,
                    startLifetime = Random.Range(0.9f, 1.6f) * (0.7f + 0.5f * amount),
                    startSize = Random.Range(1.1f, 1.8f) * (0.6f + 0.6f * amount) * bigger,
                    startColor = new Color(look.r * shade, look.g * shade, look.b * shade, 0.12f + 0.3f * amount),
                    rotation = Random.Range(0f, 360f), angularVelocity = Random.Range(-40f, 40f),
                }, 1);
        }

        // ---------- The engine ----------

        void Smoke(CarController car, CarState state, Vector3 velocity, float dt, bool inSight)
        {
            bool wrecked = state.boarding != null && state.boarding.Wrecked;
            if (wrecked && !state.wasWrecked && Time.time - state.metAt > OldNews) state.wreckedAt = Time.time;
            if (!wrecked) state.wreckedAt = float.NegativeInfinity;
            state.wasWrecked = wrecked;

            // Someone who joins half-way has no car to drive yet, which also counts as wrecked, but theirs is whole.
            float wear = state.readings.Wear;
            var look = EngineSmoke.Of(wear, !car.Driverless && !wrecked, wear > 0f ? Time.time - state.wreckedAt : float.PositiveInfinity);
            if (look.rate > 0f && inSight && SeenFromInside(car)) look = EngineSmoke.FromInside(look);
            int count = PuffRate.Take(ref state.owedSmoke, inSight ? look.rate * share : 0f, dt);
            if (count == 0) return;
            EngineSmoke.Outlet(CarBody.ShapeOf(car), out float height, out float ahead, out float depth);
            if (state.fitter != null) ahead = state.fitter.Body.Map(ahead); // the wheelbase it has now
            Vector3 engine = car.transform.TransformPoint(new Vector3(0f, height, ahead));
            Vector3 along = velocity.sqrMagnitude < TooFast * TooFast ? velocity : Vector3.zero;
            float bigger = 1f / Mathf.Sqrt(Mathf.Max(0.1f, share));
            for (int n = 0; n < count; n++)
            {
                float shade = look.shade * Random.Range(0.85f, 1.1f);
                smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = engine + car.transform.right * Random.Range(-0.35f, 0.35f) + car.transform.forward * Random.Range(0f, depth),
                    velocity = along * look.follows + Vector3.up * Random.Range(1f, 1.8f) + Random.insideUnitSphere * 0.35f, // up, whichever way the car lies
                    startLifetime = look.seconds * Random.Range(0.75f, 1.25f),
                    startSize = look.size * Random.Range(0.8f, 1.25f) * bigger,
                    startColor = new Color(shade, shade, shade, look.solid),
                    rotation = Random.Range(0f, 360f), angularVelocity = Random.Range(-30f, 30f),
                }, 1);
            }
        }

        /// <summary>This machine's player looks out of this car through their own eyes, from any place in or on it.</summary>
        static bool SeenFromInside(CarController car)
        {
            var eyes = FirstPerson.Eyes;
            if (eyes == null) return false;
            if (eyes.transform.IsChildOf(car.transform)) return true; // the driver is part of the car
            var walker = eyes.GetComponentInParent<PlayerWalker>();
            return walker != null && walker.Mount is CarSeat seat && seat != null && seat.Boarding.Car == car;
        }

        static System.Numerics.Vector3 Plain(Vector3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);

        // ---------- Making it ----------

        /// <summary>A copy keeps the shader variant of the material in Resources, which is the one builds include.</summary>
        static Material Copy(Material source, Texture picture, int order)
        {
            var copy = new Material(source);
            copy.SetTexture(BaseMap, picture);
            copy.renderQueue = source.renderQueue + order;
            return copy;
        }

        /// <summary>Puffs that stay where they are let go. Each is given its place, speed and looks when it is made.</summary>
        ParticleSystem Puffs(string name, int most, float startsAt)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            var main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = most;
            main.startSpeed = 0f;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate; // or old puffs would still be there on turning round
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, startsAt, 0f, 1.6f), new Keyframe(1f, 1f, 0.2f, 0f)));
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var look = go.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Billboard;
            look.sharedMaterial = puffs;
            look.shadowCastingMode = ShadowCastingMode.Off;
            look.receiveShadows = false;
            look.lightProbeUsage = LightProbeUsage.Off;
            look.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return system;
        }

        /// <param name="alpha">From a place in the picture, 0..1 each way.</param>
        static Texture2D Picture(string name, int size, TextureWrapMode wrap, System.Func<float, float, float> alpha)
        {
            var picture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, wrapMode = wrap };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) pixels[y * size + x] = new Color(1f, 1f, 1f, alpha((x + 0.5f) / size, (y + 0.5f) / size));
            picture.SetPixels(pixels);
            picture.Apply(true, true);
            return picture;
        }
    }
}
