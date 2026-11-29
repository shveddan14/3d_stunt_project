using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>
    /// Збирання готової гри: Builds/Mac/3D Stunt.app і Builds/Windows/3D Stunt.exe.
    /// Меню Stunt → Build Mac / Build Windows, або з коду GameBuilder.BuildMac().
    /// </summary>
    public static class GameBuilder
    {
        const string Scene = "Assets/Scenes/Parking.unity";
        public const string ProductName = "3D Stunt";

        [MenuItem("Stunt/Build Mac")]
        public static string BuildMac() => Build(BuildTarget.StandaloneOSX, $"Builds/Mac/{ProductName}.app");

        [MenuItem("Stunt/Build Windows")]
        public static string BuildWindows() => Build(BuildTarget.StandaloneWindows64, $"Builds/Windows/{ProductName}.exe");

        static string Build(BuildTarget target, string path)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                return $"Немає модуля збирання для {target}";

            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = "Stunt";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.stunt.game");
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = path,
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            });
            var s = report.summary;
            string msg = $"{target}: {s.result}, {s.totalSize / (1024 * 1024)} МБ, {s.totalTime.TotalSeconds:0} с, помилок {s.totalErrors} → {path}";
            Debug.Log("[Stunt] " + msg);
            return msg;
        }
    }
}
