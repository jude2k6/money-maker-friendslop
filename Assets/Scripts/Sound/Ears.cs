using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>
    /// Where this machine's player hears from: the camera, unless that has gone to watch somebody else. Their ears then stay
    /// behind with their body, so that they go on hearing the people beside them, and nothing from where they are looking.
    /// Anything that works out for itself how loud a sound is, or from which side, must ask here and not the camera.
    /// </summary>
    public static class Ears
    {
        static AudioListener left, usual; // the one left behind, and the camera's own

        /// <summary>Null if there is no camera either.</summary>
        public static Transform At
        {
            get
            {
                if (left != null) return left.transform;
                var cam = Camera.main;
                return cam != null ? cam.transform : null;
            }
        }

        /// <summary>The camera is about to go somewhere without the player.</summary>
        public static void StayHere(Camera camera)
        {
            if (left != null) return;
            usual = camera.GetComponent<AudioListener>();
            if (usual != null) usual.enabled = false; // first, as Unity wants no more than one at a time
            var place = new GameObject("Ears left behind");
            place.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
            left = place.AddComponent<AudioListener>();
        }

        /// <summary>The camera is back.</summary>
        public static void GoWithCamera()
        {
            if (left == null) return;
            left.enabled = false; // now, as Destroy waits for the end of the frame
            Object.Destroy(left.gameObject);
            left = null;
            if (usual != null) usual.enabled = true;
            usual = null;
        }
    }
}
