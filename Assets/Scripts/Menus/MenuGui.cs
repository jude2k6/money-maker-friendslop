using System;
using System.Collections.Generic;
using Downhill.Controls;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// GUILayout buttons that also work from the keyboard and a gamepad, which Unity's own don't. Draw a page between
    /// Begin and End, in three parts: a header, a body that scrolls and a footer. What a button does runs in the
    /// next <see cref="Update"/> rather than while drawing, because changing a page half way through upsets Unity's layout.
    /// </summary>
    public sealed class MenuGui
    {
        // Keeps the three parts in order however far the body is scrolled.
        const float SectionHeight = 100000f;
        const float SwatchWidth = 34f, SwatchHeight = 30f;
        const float LabelWidth = 330f, StepWidth = 46f, ValueWidth = 260f, BarHeight = 16f;

        readonly List<MenuSpot> spots = new List<MenuSpot>(), drawing = new List<MenuSpot>();
        readonly List<string> labels = new List<string>(), drawingLabels = new List<string>();
        readonly List<Action> actions = new List<Action>(), drawingActions = new List<Action>();
        readonly MenuRepeat sideways = new MenuRepeat(), upAndDown = new MenuRepeat();

        int focus, section;
        string focused = "";
        bool toBody = true, reveal, mouseMoved, laidOut;
        Vector2 scroll, mouse;
        float viewHeight, deafUntil;
        Action chosen;

        /// <summary>Starts a page from the top, on the body's first button.</summary>
        /// <param name="deafFor">Seconds to ignore buttons for, so that a screen that pops up isn't answered by accident.</param>
        public void Reset(float deafFor = 0f)
        {
            toBody = true;
            scroll = Vector2.zero;
            chosen = null;
            deafUntil = Time.unscaledTime + deafFor;
        }

        /// <summary>Scrolls back up, as when a tab changes what is below it.</summary>
        public void ToTop() => scroll = Vector2.zero;

        /// <summary>Call once a frame while the menu is up.</summary>
        public void Update(MenuInput input)
        {
            int dx = sideways.Step(input.x, Time.unscaledTime), dy = upAndDown.Step(input.y, Time.unscaledTime);
            if (dx != 0 || dy != 0)
            {
                // One at a time, or a diagonal would skip about.
                focus = MenuFocus.Move(spots, focus, dy == 0 ? dx : 0, dy);
                focused = focus < labels.Count ? labels[focus] : "";
                reveal = true;
            }
            if (input.submitPressed && focus < actions.Count) chosen = actions[focus];

            var action = chosen;
            chosen = null;
            if (Time.unscaledTime >= deafUntil) action?.Invoke();
        }

        /// <summary>Draws a whole page in a panel of its own, over the run's screens. Call from OnGUI.</summary>
        /// <param name="low">At the bottom of the screen instead of in the middle.</param>
        public void Panel(bool visible, float height, bool low, Action page)
        {
            // It can be opened half way through a frame, but Unity must lay it out before anything else.
            if (Event.current.type == EventType.Layout) laidOut = visible;
            if (!laidOut) return;
#if ENABLE_INPUT_SYSTEM
            // The click that is being bound mustn't also press a button.
            if (ControlsScreen.TakesClicks && Event.current.isMouse) Event.current.Use();
#endif
            MenuStyle.Prepare();
            GUI.depth = -2;
            var before = GUI.matrix;
            float scale = MenuStyle.Scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float across = Screen.width / scale, down = Screen.height / scale;
            var size = new Vector2(Mathf.Min(MenuStyle.PanelWidth, across - 20f), Mathf.Min(height, down - 20f));
            var panel = new Rect((across - size.x) / 2f, low ? down - size.y - 10f : (down - size.y) / 2f, size.x, size.y);
            GUILayout.BeginArea(panel, MenuStyle.Panel);
            Begin();
            page();
            End();
            GUILayout.EndArea();
            // Or a click beside a button would reach whatever is underneath.
            if (Event.current.isMouse && panel.Contains(Event.current.mousePosition)) Event.current.Use();
            GUI.matrix = before;
        }

        public void Begin()
        {
            section = 0;
            drawing.Clear();
            drawingLabels.Clear();
            drawingActions.Clear();
            if (Event.current.type != EventType.Repaint) return;
            // The mouse only takes over when it is moved.
            Vector2 now = Event.current.mousePosition;
            mouseMoved = (now - mouse).sqrMagnitude > 1f;
            mouse = now;
        }

        public void BeginBody()
        {
            section = 1;
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
        }

        public void EndBody()
        {
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint) viewHeight = GUILayoutUtility.GetLastRect().height;
            section = 2;
        }

        public void End()
        {
            if (Event.current.type != EventType.Repaint) return;
            spots.Clear();
            spots.AddRange(drawing);
            labels.Clear();
            labels.AddRange(drawingLabels);
            actions.Clear();
            actions.AddRange(drawingActions);

            if (toBody)
            {
                focus = Math.Max(0, spots.FindIndex(s => s.y >= SectionHeight));
                toBody = false;
            }
            else focus = MenuFocus.Keep(labels, focused, focus);
            focused = focus < labels.Count ? labels[focus] : "";
        }

        public void Button(string label, Action action, params GUILayoutOption[] options) => Button(label, label, action, options);

        /// <param name="key">Tells it from other buttons with the same label, or while its label changes.</param>
        public void Button(string key, string label, Action action, params GUILayoutOption[] options)
        {
            if (!GUI.enabled)
            {
                GUILayout.Button(label, MenuStyle.Button, options); // greyed out, and passed over
                return;
            }
            Color before = GUI.backgroundColor;
            if (drawing.Count == focus) GUI.backgroundColor = MenuStyle.Focus;
            if (GUILayout.Button(label, MenuStyle.Button, options)) chosen = action;
            GUI.backgroundColor = before;
            Track(key, action, Event.current.type == EventType.Repaint ? GUILayoutUtility.GetLastRect() : default);
        }

        /// <summary>A square of colour to pick, with a white edge if it is the one in use.</summary>
        public void Swatch(string key, Color color, bool on, Action action)
        {
            Rect r = GUILayoutUtility.GetRect(SwatchWidth, SwatchHeight, GUILayout.Width(SwatchWidth));
            if (Event.current.type == EventType.Repaint)
            {
                bool here = drawing.Count == focus;
                Color before = GUI.color;
                void Fill(float edge, Color with)
                {
                    GUI.color = with;
                    GUI.DrawTexture(new Rect(r.x + edge, r.y + edge, r.width - 2f * edge, r.height - 2f * edge), Texture2D.whiteTexture);
                }
                Fill(0f, here ? MenuStyle.Focus : on ? Color.white : new Color(0f, 0f, 0f, 0.6f));
                if (here && on) Fill(3f, Color.white);
                Fill(here && on ? 7f : here || on ? 4f : 1f, color);
                GUI.color = before;
            }
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) chosen = action;
            Track(key, action, r);
        }

        /// <summary>Notes where a button is, and moves the focus there if the mouse has.</summary>
        void Track(string key, Action action, Rect r)
        {
            int index = drawing.Count;
            if (Event.current.type == EventType.Repaint)
            {
                Vector2 at = Event.current.mousePosition;
                bool scrolledAway = section == 1 && (at.y < scroll.y || at.y > scroll.y + viewHeight);
                if (mouseMoved && !scrolledAway && r.Contains(at))
                {
                    focus = index;
                    focused = key;
                }
                else if (reveal && index == focus)
                {
                    reveal = false;
                    if (section == 1) scroll.y = MenuFocus.Reveal(scroll.y, viewHeight, r.y, r.height);
                }
            }
            drawing.Add(new MenuSpot(r.x, r.y + section * SectionHeight, r.width, r.height));
            drawingLabels.Add(key);
            drawingActions.Add(action);
        }

        public void Title(string text) => GUILayout.Label(text, MenuStyle.Title);
        public void Heading(string text) => GUILayout.Label(text, MenuStyle.Heading);
        public void Text(string text, params GUILayoutOption[] options) => GUILayout.Label(text, MenuStyle.Text, options);
        public void Warning(string text) => GUILayout.Label(text, MenuStyle.Warning);

        /// <summary>One line of a table: what on the left, and how much on the right.</summary>
        public void Line(string what, string amount)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(what, MenuStyle.Text);
            GUILayout.FlexibleSpace();
            GUILayout.Label(amount, MenuStyle.Text, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
        }

        /// <summary>A row of tabs, with the one that is showing marked.</summary>
        public void Tabs(string[] names, int current, Action<int> pick)
        {
            GUILayout.BeginHorizontal();
            TabButtons("", names, current, pick);
            GUILayout.EndHorizontal();
        }

        /// <summary>A named setting with everything it can be in a row beside it.</summary>
        public void Choice(string label, string[] names, int current, Action<int> pick)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, MenuStyle.Text, GUILayout.Width(LabelWidth));
            TabButtons(label + "/", names, current, pick);
            GUILayout.EndHorizontal();
        }

        void TabButtons(string prefix, string[] names, int current, Action<int> pick)
        {
            for (int i = 0; i < names.Length; i++)
            {
                int tab = i;
                Button(prefix + names[i], i == current ? $"[ {names[i]} ]" : names[i], () => pick(tab), GUILayout.ExpandWidth(false));
            }
        }

        public void OnOff(string label, bool on, Action<bool> set) => Choice(label, new[] { "Off", "On" }, on ? 1 : 0, to => set(to == 1));

        /// <summary>A named setting with a button either side of it, to step it down and up.</summary>
        /// <param name="step">Gets -1 or 1.</param>
        public void Stepper(string label, string value, Action<int> step)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, MenuStyle.Text, GUILayout.Width(LabelWidth));
            Button(label + "/less", "<", () => step(-1), GUILayout.Width(StepWidth));
            GUILayout.Label(value, MenuStyle.Value, GUILayout.Width(ValueWidth));
            Button(label + "/more", ">", () => step(1), GUILayout.Width(StepWidth));
            GUILayout.EndHorizontal();
        }

        /// <summary>A level from 0 to 1, with a line across it if <paramref name="mark"/> is.</summary>
        public void Bar(string label, float fill, float? mark = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, MenuStyle.Text, GUILayout.Width(LabelWidth));
            Rect r = GUILayoutUtility.GetRect(ValueWidth + 2f * StepWidth, BarHeight, GUILayout.Width(ValueWidth + 2f * StepWidth));
            GUILayout.EndHorizontal();
            if (Event.current.type != EventType.Repaint) return;
            Color before = GUI.color;
            void Fill(float x, float width, Color with)
            {
                GUI.color = with;
                GUI.DrawTexture(new Rect(r.x + x, r.y + 4f, width, r.height), Texture2D.whiteTexture);
            }
            Fill(0f, r.width, new Color(0f, 0f, 0f, 0.6f));
            Fill(0f, r.width * Mathf.Clamp01(fill), new Color(0.55f, 0.9f, 0.5f));
            if (mark.HasValue) Fill(r.width * Mathf.Clamp01(mark.Value) - 1f, 3f, MenuStyle.Focus);
            GUI.color = before;
        }
    }
}
