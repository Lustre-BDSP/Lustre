# Converter (developer side)

The player converts the user's dump itself, in C# (`Assets/Scripts/_Ours/Player/Converter`, see
[docs/PLAYER_PACKAGING.md](../docs/PLAYER_PACKAGING.md)). The Python package here, `udpr_convert`, is the developer's side of
that conversion: `setup/stages/release.py` uses it to make the packs a release package carries (`shaders.pack`, `scripts.pack`)
from a player build. Its `bundle.py` is the Python form of the bundle conversion the C# converter was written after.

## Modules (`udpr_convert`, Python 3 with UnityPy, lz4)

| module | what |
|---|---|
| `unityfs.py` | reads UnityFS archives formats 6-9 (9 = Unity 7000; UnityPy 1.25 cannot) |
| `sf28.py` | reads serialized files format 28 (Unity 7000: compact type trees with a shared-tree pool); objects are read through UnityPy's type-tree reader. Checked on 300 random bundles of our build: 58,779 objects, all read to their exact size |
| `bundle.py` | one Switch bundle -> one bundle for our player: target platform, textures (`textures.py`, uDPRE's), mesh streams, shaders (shader pack), and the URP data rules of `setup/stages/shaders.py` - BlendUV1 map materials without a cascade keyword get `_CASCADE_BLENDUV0`; renderers with Receive Shadows off get bit 31 of `m_RenderingLayerMask`. Adapted from uDPRE (MIT) |
| `scripts.py` | script pack: `make` collects our tree + per-field values of every script whose layout differs from the Switch data; `relayout` puts a pack in the layouts of another Unity version's bundle (the product build's `converter_layouts/layouts`); `apply` rebuilds those MonoBehaviours in our layout |
| `shaderpack.py` | `make`: our Shader objects (bytes, type tree, dependencies by meaning) from our player build, keyed by (container, name); `apply`: puts them into a converted file (developer step + converter step) |
| `shader_table.py` | report: which Switch shaders have a build of ours, by name |

    python -m udpr_convert.shaderpack make <our AssetAssistant> <out.pack>
    python -m udpr_convert.scripts make <our AssetAssistant> <switch AssetAssistant> <out.pack>
    python -m udpr_convert.scripts relayout <pack> <layouts bundle>
    python -m udpr_convert.shaderpack list <pack>
    python -m udpr_convert.shader_table <switch Dpr/shaders> <our Dpr/shaders> [report.json]
    python -m udpr_convert.sf28 <bundle> [type name to list]

The package name `udpr_convert` and the pack file magic (`UDPRSHP1`) are historical identifiers.

## What converting Switch bundles takes

- A Switch 2019.4 bundle (serialized format 21, with type trees) loads once its target platform is changed; Unity upgrades the
  objects on load.
- ASTC / ETC textures are decoded, crunch is unpacked and the `.resS` rebuilt.
- Every Switch Shader object keeps its path ID and gets the bytes of our build of the same name: materials, skinned mesh
  renderers and preload data point into the shader containers (`Dpr/shaders`, `Effects/fxparticle` and one shader in a few
  field, scene, environment and Poffin bundles).
- Cross-bundle references use Switch path IDs, so a whole dependency chain is converted or none of it.
- Scripts whose serialized layout changed since 2019.4 (TextMeshPro, uGUI, Timeline and a few of the game's) are rebuilt in
  our layout, matching fields by name and `FormerlySerializedAs`; fields the Switch data lacks get the value our build stores.
- URP: map materials in BlendUV1 cascade mode without a cascade keyword need `_CASCADE_BLENDUV0`, and renderers with Receive Shadows off get bit 31 of
  their rendering-layer mask.
