// Compile-only stand-ins for the parts of URP 17.7 this project uses, as Netcode.Stubs.cs is for Netcode.
using UnityEngine;

namespace UnityEngine.Rendering.Universal
{
    public enum RenderingMode { Forward = 0, Deferred = 1, ForwardPlus = 2, DeferredPlus = 3 }
    public class PostProcessData : ScriptableObject { }
    public abstract class ScriptableRendererData : ScriptableObject { }
    public class UniversalRendererData : ScriptableRendererData
    {
        public PostProcessData postProcessData = null;
        public RenderingMode renderingMode { get; set; }
    }
    public class UniversalRenderPipelineAsset : RenderPipelineAsset
    {
        public static UniversalRenderPipelineAsset Create(ScriptableRendererData rendererData = null) => null;
        public float shadowDistance { get; set; }
        public int shadowCascadeCount { get; set; }
        public int msaaSampleCount { get; set; }
        public float renderScale { get; set; }
        protected override RenderPipeline CreatePipeline() => null;
    }
}
