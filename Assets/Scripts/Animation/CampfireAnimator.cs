using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>Flickers the Campfire model's flames, lights up what is around it, and turns someone's dinner. Only for looks.</summary>
    public class CampfireAnimator : MonoBehaviour
    {
        public float brightness = 1.6f, range = 9f;

        readonly ModelJoint[] flames = new ModelJoint[3];
        ModelJoint stick;
        Light glow;
        float seed;

        void Awake()
        {
            foreach (var joint in GetComponentsInChildren<ModelJoint>(true))
            {
                switch (joint.name)
                {
                    case "FlameBig": flames[0] = joint; break;
                    case "FlameLeft": flames[1] = joint; break;
                    case "FlameRight": flames[2] = joint; break;
                    case "Stick": stick = joint; break;
                }
            }
            glow = new GameObject("Glow").AddComponent<Light>();
            glow.transform.SetParent(transform, false);
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.62f, 0.28f);
            glow.range = range;
            seed = Random.value * 100f;
        }

        /// <summary>Smooth noise from -1 to 1. Each row is its own.</summary>
        float Flicker(float rate, float row) => Mathf.Clamp(Mathf.PerlinNoise(seed + Time.time * rate, row * 7.3f) * 2f - 1f, -1f, 1f);

        void LateUpdate()
        {
            for (int i = 0; i < flames.Length; i++)
            {
                if (flames[i] == null || flames[i].axes.Length < 3) continue;
                flames[i].SetAmount(Flicker(5f, i), 0);        // taller and shorter
                flames[i].SetAmount(Flicker(1.2f, i + 3f), 1); // twisting
                flames[i].SetAmount(Flicker(2.5f, i + 6f), 2); // leaning
            }
            float flare = Flicker(4f, 9f);
            glow.intensity = brightness * (1f + 0.25f * flare);
            glow.transform.localPosition = new Vector3(Flicker(3f, 10f) * 0.05f, 0.7f + 0.08f * flare, Flicker(3f, 11f) * 0.05f);
            if (stick == null || stick.axes.Length < 2) return;
            stick.SetAmount(Mathf.Sin(Time.time * 0.5f + seed) * 0.4f, 0);
            stick.SetAmount(Flicker(0.4f, 12f) * 0.25f, 1);
        }
    }
}
