using System.Collections.Generic;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Networking;
using Downhill.OnFoot;
using Downhill.Replay;
using Downhill.Rules.Economy;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.Settings;
using Downhill.World;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// A thin bar down the left side: the camps, the storm and a dot in each player's colour, with how far it still is to
    /// the next camp over it. Everything on it is a distance along the trail (see RouteProgress), so it says nothing about
    /// where the trail goes, shortcuts or hazards. NetworkRun adds this to itself.
    /// </summary>
    public class RouteStrip : MonoBehaviour
    {
        // The dashboard is on the other side, and NetSession's corner is below. At the biggest text a screen is 720 high.
        const float Left = 14f, LabelTop = 10f, LabelHeight = 32f, BarTop = 56f, BarWidth = 6f, MostTall = 460f, BottomClear = 180f;
        const float Dot = 13f, Ring = 2.5f, Lane = 5f;
        /// <summary>As far right as the bar reaches, so that nothing else is drawn over it.</summary>
        const float Reach = 92f;
        static readonly Color Bar = new Color(1f, 1f, 1f, 0.55f), Edge = new Color(0f, 0f, 0f, 0.6f), Swept = new Color(0.35f, 0.42f, 0.6f, 1f), Mark = new Color(1f, 1f, 1f, 0.9f);

        public NetworkRun run;

        static int shownFrame = -10;
        /// <summary>How much of the screen's left side it takes, in MenuStyle's units. 0 when it isn't there.</summary>
        public static float Taken => Time.frameCount - shownFrame <= 1 ? Reach : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => shownFrame = -10; // frames are counted from 0 again

        readonly List<(int id, NetworkCar car)> crew = new List<(int, NetworkCar)>();
        readonly StormConfig usualStorm = new StormConfig();
        SteadyMetres toGo;
        int toGoStop = -1, written = -1;
        string label = "";
        GUIStyle text, small;
        Texture2D round;

        void OnDestroy()
        {
            if (round != null) Destroy(round);
        }

        bool Shows(out RunState state, out MountainLayout layout)
        {
            state = run != null && run.IsSpawned && run.Run != null ? run.Run.state : null;
            layout = state != null && run.Mountain != null ? run.Mountain.Layout : null;
            if (layout == null || !GameSettings.RouteStrip || CrashTheatre.OnScreen != null) return false;
            if (state.phase != RunPhase.Driving && state.phase != RunPhase.AtCamp) return false;
            return layout.MountainNumber == state.mountain + 1 && state.stop < layout.Camps.Length // the generator counts from 1
                && (!DriverControls.MenuOpen || SpectateCamera.Watching);
        }

        void OnGUI()
        {
            GUI.depth = 1; // behind every menu and prompt
            if (Event.current.type != EventType.Repaint || !Shows(out var state, out var layout)) return;
            shownFrame = Time.frameCount;
            MenuStyle.Prepare();
            if (text == null || text.normal.background == null)
            {
                text = new GUIStyle(MenuStyle.Hud) { fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = false, padding = new RectOffset(7, 7, 3, 3) };
                small = new GUIStyle(MenuStyle.Text) { fontSize = 15, wordWrap = false, alignment = TextAnchor.MiddleLeft, padding = new RectOffset() };
            }
            if (round == null) round = Disc();
            Gather();

            var before = GUI.matrix;
            var tint = GUI.color;
            float scale = MenuStyle.Scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            string says = Label(state, layout);
            GUI.Label(new Rect(Left, LabelTop, text.CalcSize(new GUIContent(says)).x, LabelHeight), says, text);

            float tall = Mathf.Min(MostTall, Screen.height / scale - BarTop - BottomClear), middle = Left + Dot;
            int stage = RouteProgress.StageTo(state.stop);
            float Down(double station) => BarTop + tall * RouteProgress.PlaceOf(layout, stage, station);

            Fill(new Rect(middle - BarWidth / 2f - 1f, BarTop - 1f, BarWidth + 2f, tall + 2f), Edge);
            Fill(new Rect(middle - BarWidth / 2f, BarTop, BarWidth, tall), Bar);
            if (Storm(state, layout, out double station))
            {
                float y = Down(station);
                Fill(new Rect(middle - BarWidth / 2f, BarTop, BarWidth, y - BarTop), Swept);
                Fill(new Rect(middle - 9f, y - 1.5f, 18f, 3f), Swept);
            }
            for (int stop = 0; stop < layout.Camps.Length; stop++)
            {
                float y = Down(RouteProgress.StationOf(layout, stop));
                Fill(new Rect(middle - 8f, y - 1f, 16f, 2f), Mark);
                if (stop == 0) continue;
                GUI.color = Color.white;
                GUI.Label(new Rect(middle + 26f, y - 10f, 36f, 20f), stop == layout.Camps.Length - 1 ? "Base" : stop.ToString(), small);
            }

            // Our own last, on top. Each has a lane of its own, so that none hides another and none moves aside.
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < crew.Count; i++)
                {
                    var car = crew[i].car;
                    if (car.IsOwner != (pass == 1)) continue;
                    MapPoint at = run.Mountain.ToMap(car.VoicePoint);
                    if (!UnstuckRules.IsOn(layout, at)) continue; // still where players wait
                    float x = middle + (i - (crew.Count - 1) / 2f) * Lane, y = Down(RouteProgress.StationAt(layout.Trail, at.Z));
                    Round(x, y, Dot + 2f * Ring, car.IsOwner ? Color.white : Color.black);
                    Round(x, y, Dot, car.paint != null ? car.paint.Color : Color.gray);
                }
            GUI.matrix = before;
            GUI.color = tint;
        }

        /// <summary>Everyone here in order of player id, which gives them their lanes.</summary>
        void Gather()
        {
            crew.Clear();
            foreach (var car in CarController.All)
            {
                if (!car.TryGetComponent(out NetworkCar net) || !net.IsSpawned || !net.NetworkObject.IsPlayerObject) continue;
                int id = run.PlayerOfClient(net.OwnerClientId);
                if (id != PlayerRoster.Nobody) crew.Add((id, net));
            }
            crew.Sort((a, b) => a.id.CompareTo(b.id));
        }

        /// <summary>"Camp 2: 640 m", or only where they are once they have got there.</summary>
        string Label(RunState state, MountainLayout layout)
        {
            var me = state.FindPlayer(run.LocalPlayer);
            NetworkCar mine = null;
            foreach (var (_, car) in crew) if (car.IsOwner) mine = car;
            int metres = 0;
            if (state.phase == RunPhase.Driving && me != null && !me.arrived && mine != null)
            {
                MapPoint at = run.Mountain.ToMap(mine.VoicePoint);
                if (toGoStop != state.stop) toGo = default;
                if (UnstuckRules.IsOn(layout, at)) metres = toGo.Tick(RouteProgress.ToGo(layout, state.stop, at));
            }
            if (metres == written && toGoStop == state.stop) return label;
            (written, toGoStop) = (metres, state.stop);
            label = RouteProgress.Name(state.stop) + (metres > 0 ? ": " + TagRules.Distance(metres) : "");
            return label;
        }

        /// <summary>Where the storm is, if there is one: the same sum as MountainStorm draws it by.</summary>
        bool Storm(RunState state, MountainLayout layout, out double station)
        {
            station = 0;
            if (state.phase != RunPhase.Driving || state.stop < 1 || state.stop > layout.Stages.Length || state.stop > state.driveSeconds.Length) return false;
            var config = MountainStorm.Current != null ? MountainStorm.Current.config : usualStorm;
            station = StormMath.StationAt(layout.Stages[state.stop - 1], state.stageSeconds, state.StormSeconds, config);
            return station > 0;
        }

        static void Fill(Rect at, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(at, Texture2D.whiteTexture);
        }

        void Round(float x, float y, float size, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x - size / 2f, y - size / 2f, size, size), round);
        }

        internal static Texture2D Disc()
        {
            const int size = 32;
            var picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float away = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).magnitude;
                picture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(size / 2f - away)));
            }
            picture.Apply();
            return picture;
        }
    }
}
