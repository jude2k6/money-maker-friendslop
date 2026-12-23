using System.Collections.Generic;
using Downhill.Animation;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Fits everything on a car to its wheelbase: moves the parts, bends their meshes and resizes the box colliders,
    /// as StretchMap says. Works from the car as it was when this was made, so it never adds up. The models must be
    /// imported readable (ModelImportSettings).
    /// </summary>
    sealed class BodyStretch
    {
        class Piece
        {
            public Transform transform;
            public ModelJoint joint;
            public Piece parent;
            public Matrix4x4 rest; // from the part to the car, as modelled
            public Vector3 localPosition, localScale;
            public MeshFilter filter;
            public Mesh mesh;
            public BoxCollider box;
            public float moved;
        }

        // Shared by every car and never freed. There are only a few wheelbases, and torn off parts keep using theirs.
        static readonly Dictionary<(Mesh, float, StretchMap), Mesh> bent = new Dictionary<(Mesh, float, StretchMap), Mesh>();

        readonly List<Piece> pieces = new List<Piece>(); // parents first
        StretchMap now;

        /// <param name="leaveOut">Parts that look after themselves, with everything under them: the wheels and the driver.</param>
        public BodyStretch(Transform car, ICollection<Transform> leaveOut)
        {
            var root = new Piece { transform = car, rest = Matrix4x4.identity };
            foreach (Transform child in car) Gather(child, root, leaveOut);
        }

        void Gather(Transform t, Piece parent, ICollection<Transform> leaveOut)
        {
            if (leaveOut.Contains(t)) return;
            var piece = new Piece
            {
                transform = t, parent = parent, joint = t.GetComponent<ModelJoint>(), box = t.GetComponent<BoxCollider>(),
                localPosition = t.localPosition, localScale = t.localScale, filter = t.GetComponent<MeshFilter>(),
            };
            Quaternion rotation = t.localRotation;
            if (piece.joint != null) (piece.localPosition, rotation) = (piece.joint.RestPosition, piece.joint.RestRotation);
            piece.rest = parent.rest * Matrix4x4.TRS(piece.localPosition, rotation, piece.localScale);
            if (piece.filter != null) piece.mesh = piece.filter.sharedMesh;
            pieces.Add(piece);
            foreach (Transform child in t) Gather(child, piece, leaveOut);
        }

        public void Apply(StretchMap map)
        {
            if (map.Equals(now)) return;
            now = map;
            foreach (var p in pieces)
            {
                float z = p.rest.m23;
                if (p.box != null)
                {
                    // A plain box, square to the car: move both ends.
                    float half = p.localScale.z * p.box.size.z / 2f;
                    float back = map.Map(z - half), front = map.Map(z + half);
                    p.moved = (back + front) / 2f - z;
                    p.transform.localScale = new Vector3(p.localScale.x, p.localScale.y, (front - back) / p.box.size.z);
                }
                else p.moved = map.Map(z) - z;

                Vector3 at = p.localPosition + p.parent.rest.inverse.MultiplyVector(Vector3.forward * (p.moved - p.parent.moved));
                if (p.joint != null) p.joint.MoveRest(at);
                else p.transform.localPosition = at;
                if (p.mesh != null && p.box == null) p.filter.sharedMesh = map.IsStock ? p.mesh : Bend(p, map);
            }
        }

        static Mesh Bend(Piece p, StretchMap map)
        {
            if (!p.mesh.isReadable)
            {
                Debug.LogWarning($"{p.mesh.name} can't be stretched to the wheelbase: reimport Assets/Art/Models/Vehicles.");
                return p.mesh;
            }
            var key = (p.mesh, p.rest.m23, map);
            if (bent.TryGetValue(key, out var mesh) && mesh != null) return mesh;

            mesh = Object.Instantiate(p.mesh);
            mesh.name = p.mesh.name;
            var vertices = mesh.vertices;
            Matrix4x4 back = p.rest.inverse;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = p.rest.MultiplyPoint3x4(vertices[i]);
                v.z = map.Map(v.z) - p.moved;
                vertices[i] = back.MultiplyPoint3x4(v);
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals(); // the models are flat-shaded, so faces don't share corners
            mesh.RecalculateBounds();
            return bent[key] = mesh;
        }
    }
}
