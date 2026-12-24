using System;
using System.Collections.Generic;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>Draws an open ChoiceWheel: numbered boxes in a circle round the middle of the screen, clockwise from the top.</summary>
    public static class WheelView
    {
        const float Radius = 190f, Width = 170f, Height = 44f; // on a 1080p screen

        static GUIStyle style;

        /// <param name="chosen">The one pointed at, or -1.</param>
        /// <param name="dim">These can't be picked now.</param>
        /// <param name="centre">Said in the middle, or null for nothing.</param>
        /// <param name="centreChosen">Pointing at nothing picks that.</param>
        public static void Draw(IReadOnlyList<string> labels, int chosen, Func<int, bool> dim = null, string centre = null, bool centreChosen = false)
        {
            // On every play the skin is new, and Unity only has one to copy from in OnGUI.
            if (style == null || style.normal.background == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            float scale = MenuStyle.PromptScale;
            style.fontSize = Mathf.RoundToInt(22f * scale);
            var middle = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            for (int i = 0; i < labels.Count; i++)
            {
                float a = i * 2f * Mathf.PI / labels.Count;
                Box(middle + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * (Radius * scale), $"{i + 1}  {labels[i]}", i == chosen, dim != null && dim(i), Width * scale, scale);
            }
            if (centre != null) Box(middle, centre, centreChosen, false, 0f, scale);
        }

        static void Box(Vector2 at, string label, bool chosen, bool dim, float least, float scale)
        {
            var content = new GUIContent(chosen ? $"> {label} <" : label);
            var size = new Vector2(Mathf.Max(least, style.CalcSize(content).x + 16f * scale), Height * scale);
            style.normal.textColor = dim ? Color.gray : chosen ? Color.yellow : Color.white;
            GUI.Box(new Rect(at - size * 0.5f, size), content, style);
        }
    }
}
