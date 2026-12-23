using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Headlights and tail lights, switched together. The machine simulating the car flips the switch, and
    /// NetworkCar tells everyone else.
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

        [SerializeField] bool on;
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

        void OnEnable() => car.LightsToggleRequested += Toggle;
        void OnDisable() => car.LightsToggleRequested -= Toggle;

        void Toggle() => On = !On;

        void Apply()
        {
            if (beams[0] == null) return; // Awake applies it
            foreach (var beam in beams) beam.enabled = on;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "CBLamp") continue; // the radio's own lamp uses the same material
                Glow.Set(r, on ? new Color(1.6f, 1.5f, 1.1f) : Color.black, Glow.Headlight);
                Glow.Set(r, on ? new Color(1.2f, 0.08f, 0.05f) : Color.black, Glow.Taillight);
            }
        }
    }
}
