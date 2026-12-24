using System.Collections.Generic;
using Downhill.Networking;
using Downhill.Radio;
using Downhill.Replay;
using Downhill.Rules.Run;
using Downhill.Settings;
using Downhill.Sound;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// What the crew says in quick chat, at the lower left, for those whose tag isn't on the screen to say it. It stays up
    /// behind the run's screens. Also plays the sound of it. NetworkRun adds this to itself.
    /// </summary>
    public class ChatList : MonoBehaviour
    {
        const float Edge = 8f, BottomClear = 170f, Line = 28f, Gap = 2f; // NetSession's corner is below
        const float Loudness = 0.25f, Far = 50f;

        public NetworkRun run;

        static Rect taken;
        static int shownFrame = -10;
        /// <summary>Where it is on the screen, in MenuStyle's units, for others to stay clear of. Empty if it isn't there.</summary>
        public static Rect Taken => Time.frameCount - shownFrame <= 1 ? taken : default;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => shownFrame = -10; // frames are counted from 0 again

        readonly List<(int player, Phrase phrase)> lines = new List<(int, Phrase)>();
        int heard;
        GUIStyle style;

        /// <summary>What this player is saying, if this machine's player wants to know.</summary>
        public static Phrase? Of(NetworkRun run, int player) =>
            GameSettings.Callouts == CalloutMode.Off || VoiceMix.Session.IsMuted(player) ? null : run.Chat.Of(player, Time.unscaledTimeAsDouble);

        void Update()
        {
            if (run == null || run.Chat.Heard == heard) return;
            heard = run.Chat.Heard;
            var ears = Ears.At;
            if (ears == null || GameSettings.Callouts != CalloutMode.On || VoiceMix.Session.IsMuted(run.Chat.LastSpeaker) || CrashTheatre.OnScreen != null) return;
            SoundStage.Play(SoundId.Phrase, ears, Loudness, Far);
        }

        void OnGUI()
        {
            GUI.depth = 1; // behind every menu and prompt
            if (Event.current.type != EventType.Repaint || run == null || !run.IsSpawned || CrashTheatre.OnScreen != null) return;
            run.Chat.Now(Time.unscaledTimeAsDouble, lines);
            lines.RemoveAll(l => Of(run, l.player) == null || TeammateTags.Speaks(l.player));
            if (lines.Count == 0) return;
            MenuStyle.Prepare();
            if (style == null || style.normal.background == null)
                style = new GUIStyle(MenuStyle.Hud) { fontSize = 17, wordWrap = false, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 2, 2) };

            var before = GUI.matrix;
            float scale = MenuStyle.Scale, left = Mathf.Max(Edge, RouteStrip.Taken), bottom = Screen.height / scale - BottomClear, widest = 0f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float top = bottom - lines.Count * (Line + Gap);
            for (int i = 0; i < lines.Count; i++)
            {
                var text = new GUIContent($"{RunText.Player(lines[i].player, run.LocalPlayer)}: {QuickChat.Words(lines[i].phrase)}");
                float wide = style.CalcSize(text).x;
                widest = Mathf.Max(widest, wide);
                GUI.Label(new Rect(left, top + i * (Line + Gap), wide, Line), text, style);
            }
            GUI.matrix = before;
            taken = new Rect(left, top, widest, bottom - top);
            shownFrame = Time.frameCount;
        }
    }
}
