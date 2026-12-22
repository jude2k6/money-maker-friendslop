using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>Colours every part of the car that uses the "Paint" material and leaves the rest alone.</summary>
    public class CarPaint : MonoBehaviour
    {
        public const string MaterialName = "Paint";

        [SerializeField] Color color = new Color(0.75f, 0.15f, 0.12f);

        public Color Color
        {
            get => color;
            set { color = value; Apply(); }
        }

        void Awake() => Apply();

        void Apply()
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].name.StartsWith(MaterialName)) continue;
                    r.GetPropertyBlock(block, i);
                    block.SetColor("_Color", color);
                    r.SetPropertyBlock(block, i);
                }
            }
        }
    }
}
