using System;
using System.Collections.Generic;
using Downhill.CameraRig;
using Downhill.Controls;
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
    /// Shows the crew's pings: a picture, what it means, how far it is and who placed it. Drawn on top of the world, like
    /// TeammateTags, so fog and night don't hide them. Out of view they wait at the screen's edge, but only the
    /// newest few. They keep clear of the tags. NetworkRun adds this to itself.
    /// </summary>
    public class PingMarkers : MonoBehaviour
    {
        const float Picture = 34f, Tall = 46f, Edge = 8f, TopClear = 110f, BottomClear = 170f, Above = 0.4f;
        const int MostAtEdge = 4;
        /// <summary>One on the car they are in, or on themselves, is only shown for this long, so they see that it worked.</summary>
        const float OnOwnSeconds = 3f;
        const float Loudness = 0.3f, Far = 50f;
        static readonly int Meanings = Enum.GetValues(typeof(PingMeaning)).Length;
        static readonly Color[] Colors = { Color.white, new Color(0.45f, 0.95f, 0.45f), new Color(1f, 0.45f, 0.35f), new Color(1f, 0.8f, 0.3f) }; // in PingMeaning order

        public NetworkRun run;

        readonly Dictionary<int, float> since = new Dictionary<int, float>(); // when each was first seen here, by serial
        readonly List<Box> taken = new List<Box>();
        IReadOnlyList<PingMark> known;
        int newest;
        Texture2D[] pictures;
        GUIStyle style;

        void OnDestroy()
        {
            if (pictures != null) foreach (var picture in pictures) Destroy(picture);
        }

        static bool Muted(int player) => VoiceMix.Session.IsMuted(player);

        void Update()
        {
            if (run == null || ReferenceEquals(run.Pings, known)) return;
            bool first = known == null; // whatever was there before this player isn't news
            known = run.Pings;
            PingMark? news = null;
            var still = new Dictionary<int, float>();
            foreach (var ping in known)
            {
                still[ping.serial] = since.TryGetValue(ping.serial, out float at) ? at : first ? -100f : Time.unscaledTime;
                if (ping.serial <= newest) continue;
                newest = ping.serial;
                if (!first && !Muted(ping.player)) news = ping;
            }
            since.Clear();
            foreach (var pair in still) since[pair.Key] = pair.Value;
            if (news == null || GameSettings.Callouts != CalloutMode.On || CrashTheatre.OnScreen != null) return;
            var ears = Ears.At;
            float pitch = news.Value.meaning == PingMeaning.Avoid ? 0.75f : news.Value.meaning == PingMeaning.Tow ? 0.88f : 1f;
            // At their own ears wherever the ping is, and through the mix, which turns it down under voices.
            if (ears != null) SoundStage.Play(SoundId.Ping, ears, Loudness, Far, pitch);
        }

        void OnGUI()
        {
            GUI.depth = 1; // behind every menu and prompt, and after TeammateTags
            if (Event.current.type != EventType.Repaint || run == null || !run.IsSpawned || run.Pings.Count == 0) return;
            var cam = Camera.main;
            if (cam == null || GameSettings.Callouts == CalloutMode.Off || CrashTheatre.OnScreen != null || DriverControls.MenuOpen && !SpectateCamera.Watching) return;
            var own = run.CarOf(run.LocalPlayer);
            if (own == null || !own.TryGetComponent(out NetworkCar me)) return;

            MenuStyle.Prepare();
            if (style == null || style.normal.background == null)
                style = new GUIStyle(MenuStyle.Hud) { fontSize = 16, fontStyle = FontStyle.Bold, wordWrap = false, alignment = TextAnchor.MiddleLeft, padding = new RectOffset((int)Picture + 8, 8, 2, 2) };
            if (pictures == null) pictures = Draw();
            float scale = MenuStyle.Scale, width = Screen.width / scale, height = Screen.height / scale;
            float left = Mathf.Max(Edge, RouteStrip.Taken);
            var area = new Box(left, TopClear, width - left - Edge, height - TopClear - BottomClear);
            taken.Clear();
            foreach (var tag in TeammateTags.Shown) taken.Add(new Box(tag.x, tag.y, tag.width, tag.height));
            var chat = ChatList.Taken;
            if (chat.height > 0f) taken.Add(new Box(chat.x, chat.y, chat.width, chat.height));
            var dashboard = DriverHud.Taken;
            if (dashboard.height > 0f) taken.Add(new Box(dashboard.x, dashboard.y, dashboard.width, dashboard.height));
            var hint = Hints.Taken;
            if (hint.height > 0f) taken.Add(new Box(hint.x, hint.y, hint.width, hint.height));

            var before = GUI.matrix;
            var text = GUI.contentColor;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            // Whoever watches a teammate wants to know how far things are from there.
            Vector3 self = SpectateCamera.Watching ? cam.transform.position : me.VoicePoint;
            int atEdge = 0;
            for (int i = run.Pings.Count - 1; i >= 0; i--) // the newest first, while there is room
            {
                var ping = run.Pings[i];
                if (Muted(ping.player)) continue;
                Vector3 at = new Vector3(ping.x, ping.y, ping.z);
                if (ping.on != PingOn.Place && run.FindPinged(ping.on, ping.target, out Vector3 now)) at = now;
                if (IsOnMe(ping, me) && (!since.TryGetValue(ping.serial, out float seen) || Time.unscaledTime - seen > OnOwnSeconds)) continue;

                at += Vector3.up * Above;
                Vector3 view = cam.WorldToViewportPoint(at);
                var side = MarkerMath.Where(view.x, view.y, view.z > 0f, cam.transform.InverseTransformPoint(at).x >= 0f);
                if (side != OutOfView.No && atEdge >= MostAtEdge) continue;
                var label = new GUIContent(MarkerMath.Label(ping.meaning, Vector3.Distance(at, self), RunText.Player(ping.player, run.LocalPlayer), side));
                if (!MarkerMath.Place(view.x, view.y, side, width, height, style.CalcSize(label).x, Tall, area, taken, out Box box)) continue;
                if (side != OutOfView.No) atEdge++;
                taken.Add(box);
                GUI.contentColor = Colors[(int)ping.meaning];
                GUI.Label(new Rect(box.x, box.y, box.wide, box.tall), label, style);
                GUI.DrawTexture(new Rect(box.x + 4f, box.y + (Tall - Picture) / 2f, Picture, Picture), pictures[(int)ping.meaning]);
            }
            GUI.matrix = before;
            GUI.contentColor = text;
        }

        /// <summary>It is on this machine's player, or the car they are in.</summary>
        bool IsOnMe(in PingMark ping, NetworkCar me) =>
            ping.on == PingOn.Player ? ping.target == run.LocalPlayer
            : ping.on == PingOn.Car && me.Aboard != null && run.CarOf(ping.target) == me.Aboard;

        /// <summary>The pictures in their own colours, with a dark edge.</summary>
        static Texture2D[] Draw()
        {
            const int size = 64;
            const float ink = 0.13f, edge = 0.1f, soft = 0.04f;
            var all = new Texture2D[Meanings];
            for (int i = 0; i < all.Length; i++)
            {
                var picture = all[i] = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float away = MarkerMath.FromLines((PingMeaning)i, (x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    var color = Color.Lerp(Colors[i], Color.black, Mathf.Clamp01((away - ink) / soft));
                    color.a = Mathf.Clamp01((ink + edge - away) / soft);
                    picture.SetPixel(x, y, color);
                }
                picture.Apply();
            }
            return all;
        }
    }
}
