# Wwise settings are created locally

The `wwise_settings` setup stage creates the three Wwise settings assets from the types in the builder's installed SDK; the
repository carries no settings assets or values. It runs after `sprite_bake` and before `atlases`.

- A project that already has all three assets keeps them, and the stage does not start the Editor. An incomplete set is refused
  rather than guessed at.
- The Editor creates `AkWwiseInitializationSettings`, `AkMacSettings` and `AkWindowsSettings` through Unity's object factory, so
  the SDK's constructors provide the values. Only the common asset's two platform references are assigned.
- The assets are created at explicit paths. The SDK's own `GetOrCreateAsset` can pick up the game's exported
  `Assets/MonoBehaviour/AkWwiseInitializationSettings.asset` instead.
- After the Editor closes, the three new assets get stable Lustre GUIDs (orphaned metadata keeps its GUID) and the references
  between them are updated. Colliding GUIDs, unsafe paths or an open Editor stop the stage before it changes anything.

The helper also compiles into the setup window (`Lustre.Setup.Editor`), which has no reference to the Wwise assemblies: it looks
the three types up in the installed `AkWwise` assembly when the stage runs.
