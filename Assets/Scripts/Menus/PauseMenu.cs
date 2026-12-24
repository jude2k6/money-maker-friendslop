using Downhill.Cars;
using Downhill.Controls;
using Downhill.Debugging;
using Downhill.Networking;
using Downhill.OnFoot;
using Downhill.Rules.Run;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// The menu on Escape or a gamepad's Start: resume, settings, controls, paint, career totals, leave and quit. It never pauses the
    /// game, as others are playing. Escape closes whatever is on top first, and only then opens this. The screens
    /// opened from here close back to it. It works before hosting too, and creates itself.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        enum Page { Main, Career, Leave, Quit }

        const float Height = 560f, ButtonWidth = 420f;

        static PauseMenu instance;

        readonly MenuGui gui = new MenuGui();
        readonly MenuGate gate = new MenuGate();
        bool visible, typing, stopTyping, wasInGame;
        Page page;
        CareerFile.Found career; // as it was when the page was opened

        public static bool IsOpen => instance != null && instance.visible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("PauseMenu");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PauseMenu>();
        }

        /// <summary>A screen that this menu opens is up, over whatever else there is, and has the controls.</summary>
        static bool Covered =>
#if ENABLE_INPUT_SYSTEM
            ControlsScreen.IsOpen ||
#endif
            SettingsScreen.IsOpen || PaintScreen.IsOpen;

        /// <summary>This menu or one of its screens is up.</summary>
        public static bool Showing => IsOpen || Covered;

        static bool InGame => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        void Show(bool on)
        {
            visible = on;
            page = Page.Main;
            stopTyping |= on; // or keys would go to the address box behind
            DriverControls.SetMenuOpen(this, on);
            gui.Reset();
            gate.Shut();
        }

        void OnDisable() => Show(false);

        /// <summary>
        /// The game was left or lost. This and the screens opened from it go, so that whatever says why is alone on
        /// top, and one press of Escape doesn't answer it and something else.
        /// </summary>
        void CloseEverything()
        {
            SettingsScreen.Close();
            PaintScreen.Close();
#if ENABLE_INPUT_SYSTEM
            if (ControlsScreen.IsOpen) ControlsScreen.Toggle();
#endif
            if (visible) Show(false);
        }

        void Update()
        {
            bool inGame = InGame;
            if (wasInGame && !inGame) CloseEverything();
            wasInGame = inGame;

            bool escape = DriverControls.EscapePressed;
            var input = MenuControls.Read();
            if (!visible)
            {
                if ((escape || input.startPressed) && !CloseSomethingElse(escape)) Show(true);
                return;
            }
            // A screen opened from here is on top, and reads its own controls.
            if (Covered)
            {
                gate.Shut();
                return;
            }
            if (!gate.IsOpen(input.held)) input = default;
            if (input.cancelPressed && page != Page.Main) Turn(Page.Main);
            else if (input.cancelPressed || input.startPressed) Show(false);
            else gui.Update(input);
        }

        /// <summary>
        /// True if the press was for something on screen already, or that closed this frame, so this menu stays
        /// shut. A screen that says so to DriverControls.SetMenuOpen needs nothing here.
        /// </summary>
        bool CloseSomethingElse(bool escape)
        {
            if (escape && (TuningPanel.IsOpen || RunPanel.IsOpen))
            {
                TuningPanel.Close();
                RunPanel.Close();
                return true;
            }
            // The wheel of a walker who has since got into a car is gone, open or not.
            if (FindAnyObjectByType<LocalWalkerInput>() != null && EmoteWheel.Dismiss()) return true;
            if (escape && typing && !InGame)
            {
                stopTyping = true;
                typing = false;
                return true;
            }
            // Every other screen closes itself. This stays true for the frame it does, whichever of us is first.
            // Start may open over the run's screens, or a gamepad could not get here from them.
            return DriverControls.MenuOpen && !RunScreens.OnlyBlind && (escape || !RunScreens.OnlyRunPage);
        }

        void Turn(Page to)
        {
            page = to;
            gui.Reset();
        }

        void ShowCareer()
        {
            career = new CareerFile(CareerKeeper.SavePath).Load();
            Turn(Page.Career);
        }

        void Leave()
        {
            var session = FindAnyObjectByType<NetSession>();
            if (session != null) session.Leave();
            Show(false);
        }

        void Quit()
        {
            if (InGame) Leave(); // so that the others are told
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnGUI()
        {
            // Only IMGUI knows whether a text box has the keyboard, and only here can it be taken away.
            if (stopTyping)
            {
                GUIUtility.keyboardControl = 0;
                stopTyping = false;
            }
            typing = GUIUtility.keyboardControl != 0;
            gui.Panel(visible && !Covered, Height, false, Draw);
        }

        void Draw()
        {
            gui.Title(page == Page.Career ? "Career totals" : page == Page.Leave ? "Leave the game?" : page == Page.Quit ? "Quit?" : "Menu");
            gui.BeginBody();
            var wide = GUILayout.Width(ButtonWidth);
            if (page == Page.Main)
            {
                if (InGame) gui.Text("The game carries on. Your car holds its handbrake while a menu is open.");
                gui.Button("Resume", () => Show(false), wide);
                gui.Button("Settings", SettingsScreen.Toggle, wide);
#if ENABLE_INPUT_SYSTEM
                gui.Button("Controls", ControlsScreen.Toggle, wide);
#endif
                gui.Button("Paint and clothes", PaintScreen.Toggle, wide);
                gui.Button("Career totals", ShowCareer, wide);
                if (InGame) gui.Button("Leave game", () => Turn(Page.Leave), wide);
                gui.Button("Quit", () => Turn(Page.Quit), wide);
            }
            else if (page == Page.Career)
            {
                if (career.problem.Length > 0) gui.Warning(career.problem);
                foreach (var (what, amount) in career.book.totals.Lines()) gui.Line(what, amount);
                gui.Text("Your own, on this computer. They are added up when a mountain ends.");
                gui.Button("Back", () => Turn(Page.Main), wide);
            }
            else
            {
                bool host = InGame && NetworkManager.Singleton.IsHost;
                if (host) gui.Warning("You are the host, so this ends the game for everyone.");
                gui.Button("No, go back", () => Turn(Page.Main), wide);
                if (page == Page.Leave) gui.Button("Yes, leave", Leave, wide);
                else gui.Button("Yes, quit", Quit, wide);
            }
            gui.EndBody();
        }
    }
}
