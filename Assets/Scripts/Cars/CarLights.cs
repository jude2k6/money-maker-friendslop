using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// The car's lamps. Headlights and tail lights are switched together. The brake and reversing lamps follow the
    /// pedals and handbrake (LampRules), headlights on or off. The machine simulating the car decides all of it, and
    /// NetworkCar tells everyone else. No lamp can break: the game keeps no track of that.
    /// <para>
    /// The brake lamps are the tail lights, brighter. The models have no reversing lamps, so a small pair is added to
    /// each body when the car wakes, made of the headlights' material.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarLights : MonoBehaviour
    {
        public float range = 50f;
        public float beamAngle = 65f;
        [Tooltip("URP lamps fade with the square of the distance, so this is about 0.5 at 15 m.")]
        public float intensity = 120f;
        [Tooltip("How far the beams point down, in degrees.")]
        public float dip = 6f;

        static readonly Color HeadGlow = new Color(1.6f, 1.5f, 1.1f), TailGlow = new Color(1.2f, 0.08f, 0.05f);
        static readonly Color BrakeGlow = new Color(4.5f, 0.3f, 0.18f), ReverseGlow = new Color(2.2f, 2.2f, 2.2f);
        const string ReverseLamp = "ReverseLamp";

        [SerializeField] bool on;
        Lamps driven; // the brake and reversing lamps
        readonly System.Collections.Generic.List<Renderer> reversing = new System.Collections.Generic.List<Renderer>();
        CarController car;
        readonly Light[] beams = new Light[2];

        public bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                Apply();
            }
        }

        /// <summary>Everything that is lit. Setting it is for a machine that only shows what the host says.</summary>
        public Lamps Lit
        {
            get => driven | (on ? Lamps.Headlights : Lamps.None);
            set
            {
                if (value == Lit) return;
                on = (value & Lamps.Headlights) != 0;
                driven = value & (Lamps.Brake | Lamps.Reverse | Lamps.Held | Lamps.Handbrake);
                Apply();
            }
        }

        public bool Braking => (driven & Lamps.Brake) != 0;
        /// <summary>The driver's car stays where it stopped, until the gas. No lamp: the dashboard says so.</summary>
        public bool Held => (driven & Lamps.Held) != 0;
        public bool Reversing => (driven & Lamps.Reverse) != 0;

        void FixedUpdate()
        {
            if (!car.Simulate) return;
            Lit = LampRules.Of(car.Input.throttle, car.Input.handbrake, car.ForwardSpeed, car.Braking)
                | (car.Held && !car.Driverless ? Lamps.Held : Lamps.None) | (car.Input.handbrake || car.parked ? Lamps.Handbrake : Lamps.None) | (on ? Lamps.Headlights : Lamps.None);
        }

        void Awake()
        {
            car = GetComponent<CarController>();
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? "L" : "R";
                var beam = new GameObject("Beam_" + side).AddComponent<Light>();
                beam.type = LightType.Spot;
                beam.range = range;
                beam.spotAngle = beamAngle;
                beam.intensity = intensity;
                beam.color = new Color(1f, 0.93f, 0.75f);
                beams[i] = beam;
            }
            if (TryGetComponent(out CarBody body)) body.Changed += () => { Place(); Apply(); };
            AddReversingLamps(body);
            Place();
            Apply();
        }

        void Place()
        {
            var parts = CarParts.Of(this);
            for (int i = 0; i < 2; i++)
            {
                var beam = beams[i].transform;
                beam.SetParent(transform, false);
                beam.localPosition = new Vector3(i == 0 ? -0.65f : 0.65f, 0.7f, 2.05f);
                var at = i == 0 ? parts.leftBeam : parts.rightBeam;
                if (at != null) beam.SetParent(at, false); // moves with the nose
                if (beam.parent != transform) beam.localPosition = Vector3.zero;
                beam.localRotation = Quaternion.Euler(dip, 0f, 0f);
            }
        }

        /// <summary>
        /// Each body gets its own, as part of its model, so they go where it goes: shown and hidden with a loaner, and
        /// moved with a longer or shorter wheelbase. This must run before CarFitter measures the car, which it does:
        /// prefabs add it after the lights. A car without the art has no lamp material, and gets none.
        /// </summary>
        void AddReversingLamps(CarBody body)
        {
            if (body == null) return;
            var lens = CarParts.LensOf(this);
            if (lens == null) return;

            Add(null, body.own);
            for (int i = 0; i < body.loaners.Length; i++) Add((Rules.Garage.LoanerBody)i, new[] { body.loaners[i] });

            void Add(Rules.Garage.LoanerBody? which, GameObject[] parts)
            {
                var its = CarParts.Of(this, which);
                var shape = body.ShapeWith(which);
                // The model, which is what has the lamps: the colliders beside it are hidden.
                Transform model = null;
                foreach (var part in parts)
                    if (part != null)
                        foreach (var r in part.GetComponentsInChildren<MeshRenderer>(true))
                            foreach (var m in r.sharedMaterials)
                                if (model == null && its.IsHeadlight(m)) model = part.transform;
                if (model == null) return;
                for (int side = -1; side <= 1; side += 2)
                {
                    var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    DestroyImmediate(lamp.GetComponent<Collider>()); // now, or the car would feel it, and CarFitter would take it for one of the body's boxes
                    lamp.name = ReverseLamp;
                    lamp.transform.SetPositionAndRotation(transform.TransformPoint(side * shape.lampX, shape.lampY, shape.lampZ), transform.rotation);
                    lamp.transform.localScale = new Vector3(0.11f, 0.07f, 0.04f);
                    lamp.transform.SetParent(model, true);
                    var renderer = lamp.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = lens;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    reversing.Add(renderer);
                }
            }
        }

        void OnEnable() => car.LightsToggleRequested += Toggle;
        void OnDisable() => car.LightsToggleRequested -= Toggle;

        void Toggle() => On = !On;

        void Apply()
        {
            if (beams[0] == null) return; // Awake applies it
            foreach (var beam in beams) beam.enabled = on;
            var parts = CarParts.Of(this);
            foreach (var r in CarBody.Parts<Renderer>(this))
            {
                // The radio's own lamp and the reversing lamps use the same material.
                if (r == parts.radioLamp || r.name == ReverseLamp) continue;
                Glow.Set(r, on ? HeadGlow : Color.black, parts.IsHeadlight);
                Glow.Set(r, Braking ? BrakeGlow : on ? TailGlow : Color.black, parts.IsTaillight);
            }
            foreach (var r in reversing) Glow.Set(r, Reversing ? ReverseGlow : Color.black);
        }
    }
}
