using UnityEngine;

namespace Downhill.World
{
    /// <summary>
    /// Simple colliders for what stands in the camps and at the garage, in the models' own metres (Tools/blender/scenery.py).
    /// Shared by the generated mountains and the test slope.
    /// </summary>
    public static class CampShapes
    {
        const float Buried = 0.4f; // the models carry on this far underground too

        public static void AddTo(GameObject go, PropKind kind)
        {
            switch (kind)
            {
                case PropKind.CargoBoard: Box(go, 0f, 0f, 2.4f, 2.4f, 0.3f); break;
                case PropKind.RepairBench:
                    Box(go, 0f, 0f, 2.25f, 0.92f, 0.8f);
                    Box(go, 0f, -0.39f, 2.1f, 1.95f, 0.12f); // the tool wall
                    break;
                case PropKind.CampLantern: Box(go, 0f, 0f, 0.16f, 2.3f, 0.16f); break;
                case PropKind.OilDrum: Box(go, 0f, 0f, 0.55f, 0.9f, 0.55f); break;
                case PropKind.Generator: Box(go, 0f, 0f, 1.1f, 0.85f, 0.75f); break;
                case PropKind.TyreStack: Box(go, 0f, 0f, 0.8f, 1f, 0.8f); break;
                case PropKind.ScrapPile:
                    var pile = go.AddComponent<SphereCollider>();
                    pile.center = new Vector3(0f, -0.6f, 0f);
                    pile.radius = 1.5f;
                    break;
                case PropKind.Shack:
                    // Open at the front from x = -2.8 to 1.35, and at the side door.
                    Box(go, 0f, -1.94f, 6f, 2.6f, 0.15f);
                    Box(go, -2.94f, 0f, 0.15f, 2.6f, 3.9f);
                    Box(go, 2.94f, -1.43f, 0.15f, 2.6f, 0.94f);
                    Box(go, 2.94f, 0.98f, 0.15f, 2.6f, 1.93f);
                    Box(go, 2.17f, 1.94f, 1.5f, 2.6f, 0.15f);
                    var roof = go.AddComponent<BoxCollider>();
                    roof.center = new Vector3(0f, 2.95f, 0f);
                    roof.size = new Vector3(6.4f, 0.2f, 4.4f);
                    break;
            }
        }

        static void Box(GameObject go, float x, float z, float sizeX, float height, float sizeZ)
        {
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(x, (height - Buried) / 2f, z);
            box.size = new Vector3(sizeX, height + Buried, sizeZ);
        }
    }
}
