# The edit layer (tools/editlayer)

The player's game code after its first start is **the user's own generated code** (our Cpp2IL fork, from their ExeFS + RomFS)
**plus this edit layer**: uDPR's and this project's deliberate changes to game methods as hooks, added members, clean-room
methods and `_Ours`' game side - one patch assembly applied to the generated assemblies. No game code is in this repository and
none ships: the patch assembly holds our IL only, and the player makes its game assembly on the user's machine
(`Lustre.Graft.EditLayer`, Assets/Scripts/_Ours/Player/Graft).

## How a player gets it
`setup/stages/editlayer.py` (the `build` stage's last step) only starts the built desktop player's developer command:

    Lustre.x86_64 -batchmode -nographics --build-editlayer --project <checkout> --dump <your ExeFS + RomFS> --work <folder> \
        --refpack <.NET reference pack> [--generated <folder>] [--no-bundle]

The player (Lustre.Player `PcDevCommands`) compiles `devtools/` (this command + the porter) with the developer's own Roslyn - the
.NET SDK the reference pack belongs to; Unity takes no assembly named Microsoft.CodeAnalysis* into a build, so players carry
neither - loads it and runs `Lustre.DevTools.EditLayerBuild.Main`, in the same process:
1. generates the game's code from the dump with the inline-lift targets derived from the port - generate, port, derive, again
   until the targets are the ones the generation used (a fixed point; the generator profile's hashes are for that generation);
2. compiles DOTween's modules and DOTween Pro's scripts (each builder's own purchase) as assemblies of their own; in a checkout with
   the free DOTween only the modules, and the game's calls to Pro's scripts go to Lustre.Animation (`dotween free` in the manifest);
3. takes the committed port of the edits (`ported/`: uDPR's and this project's changes to game methods as hook files and added
   members, made once by the porter and reviewed - it reads no uDPR or game source), adds the clean-room methods (port-clean) and
   the hand-finished `manual/` files, compiles the patch assembly against the
   player's Lustre.Player / AkWwise (csc's own command line, parsed by Roslyn), applies it and makes the Switch facade;
4. FAILS on any hook file that does not compile, any _Ours method that would need a stub, any descriptor not applied beyond
   `known_unapplied.tsv`, and a final generation that does not match the profile;
5. writes the bundle into the player (`StreamingAssets/Lustre/editlayer/`: patch assembly, descriptors, the DOTween assemblies,
   the inline-lift lists, the literal lists for the game texts, `manifest.tsv`) and runs the first start's step once
   (`EditLayer.Apply`): the manifest records its result hash, which every player's first start must reproduce.
Both commands of the player (`--generate-only`, `--build-editlayer`) run before any scene and need no game code in the player.

At the first start the player generates, checks the hashes, writes the game texts the clean code reads from the user's own
metadata (`PcDebugViewText`: the debug view table, `PcGameText`'s literals), applies the bundle (retarget, `graft patch` per
generated assembly, flatten into one Assembly-CSharp as the player's serialized scripts name it, relax to itself only - no
IgnoresAccessChecksTo), compares the result with the manifest, installs it into Managed/ and restarts into it.

## What is here
| | |
|---|---|
| `ported/` | the committed port: `hooks/` (hook files + descriptors + ported.tsv), `added/` (added members), `held_out.tsv` (what waits for a clean-room version), `reviewed_overlap.tsv` - see `ported/README.md` |
| `port_check.py` | the commit gate of `ported/` and `manual/`: no game text, no shared game code beyond the reviewed sizes |
| `devtools/` | the developer command (`EditLayerBuild.cs`, `FacadeTool.cs`) and the porter (`Porter/`) - compiled by the player at the command's start |
| `manual/` | hand-finished hook files: `src/<stem>.cs` (our statements) + `descriptors/<stem>.tsv` (where they attach). Files may hook the same method at different places; the build stops when two hook the same place, or one replaces a method another hooks. A `# replaces ported <name>` line takes a ported hook out |
| `cleanroom/` | the clean-room methods (docs/cleanroom/PROTOCOL.md: written from behavioural specs only) the shipped rows name + `cleanroom_shipped.tsv` |
| `gametext/`, `dvt/` | the game texts the edit layer's code uses, as indices into the user's metadata (no text here; `gametext/literals.py` converts and checks) + their run-time readers |
| `api_retarget/` | Unity 7's [Obsolete] engine members the generated code calls -> the current API |
| `stringhash/` | the original's string hash (the .NET Framework legacy algorithm IL2CPP's mscorlib runs) - the game persists name hashes |
| `switch_facade.tsv` | the Switch API members the generated code still calls, with uDPR's PC behaviour at that place |
| `closed_edits.tsv`, `inline_exclude.tsv`, `phase2_keys.tsv`, `known_unapplied.tsv`, `layouts.tsv` | decisions per key (reviewed) |
| `player_defines.txt` | the player's scripting defines |
| `private_refs.py` | lists private paths, worktree names and commit hashes left in these comments (exit 1 if any); `--fix` takes them out |

## Nothing held out
Every input is in the repository or derived at setup: the inline-lift targets come from the port; the game texts of clean
code are literal indices (`gametext/literals.py` turns each game-text literal into `PcGameText.Lit(<index>)` against your own metadata);
manual hooks that carried a line of uDPR's source verbatim are restated.

## Pokemon the import lacks
A save can hold a Pokemon whose species or form the installed National Dex does not have. `NatDex.Missing` (`_Ours/Species/NatDexMissing.cs`) knows
them, and `m258` turns the methods of `CoreParam` that change what a Pokemon is into nothing for them. That is enough because the game writes a Pokemon's
data only there: outside of `CoreParam` the setters of its `Accessor` are called for new Pokemon, for the slots of a party that are emptied, and for
Pokerus. Reading and writing a save copies the data as it is, with level and stats. A new method that calls such a setter needs a line in `m258`.
`m223` (form), `m073` (Evolution), `m259` (eggs, Day Care), `m260`, `m175` and `m063` (model) `m222` (trade) and `m261` (services) belong to it.

## Changing it
Edit the files here. Comments that name the harness mean the test project for the generator in which the first version was written; it is
not needed for anything.

After any change to the edit layer, rebuild (`python3 -I setup/stages/build.py --from player`) and run the suites. A new generator round, or a port whose
derived inline-lift targets change, also means new generator profile hashes (`StreamingAssets/Lustre/generator/<id>/outputs.sha256`;
the command says so and names the generated folder).

## Credits
- uDPR (Manurocker95 / pkdec, MIT): the porter carries uDPR's own PC changes to game methods (its `#if !SWITCH` paths, the bodies
  it gave the Switch SDK's natives) from uDPR's published source at setup time; `switch_facade.tsv` mirrors uDPR's PC bodies;
  several manual hooks restate one of uDPR's edits (each says so).
- AsmResolver (Washi, MIT) - the graft library; Roslyn (.NET Foundation, MIT) - the developer's own SDK's, compiles devtools and the patch;
  DOTween / DOTween Pro (Demigiant) - each builder's own.
