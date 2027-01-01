using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class AndroidHostSmokeBuild
{
    public static void Export()
    {
        if (Application.unityVersion != "7000.0.0b2")
            throw new InvalidOperationException("The smoke baseline requires Unity 7000.0.0b2");

        string output = Environment.GetEnvironmentVariable("LUSTRE_SMOKE_ANDROID_EXPORT")
            ?? throw new InvalidOperationException("Missing LUSTRE_SMOKE_ANDROID_EXPORT");

        var target = NamedBuildTarget.Android;
        PlayerSettings.productName = "Lustre Android Host Smoke";
        PlayerSettings.SetApplicationIdentifier(target, "org.lustre.androidhostsmoke");
        PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel36;
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
        EditorUserBuildSettings.buildAppBundle = false;

        const string scenePath = "Assets/AndroidHostSmoke.unity";
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Smoke camera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.06f, 0.26f, 0.32f);
        camera.gameObject.AddComponent<AndroidHostSmokeMarker>();
        if (!EditorSceneManager.SaveScene(scene, scenePath))
            throw new InvalidOperationException("Could not save the synthetic scene");

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { scenePath },
            locationPathName = output,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Android export failed: " + report.summary.result);
    }
}
