using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Downhill.EditorTools
{
    /// <summary>
    /// Switches the project to the Universal Render Pipeline the first time it is opened, by making its settings
    /// assets and assigning them. After that this does nothing, and the settings can be edited in the inspector.
    /// </summary>
    public static class RenderPipelineSetup
    {
        const string PipelinePath = "Assets/Settings/URP.asset", RendererPath = "Assets/Settings/URP_Renderer.asset";
        const string PostProcessPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";
        public const string LitShader = "Universal Render Pipeline/Lit", TerrainShader = "Universal Render Pipeline/Terrain/Lit",
            ParticleShader = "Universal Render Pipeline/Particles/Unlit";

        [InitializeOnLoadMethod]
        static void OnLoad() => EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) Ensure();
        };

        /// <summary>Called before anything that makes materials or a build, in case it runs before OnLoad has had its turn.</summary>
        public static void Ensure()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset) return;

            TowTestSceneBuilder.EnsureFolder("Assets", "Settings");
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                // Plain Forward lights each object with a few lamps at most, and four cars have eight headlights
                // all pointing at the same terrain.
                renderer.renderingMode = RenderingMode.ForwardPlus;
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessPath);
                AssetDatabase.CreateAsset(renderer, RendererPath);

                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.shadowDistance = 150f;
                pipeline.shadowCascadeCount = 4;
                pipeline.msaaSampleCount = 4;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            GraphicsSettings.defaultRenderPipeline = pipeline; // no quality level has its own, so they all use this
            AssetDatabase.SaveAssets();

            // Models get their materials' shader when they are imported, and those imported before now have the old one.
            if (AssetDatabase.IsValidFolder(Models.Folder))
                AssetDatabase.ImportAsset(Models.Folder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            Debug.Log("Switched to the Universal Render Pipeline. If you had already built scenes, build them again from the Downhill menu.");
        }

        /// <summary>A shader that has to be there. Without it materials would be made pink and stay that way.</summary>
        public static Shader Find(string name)
        {
            var shader = Shader.Find(name);
            if (shader == null) throw new System.InvalidOperationException($"No shader called {name}. Is the Universal RP package installed?");
            return shader;
        }
    }
}
