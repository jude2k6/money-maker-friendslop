using Downhill.Sound;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// What you see and hear of the rocket booster: a flame and a roar while it pushes, a cough when it dies, and a
    /// bang with a burst of fire when it relights. Every machine works it out from RocketMisfire.State.
    /// CarHaptics does the rumble.
    /// </summary>
    [RequireComponent(typeof(RocketMisfire))]
    public class RocketEffects : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 0.7f;
        [Tooltip("Length of the flame, metres.")]
        public float flameLength = 0.8f;
        [Tooltip("How many times longer it is for a moment after a bang.")]
        public float bangFlare = 2.5f;
        [Tooltip("Brightness of the light it throws on things nearby.")]
        public float glow = 6f;

        const int SampleRate = 22050;
        static readonly Color Outer = new Color(1f, 0.35f, 0.05f), Inner = new Color(1f, 0.85f, 0.35f);
        static AudioClip roarClip, coughClip, bangClip;
        static Mesh cone;

        RocketMisfire rocket;
        Transform nozzle;
        Transform flame, core;
        Light fire;
        AudioSource roar, shots;
        Material outerMaterial, coreMaterial;
        bool wasCutOut;
        float power, flare;

        void Awake()
        {
            rocket = GetComponent<RocketMisfire>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Nozzle") nozzle = t;
        }

        void OnEnable() => rocket.Banged += OnBang;

        void OnDisable()
        {
            rocket.Banged -= OnBang;
            if (flame != null) flame.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (flame == null) return;
            Destroy(flame.gameObject);
            Destroy(outerMaterial);
            Destroy(coreMaterial);
        }

        void OnBang()
        {
            flare = 1f;
            if (nozzle == null) return;
            Make();
            flame.gameObject.SetActive(true);
            shots.PlayOneShot(bangClip, volume * SoundStage.Others);
        }

        void LateUpdate()
        {
            var state = rocket.State;
            float dt = Time.deltaTime;
            power = Mathf.MoveTowards(power, state.Burning ? 1f : 0f, dt * (state.Burning ? 6f : 15f));
            flare = Mathf.MoveTowards(flare, 0f, dt * 3f);
            bool died = state.CutOut && !wasCutOut;
            wasCutOut = state.CutOut;

            bool on = nozzle != null && (rocket.isActiveAndEnabled && (power > 0f || state.CutOut) || flare > 0f);
            if (!on)
            {
                if (flame != null && !shots.isPlaying) flame.gameObject.SetActive(false);
                if (flame != null) { roar.volume = 0f; fire.enabled = false; flame.localScale = Vector3.zero; }
                return;
            }
            Make();
            flame.gameObject.SetActive(true);
            if (died) shots.PlayOneShot(coughClip, volume * SoundStage.Others);

            // In the world, not on the car, so it isn't copied when the rocket breaks off.
            float flicker = 0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 14f, 0f), big = 1f + flare * (bangFlare - 1f);
            float length = Mathf.Max(power, flare) * flameLength * flicker * big, width = Mathf.Max(power, flare) * (0.7f + 0.3f * big);
            flame.SetPositionAndRotation(nozzle.TransformPoint(0f, 0f, -0.25f), nozzle.rotation);
            flame.localScale = new Vector3(width, width, length);
            core.localScale = new Vector3(0.55f, 0.55f, 0.45f + 0.15f * Mathf.PerlinNoise(0f, Time.time * 19f));
            fire.enabled = length > 0.01f;
            fire.intensity = glow * Mathf.Max(power, flare) * flicker * big;

            roar.volume = volume * 0.6f * power * SoundStage.Others;
            roar.pitch = 0.9f + 0.2f * Mathf.PerlinNoise(Time.time * 3f, 5f) + 0.3f * flare;
            if (!roar.isPlaying) roar.Play();
        }

        void Make()
        {
            if (flame != null) return;
            if (roarClip == null) roarClip = Clip("RocketRoar", RocketSound.Roar(SampleRate, 2f));
            if (coughClip == null) coughClip = Clip("RocketCough", RocketSound.Cough(SampleRate));
            if (bangClip == null) bangClip = Clip("RocketBang", RocketSound.Bang(SampleRate));
            if (cone == null) cone = MakeCone();

            flame = Cone("Rocket flame", null, Outer, out outerMaterial);
            core = Cone("Core", flame, Inner, out coreMaterial);
            fire = new GameObject("Fire").AddComponent<Light>();
            fire.transform.SetParent(flame, false);
            fire.transform.localPosition = Vector3.back * 0.4f;
            fire.type = LightType.Point;
            fire.color = new Color(1f, 0.55f, 0.2f);
            fire.range = 8f;
            roar = Speaker(loop: true);
            roar.clip = roarClip;
            roar.volume = 0f;
            shots = Speaker(loop: false);
        }

        AudioSource Speaker(bool loop)
        {
            var source = flame.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0.3f;
            source.minDistance = 7f; // full volume for its own driver, with the camera behind the car
            source.maxDistance = 150f;
            return source;
        }

        static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        Transform Cone(string name, Transform parent, Color color, out Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = cone;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // The headlight's material is one that builds keep the glowing shader for. See Glow.
            material = null;
            foreach (var other in GetComponentsInChildren<Renderer>(true))
                foreach (var m in other.sharedMaterials)
                    if (material == null && m != null && m.name.StartsWith(Glow.Headlight)) material = new Material(m) { name = "RocketFlame" };
            if (material == null) return go.transform;
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", color * 2f);
            r.sharedMaterial = material;
            return go.transform;
        }

        /// <summary>A chunky flame 1 m long, pointing backwards from the origin.</summary>
        static Mesh MakeCone()
        {
            const int sides = 7;
            var points = new Vector3[sides * 9];
            Vector3 Rim(int i, float radius, float z) =>
                new Vector3(Mathf.Cos(i * 2f * Mathf.PI / sides) * radius, Mathf.Sin(i * 2f * Mathf.PI / sides) * radius, z);
            for (int i = 0; i < sides; i++)
            {
                // From the nozzle out to its widest, then in to the tip. Corners aren't shared, for flat shading.
                Vector3 a = Rim(i, 0.09f, 0f), b = Rim(i + 1, 0.09f, 0f), c = Rim(i, 0.14f, -0.25f), d = Rim(i + 1, 0.14f, -0.25f);
                new[] { a, c, b, b, c, d, c, Vector3.back, d }.CopyTo(points, i * 9);
            }
            var triangles = new int[points.Length];
            for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
            var mesh = new Mesh { name = "RocketFlame", vertices = points, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
