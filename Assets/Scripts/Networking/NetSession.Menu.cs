using System;
using System.IO;
using Downhill.Controls;
using Downhill.Debugging;
using Downhill.Menus;
using Downhill.Rules.Run;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    // The corner menu for hosting and joining, the box that says why the connection ended, and the file that keeps
    // the name and address for next time. Sizes are for a 1080p screen, as in MenuStyle.
    public partial class NetSession
    {
        const float JoinWidth = 720f, JoinHeight = 206f, PlayingWidth = 480f, PlayingHeight = 140f, EndHeight = 330f;

        readonly MenuGui endGui = new MenuGui();
        readonly MenuGate endGate = new MenuGate();
        ConnectionEnd end; // on screen until it is answered
        GUIStyle field;

        /// <summary>The last name and address, on this machine only. See JoinFile.</summary>
        public static string LastPath => Path.Combine(Application.persistentDataPath, "player.txt");

        void LoadLast()
        {
            try
            {
                if (!File.Exists(LastPath)) return;
                var last = JoinFile.Read(File.ReadAllText(LastPath));
                playerName = last.name;
                if (last.address.Length > 0) address = last.address;
                if (last.port != 0) port = last.port;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Couldn't read the last name and address: " + e.Message);
            }
        }

        void SaveLast()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LastPath));
                // Beside the real file and then swapped in, so a crash can't leave half a file.
                string temp = LastPath + ".tmp";
                File.WriteAllText(temp, new JoinFile { name = playerName, address = address, port = port }.Write());
                if (File.Exists(LastPath)) File.Replace(temp, LastPath, null);
                else File.Move(temp, LastPath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Couldn't save the name and address: " + e.Message);
            }
        }

        void Update()
        {
            LetBackIn();
            if (end == null) return;
            if (PauseMenu.Showing) { endGate.Shut(); return; } // F11 opened a screen over the box, and Escape is for that
            var input = MenuControls.Read();
            if (!endGate.IsOpen(input.held)) input = default;
            if (input.cancelPressed) ShowEnd(null);
            else endGui.Update(input);
        }

        void OnDisable() => DriverControls.SetMenuOpen(this, false);

        /// <summary>Puts up the box about how the connection ended, or takes it away with null.</summary>
        void ShowEnd(ConnectionEnd how)
        {
            end = how;
            DriverControls.SetMenuOpen(this, how != null);
            endGui.Reset();
            endGate.Shut(); // whatever they were holding while driving mustn't answer it
        }

        static Rect taken;
        static int takenFrame = -10;

        /// <summary>Where the connection box is, in MenuStyle's units, for prompts to keep clear of. Empty when it isn't on the screen.</summary>
        public static Rect Taken => Time.frameCount - takenFrame <= 1 ? taken : default;

        void OnGUI()
        {
            endGui.Panel(end != null, EndHeight, false, DrawEnd);
            if (end != null) return;
            MenuStyle.Prepare();
            if (field == null) field = new GUIStyle(GUI.skin.textField) { fontSize = MenuStyle.Text.fontSize };
            var before = GUI.matrix;
            float scale = MenuStyle.Scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float down = Screen.height / scale;
            bool playing = net.IsListening;
            float wide = Mathf.Min(playing ? PlayingWidth : JoinWidth, Screen.width / scale - 20f), high = playing ? PlayingHeight : JoinHeight;
            taken = new Rect(10f, down - high - 10f, wide, high);
            takenFrame = Time.frameCount;
            GUILayout.BeginArea(taken, GUI.skin.box);
            if (playing) DrawPlaying();
            else DrawJoin();
            if (status.Length > 0) GUILayout.Label(status, MenuStyle.Text);
            GUILayout.EndArea();
            GUI.matrix = before;
        }

        void DrawEnd()
        {
            var how = end;
            if (how == null) return; // answered since Unity laid this out
            endGui.Title(how.title);
            endGui.BeginBody();
            endGui.Text(how.text);
            endGui.EndBody();
            GUILayout.BeginHorizontal();
            if (how.CanRetry) endGui.Button(how.RetryLabel, Join, GUILayout.ExpandWidth(false));
            endGui.Button("Close", () => ShowEnd(null), GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
        }

        void DrawJoin()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Your name", MenuStyle.Text, GUILayout.Width(100));
            playerName = GUILayout.TextField(playerName, PlayerNames.MaxLength, field, GUILayout.Width(220));
            // Never filled in from the computer's account, which may be someone's real name.
            GUILayout.Label("Leave it empty to be Player 1, 2 and so on", MenuStyle.Text);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Address", MenuStyle.Text, GUILayout.Width(100));
            address = GUILayout.TextField(address, JoinFile.MaxAddressLength, field, GUILayout.Width(220));
            GUILayout.Label("Port", MenuStyle.Text, GUILayout.Width(45));
            portText = GUILayout.TextField(portText, 5, field, GUILayout.Width(80));
            if (ushort.TryParse(portText, out ushort p)) port = p;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Host", MenuStyle.Button)) { SaveLast(); Host(); }
            if (GUILayout.Button("Join", MenuStyle.Button)) { SaveLast(); Join(); }
            if (!string.IsNullOrEmpty(soloScene) && GUILayout.Button("Solo test", MenuStyle.Button)) OpenAlone(soloScene);
            if (hasMountain && GUILayout.Button("Mountain", MenuStyle.Button)) OpenAlone(mountainScene);
#if ENABLE_INPUT_SYSTEM
            if (GUILayout.Button("Controls", MenuStyle.Button)) ControlsScreen.Toggle();
#endif
            if (GUILayout.Button("Settings", MenuStyle.Button)) SettingsScreen.Toggle();
            GUILayout.EndHorizontal();
        }

        void DrawPlaying()
        {
            bool joining = !net.IsHost && !wasIn;
            string ping = net.IsHost ? "" : $"  ping {transport.GetCurrentRtt(NetworkManager.ServerClientId)} ms";
            GUILayout.Label(joining ? "Joining" : $"{(net.IsHost ? "Host" : "Client")}  players {net.ConnectedClientsIds.Count}/{MaxPlayers}{ping}", MenuStyle.Text);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(joining ? "Cancel" : "Leave", MenuStyle.Button)) Leave();
            if (GUILayout.Button("Settings", MenuStyle.Button)) SettingsScreen.Toggle();
            var panel = FindAnyObjectByType<RunPanel>();
            if (panel != null && GUILayout.Button("Run", MenuStyle.Button)) panel.visible = !panel.visible;
            GUILayout.EndHorizontal();
        }
    }
}
