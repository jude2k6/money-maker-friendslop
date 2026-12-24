using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// Gives everything drawn in OnGUI a font of our own. Unity's built-in one has no letters in a build: it looks for Arial or
    /// Liberation Sans on the player's machine, and many Linux machines have neither, so no text was shown at all. The
    /// editor has its own copy, so there it looks fine without this. Noto Sans also has the letters of most players' names.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // before anything else draws or measures text
    public sealed class MenuFont : MonoBehaviour
    {
        /// <summary>In a Resources folder, which builds take along whole.</summary>
        public const string Path = "Fonts/NotoSans-Regular";

        Font font;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create() => DontDestroyOnLoad(new GameObject("MenuFont", typeof(MenuFont)));

        void Awake()
        {
            font = Resources.Load<Font>(Path);
            if (font == null) Debug.LogError($"There is no Resources/{Path}, so a build may show no text.");
        }

        // The skin can only be reached in here, and is a new one on every play.
        void OnGUI()
        {
            if (font != null && GUI.skin.font != font) GUI.skin.font = font;
        }
    }
}
