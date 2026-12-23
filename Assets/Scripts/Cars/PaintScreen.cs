using Downhill.Animation;
using Downhill.Controls;
using Downhill.Menus;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Pick a colour and a finish for each panel of your car, and what you look like. Open with F12, or from the
    /// run's screens. Works by mouse, keyboard or gamepad. Changes show at once and are saved. Everything is free for now.
    /// </summary>
    public class PaintScreen : MonoBehaviour
    {
        const float LabelWidth = 105f, DefaultWidth = 115f, FinishWidth = 105f;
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
        readonly MenuGui gui = new MenuGui();
        readonly MenuGate gate = new MenuGate();
        bool visible;

        public static bool IsOpen => instance != null && instance.visible;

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
            instance.Show(!instance.visible);
        }

        public static void Close()
        {
            if (IsOpen) instance.Show(false);
        }

        void Show(bool on)
        {
#if ENABLE_INPUT_SYSTEM
            if (on && ControlsScreen.IsOpen) ControlsScreen.Toggle(); // one at a time
#endif
            if (on) SettingsScreen.Close();
            visible = on;
            DriverControls.SetMenuOpen(this, on);
            gui.Reset();
            gate.Shut();
        }

        void OnDisable() => Show(false);

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            // Shift+F12 is a debug key (CarDebugHud).
            if (Input.GetKeyDown(KeyCode.F12) && !(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) Toggle();
#endif
            if (!visible) return;
            var input = MenuControls.Read();
            if (!gate.IsOpen(input.held)) input = default;
            if (input.cancelPressed) Show(false);
            else gui.Update(input);
        }

        // Low, so you can see the car while you paint it.
        void OnGUI() => gui.Panel(visible, MenuStyle.LowPanelHeight, true, Draw);

        /// <summary>The car of the player on this machine.</summary>
        static CarPaint Mine
        {
            get
            {
                foreach (var car in CarController.All)
                    if (car.TryGetComponent(out CarPaint p) && p.IsMine) return p;
                return null;
            }
        }

        void Draw()
        {
            CarPaint paint = Mine;
            if (paint == null)
            {
                gui.Text("Host or join a game first, so there's a car to paint.");
                gui.Button("Close", Close, GUILayout.ExpandWidth(false));
                return;
            }

            gui.Tabs(Tabs, tab, to => tab = to);
            if (tab == 0) DrawCar(paint.Job);
            else DrawPlayer(paint.Look);
        }

        // What a button does runs later, so each starts from the paint as it is by then.
        static void Paint(System.Func<PaintJob, PaintJob> change)
        {
            var paint = Mine;
            if (paint != null) paint.Repaint(change(paint.Job));
        }

        static void Dress(System.Func<PlayerLook, PlayerLook> change)
        {
            var paint = Mine;
            if (paint != null) paint.Dress(change(paint.Look));
        }

        void DrawCar(PaintJob job)
        {
            gui.BeginBody();
            GUILayout.BeginHorizontal();
            gui.Text("Whole car", GUILayout.Width(LabelWidth));
            Swatches("all", -1, PaintJob.Palette, pick => Paint(j =>
            {
                for (int i = 0; i < PaintJob.PanelCount; i++) j[(PaintPanel)i] = pick;
                return j;
            }));
            gui.Button("all/finish", PaintJob.Finishes[(int)job.Finish(PaintPanel.Body)].name, () => Paint(j =>
            {
                var next = Next(j.Finish(PaintPanel.Body));
                for (int i = 0; i < PaintJob.PanelCount; i++) j.SetFinish((PaintPanel)i, next);
                return j;
            }), GUILayout.Width(FinishWidth));
            GUILayout.EndHorizontal();

            for (int i = 0; i < PaintJob.PanelCount; i++)
            {
                var panel = (PaintPanel)i;
                GUILayout.BeginHorizontal();
                gui.Text(Names[i], GUILayout.Width(LabelWidth));
                Swatches(Names[i], job[panel], PaintJob.Palette, pick => Paint(j => { j[panel] = pick; return j; }));
                gui.Button(Names[i] + "/finish", PaintJob.Finishes[(int)job.Finish(panel)].name,
                    () => Paint(j => { j.SetFinish(panel, Next(j.Finish(panel))); return j; }), GUILayout.Width(FinishWidth));
                GUILayout.EndHorizontal();
            }
            gui.EndBody();
            DrawFooter("Random scrapyard", () => Paint(_ => PaintJob.Random(random)));
        }

        static PaintFinish Next(PaintFinish finish) => (PaintFinish)(((int)finish + 1) % PaintJob.FinishCount);

        void DrawPlayer(PlayerLook look)
        {
            gui.BeginBody();
            void Row(LookSlot slot, string label, (string name, int rgb)[] colors)
            {
                GUILayout.BeginHorizontal();
                gui.Text(label, GUILayout.Width(LabelWidth));
                Swatches(label, look[slot], colors, pick => Dress(l => { l[slot] = pick; return l; }));
                GUILayout.EndHorizontal();
            }
            Row(LookSlot.Skin, "Skin", PlayerLook.SkinTones);

            GUILayout.BeginHorizontal();
            gui.Text("Headgear", GUILayout.Width(LabelWidth));
            for (int i = 0; i < PlayerLook.HatNames.Length; i++)
            {
                int hat = i;
                string name = PlayerLook.HatNames[i];
                gui.Button("hat/" + name, look[LookSlot.Hat] == i ? $"[ {name} ]" : name, () => Dress(l => { l[LookSlot.Hat] = hat; return l; }), GUILayout.ExpandWidth(false));
            }
            GUILayout.EndHorizontal();

            foreach (var (slot, label) in Clothes) Row(slot, label, PaintJob.Palette);
            gui.Text("Your scarf stays your own colour, so the crew can tell who is who.");
            gui.EndBody();
            DrawFooter("Random jumble sale", () => Dress(_ => PlayerLook.Random(random)));
        }

        void DrawFooter(string shuffle, System.Action onShuffle)
        {
            GUILayout.BeginHorizontal();
            gui.Button(shuffle, onShuffle, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            gui.Button("Close", Close, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
        }

        /// <summary>A row of colours with the current one marked. 0 is the default, and -1 marks none.</summary>
        void Swatches(string key, int current, (string name, int rgb)[] colors, System.Action<int> pick)
        {
            gui.Button(key + "/0", current == 0 ? "[Default]" : "Default", () => pick(0), GUILayout.Width(DefaultWidth));
            for (int i = 0; i < colors.Length; i++)
            {
                int color = i + 1;
                gui.Swatch(key + "/" + color, CarPaint.FromRgb(colors[i].rgb), current == color, () => pick(color));
            }
        }
    }
}
