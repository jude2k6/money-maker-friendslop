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
                driven = value & (Lamps.Brake | Lamps.Reverse);
                Apply();
            }
        }

        public bool Braking => (driven & Lamps.Brake) != 0;
        public bool Reversing => (driven & Lamps.Reverse) != 0;

        void FixedUpdate()
        {
            if (!car.Simulate) return;
            Lit = LampRules.Of(car.Input.throttle, car.Input.handbrake, car.ForwardSpeed) | (on ? Lamps.Headlights : Lamps.None);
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
            if (TryGetComponent(out CarBody body)) body.Changed += Place;
            AddReversingLamps(body);
            Place();
            Apply();
        }

        void Place()
        {
            for (int i = 0; i < 2; i++)
            {
                var beam = beams[i].transform;
                beam.SetParent(transform, false);
                beam.localPosition = new Vector3(i == 0 ? -0.65f : 0.65f, 0.7f, 2.05f);
                foreach (var t in CarBody.Parts<Transform>(this))
                    if (t.name == (i == 0 ? "LightPoint_L" : "LightPoint_R")) beam.SetParent(t, false); // moves with the nose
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
            Material lens = null;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (lens == null && m != null && m.name.StartsWith(Glow.Headlight)) lens = m;
            if (lens == null) return;

            // Behind each body's rear panel, between its tail lights. From Tools/blender/vehicles.py.
            Add(body.own, 0.55f, 0.8f, -1.96f);
            for (int i = 0; i < body.loaners.Length; i++)
            {
                var at = (Rules.Garage.LoanerBody)i == Rules.Garage.LoanerBody.MilkFloat ? new Vector3(0.6f, 0.77f, -1.96f)
                    : (Rules.Garage.LoanerBody)i == Rules.Garage.LoanerBody.GolfCart ? new Vector3(0.26f, 0.7f, -1.34f)
                    : new Vector3(0.6f, 0.72f, -2.555f);
                Add(new[] { body.loaners[i] }, at.x, at.y, at.z);
            }

            void Add(GameObject[] parts, float x, float y, float z)
            {
                // The model, which is what has the lamps: the colliders beside it are hidden.
                Transform model = null;
                foreach (var part in parts)
                    if (part != null)
                        foreach (var r in part.GetComponentsInChildren<MeshRenderer>(true))
                            foreach (var m in r.sharedMaterials)
                                if (model == null && m != null && m.name.StartsWith(Glow.Headlight)) model = part.transform;
                if (model == null) return;
                for (int side = -1; side <= 1; side += 2)
                {
                    var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    var shape = lamp.GetComponent<Collider>();
                    shape.enabled = false; // now, or the car would feel it until the end of the frame
                    Destroy(shape);
                    lamp.name = ReverseLamp;
                    lamp.transform.SetPositionAndRotation(transform.TransformPoint(side * x, y, z), transform.rotation);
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
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                // The radio's own lamp and the reversing lamps use the same material.
                if (r.name == "CBLamp" || r.name == ReverseLamp) continue;
                Glow.Set(r, on ? HeadGlow : Color.black, Glow.Headlight);
                Glow.Set(r, Braking ? BrakeGlow : on ? TailGlow : Color.black, Glow.Taillight);
            }
            foreach (var r in reversing) Glow.Set(r, Reversing ? ReverseGlow : Color.black);
        }
    }
}
