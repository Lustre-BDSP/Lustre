# Luminescent Platinum 2.2F port

**Playing it:** the player imports the 2.2F download itself (`--mod <the release .zip>`, or "Add a mod" on the start screen;
see `PLAYER_PACKAGING.md` section 6) and offers it at start. The Lumi code here runs when that game is chosen
(`Lumi.LumiMode` asks `PcMods`). Luminescent runs through the mod loader in the shared Lustre project; separate Lumi projects
are no longer the development workflow.

The Luminescent code in `Assets/Scripts/_Ours/Lumi/` (and the hooks guarded by `Lumi.LumiMode.On`) is a C# port of the mod's
own code. It was first ported from uDPRE's Luminescent pack 1.3.13 (u2-bot, MIT) and then checked function by function against
the mod's source: hook points, conditions, constants, tables and order.

## The source

- **Repository:** github.com/SaltContainer/Luminescent, commit `a8b0bf44` (2025-01-06), a fork of
  github.com/z80rotom/Luminescent. Licence: MIT, "Copyright (c) 2020 The Luminescent Team" (`docs/licenses/Luminescent-MIT.txt`).
- It is the 2.2F release: its patches and function names match the shipped `exefs/subsdk1`. The BSD-3 `LICENSE` and `NOTICE`
  inside the 2.2F download are release packaging and match no repository.

## Departures from the source (each documented at the spot)

- **Gorilla Tactics:** Lumi's `move_restoration.cpp:494` tests `GetValue(20)` (BPP_SEX), so its move lock never applies. Ours
  tests the effective ability.
- **`_CHANGE_FORMNO` on a boxed Pokémon:** a box slot's param is a copy, so Lumi loses the change. Ours writes it back.
- **Scripted `NAME_IN_POKE`:** Lumi's replacement callback drops the command's end, so the script never finishes. Ours keeps
  the end and sets the close-window flag only for the name rater.
- **Re-using a Repel, "can't use that here", the Point Card and the no-effect message:** Lumi's incense `nop` at 1bdeefc
  silences all of them. Ours shows the shipped messages.
- **Shiny egg ids:** in 1.3.0, `GetUniqueID(PokemonParam)` has the hooked overloads inlined, so Lumi shows the plain egg
  there. Ours shows the shiny egg everywhere.
- **Rematch win check:** Switch inlines it in `RematchTrainerID`, so with the packed trainer bits Lumi reads the wrong
  bits. Ours reads the right ones.
- **Arceus:** Lumi's 493 -> 1010 replacement also hit `IsTypeChangeForbidPokeTable`. Ours keeps Arceus protected.
- **Sinnoh Pokédex completion:** `CheckShinouZukanCompSee` tests the rating exclusions with `monsno + 1` and reads the status of
  slot `monsno`, so it checks the next species (the Sinnoh counters next to it test `monsno` and read `monsno - 1`). Ours checks
  the right species.
- **Great Marsh binoculars:** Lumi picks the Pokémon of the area the player stands in, which is the binoculars' own zone while
  they are used, so every area showed the same one. Ours uses the area looked at.
- **Party window after a rename:** a real B press on the same frame as the name rater's left its close flag set, so the next party
  window closed at once. Ours clears the flag.
- **Pokédex writes for species 0, and the unused `LoadBytes`:** Lumi's `SetPoke` indexed slot -1 and threw; its `LoadBytes`
  read the trainer block at a wrong offset (past any save). Ours refuses species 0 and reads at the trainer block's offset.
- **Barry's Pokétch:** Lumi's `persons/battle/tr0002_00` has the watch on the cuff of the long sleeve, in the sleeve's own orange, with
  strap bars that end halfway round, so in the opening it looks as if it came through the sleeve. Our import leaves those 112
  triangles empty (`BarryWatch.cs`), for that one mesh only. His small field model keeps its watch.

## Not Luminescent's code

- **Depth of field / FXAA off (`Rendering.cs`):** this is Lumi's *data*. Its shader bundle leaves out `Custom/DepthOfField`
  and `Custom/Fxaa`; every other shader in it is byte-identical. We reproduce it in code because the project builds its own
  shaders.
- **Lustre's options that also run in Lumi mode:** every option without a Luminescent version of its own (`VanillaOnly` false in
  `PcGameOptions.cs`), and `StreamingAssets/Lumi/shiny_rolls.txt` (absent by default, so the source's 8 / 10 rolls apply).

## Open

- Ports of patches the mod ships disabled (raid setup, double and scaled wild battles, alternate starter, asset log) have no
  callers, in `BattleSetup.cs`, `Abilities.cs`, `EvCmd.cs`, `SaveDex.cs`, `LevelCap.cs`, `Encounters.cs` and `ItemsUI.cs`.
- The Ability Patch reads a garbage form number in the shipped mod (a duplicate symbol); Lustre uses form 0, which gives the
  shipped result in practice.
