using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Parts broken off a car: a copy becomes a loose physics object left on the mountain, as knocked-off wheels do.
    /// Only for looks, so every machine throws and simulates its own.
    /// </summary>
    static class Debris
    {
        /// <summary>Throws a copy of the part. The caller hides the original, which the car keeps for a repair.</summary>
        /// <returns>The copy, or null if there is nothing to see.</returns>
        public static Rigidbody Throw(GameObject part, CarController car, float kg, Vector3 velocity)
        {
            var copy = Object.Instantiate(part, part.transform.position, part.transform.rotation);
            copy.name = part.name + " (broken off)";
            copy.transform.localScale = part.transform.lossyScale;
            copy.SetActive(true);

            // Copies come without the colours set from code.
            var from = part.GetComponentsInChildren<Renderer>(true);
            var to = copy.GetComponentsInChildren<Renderer>(true);
            var block = new MaterialPropertyBlock();
            Bounds bounds = default;
            bool any = false;
            for (int i = 0; i < to.Length; i++)
            {
                for (int m = 0; m < to[i].sharedMaterials.Length; m++)
                {
                    from[i].GetPropertyBlock(block, m);
                    to[i].SetPropertyBlock(block, m);
                }
                if (!to[i].TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
                Matrix4x4 toCopy = copy.transform.worldToLocalMatrix * to[i].transform.localToWorldMatrix;
                Bounds b = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                    Vector3 p = toCopy.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, sign));
                    if (any) bounds.Encapsulate(p);
                    else bounds = new Bounds(p, Vector3.zero);
                    any = true;
                }
            }
            if (!any) { Object.Destroy(copy); return null; }

            var box = copy.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = Vector3.Max(bounds.size, Vector3.one * 0.08f); // a thin sheet would slip through the ground
            foreach (var own in car.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(box, own);

            var body = copy.AddComponent<Rigidbody>();
            body.mass = kg;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = velocity;
            body.angularVelocity = Random.insideUnitSphere * 4f;
            return body;
        }
    }
}
