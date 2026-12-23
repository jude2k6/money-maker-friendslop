using System;
using Downhill.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Downhill.Settings
{
    /// <summary>
    /// Puts this player's quality preset into effect: see <see cref="QualityRules"/>. The render pipeline's settings
    /// are changed while the game runs and put back when it quits, so that the editor doesn't keep them.
    /// </summary>
    public static class GraphicsQuality
    {
        const string PresetPref = "QualityPreset";
        /// <summary>The layer trees are on, so that a camera can stop drawing them far off. Unnamed, and it collides as usual.</summary>
        public const int SceneryLayer = 8;

        static UniversalRenderPipelineAsset changed;
        static float shadowDistance, renderScale;
        static int cascades, antiAliasing;
        static QualityPreset? preset;
        static QualityLook look;

        public static QualityPreset Preset
        {
            get
            {
                if (preset == null)
                {
                    int saved = PlayerPrefs.GetInt(PresetPref, -1);
                    preset = Enum.IsDefined(typeof(QualityPreset), saved) ? (QualityPreset)saved
                        : QualityRules.FirstRun(QualityRules.IsSteamDeck(Environment.GetEnvironmentVariable("SteamDeck"), SystemInfo.deviceModel), SystemInfo.graphicsMemorySize);
                }
                return preset.Value;
            }
            set
            {
                preset = value;
                look = null;
                PlayerPrefs.SetInt(PresetPref, (int)value);
                PlayerPrefs.Save();
                Apply();
            }
        }

        public static QualityLook Look => look ?? (look = QualityRules.For(Preset));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            preset = null;
            look = null;
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
            Application.quitting -= Restore;
            Application.quitting += Restore;
            Apply();
        }

        static void OnScene(Scene scene, LoadSceneMode mode) => Apply();

        static void Apply()
        {
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null)
            {
                if (changed != pipeline)
                {
                    Restore();
                    changed = pipeline;
                    (shadowDistance, renderScale) = (pipeline.shadowDistance, pipeline.renderScale);
                    (cascades, antiAliasing) = (pipeline.shadowCascadeCount, pipeline.msaaSampleCount);
                }
                pipeline.shadowDistance = Mathf.Min(shadowDistance, Look.shadowDistance);
                pipeline.shadowCascadeCount = Mathf.Min(cascades, Look.shadowCascades);
                pipeline.msaaSampleCount = Mathf.Min(antiAliasing, Look.antiAliasing);
                pipeline.renderScale = renderScale * Look.renderScale;
            }
            var mountain = UnityEngine.Object.FindAnyObjectByType<MountainBuilder>();
            if (mountain != null)
                foreach (var terrain in mountain.GetComponentsInChildren<Terrain>())
                    terrain.detailObjectDistance = mountain.coverDistance * Look.coverShare;
            foreach (var camera in Camera.allCameras) Cull(camera);
        }

        /// <summary>Call for a camera made after the scene has loaded.</summary>
        public static void Cull(Camera camera)
        {
            var distances = new float[32]; // 0 is as far as the camera sees
            distances[SceneryLayer] = Look.treeDistance;
            camera.layerCullDistances = distances;
            camera.layerCullSpherical = true; // or turning on the spot would make trees come and go
        }

        static void Restore()
        {
            if (changed == null) return;
            (changed.shadowDistance, changed.renderScale) = (shadowDistance, renderScale);
            (changed.shadowCascadeCount, changed.msaaSampleCount) = (cascades, antiAliasing);
            changed = null;
        }
    }
}
