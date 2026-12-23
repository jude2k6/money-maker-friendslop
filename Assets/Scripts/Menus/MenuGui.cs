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

        readonly List<MenuSpot> spots = new List<MenuSpot>(), drawing = new List<MenuSpot>();
        readonly List<string> labels = new List<string>(), drawingLabels = new List<string>();
        readonly List<Action> actions = new List<Action>(), drawingActions = new List<Action>();
        readonly MenuRepeat sideways = new MenuRepeat(), upAndDown = new MenuRepeat();

        int focus, section;
        string focused = "";
        bool toBody = true, reveal, mouseMoved;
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

        public void Button(string label, Action action, params GUILayoutOption[] options)
        {
            int index = drawing.Count;
            Color before = GUI.backgroundColor;
            if (index == focus) GUI.backgroundColor = MenuStyle.Focus;
            if (GUILayout.Button(label, MenuStyle.Button, options)) chosen = action;
            GUI.backgroundColor = before;

            Rect r = default;
            if (Event.current.type == EventType.Repaint)
            {
                r = GUILayoutUtility.GetLastRect();
                Vector2 at = Event.current.mousePosition;
                bool scrolledAway = section == 1 && (at.y < scroll.y || at.y > scroll.y + viewHeight);
                if (mouseMoved && !scrolledAway && r.Contains(at))
                {
                    focus = index;
                    focused = label;
                }
                else if (reveal && index == focus)
                {
                    reveal = false;
                    if (section == 1) scroll.y = MenuFocus.Reveal(scroll.y, viewHeight, r.y, r.height);
                }
            }
            drawing.Add(new MenuSpot(r.x, r.y + section * SectionHeight, r.width, r.height));
            drawingLabels.Add(label);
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
            for (int i = 0; i < names.Length; i++)
            {
                int tab = i;
                Button(i == current ? $"[ {names[i]} ]" : names[i], () => pick(tab), GUILayout.ExpandWidth(false));
            }
            GUILayout.EndHorizontal();
        }
    }
}
