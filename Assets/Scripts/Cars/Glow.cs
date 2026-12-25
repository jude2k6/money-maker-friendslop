using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>Lights up the lenses on a model: the materials called Headlight and Taillight, which are imported ready to glow.</summary>
    public static class Glow
    {
        public const string Headlight = CarPartNames.Headlight, Taillight = CarPartNames.Taillight;
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        /// <summary>Black turns it off. Leave the material name out to light every part of the renderer.</summary>
        public static void Set(Renderer renderer, Color color, string material = null) => Set(renderer, color, m => material == null || m.name.StartsWith(material));

        /// <param name="which">The materials to light.</param>
        public static void Set(Renderer renderer, Color color, System.Predicate<Material> which)
        {
            if (renderer == null) return;
            var block = new MaterialPropertyBlock();
            var mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !which(mats[i])) continue;
                renderer.GetPropertyBlock(block, i);
                block.SetColor(Emission, color);
                renderer.SetPropertyBlock(block, i);
            }
        }
    }
}
