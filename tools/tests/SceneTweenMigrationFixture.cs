// Copy into the Assets of a fixture project with SceneTween, SceneTweenLifecycle and free DOTween.
// Build with -executeMethod SceneTweenMigrationFixture.BuildWindows (LUSTRE_TWEEN_FIXTURE_OUTPUT sets the executable).
using System;
using System.Collections;
using DG.Tweening;
using Lustre.Animation;
using UnityEngine;
using UnityEngine.UI;

public sealed class SceneTweenMigrationFixture : MonoBehaviour
{
    static Tween TweenFor(GameObject owner)
    {
        var tweens = DOTween.TweensByTarget(owner, false);
        if (tweens == null || tweens.Count != 1)
            throw new InvalidOperationException("Expected exactly one tween for " + owner.name);
        return tweens[0];
    }

    public Image image;
    public SceneTween colorTween;
    public RectTransform shakeTarget;
    public SceneTween shakeTween;
    public Transform managedTarget;
    public SceneTween lifecycleTween;

    static bool Near(float left, float right) => Mathf.Abs(left - right) < .001f;

    IEnumerator Start()
    {
        image.color = new Color(.2f, .4f, .6f, .25f);
        colorTween.Play();
        var color = TweenFor(image.gameObject);
        color.Goto(.25f);
        var quarter = image.color;
        color.Goto(1.75f);
        var repeat = image.color;
        bool rgba = Near(quarter.r, .35f) && Near(quarter.g, .375f) && Near(quarter.b, .475f)
            && Near(quarter.a, .4125f) && Near(repeat.a, quarter.a);

        UnityEngine.Random.InitState(5432);
        shakeTween.Play();
        var shake = TweenFor(shakeTarget.gameObject);
        shake.Goto(.173f);
        var motion = shakeTarget.anchoredPosition3D;
        shake.Goto(1);
        var rest = shakeTarget.anchoredPosition3D;
        bool shaken = motion == new Vector3(13, 20, 7) && rest == new Vector3(12, 23, 7);

        lifecycleTween.Play();
        var managerTween = TweenFor(managedTarget.gameObject);
        managerTween.SetUpdate(UpdateType.Manual);
        managerTween.Goto(.35f, true);
        managedTarget.gameObject.SetActive(false);
        DOTween.ManualUpdate(.1f, .1f);
        bool advancedWhileDisabled = Near(managedTarget.localScale.x, 1.45f);
        managedTarget.gameObject.SetActive(true);
        bool retained = ReferenceEquals(managerTween, TweenFor(managedTarget.gameObject))
            && Near(managedTarget.localScale.x, 1.45f);
        Destroy(managedTarget.GetComponent<SceneTweenLifecycle>());
        yield return null;
        bool removalRetained = managerTween.IsActive();
        Destroy(managedTarget.gameObject);
        yield return null;
        bool lifecycle = advancedWhileDisabled && retained && removalRetained && !managerTween.IsActive();

        Debug.Log($"LUSTRE_TWEEN_MIGRATION color={rgba}, snappedShake={shaken}, lifecycle={lifecycle}");
        Application.Quit(rgba && shaken && lifecycle ? 0 : 1);
    }

#if UNITY_EDITOR
    public static void BuildWindows()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
            UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
        var fixture = new GameObject("Animation migration fixture").AddComponent<SceneTweenMigrationFixture>();
        fixture.image = new GameObject("Color", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        fixture.colorTween = Attach(fixture.image, SceneTween.Property.ImageColor);
        var color = new UnityEditor.SerializedObject(fixture.colorTween);
        color.FindProperty("colorDestination").colorValue = new Color(.8f, .3f, .1f, .9f);
        color.FindProperty("loops").intValue = -1;
        color.FindProperty("loopType").intValue = (int)LoopType.Yoyo;
        color.ApplyModifiedPropertiesWithoutUndo();

        fixture.shakeTarget = new GameObject("Shake", typeof(RectTransform)).GetComponent<RectTransform>();
        fixture.shakeTarget.anchoredPosition3D = new Vector3(12.25f, 22.75f, 7);
        fixture.shakeTween = Attach(fixture.shakeTarget, SceneTween.Property.AnchoredShake);
        var shake = new UnityEditor.SerializedObject(fixture.shakeTween);
        shake.FindProperty("vectorDestination").vector3Value = new Vector3(5, 5, 1);
        shake.FindProperty("shakeVibrato").intValue = 18;
        shake.FindProperty("shakeRandomness").floatValue = 34.7f;
        shake.FindProperty("shakeSnapping").boolValue = true;
        shake.ApplyModifiedPropertiesWithoutUndo();

        fixture.managedTarget = new GameObject("Lifecycle", typeof(SceneTweenLifecycle)).transform;
        fixture.lifecycleTween = Attach(fixture.managedTarget, SceneTween.Property.LocalScale);
        var managed = new UnityEditor.SerializedObject(fixture.lifecycleTween);
        managed.FindProperty("vectorDestination").vector3Value = Vector3.one * 2;
        managed.ApplyModifiedPropertiesWithoutUndo();

        const string scenePath = "Assets/AnimationMigrationFixture.unity";
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, scenePath))
            throw new InvalidOperationException("Could not save the test scene.");
        UnityEditor.PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,
            UnityEditor.ScriptingImplementation.CoreCLR);
        var report = UnityEditor.BuildPipeline.BuildPlayer(new UnityEditor.BuildPlayerOptions
        {
            scenes = new[] { scenePath },
            locationPathName = Environment.GetEnvironmentVariable("LUSTRE_TWEEN_FIXTURE_OUTPUT"),
            target = UnityEditor.BuildTarget.StandaloneWindows64,
        });
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new InvalidOperationException("Animation migration fixture did not build.");
    }

    static SceneTween Attach(Component target, SceneTween.Property property)
    {
        var tween = target.gameObject.AddComponent<SceneTween>();
        var state = new UnityEditor.SerializedObject(tween);
        state.FindProperty("subject").objectReferenceValue = target;
        state.FindProperty("property").intValue = (int)property;
        state.FindProperty("seconds").floatValue = 1;
        state.FindProperty("autoKill").boolValue = false;
        state.ApplyModifiedPropertiesWithoutUndo();
        return tween;
    }
#endif
}
