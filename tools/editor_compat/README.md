# Local Unity 7 Editor compatibility

These authored sources support the builder's locally purchased DOTween Editor DLL. No purchased implementation or compiled
output is included here. `TweenEditorCompatibility.cs` uses Unity's public named build-target API and locates an imported DLL
through the AssetDatabase. `RedirectTweenEditor.cs` reads metadata only and changes exactly the two corresponding vendor method
bodies, preserving other method bodies/flags and type/field declarations. It never executes the vendor assembly.

The `dotween_pro` setup stage calls `setup/lib/editor_compat.py` before its normal destination/GUID validation and asset-write
transaction. Preparation uses the configured local Unity SDK and the generator stage's AsmResolver libraries. A private cache
pins the compiler, reference assemblies, Editor modules, authored sources and original vendor bytes, plus every output hash.
An invalid signature or changed cache is refused before project assets change. The installer keeps helper/vendor before-images
and includes both outputs in its existing rollback path.

To prepare outputs for inspection without installing them:

```sh
python setup/lib/editor_compat.py --unity /installed/Editor/Unity \
  --asmresolver /local/AsmResolver-libraries --vendor /local/purchased/DOTweenEditor.dll \
  --work /private/new-compat-work
```

Keep the outputs, cache and purchase private. Preparation is outside `Assets`; the installed helper belongs under an `Editor`
folder and must be excluded from standalone players. The SDK controls are documented in [setup/tests](../../setup/tests/README.md).
