using System.Collections.Generic;
using Downhill.Controls;
using Downhill.Networking;
using Downhill.Replay;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;
using Downhill.Settings;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// A small name and distance over each teammate. It is drawn on top of the world, so fog, night and the storm
    /// don't hide it. Teammates out of view have no tag unless they are in trouble, when it waits at the edge. So
    /// does the tag that shows a player on foot the way back to their own car. What a teammate says in quick chat is on
    /// their tag for a moment, however close they are.
    /// NetworkRun adds this to itself.
    /// </summary>
    public class TeammateTags : MonoBehaviour
    {
        const float Width = 240f, LineHeight = 20f, Above = 1.6f, Edge = 8f, TopClear = 110f, BottomClear = 170f;
        static readonly Color Trouble = new Color(1f, 0.45f, 0.35f), Walking = new Color(0.6f, 0.85f, 1f), Own = new Color(1f, 0.85f, 0.45f);

        public NetworkRun run;

        struct Tag { public Rect at; public string text; public Color color; }

        readonly List<Tag> tags = new List<Tag>();
        readonly List<(NetworkCar car, int player)> others = new List<(NetworkCar, int)>();
        GUIStyle style;

        static readonly List<Rect> shown = new List<Rect>();
        static int shownFrame = -10;
        /// <summary>Where the tags are on the screen just now, in MenuStyle's units, for others to stay clear of.</summary>
        public static IReadOnlyList<Rect> Shown
        {
            get
            {
                if (Time.frameCount - shownFrame > 1) shown.Clear();
                return shown;
            }
        }

        static readonly HashSet<int> speaking = new HashSet<int>();
        /// <summary>This player's tag is on the screen, with what they are saying on it.</summary>
        public static bool Speaks(int player) => Time.frameCount - shownFrame <= 1 && speaking.Contains(player);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            shown.Clear();
            shownFrame = -10; // frames are counted from 0 again
        }

        void OnGUI()
        {
            GUI.depth = 2; // behind every menu and prompt, and before PingMarkers, which keeps clear of them
            if (Event.current.type != EventType.Repaint || run == null || !run.IsSpawned) return;
            var cam = Camera.main;
            if (cam == null || !GameSettings.TeammateTags || DriverControls.MenuOpen || CrashTheatre.OnScreen != null) return;

            MenuStyle.Prepare();
            if (style == null || style.normal.background == null)
                style = new GUIStyle(MenuStyle.Hud) { fontSize = 16, fontStyle = FontStyle.Bold, wordWrap = false, padding = new RectOffset(4, 4, 1, 1) };
            float scale = MenuStyle.Scale;
            Gather(cam, Screen.width / scale, Screen.height / scale);

            shownFrame = Time.frameCount;
            shown.Clear();
            foreach (var tag in tags) shown.Add(tag.at);

            var before = GUI.matrix;
            var tint = GUI.color;
            var text = GUI.contentColor;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            foreach (var tag in tags)
            {
                GUI.color = new Color(1f, 1f, 1f, tag.color.a);
                GUI.contentColor = new Color(tag.color.r, tag.color.g, tag.color.b);
                GUI.Label(tag.at, tag.text, style);
            }
            GUI.matrix = before;
            GUI.color = tint;
            GUI.contentColor = text;
        }

        void Gather(Camera cam, float width, float height)
        {
            tags.Clear();
            others.Clear();
            speaking.Clear();
            NetworkCar mine = null;
            foreach (var car in Cars.CarController.All)
            {
                if (!car.TryGetComponent(out NetworkCar net) || !net.IsSpawned || !net.NetworkObject.IsPlayerObject) continue;
                if (net.IsOwner) mine = net;
                else others.Add((net, run.PlayerOfClient(net.OwnerClientId)));
            }
            if (mine == null) return;

            var state = run.Run?.state;
            var mountain = run.Mountain;
            bool racing = state != null && state.phase == RunPhase.Driving && mountain != null && mountain.Layout != null;
            float lead = float.MinValue;
            if (racing)
            {
                lead = (float)mountain.ToMap(mine.VoicePoint).Z;
                foreach (var (net, _) in others) lead = Mathf.Max(lead, (float)mountain.ToMap(net.VoicePoint).Z);
            }

            var config = TagRules.Config;
            foreach (var (net, id) in others)
            {
                if (id == PlayerRoster.Nobody) continue;
                Vector3 at = net.VoicePoint;
                var driven = net.Aboard; // or a passenger would seem to be on foot
                float behind = racing ? lead - (float)mountain.ToMap(at).Z : 0f;
                bool wrecked = state?.FindPlayer(id)?.ride == Ride.OnFoot;
                var doing = TagRules.State(wrecked, driven == null, driven != null ? driven.transform.up.y : 1f, behind, config);
                float distance = Vector3.Distance(at, mine.VoicePoint);
                float alpha = TagRules.Alpha(distance, doing, config);
                var said = ChatList.Of(run, id);
                if (said != null) alpha = 1f;
                if (alpha <= 0.02f) continue;

                Color color = TagRules.Trouble(doing) ? Trouble : doing == TagState.OnFoot ? Walking : Color.white;
                color.a = alpha;
                string text = TagRules.Label(RunText.Player(id), distance, doing);
                int lines = TagRules.Note(doing) != null ? 2 : 1;
                if (said != null) { text += "\n" + QuickChat.Words(said.Value); lines++; }
                if (Add(cam, width, height, at, lines, atEdge: TagRules.Trouble(doing), color, text) && said != null) speaking.Add(id);
            }

            if (mine.Aboard != null) return;
            if (state?.FindPlayer(run.LocalPlayer)?.ride == Ride.OnFoot) return; // a wreck, or for a newcomer not on the mountain
            Vector3 parked = mine.transform.position + Vector3.up;
            string own = TagRules.OwnCar(Vector3.Distance(parked, mine.VoicePoint), config);
            if (own != null) Add(cam, width, height, parked, 1, atEdge: true, Own, own);
        }

        /// <param name="atEdge">Out of view it waits at the edge of the screen, instead of not being there.</param>
        /// <returns>It is on the screen.</returns>
        bool Add(Camera cam, float width, float height, Vector3 at, int lines, bool atEdge, Color color, string text)
        {
            Vector3 seen = cam.WorldToViewportPoint(at + Vector3.up * Above);
            float x = seen.x * width, y = (1f - seen.y) * height;
            bool inView = seen.z > 0f && seen.x >= 0f && seen.x <= 1f && seen.y >= 0f && seen.y <= 1f;
            if (!inView)
            {
                if (!atEdge) return false;
                // At the side they are on, which behind the camera isn't what the sums above give.
                bool right = cam.transform.InverseTransformPoint(at).x >= 0f;
                x = right ? width : 0f;
                y = seen.z > 0f ? y : height / 2f;
            }
            float tall = lines * LineHeight;
            var rect = new Rect(Mathf.Clamp(x - Width / 2f, Mathf.Max(Edge, RouteStrip.Taken), width - Width - Edge), Mathf.Clamp(y - tall, TopClear, height - BottomClear), Width, tall);
            var dashboard = DriverHud.Taken;
            if (rect.Overlaps(dashboard)) rect.x = dashboard.x - Width - 2f;
            var chat = ChatList.Taken;
            if (rect.Overlaps(chat)) rect.y = chat.y - tall - 2f;
            var hint = Hints.Taken;
            if (rect.Overlaps(hint)) rect.y = hint.yMax + 2f;
            // Teammates close together: stack the tags rather than print one over another.
            for (int i = 0; i < tags.Count; i++)
                if (rect.Overlaps(tags[i].at)) { rect.y = tags[i].at.y - tall - 2f; i = -1; }
            tags.Add(new Tag { at = rect, color = color, text = text });
            return true;
        }
    }
}
