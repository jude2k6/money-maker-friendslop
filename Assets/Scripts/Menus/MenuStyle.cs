using Downhill.Settings;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// How the menus look. Everything about it is here, because the art direction isn't decided yet.
    /// Sizes are for a 1080p screen and scale with its height and the text size setting.
    /// </summary>
    public static class MenuStyle
    {
        public const float PanelWidth = 1040f, PanelHeight = 860f, HudWidth = 700f;
        /// <summary>The paint screen, which leaves room to see the car.</summary>
        public const float LowPanelHeight = 560f;

        static readonly Color PanelColor = new Color(0.1f, 0.11f, 0.13f, 0.96f), HudColor = new Color(0f, 0f, 0f, 0.55f);
        /// <summary>Tints the button that Enter or A would press.</summary>
        public static readonly Color Focus = new Color(1f, 0.75f, 0.25f);
        static readonly Color Bad = new Color(1f, 0.5f, 0.45f), Good = new Color(0.55f, 0.9f, 0.5f);

        public static GUIStyle Panel, Hud, Title, Heading, Text, Value, Warning, Success, Button, Cover;
        static Texture2D panelFill, hudFill, coverFill;

        /// <summary>By the screen's height and the player's text size.</summary>
        public static float Scale => SettingsRules.UiScale(Screen.width, Screen.height, GameSettings.TextScale);

        /// <summary>Call first in OnGUI: Unity only has a skin to copy from in there.</summary>
        public static void Prepare()
        {
            if (Panel != null && panelFill != null) return;
            panelFill = Fill(PanelColor);
            hudFill = Fill(HudColor);
            coverFill = Fill(Color.black);

            Panel = Box(panelFill, 28);
            Hud = Box(hudFill, 10);
            Hud.fontSize = 20;
            Hud.alignment = TextAnchor.MiddleCenter;
            Cover = Box(coverFill, 40);
            Cover.fontSize = 28;
            Cover.alignment = TextAnchor.MiddleCenter;
            Title = Label(32, Color.white, FontStyle.Bold);
            Heading = Label(23, Color.white, FontStyle.Bold);
            Heading.margin.top = 14;
            Text = Label(19, Color.white);
            Warning = Label(19, Bad);
            Success = Label(19, Good);
            Value = Label(19, Color.white);
            Value.alignment = TextAnchor.MiddleCenter;
            Value.wordWrap = false;
            Value.clipping = TextClipping.Clip;
            Button = new GUIStyle(GUI.skin.button) { fontSize = 19, wordWrap = false, padding = new RectOffset(14, 14, 7, 7) };
        }

        static GUIStyle Label(int size, Color color, FontStyle font = FontStyle.Normal)
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = font, wordWrap = true };
            style.normal.textColor = color;
            return style;
        }

        static GUIStyle Box(Texture2D fill, int padding)
        {
            var style = new GUIStyle(GUI.skin.box) { wordWrap = true, padding = new RectOffset(padding, padding, padding, padding), border = new RectOffset() };
            style.normal.background = fill;
            style.normal.textColor = Color.white;
            return style;
        }

        static Texture2D Fill(Color color)
        {
            var texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
