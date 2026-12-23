using UnityEngine;

namespace Downhill.World
{
    /// <summary>
    /// How far a tree's branches reach. They have no collider: cars brush through, and only cargo on a rack catches
    /// on them. Sits beside the trunk's collider.
    /// </summary>
    public class Branches : MonoBehaviour
    {
        [Tooltip("From the middle of the trunk, metres.")]
        public float reach = 1.6f;
        [Tooltip("The lowest and the highest branch, metres above this object.")]
        public float from = 1f, to = 5f;

        public bool AreAt(float height) => height > transform.position.y + from && height < transform.position.y + to;
    }
}
