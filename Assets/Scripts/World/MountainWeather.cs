using Downhill.Replay;
using Downhill.Rules.Mountain;
using UnityEngine;
using UnityEngine.Rendering;

namespace Downhill.World
{
    /// <summary>
    /// Shows a mountain's fog, night and storm: the fog, sun, ambient light and sky. Ice is about grip and the ground,
    /// so MountainBuilder does that. The storm comes on top of the others, and this is the only thing that sets any of
    /// these, so that they always end together. The numbers are placeholders, never seen in play.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the cameras have moved
    [RequireComponent(typeof(MountainBuilder))]
    public class MountainWeather : MonoBehaviour
    {
        public Light sun;
        [Tooltip("How far you can see in fog, metres. At 30 m/s, 80 m is under three seconds' warning.")]
        public float fogSight = 80f;
        public Color fogColor = new Color(0.72f, 0.76f, 0.8f);
        [Tooltip("The sky at night, and the colour of fog at night.")]
        public Color nightColor = new Color(0.02f, 0.03f, 0.06f);
        public Color moonColor = new Color(0.55f, 0.65f, 1f);
        public float moonIntensity = 0.15f;
        public Color nightAmbient = new Color(0.07f, 0.08f, 0.13f);

        /// <summary>How bright things without lighting of their own should be, 0..1: dust, smoke and skid marks. 1 on a clear day.</summary>
        public static float Daylight { get; private set; } = 1f;

        MountainBuilder mountain;
        MountainStorm storm;
        Color sunColor;
        float sunIntensity, ambientIntensity;
        Color ambient;
        AmbientMode ambientMode;
        MountainModifiers shown;
        StormEffect stormShown;

        void Awake()
        {
            mountain = GetComponent<MountainBuilder>();
            // Here rather than in the scene, as MountainBuilder does with MountainLife.
            if (!TryGetComponent(out storm)) storm = gameObject.AddComponent<MountainStorm>();
            if (sun != null) { sunColor = sun.color; sunIntensity = sun.intensity; }
            ambient = RenderSettings.ambientLight;
            ambientMode = RenderSettings.ambientMode;
            ambientIntensity = RenderSettings.ambientIntensity;
            Show(null, MountainModifiers.None, default);
        }

        void OnDisable() => Daylight = 1f;

        /// <summary>
        /// The weather goes with whoever is looking, not with the mountain: online the team waits on another slope
        /// between mountains, where it is always a clear day. So is the crash replay: what it shows may be from another
        /// mountain, and nobody could see it at night, as its cars have no lamps. Each machine works it out for itself.
        /// </summary>
        void LateUpdate()
        {
            var cam = Camera.main;
            bool there = cam != null && CrashTheatre.OnScreen == null && mountain.StagesReady > 0 && mountain.Covers(cam.transform.position);
            var now = there ? mountain.Modifiers : MountainModifiers.None;
            var effect = storm.Step(cam, there);
            if (now != shown || effect.Sky != stormShown.Sky || effect.Fog != stormShown.Fog) Show(cam, now, effect);
            if (storm.Here) storm.Paint(cam, effect, RenderSettings.fogColor, (now & MountainModifiers.Night) != 0);
        }

        void Show(Camera cam, MountainModifiers modifiers, in StormEffect effect)
        {
            shown = modifiers;
            stormShown = effect;
            bool fog = (modifiers & MountainModifiers.Fog) != 0, night = (modifiers & MountainModifiers.Night) != 0;

            RenderSettings.fog = fog || effect.Fog > 0f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = WeatherMath.WithStorm(fog ? WeatherMath.FogDensity(Mathf.Max(1f, fogSight)) : 0f, effect.Fog, storm.config);
            Color color = night ? nightColor : fogColor;
            // On a clear day there is no other fog for the storm's to blend with, only the sky, which its own sky covers.
            if (effect.Sky > 0f) color = Color.Lerp(color, night ? storm.nightSky : storm.daySky, fog || night ? effect.Sky : 1f);
            RenderSettings.fogColor = color;

            RenderSettings.ambientMode = night ? AmbientMode.Flat : ambientMode;
            RenderSettings.ambientLight = night ? nightAmbient : ambient; // a night is dark enough without the storm
            RenderSettings.ambientIntensity = night ? ambientIntensity : ambientIntensity * Mathf.Lerp(1f, storm.ambient, effect.Sky);
            if (sun != null)
            {
                sun.color = night ? moonColor : sunColor;
                sun.intensity = (night ? moonIntensity : sunIntensity) * Mathf.Lerp(1f, storm.sunlight, effect.Sky);
            }

            Daylight = night ? 0.3f : Mathf.Lerp(1f, storm.ambient, effect.Sky);

            // Fog doesn't cover the sky, so without this the mountain would fade out against a clear blue one.
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            cam.clearFlags = fog || night ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            cam.backgroundColor = RenderSettings.fogColor;
        }
    }
}
