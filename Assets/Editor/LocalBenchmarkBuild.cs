using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class LocalBenchmarkBuild
{
    [MenuItem("Tools/Feral Fighter/Build Benchmark Server and Client")]
    public static void BuildBoth()
    {
        Build();
        BuildClient();
    }

    [MenuItem("Tools/Feral Fighter/Build Local Benchmark Server")]
    public static void Build() => BuildPlayer(server: true);

    [MenuItem("Tools/Feral Fighter/Build Headless Benchmark Client")]
    public static void BuildClient() => BuildPlayer(server: false);

    private static void BuildPlayer(bool server)
    {
        if (Application.platform != RuntimePlatform.OSXEditor)
            throw new InvalidOperationException("Use the macOS Unity Editor for these benchmark builds.");

        string player = server ? "FeralBenchmarkServer" : "FeralBenchmarkClient";
        string path = Path.GetFullPath($".feral-benchmark/{player}.app");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string[] scenes = new[] { LANController.LocalEditorScenePath, "Assets/Scenes/MainMenu.unity" }
            .Concat(SceneLoader.CustomArenas.Select(arena => $"Assets/Scenes/{arena}.unity"))
            .Where(File.Exists)
            .ToArray();
        if (scenes.Length < 3 || scenes[0] != LANController.LocalEditorScenePath)
            throw new InvalidOperationException("Could not locate NGO_Setup and the arena scenes.");

        var target = server ? NamedBuildTarget.Server : NamedBuildTarget.Standalone;
        var backend = PlayerSettings.GetScriptingBackend(target);
        try
        {
            PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = BuildTarget.StandaloneOSX,
                subtarget = (int)(server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player),
                options = server ? BuildOptions.None : BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException(
                    server ? "Dedicated-server build failed. Check the Console and Mac Dedicated Server Build Support."
                           : "Benchmark client build failed. Check the Unity Console.");
            Debug.Log($"{player} built at {path}");
        }
        finally
        {
            PlayerSettings.SetScriptingBackend(target, backend);
        }
    }
}
