using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Downhill > Check Everything: looks over the scenes, prefabs, models, materials, cars, mountains and saved
    /// settings, and says what is wrong and what to do about it, in the console and in Logs/check-everything.txt.
    /// <para>
    /// It only looks. Scenes are read as Unity saved them, in preview scenes beside the open ones, and cars are built
    /// there and thrown away. At the end it makes sure that no file changed. What it can't see is whether anything looks,
    /// sounds or feels right, and only CheckInPlayMode runs the game.
    /// </para>
    /// </summary>
    public static class CheckEverything
    {
        const string ReportPath = "Logs/check-everything.txt"; // Logs is git-ignored

        [MenuItem("Downhill/Check Everything", priority = 2000)]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Check Everything", "Leave Play mode first.", "OK");
                return;
            }

            var report = new CheckReport();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var files = Snapshot();
            var dirty = OpenScenes().Where(s => s.isDirty).Select(s => s.name).ToList();
            var logged = new List<string>();
            void Listen(string message, string stack, LogType type)
            {
                if (type != LogType.Log && type != LogType.Warning) logged.Add(message);
            }

            var groups = new (string area, Action<CheckReport> check)[]
            {
                ("Files", CheckFiles.Assets), ("Prefabs", CheckFiles.Prefabs), ("Scenes", CheckFiles.Scenes), ("Network", CheckFiles.Network),
                ("Models", CheckModels.Run), ("Materials", CheckMaterials.Run), ("Linux build", CheckMaterials.Builds),
                ("Cars", CheckCars.Run), ("Mountains", CheckMountains.Run), ("Saves", CheckSaves.Run),
            };
            Application.logMessageReceived += Listen;
            bool cancelled = false;
            try
            {
                for (int i = 0; i < groups.Length; i++)
                {
                    var (area, check) = groups[i];
                    cancelled |= EditorUtility.DisplayCancelableProgressBar("Check Everything", area + "...", i / (float)groups.Length);
                    if (cancelled) { report.Area = area; report.Skip("Everything about this", "you cancelled"); }
                    else report.Run(area, () => check(report));
                }
            }
            finally
            {
                Application.logMessageReceived -= Listen;
                EditorUtility.ClearProgressBar();
            }

            report.Area = "This check";
            if (EditorUtility.scriptCompilationFailed)
                report.Fail("The scripts don't compile, so all of this ran on the last version that did", "", "Fix the errors in the console and run it again");
            if (logged.Count > 0) report.Warn("Unity logged errors meanwhile", CheckReport.Examples(logged), "Read them in the console. Something above may not have been checked properly");
            if (dirty.Count > 0) report.Warn("Scenes were checked as last saved, without your unsaved changes", string.Join(", ", dirty), "Save and run it again if the changes matter");
            var changed = Changes(files, Snapshot());
            report.Judge("Nothing in Assets, ProjectSettings or Packages was changed by checking", files.Count, changed,
                "This check should only look. If you or Unity didn't change these just now, that is a bug in it");
            Finish(report, $"Downhill > Check Everything, {DateTime.Now:yyyy-MM-dd HH:mm}, Unity {Application.unityVersion}, {clock.Elapsed.TotalSeconds:0} s", ReportPath,
                "This can't tell whether anything looks, sounds or feels right, and nothing here has been played or built. Downhill > Check In Play Mode runs the physics alone.");
        }

        /// <summary>Writes the report to a file and the console.</summary>
        internal static void Finish(CheckReport report, string title, string path, string footer)
        {
            string text = report.Text(title, footer), saved;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text);
                saved = "Saved in " + Path.GetFullPath(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { saved = $"Couldn't save it to {path}: {e.Message}"; }

            // The console cuts long messages short, and wants the worst in the first line.
            string message = $"{report.Summary()}. {saved}\n\n{text}";
            if (report.Count(CheckResult.Fail) > 0) Debug.LogError(message);
            else if (report.Count(CheckResult.Warn) > 0) Debug.LogWarning(message);
            else Debug.Log(message);
        }

        internal static IEnumerable<Scene> OpenScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++) yield return SceneManager.GetSceneAt(i);
        }

        static Dictionary<string, (DateTime, long)> Snapshot()
        {
            var files = new Dictionary<string, (DateTime, long)>();
            foreach (string folder in new[] { "Assets", "ProjectSettings", "Packages" })
                foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    var info = new FileInfo(path);
                    files[path] = (info.LastWriteTimeUtc, info.Exists ? info.Length : 0);
                }
            return files;
        }

        static List<string> Changes(Dictionary<string, (DateTime, long)> before, Dictionary<string, (DateTime, long)> after) =>
            after.Where(f => !before.TryGetValue(f.Key, out var was) || was != f.Value).Select(f => f.Key).Concat(before.Keys.Where(f => !after.ContainsKey(f))).ToList();

        /// <summary>Every component of a kind in a scene, on or off.</summary>
        internal static List<T> In<T>(Scene scene) => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToList();

        /// <summary>Where something is, for a person: "Parent/Child".</summary>
        internal static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;
    }
}
