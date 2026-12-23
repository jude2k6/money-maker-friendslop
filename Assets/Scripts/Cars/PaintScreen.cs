using Downhill.Animation;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Pick a colour and a finish for each panel of your car, and what you look like. Open with F12. Changes show at
    /// once and are saved. Everything is free for now.
    /// </summary>
    public class PaintScreen : MonoBehaviour
    {
        const int WindowId = 0x7061; // any id unique among OnGUI windows
        static readonly string[] Names = { "Body", "Bonnet", "Roof", "Boot", "Left door", "Right door", "Left rear", "Right rear" };

        static readonly string[] Tabs = { "Car", "You" };

        static PaintScreen instance;
        int tab;

        static readonly (LookSlot slot, string label)[] Clothes =
        {
            (LookSlot.HatColor, "Hat colour"), (LookSlot.Overalls, "Overalls"), (LookSlot.Trim, "Hi-vis"),
            (LookSlot.Gloves, "Gloves"), (LookSlot.Boots, "Boots"),
        };

        readonly System.Random random = new System.Random();
        Rect window = new Rect(0, 0, 860, 460);
        bool visible;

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
            if (visible) window = GUILayout.Window(WindowId, window, Draw, "Paint shop and wardrobe (F12)");
        }

        void Draw(int id)
        {
            CarPaint paint = null;
            foreach (var car in CarController.All)
                if (car.TryGetComponent(out CarPaint p) && p.IsMine) paint = p;
            if (paint == null)
            {
                GUILayout.Label("Host or join a game first, so there's a car to paint.");
                if (GUILayout.Button("Close")) visible = false;
                return;
            }

            tab = GUILayout.Toolbar(tab, Tabs);
            GUILayout.Space(8);
            if (tab == 0) DrawCar(paint);
            else DrawPlayer(paint);
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        void DrawCar(CarPaint paint)
        {
            PaintJob job = paint.Job;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Whole car", GUILayout.Width(90));
            int all = Swatches(-1);
            bool refinish = GUILayout.Button(PaintJob.Finishes[(int)job.Finish(PaintPanel.Body)].name, GUILayout.Width(80));
            GUILayout.EndHorizontal();
            if (all >= 0)
                for (int i = 0; i < PaintJob.PanelCount; i++) job[(PaintPanel)i] = all;
            if (refinish)
            {
                var next = Next(job.Finish(PaintPanel.Body));
                for (int i = 0; i < PaintJob.PanelCount; i++) job.SetFinish((PaintPanel)i, next);
            }
            GUILayout.Space(8);

            for (int i = 0; i < PaintJob.PanelCount; i++)
            {
                var panel = (PaintPanel)i;
                GUILayout.BeginHorizontal();
                GUILayout.Label(Names[i], GUILayout.Width(90));
                int pick = Swatches(job[panel]);
                if (GUILayout.Button(PaintJob.Finishes[(int)job.Finish(panel)].name, GUILayout.Width(80))) job.SetFinish(panel, Next(job.Finish(panel)));
                GUILayout.EndHorizontal();
                if (pick >= 0) job[panel] = pick;
            }

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Random scrapyard")) job = PaintJob.Random(random);
            if (GUILayout.Button("Close")) visible = false;
            GUILayout.EndHorizontal();
            if (!job.Equals(paint.Job)) paint.Repaint(job);
        }

        static PaintFinish Next(PaintFinish finish) => (PaintFinish)(((int)finish + 1) % PaintJob.FinishCount);

        void DrawPlayer(CarPaint paint)
        {
            PlayerLook look = paint.Look;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Skin", GUILayout.Width(90));
            int skin = Swatches(look[LookSlot.Skin], PlayerLook.SkinTones);
            GUILayout.EndHorizontal();
            if (skin >= 0) look[LookSlot.Skin] = skin;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Headgear", GUILayout.Width(90));
            look[LookSlot.Hat] = GUILayout.Toolbar(look[LookSlot.Hat], PlayerLook.HatNames);
            GUILayout.EndHorizontal();

            foreach (var (slot, label) in Clothes)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(label, GUILayout.Width(90));
                int pick = Swatches(look[slot]);
                GUILayout.EndHorizontal();
                if (pick >= 0) look[slot] = pick;
            }
            GUILayout.Label("Your scarf stays your own colour, so the crew can tell who is who.");

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Random jumble sale")) look = PlayerLook.Random(random);
            if (GUILayout.Button("Close")) visible = false;
            GUILayout.EndHorizontal();
            if (!look.Equals(paint.Look)) paint.Dress(look);
        }

        /// <summary>A row of colour buttons with the current one ticked. Returns the one clicked, or -1.</summary>
        static int Swatches(int current, (string name, int rgb)[] colors = null)
        {
            colors = colors ?? PaintJob.Palette;
            int clicked = -1;
            if (GUILayout.Button(current == 0 ? "[Default]" : "Default", GUILayout.Width(72))) clicked = 0;
            Color before = GUI.color;
            for (int i = 0; i < colors.Length; i++)
            {
                Rect r = GUILayoutUtility.GetRect(30, 24, GUILayout.Width(30));
                bool on = current == i + 1;
                GUI.color = on ? Color.white : new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = CarPaint.FromRgb(colors[i].rgb);
                float edge = on ? 4f : 1f;
                GUI.DrawTexture(new Rect(r.x + edge, r.y + edge, r.width - 2 * edge, r.height - 2 * edge), Texture2D.whiteTexture);
                GUI.color = before;
                if (GUI.Button(r, new GUIContent("", colors[i].name), GUIStyle.none)) clicked = i + 1;
            }
            return clicked;
        }
    }
}
