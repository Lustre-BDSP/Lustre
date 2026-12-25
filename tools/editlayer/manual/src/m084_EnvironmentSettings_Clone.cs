// MANUAL (edit layer, ours): EnvironmentSettings.Clone - the copy is made with Object.Instantiate (a proper ScriptableObject
// instance Unity knows) instead of MemberwiseClone. The generated body makes seven MemberwiseClone calls (its sub-settings' Clone
// methods are inlined); the first along the flow is the settings' own and is wrapped. The sub-settings are then cloned from the
// new copy's fields.
internal static class patch_EnvironmentSettings_m084
{
	public static object Clone__m084(object __recv, global::EnvironmentSettings self)
	{
		return global::UnityEngine.Object.Instantiate(self);
	}
}
