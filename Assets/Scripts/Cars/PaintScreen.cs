using System.Collections.Generic;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>Pick a colour for each panel of your car. Open with F12. Changes show at once and are saved.</summary>
    public class PaintScreen : MonoBehaviour
    {
        const int WindowId = 0x7061; // any id unique among OnGUI windows
        static readonly string[] Names = { "Body", "Bonnet", "Roof", "Boot", "Left door", "Right door", "Left rear", "Right rear" };

        static PaintScreen instance;

        readonly System.Random random = new System.Random();
        Rect window = new Rect(0, 0, 760, 430);
        bool visible;
        int selected;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("PaintScreen");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PaintScreen>();
        }

        public static void Toggle()
        {
            if (instance == null) Create();
            instance.visible = !instance.visible;
            // Low and centred, so you can see the car while you paint it.
            instance.window.x = Mathf.Max(0f, (Screen.width - instance.window.width) * 0.5f);
            instance.window.y = Mathf.Max(0f, Screen.height - instance.window.height - 10f);
        }

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            // Shift+F12 is a debug key (CarDebugHud).
            if (Input.GetKeyDown(KeyCode.F12) && !(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) Toggle();
#endif
        }

        void OnGUI()
        {
            if (visible) window = GUILayout.Window(WindowId, window, Draw, "Paint shop (F12)");
        }

        void Draw(int id)
        {
            var mine = new List<CarPaint>();
            foreach (var car in CarController.All)
                if (car.TryGetComponent(out CarPaint p) && p.IsMine) mine.Add(p);
            if (mine.Count == 0)
            {
                GUILayout.Label("Host or join a game first, so there's a car to paint.");
                if (GUILayout.Button("Close")) visible = false;
                return;
            }

            selected = Mathf.Clamp(selected, 0, mine.Count - 1);
            if (mine.Count > 1)
            {
                var players = new string[mine.Count];
                for (int i = 0; i < players.Length; i++) players[i] = mine[i].name;
                selected = GUILayout.Toolbar(selected, players);
            }
            var paint = mine[selected];
            PaintJob job = paint.Job;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Whole car", GUILayout.Width(90));
            int all = Swatches(-1);
            GUILayout.EndHorizontal();
            if (all >= 0)
                for (int i = 0; i < PaintJob.PanelCount; i++) job[(PaintPanel)i] = all;
            GUILayout.Space(8);

            for (int i = 0; i < PaintJob.PanelCount; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(Names[i], GUILayout.Width(90));
                int pick = Swatches(job[(PaintPanel)i]);
                GUILayout.EndHorizontal();
                if (pick >= 0) job[(PaintPanel)i] = pick;
            }

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Random scrapyard")) job = PaintJob.Random(random);
            if (GUILayout.Button("Close")) visible = false;
            GUILayout.EndHorizontal();
            if (!job.Equals(paint.Job)) paint.Repaint(job);
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        /// <summary>A row of colour buttons with the current one ticked. Returns the one clicked, or -1.</summary>
        static int Swatches(int current)
        {
            int clicked = -1;
            if (GUILayout.Button(current == 0 ? "[Default]" : "Default", GUILayout.Width(72))) clicked = 0;
            Color before = GUI.color;
            for (int i = 0; i < PaintJob.Palette.Length; i++)
            {
                Rect r = GUILayoutUtility.GetRect(30, 24, GUILayout.Width(30));
                bool on = current == i + 1;
                GUI.color = on ? Color.white : new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = CarPaint.FromRgb(PaintJob.Palette[i].rgb);
                float edge = on ? 4f : 1f;
                GUI.DrawTexture(new Rect(r.x + edge, r.y + edge, r.width - 2 * edge, r.height - 2 * edge), Texture2D.whiteTexture);
                GUI.color = before;
                if (GUI.Button(r, new GUIContent("", PaintJob.Palette[i].name), GUIStyle.none)) clicked = i + 1;
            }
            return clicked;
        }
    }
}
