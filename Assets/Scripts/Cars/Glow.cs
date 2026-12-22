using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>Lights up the lenses on a model: the materials called Headlight and Taillight, which are imported ready to glow.</summary>
    public static class Glow
    {
        public const string Headlight = "Headlight", Taillight = "Taillight";
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        /// <summary>Black turns it off. Leave the material name out to light every part of the renderer.</summary>
        public static void Set(Renderer renderer, Color color, string material = null)
        {
            if (renderer == null) return;
            var block = new MaterialPropertyBlock();
            var mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || (material != null && !mats[i].name.StartsWith(material))) continue;
                renderer.GetPropertyBlock(block, i);
                block.SetColor(Emission, color);
                renderer.SetPropertyBlock(block, i);
            }
        }
    }
}
