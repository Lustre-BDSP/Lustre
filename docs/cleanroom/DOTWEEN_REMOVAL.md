# Building without DOTween Pro

The game's scenes and prefabs name DOTween Pro's animation and visual-manager components, and the generated game code uses those types
and their members. There are two ways to build Lustre with that:

| | DOTween Pro | The free DOTween |
|---|---|---|
| For | every released Lustre, and developers who own it | developers who do not own it |
| The game's animation components | stay what they are | become Lustre's own, described here |
| Setup stage | `dotween_pro` | `dotween_standard` |
| Edit layer | `DOTweenPro.Scripts.dll` | `dotween free` in the manifest, calls go to `Lustre.Animation` |
| Converter's layouts (`scripts.pack`) | the game's | also those of Lustre's two components |
| Data it prepares | fits every released Lustre | fits players built with the free DOTween |

[setup/lib/tween_route.py](../../setup/lib/tween_route.py) decides which one a checkout uses, and the setup, product, edit layer and
release stages ask it. Parts of both are refused everywhere: in a checkout, in a player, between a player and its packs, and when a
player opens prepared data or a mod. A release refuses the free way. How to choose is in [DEVELOPMENT.md](../DEVELOPMENT.md).

The rest of this page is about the free way.

## Lustre's own components

[SceneTween](../../Assets/Scripts/_Ours/Player/Animation/SceneTween.cs) describes the scene actions Lustre needs and
creates tweens through Standard's APIs. It handles nine properties, including position, scale and rotation,
CanvasGroup opacity, Image color and opacity, and anchored shake. Its own serialized fields describe the target,
timing, easing, loops and playback options. Completion and rewind invoke UnityEvents.
[SceneTweenLifecycle](../../Assets/Scripts/_Ours/Player/Animation/SceneTweenLifecycle.cs) keeps playback independent
of a GameObject's activation and links tween disposal to its destruction.

The components were written from the following inputs.

| What we needed | Source |
|---|---|
| Tween operations and playback | Demigiant's public Standard documentation and the APIs and Unity modules supplied in the unmodified Standard ZIP |
| Scene settings and lifecycle | Serialized targets, timing, easing and playback values from a locally supplied game dump, and black-box observations of activation and disposal behavior |
| Object references and callbacks | Unity serialization and UnityEvent behavior, the exported callback bindings, and serialization of Lustre's own components |
| Game code that calls the components | The pinned generator's local output, used to identify consumer calls and field accesses that need to be retargeted |

The earlier adapter that mirrored Pro types was retired because its independent provenance could not be established
for all requirements. The new implementation uses the sources above. The earlier adapter and its ABI reports were
excluded as implementation inputs. The available record supports this account of the new code's sources, with
gaps in the historical record. It does not establish a formally segregated clean-room process or legal clearance.
[DOTween API documentation](https://dotween.demigiant.com/documentation.php)

## How setup and conversion work

- **Players.** Setup verifies the official ZIP and stages the unchanged engine, Unity modules and
  vendor notice locally. Desktop and phone packages retain the notice from the selected local installation,
  including builds using `--installed-from`. Unity exports the [layouts of Lustre's components](../../Assets/Editor/LustreProduct/ConverterLayouts.cs).
  During [bundle conversion](../../Assets/Scripts/_Ours/Player/Converter/Packs.cs), selected legacy bindings
  are converted to these layouts. The converter handles legacy layouts whose script is resolved through an
  already migrated mod layer. Both migration paths preserve other callback targets and retarget supported
  completion and rewind calls to the corresponding Lustre playback controls.
  The source-built edit layer [retargets the generated consumers](../../Assets/Scripts/_Ours/Player/Graft/PatchRetarget.cs)
  to the Lustre components and Standard modules. It checks for remaining references to the retired assemblies.
  Game assemblies and assets are generated on the user's machine from their own dump. The desktop player exports
  the resulting game data for separate import into the [Android player](../PHONES.md).
- **Unity Editor setup.** AssetRipper exports the user's assets. The generated-DLL cutover
  [migrates the animation YAML](../../setup/lib/scene_tween_yaml.py) and
  [binds the scripts](../../setup/lib/script_bindings.py) before Unity imports the rewritten assets.
  It keeps local IDs, object references, callback data and animation settings. It resolves nested prefab links
  and preserves supported overrides even in files with no direct legacy script reference or stripped record
  for the inherited component. Changes to the animation
  kind and unsupported callback or prefab overrides stop migration before it writes assets.
  The [development setup](../DEVELOPMENT.md) uses your local copy of the ZIP and downloads it only when asked to.
  See the [Standard setup stage](../../setup/stages/dotween_standard.py) for the version and archive hash.

Both use the free DOTween ("Standard" here) without the paid installer, `DOTweenPro.dll`, `DOTweenPro.Scripts.dll` or `DemiLib.dll`.
Legacy type names occur in input recognition and validation. If a previously exported phone pack needs replacing,
export it again with the matching desktop player and import it separately, keeping a copy of the old pack and save
while verifying the new export. In-place migration of arbitrary historical packs has not been validated.

## What was tested

- The Brilliant Diamond 1.3.0 raw scan counted 263 animations. Five identical records occur in both
  `GMS/prefabs/scene_prefabs` and `UIs/gms/prefabs/scene_prefabs`. The production catalog selects the latter,
  which contains all five, so the converted pack contains 258 distinct animations and two lifecycle components.
- Full Windows Editor setup migrated 65,342 script references across 17,646 assets. The imported project had all
  263 raw animation bindings and both lifecycle components. It retained six enabled completion and four enabled rewind
  bindings. The normal Play Mode check reached Opening with zero unreviewed errors. A separate Play Mode fixture
  verified color interpolation and actual completion and rewind callback delivery. A Unity-authored nested
  prefab fixture also verified inherited duration and color overrides, retargeted tween controls and unrelated callbacks.
- A Windows desktop gameplay check loaded a test save and exercised field movement, menus and dialogue. An ARM64
  gameplay check on an AYN Thor exercised a fresh Brilliant Diamond export/import, early gameplay and isolated
  save/reload. Luminescent Platinum 2.2F was imported as a separate entry.
- At `450046d`, the Windows suite ran 516 tests with 39 skips, and 63 targeted Linux tests passed. Fresh Windows
  reference generation matched the 45-DLL Brilliant Diamond profile. The Windows build passed a startup smoke
  test, and the signed ARM64 APK passed signature, archive, architecture and 16 KiB alignment checks.

The gameplay runs used earlier validation builds. Pending coverage includes gameplay on the exact final builds,
the GMS and contest animation sequences, Luminescent Platinum gameplay and save/reload, Shining Pearl, full Linux
gameplay, macOS, iOS and physical 16 KiB hardware. See the [setup tests](../../setup/tests/README.md),
[YAML migration tests](../../setup/tests/test_scene_tween_yaml.py), [bundle migration tests](../../tools/tests/test_scripts_relayout.py)
and [Unity animation fixture](../../tools/tests/SceneTweenMigrationFixture.cs).

## Licensing

Demigiant's Standard terms permit use and local modification. Redistribution of the unmodified Standard source
has notice and readme requirements, and the terms prohibit distributing modified versions.
The phone build's [reference generator](../../setup/lib/References.cs) rewrites managed method bodies, including
those in its copy of `DOTween.dll`. That stripped reference differs from the original DLL even when the runtime
uses the unmodified engine. This change is published as Lustre source and build instructions. Builders obtain
the official archive and generate the references locally. A public binary distribution containing the stripped
reference would require separate permission or a packaging change followed by a review of the remaining terms.
Wwise remains a separate builder-supplied dependency. [Demigiant license](https://dotween.demigiant.com/license.php)
[Lustre third-party notices](../../THIRD_PARTY.md)
