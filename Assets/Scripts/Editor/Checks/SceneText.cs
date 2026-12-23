using System.Globalization;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Reads settings out of a saved .unity file as text. The fog a build keeps shaders for goes by what is saved in
    /// its scenes, and Unity only gives the settings of the active scene. Plain C#, so it is tested.
    /// </summary>
    public static class SceneText
    {
        /// <summary>FogMode.ExponentialSquared, the only kind MountainWeather uses.</summary>
        public const int ExponentialSquared = 3;

        /// <summary>False if the file isn't a text scene with fog settings in it.</summary>
        public static bool TryFog(string text, out bool on, out int mode)
        {
            on = false;
            mode = 0;
            if (text == null || !text.StartsWith("%YAML")) return false;
            int settings = text.IndexOf("\nRenderSettings:");
            if (settings < 0) return false;
            int end = text.IndexOf("\n--- ", settings);
            string section = end < 0 ? text.Substring(settings) : text.Substring(settings, end - settings);
            if (!TryNumber(section, "m_Fog", out int fog) || !TryNumber(section, "m_FogMode", out mode)) return false;
            on = fog != 0;
            return true;
        }

        static bool TryNumber(string section, string key, out int value)
        {
            value = 0;
            string start = "\n  " + key + ": ";
            int at = section.IndexOf(start);
            if (at < 0) return false;
            at += start.Length;
            int end = section.IndexOf('\n', at);
            return int.TryParse((end < 0 ? section.Substring(at) : section.Substring(at, end - at)).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
    }
}
