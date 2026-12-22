using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>Swings every joint below it through its full range in play mode. For looking models over in the gallery.</summary>
    public class JointPreview : MonoBehaviour
    {
        public float speed = 2f;
        ModelJoint[] joints;

        void Start() => joints = GetComponentsInChildren<ModelJoint>();

        void Update()
        {
            foreach (var joint in joints)
                for (int i = 0; i < joint.axes.Length; i++)
                {
                    if (joint.axes[i].kind == ModelJoint.Kind.Spin) joint.Set(Time.time * 180f, i);
                    else joint.SetAmount(Mathf.Sin(Time.time * speed + i * 1.5f), i);
                }
        }
    }
}
