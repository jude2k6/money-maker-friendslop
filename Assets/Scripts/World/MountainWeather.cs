using Downhill.Rules.Mountain;
using UnityEngine;
using UnityEngine.Rendering;

namespace Downhill.World
{
    /// <summary>
    /// Shows a mountain's fog and night: the fog, sun, ambient light and sky. Ice is about grip and the ground,
    /// so MountainBuilder does that. The numbers are placeholders, never seen in play.
    /// </summary>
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

        MountainBuilder mountain;
        Color sunColor;
        float sunIntensity;
        Color ambient;
        AmbientMode ambientMode;
        MountainModifiers shown;

        void Awake()
        {
            mountain = GetComponent<MountainBuilder>();
            if (sun != null) { sunColor = sun.color; sunIntensity = sun.intensity; }
            ambient = RenderSettings.ambientLight;
            ambientMode = RenderSettings.ambientMode;
            Show(MountainModifiers.None);
        }

        /// <summary>
        /// The weather goes with whoever is looking, not with the mountain: online the team waits on another slope
        /// between mountains, where it is always a clear day. Each machine works it out for itself.
        /// </summary>
        void LateUpdate()
        {
            var cam = Camera.main;
            bool there = cam != null && mountain.StagesReady > 0 && mountain.Covers(cam.transform.position);
            var now = there ? mountain.Modifiers : MountainModifiers.None;
            if (now != shown) Show(now);
        }

        void Show(MountainModifiers modifiers)
        {
            shown = modifiers;
            bool fog = (modifiers & MountainModifiers.Fog) != 0, night = (modifiers & MountainModifiers.Night) != 0;

            RenderSettings.fog = fog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = WeatherMath.FogDensity(Mathf.Max(1f, fogSight));
            RenderSettings.fogColor = night ? nightColor : fogColor;

            RenderSettings.ambientMode = night ? AmbientMode.Flat : ambientMode;
            RenderSettings.ambientLight = night ? nightAmbient : ambient;
            if (sun != null)
            {
                sun.color = night ? moonColor : sunColor;
                sun.intensity = night ? moonIntensity : sunIntensity;
            }

            // Fog doesn't cover the sky, so without this the mountain would fade out against a clear blue one.
            var cam = Camera.main;
            if (cam == null) return;
            cam.clearFlags = fog || night ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            cam.backgroundColor = RenderSettings.fogColor;
        }
    }
}
