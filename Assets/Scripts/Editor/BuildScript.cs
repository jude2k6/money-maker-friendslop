using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Downhill.EditorTools
{
    /// <summary>
    /// Linux player builds, from the menu or the command line:
    ///   Unity -batchmode -quit -projectPath . -executeMethod Downhill.EditorTools.BuildScript.BuildLinux [-dev] [-out Builds/Linux]
    /// Tools/build-linux.sh wraps this.
    /// </summary>
    public static class BuildScript
    {
        const string DefaultOutDir = "Builds/Linux";

        [MenuItem("Downhill/Build Linux Player")]
        public static void BuildLinuxFromMenu() => Build(development: false, DefaultOutDir, exitOnFinish: false);

        [MenuItem("Downhill/Build Linux Player (Development)")]
        public static void BuildLinuxDevFromMenu() => Build(development: true, DefaultOutDir, exitOnFinish: false);

        /// <summary>Command-line entry point. Exits Unity with 0 on success, 1 on failure.</summary>
        public static void BuildLinux()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool dev = args.Contains("-dev");
            int outIndex = Array.IndexOf(args, "-out");
            string outDir = outIndex >= 0 && outIndex + 1 < args.Length ? args[outIndex + 1] : DefaultOutDir;
            Build(dev, outDir, exitOnFinish: Application.isBatchMode);
        }

        static void Build(bool development, string outDir, bool exitOnFinish)
        {
            RenderPipelineSetup.Ensure();
            ApplyLinuxPlayerSettings();

            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                Fail("No scenes in Build Settings. Run Downhill > Build Test Scenes first.", exitOnFinish);
                return;
            }

            string exeName = SafeFileName(PlayerSettings.productName) + ".x86_64";
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(outDir, exeName),
                target = BuildTarget.StandaloneLinux64,
                targetGroup = BuildTargetGroup.Standalone,
                options = development ? BuildOptions.Development | BuildOptions.AllowDebugging : BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"Linux build succeeded: {summary.outputPath} ({summary.totalSize / (1024 * 1024)} MB, {summary.totalTime.TotalSeconds:F0} s)");
                if (exitOnFinish) EditorApplication.Exit(0);
            }
            else
            {
                Fail($"Linux build {summary.result}: {summary.totalErrors} errors. See the log above.", exitOnFinish);
            }
        }

        /// <summary>
        /// Settings a networked game needs on Linux. Also stored in ProjectSettings, but enforced
        /// here so a stray edit in the editor can't ship a build that pauses when alt-tabbed.
        /// </summary>
        public static void ApplyLinuxPlayerSettings()
        {
            // A host that pauses when unfocused freezes everyone else's game.
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            // Mono is the only Linux backend installed. IL2CPP needs the "Linux Build Support (IL2CPP)" module.
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            // Vulkan first, OpenGL Core as a fallback for older drivers.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan, UnityEngine.Rendering.GraphicsDeviceType.OpenGLCore });
        }

        static void Fail(string message, bool exit)
        {
            Debug.LogError(message);
            if (exit) EditorApplication.Exit(1);
        }

        static string SafeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace(' ', '_');
        }
    }
}
