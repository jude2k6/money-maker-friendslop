#if ENABLE_INPUT_SYSTEM
using UnityEngine;

namespace Downhill.Controls
{
    /// <summary>
    /// Keeps up, before anything reads the controls each frame, with what has to be followed whether or not anything
    /// asks: the device used last, when mouse buttons count, and the buttons that report being let go. Creates itself.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class DeviceWatch : MonoBehaviour
    {
        static DeviceWatch instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("DeviceWatch");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DeviceWatch>();
        }

        void Update() => DriverControls.Watch();
    }
}
#endif
