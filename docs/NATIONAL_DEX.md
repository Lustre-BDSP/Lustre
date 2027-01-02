# National Dex import for Luminescent

Use a prepared desktop player with Luminescent installed. The import is optional and runs inside the player. Supply your own local sources; what the import needs of Luminescent it takes from the installed mod. Each Switch path should contain a romfs directory.

## Import from the start menu

Open **Mods** and choose **National Dex**. This button appears only after Luminescent Platinum is installed. Enable Luminescent in Mods before importing. National Dex is an overlay for Luminescent and cannot be applied to the vanilla game.

1. Select one or more source games. For Switch, open the folder containing romfs and choose **Use folder**. For 3DS, select a decrypted image or an extracted RomFS folder. Open a selected source again to change or clear it.
2. For Mega Evolution, select Legends Z-A, Ultra Sun or Ultra Moon, or Let's Go. Only Legends Z-A has all 97 Mega forms and the full transformation scenes; the others have the 48 older ones. Ultra Sun or Ultra Moon is needed for Z-Moves and Ultra Necrozma, and supplies Primal weather and the Battle Bond water animation. Sun or Moon has neither.
3. Choose **Review**, check all sources and choose **Import**. Each import replaces the previous selection. Launch Luminescent to play.

Luminescent itself is not asked for. Importing it in **Mods** keeps the few original files the National Dex is built on (68 MB) in
`data/Luminescent Platinum.lustre`, so its download can be deleted. If the installed Luminescent lacks them, Lustre uses the folder it was
imported from; when that was an archive, or is gone, the page has a row **Luminescent** for its original folder. Import Luminescent
once more in Mods and the row goes away.

### Stop it and go on later

While it works, the page shows a bar for each chosen game, one for the animations, one for Mega Evolution and one for the whole. After a stop the bars begin where the finished part ends.

An import can be stopped, and it also survives when Lustre is closed or the system ends it. What it has finished stays in `cache/`, as an unfinished `National Dex.lustre`;
the step it was in is made anew. The National Dex you play with is replaced only when the new one is complete and checked.

Open **National Dex** again: the page then says how much is there. **Go on** makes the rest from the same games, **Choose the games** begins with another choice, **Throw away**
deletes it. On an iPhone, and when **Remember folders** is off, choose the same games again first. Lustre goes on only when the games, Luminescent and Lustre itself are the same as
before; otherwise it begins anew and says why. The command line goes on in the same way when it is given the same games.

## Remembered dump folders (Lustre extension)

**Remember folders (Lustre)** is a switch in the right column of the National Dex page. It is a Lustre extension and starts on. With it on, a
finished import keeps the folders and image files you selected in `settings.ini` on this computer
(`natdex_dump_<game>` lines). They are not uploaded, not sent to other players in multiplayer and not written to the log: the
log only says whether each saved folder is still there and still matches. Each entry records the dump's title id (from its
`exefs/main.npdm`) or, for a 3DS image, its size, and the folder must still pass the same check as when you selected it.
The National Dex page starts with the saved folders that still match.

Each National Dex layer records the version of the import that built it. When a newer Lustre writes different output, it
handles an older layer at start:

- If every saved folder still matches, Lustre imports the National Dex again from them before the game starts. The progress
  is shown on the start screen. Then the player starts again with the new layer. **Stop** keeps the old layer for this run, and
  the next start tries again. On that screen B on a pad or the keyboard presses **Stop**, and A presses **Continue**. If the update fails, the start continues with the old layer. Lustre then shows a notice
  instead of trying again for that version. A saved dump that matches but cannot be read stops the update too: it never
  replaces the layer with one that lacks a game's Pokémon. The same goes for a single damaged or missing file: an update that would
  leave out a model, a sound or anything else that the installed layer has does not take its place, and the start screen names the file.
  An import that you start yourself goes on without such a file and tells what it left out. (The layer keeps that list in
  `NatDex/left.txt`, so later updates do not stop for the same file.)
- If only new files of Scarlet/Violet are missing (the scenes of raids, output version 58), they are added to the National Dex that is there: about 80 MB, and
  nothing is imported again. Only the Scarlet/Violet folder is needed. Until they are added there are no raids. When it is not saved, choose it on the National Dex page; the page says that it only adds. The game has the
  National Dex open there, so the page keeps what it made, and it goes in when the game is started from the menu (it starts again for it) or at the next start.
- If a saved folder is missing or no longer matches, for example a renamed folder or a different game in it, the start menu
  says which content is out of date and which dump to select. For example: "National Dex: Legends Arceus ranged-attack clips,
  Mega and Z-Move table rows, Shed Tail texts, Legends Z-A FXAA programs, Mega Evolution finish effects and Dynamax leftovers are
  from an older version; select your Legends Arceus dump to update". Select it on the National Dex page, then choose **Review** and **Import**.
- If nothing is saved, or remembering is off, Luminescent's page in the start menu shows a short notice that a new import
  gives the newer content.
- If the start menu does not show at that start (start menu off in the options, **Start automatically** on, or `--game`), the
  same ask or notice shows on a screen before the game, once for each new import version (`natdex_notice_shown` in
  `settings.ini`). **Continue** (A) starts the game. **Open the start menu** (Y) shows the start menu for this start
  only, on the National Dex page when a dump must be selected again or on Luminescent's page otherwise. The mouse and touch
  press both buttons too.

The update replaces the whole layer, as every import does. Anything an older import wrote and the current one no longer
writes is removed.

**Forget saved folders** on the National Dex page removes the saved entries; when `settings.ini` cannot be written, the
page says that they are still there. Turning **Remember folders** off removes
them too, and later imports keep nothing. From the command line, `--prepare --natdex-forget` removes them (exit code 6 when
`settings.ini` cannot be written and they are still there), and
`--set natdex_remember_dumps=0` turns remembering off for one run. `--prepare` without National Dex sources performs the same
check as a start. It updates a stale layer from the saved folders, or prints the line that the start menu would show.
`--natdex-species` limits that update to the listed national numbers. A headless import with `--natdex-*` sources saves its
folders too.

## Import from the command line

For example, on Linux run

```sh
./Lustre.x86_64 -batchmode -nographics --prepare \
  --natdex-sv "/path/to/violet" \
  --natdex-swsh "/path/to/shield" \
  --natdex-la "/path/to/arceus" \
  --natdex-za "/path/to/legends-za" \
  --natdex-letsgo "/path/to/lets-go" \
  --natdex-usum "/path/to/ultra-sun.ncch"
```

Use the same data directory as your normal player, with Luminescent installed (`--mod` in the same command imports it first). Launch with Luminescent after preparation. The resulting mod is named **Lustre National Dex**. No Python or network service is used. Everything is read by the player itself; it needs no helper program.

For animated Violet panels, place your local HOME blueprint exports (such as `pm0991_00.json`) in `home_blueprints` inside the selected Scarlet or Violet directory, or pass `--natdex-home-blueprints "/path/to/home_blueprints"`. Reimport to apply changes. The importer saves only the matched panel tracks alongside the local model. Without these exports the panels keep their source material settings and lack the HOME animation tracks.

Reimport Violet and Z-A models to regenerate the emission masks and the local `panel.bundle`. The panel pass uses the second UV set, height and intensity maps on supported desktop builds. This includes Mega Heatran and Mega Zygarde. Iron Moth uses its secondary layer mask to preserve the red wing seams. Old imports with only a baked layer still load, but lack the new depth inputs.

## Choosing sources

At least one source is needed. Omit flags for games you don't have. `--natdex-lumi` names a Luminescent folder; it is needed only when the installed Luminescent lacks its original files, and Lustre says so. Missing sources reduce coverage. An updated Scarlet or Violet dump supplies the final national numbers and Gen 9 moves, items and localizations. When several games have a form, the newest one supplies its battle model: Legends Z-A, Scarlet/Violet, Legends Arceus, Sword/Shield, Let's Go, Ultra Sun/Moon, Sun/Moon, Omega Ruby/Alpha Sapphire, then X/Y. Sword or Shield supplies the Gen 8 models the newer games lack and the motions of Galarian signature moves. Legends Arceus and Legends Z-A provide additional forms and models. Let's Go contributes Alolan models and Meltan and Melmetal.

### Which update each game needs

Lustre looks at what is in a copy, not at a version number. A copy without its update imports as well: only what it lacks is left out. The page before the import and the one after it name each such game and what is missing, and an updated copy can be imported later. The Pokémon of an expansion are in the game's own data once the game is updated.

| Game | Needed for everything | Without it |
| --- | --- | --- |
| Scarlet / Violet | An update with the data of The Teal Mask and The Indigo Disk | No Pokémon 1011 to 1025, no Bloodmoon Ursaluna, no Stellar type, and the moves up to 919 that the copy lacks stay off. A copy with none of the moves from 827 on gives no Gen 9 moves, Abilities and items and no Terastallization. |
| Sword / Shield | An update with the data of The Isle of Armor and The Crown Tundra | No Pokémon 891 to 898. |
| Legends Z-A | An update with the later Mega Evolutions | Mega Evolutions such as those of Raichu, Darkrai, Zeraora and Baxcalibur, and Primal Groudon and Primal Kyogre, are missing unless another chosen game has them. |
| Legends Arceus, Let's Go | Nothing known | |
| The 3DS games | Nothing known | |

Use `--natdex-xy` or `--natdex-oras` for older Kalos and Hoenn models. For Alola models, including Ash-Greninja, use `--natdex-usum` or `--natdex-sm`. Give the game's main partition (NCCH), its game image (NCSD), an extracted RomFS root or its model GARC; the files must not be encrypted, Lustre decrypts nothing. Ultra Sun or Ultra Moon has the larger roster. For Ash-Greninja, the importer projects compatible texture detail from Legends Z-A or Scarlet/Violet onto the Alola model at four times the texture dimensions. Without a compatible donor it keeps the Alola textures. Include the original Scarlet or Violet audio files and Luminescent sound bank to build the additional cries. The player reports how many clips and events it prepared. Each import writes a report: the source coverage, the unavailable national numbers, the missing regional models and the files that could not be read. It is the entry `NatDex/report.txt` in the data file `data/National Dex.lustre`. Read it with `python3 tools/data_files.py read "data/National Dex.lustre" NatDex/report.txt`.

To try a subset, append `--natdex-species 564,658,1017`. The filter selects national numbers with their forms. Shared tables, items and labels are still built for the available sources. A new import replaces the previous selection. Keep all desired sources in the same command.

The menu and command line use the same importer. It builds the National Dex tables, then applies the Mega rules of the selected games (Legends Z-A, Ultra Sun or Ultra Moon, Let's Go). Both features install in **Lustre National Dex**. When the combined mod is active, Lustre skips older standalone Mega layers to prevent conflicting tables. The Mega gameplay setting still works independently.

Older launchers can use `--mega-lumi`, `--mega-letsgo`, `--mega-za` and `--mega-ultrasun` as aliases for the corresponding National Dex options. Supply each source once. For Primal weather and Battle Bond, use a complete decrypted Ultra Sun image or extracted RomFS. A model-only GARC lacks the effects, and an isolated effects archive lacks the Battle Bond timeline. Reimport in **Lustre National Dex** to rebuild the water materials and timing from your local files.

The converter applies the fitted HOME colors to normal and shiny textures before installation. A form with no dedicated fit uses its game's general correction. Reimport older models to get the updated colors.

Reimport to include per-motion mesh visibility in battle and in the field. The converter reads the companion tracks for Legends Z-A, Scarlet, Violet and Legends Arceus, and the embedded tracks for Sword, Shield and Let's Go. This lets a model switch parts during a motion without displaying both poses at once.

With Legends Z-A supplied, Full Primal Reversion begins on the first shot of the battler. Brief uses the shorter field sequence. Older installations without the full scene keep the short sequence until reimport.

### Ogerpon and Terastallization

For Ogerpon, import an updated copy of Scarlet or Violet that includes The Teal Mask. Then turn on **Terastallization** in the options. It needs no Mega Evolution data. The four masks use their own crystal models, animations, reflections and battle effects. Full and Short use the mask reveal from the game you supplied. Update National Dex if the option is missing on an older import.

For Terapagos, use a Scarlet or Violet dump with The Indigo Disk. Reimport to include its dedicated camera, effects and sounds. If the import report lists skipped Vorbis cues, check that the desktop audio helper is installed before reimporting.

### Fused Pokémon

The DNA Splicers fuse Kyurem with Reshiram or Zekrom, the N-Solarizer and the N-Lunarizer fuse Necrozma with Solgaleo or Lunala,
and the Reins of Unity unite Calyrex with Glastrier or Spectrier, as in the source games: use the item from the Bag, choose the
Pokémon, then its partner. The item then separates them again; that needs a free place in the party. One partner per item. A fused
Pokémon can be kept in a box and used in battles, but not released and not traded.

The partner is kept inside the save file. Quitting before you save undoes the fusion as a whole, and a backup or an exported save has
the partner in it. If a save's record of a partner is missing or damaged, separating is refused with a message and nothing changes;
the log names the reason. On a Switch, neither the original game nor Luminescent has these Pokémon. Take fused Pokémon apart before
you move a save there (not tested on a Switch).

### Items that change a form

| Item | Pokémon | How |
|---|---|---|
| Prison Bottle | Hoopa | from the Bag, there and back; Hyperspace Hole and Hyperspace Fury follow |
| Reveal Glass | Tornadus, Thundurus, Landorus, Enamorus | from the Bag, there and back |
| Zygarde Cube | Zygarde | from the Bag: 50% or 10% Forme, or its Ability (Aura Break or Power Construct) |
| Red, Yellow, Pink, Purple Nectar | Oricorio | from the Bag, used up |
| Adamant Crystal, Lustrous Globe | Dialga, Palkia | held: Origin Forme. The Adamant and Lustrous Orbs only strengthen moves |
| Drives, Memories | Genesect, Silvally | held |
| Wellspring, Hearthflame, Cornerstone Mask | Ogerpon | held |
| Rusted Sword, Rusted Shield | Zacian, Zamazenta | held: the crowned form in battle, where Iron Head becomes Behemoth Blade or Behemoth Bash |

**How you get them:** from the Pokémon itself. Once you are Champion, [distortion rifts](FEATURES.md#national-dex-add-on-for-luminescent-platinum)
open across Sinnoh. Catch or beat the Pokémon behind one, and it hands over the items of its forms, once, and only those you don't have yet.

| Pokémon in the rift | Gives |
|---|---|
| Kyurem | DNA Splicers |
| Necrozma | N-Solarizer and N-Lunarizer |
| Calyrex | Reins of Unity |
| Hoopa | Prison Bottle |
| Tornadus, Thundurus, Landorus or Enamorus | Reveal Glass, one for all four |
| Zygarde | Zygarde Cube |
| Genesect | all four Drives |
| Type: Null | all 17 Memories |
| Zacian, Zamazenta | Rusted Sword, Rusted Shield |
| Ogerpon | its three masks |

With **Distortion rifts per day** off there is no other way to get these. The Nectars, Furfrou's trims, the Adamant Crystal and the Lustrous
Globe don't need a rift:

The clerk in Floaroma Town's flower shop who trades Stickers for Berries sells the Nectars (300 each). The player's mother trims
Furfrou at home, free of charge, after her usual rest: only with a Furfrou in the party, and only once the player has met her in the
Super Contest Hall. With more than one Furfrou you choose it, also from a Box. A trim stays until it is changed; in X and Y it grew out
after five days. Neither person does this in the source games.

Keldeo is in its Resolute Form while it knows Secret Sword. Giratina changes with the Griseous Orb, as it always did here; there is
no Griseous Core. In battle nothing takes a form's item away from its Pokémon.

After the Hall of Fame, the Adamant Crystal and the Lustrous Globe lie at Spear Pillar, once each. A save that is already past that
point finds them too. Their names, texts and pictures come from your Scarlet/Violet dump, or from Legends Arceus when you give only
that one. Without either there are no crystals and no Origin Formes. Event flags 3990 to 3993 remember them; nothing else may use
these flags.

## The rebalance

The import writes the rebalance into the National Dex only. Luminescent without it, and the original games, stay as they are. None of it is
final: suggestions are welcome as an issue.

**Pokémon Luminescent has.** Every value Luminescent changed itself stays. A value it left at an older game's is replaced by the newest: stats one by
one (Legends: Z-A first, then Scarlet/Violet), types, abilities and level-up moves each as a whole. The aim is one consistent state:
Luminescent's design on top of the current games' values.

**Pokémon and forms it does not have** follow these rules:

| What | Rule | Why |
|---|---|---|
| Stats | A final evolution with an official total under 470 gains 0.7 × (470 − total), in steps of 5. Of that, 45 % go to its better attacking stat, 30 % to Speed, 10 % to HP, 7.5 % to each defence. A total of 400 becomes 450. | Luminescent helps weak final evolutions most and strong ones hardly at all. The formula was fitted to its changes. |
| Not changed | Pokémon that still evolve, legendaries, and those whose stats are their idea, such as Ditto, Shedinja, Wobbuffet or Wishiwashi | A buff would spoil the early game or what makes them special. |
| Abilities, second types | Picked by us per evolution family. Signature abilities stay, and a Mega's ability stays with the Mega. | Luminescent's choices follow a theme, not a formula. |
| Level-up moves | Up to five more from the Pokémon's own TMs: two strong attacks of its own type, two of other types, one move that raises its stats. | A useful move set without hunting for TMs. |

**Mega Evolutions** take the rebalanced Pokémon's stats plus what the official Mega adds. **Forms that only look different** follow their base form.

What the formula cannot do: Luminescent's stat changes are choices made one Pokémon at a time. The rule gets the amount about right, but not always
the place. That is where suggestions help most.

## Animation variants

Reimport with all the games you want to draw animations from. The native importer looks for additional takes even when Lustre keeps the original BDSP model. For example, a species can use its BDSP mesh, an extra idle from Violet and a distinct physical attack from Sword. The species filter also applies to animation variants.

The converter groups compatible clips by species, form and action. It compares joint movement across different rigs and frame rates, then keeps the better copy of repeated motions. Local files in `NatDex/Variants` store the tracks and source rest poses. The import report counts takes before the player checks them against the installed model.

Each Pokémon shuffles its original animation and distinct alternatives for the same action. Idle loops can change at a loop boundary. A new attack can pick a different take when it starts. Scripted move and transformation sequences retain their timing. The model viewer can also play complete gestures and alternate stances that have no equivalent BDSP action. When a sequence has a start, loop and finish, the viewer plays them together before choosing again. Battle and field idles use a smaller pool of suitable gestures. Isolated fragments stay out of the shuffle. Older installations keep their existing animations until you reimport.

A take is fitted to the model when it is loaded. BDSP splits joints that it stretches (`trWaist` moves the body, `Waist` below it only stretches): the movement goes to the upper one, so that the face stays on the body. Legends: Arceus and Legends: Z-A keep the clips of a flying Pokémon just above the origin; they are raised to the height of the model's own clips. The Pokédex page leaves out takes that leave the place of the model's idle for a quarter of their time or more. Some shapes show in some movements only (Starly's folded wings, Sandslash rolled up): a take shows and hides them as its own game does, and an unnamed take that does not tell is left out where the others differ.

## Scope

The importer validates normal and shiny battle models before adding their references. The normal Luminescent prefab supplies battle timing. Followers and roaming encounters reuse the imported rig on the existing field prefab. The importer adds walking and running loops where available. Older imports and models without movement clips use idle animation. Reimport to pick up new movement clips.

Files are named by species and form. Where the games keep a separate model for the female (Unfezant, Frillish, Jellicent, Pyroar and Hisuian Sneasel), hers are numbered 64 past the form: `668_0` is the male Pyroar and `668_64` the female (`SexLooks`). Whatever she has no file of is the male's. The sexes of Meowstic, Indeedee, Basculegion and Oinkologne are forms in the games themselves.

`NatDex/Lively` holds the everyday motions the option **Livelier Pokémon (Lustre)** plays: look, search, notice, glad, angry, inquiring, rest, sleep, eat, a hop over a ledge and a turn on the spot, and the standing, walking and running clips of a second stance (swimming, flying). Each comes whole from the newest supplied game that has it: Z-A, Scarlet and Violet, Legends Arceus, Sword and Shield, Let's Go, then the handhelds. BDSP's own Pokémon get them too, moved onto their skeletons; a motion that would lose a fifth of its movement there, sink into the ground or put a limb somewhere else is left out and the model's own clip is used. A species without a motion does without it. All seven games together add about 320 MB. Forms that share a model share the file.
 Support for an existing model or move does not imply that every corresponding story event, animation or battle effect has been ported.

## Other move sources

The importer keeps the additional source files separate under `NatDex/Moves`. A local run with all three games used about 968 MiB for these files.

- `Galar` holds Sword and Shield sequences for moves 743–826 and their particle banks and models. Each model keeps its referenced textures and vertex and fragment shader files. Motion configurations also bring along their referenced animation clips. These files stay in the local import. Reimport to pair the prop shaders with their animation and texture dependencies.
- `Hisui` holds Legends Arceus scripts for moves 827–850 and the particle files referenced by those scripts.
- `ZA` holds the Legends Z-A timeline pack for move 920, including its projectile, hit scene, motion clips and particle banks.

The importer also saves resolved Wwise play actions, sound definitions and media in each game's own `Audio` directory. Events with several direct play actions keep each layer separately. The report counts resolved events and sound layers independently.

`NatDex/Alpha` holds the two sounds of an Alpha Pokémon, its roar and its notice, from Legends Z-A, or the roar from Legends Arceus. Without them an Alpha only cries.

The import report counts available scripts and command records separately. Several scripts may belong to the same move. Reimport to compile the move shaders. The importer decodes the Wwise Vorbis sounds of Sword and Shield, Legends Arceus, the Alpha Pokémon and Terastal itself (`WwiseVorbis.cs`, on every platform). A sound that cannot be decoded is named with its bank file, and a move that needs it keeps its previous presentation.

Battle playback reads original scripts directly.

- The Sword and Shield importer handles 63 ordinary move IDs and 19 Max Move IDs. These totals describe script coverage. They do not count verified battles. Reimport from an updated dump with both DLC areas to include all the expansion moves. Body Press and Life Dew keep their BDSP presentations. The Max scripts use the original `eg` files and require a battle mode that calls the move. Importing them does not enable Dynamax.
- When a Galar script or a required sound, particle file or shader bundle is absent, the player tries a matching imported Scarlet or Violet timeline. An updated Scarlet or Violet dump supplies 56 matching ordinary move IDs, including all 30 Sword and Shield expansion moves. The importer keeps both copies so players can change their available games. Each Dragon Darts strike and Meteor Beam’s release have their own timelines.
  An older Scarlet or Violet dump can still provide compatible Galar animations when its move table is incomplete.
  Moves 753–755, 779, 792, 794 and 795 require Sword or Shield for their original presentation.
- Octolock, Drum Beating, Steel Roller, Stuff Cheeks, Coaching and Jungle Healing use imported models. Coaching requires an active partner in a double battle. The importer translates each prop’s vertex and fragment shaders and preserves bone animation, visibility, material parameters and timing. An incomplete prop import can use a matching Scarlet or Violet timeline if one exists.
- Max Lightning, Max Phantasm, Max Rockfall and Max Overgrowth have prop bindings. Their framing and scale still need testing with Dynamax.
- Legends Arceus provides all 24 presentations for IDs 827–850. The player distinguishes an effect's creation, emission, stop and removal frames. Reimport Legends Arceus to add the step out, loop and recovery clips. These clips stay together during an attack and are excluded from random idle selection.
- Mega Zygarde uses the Legends Z-A Nihil Light presentation for Core Enforcer. This changes presentation only. The charge sound uses the default settings when every branch of a sound switch uses the same recording.

The two Legends games use Lustre battle views. A script in the import report alone does not guarantee playback. Some conditional and multi-hit scripts, pose variants, camera shake and screen filters still need work. For moves 827–850 the player tries the Legends Arceus script first. If its script, shader bundle, a referenced particle bank or a required decoded sound is missing, it tries the local Scarlet or Violet timeline.

With Scarlet or Violet's move table, the importer uses its battle data regardless of which animation plays. Without that table, moves 827–850 stay off, and so does each later move that the copy lacks. Legends Arceus is not turn-based, so its move numbers and level-up entries are not used; it supplies only presentations.

## Scarlet and Violet move resources

**Raids at rifts (Lustre)** shows the shield, the cheers, the boss's actions and the end of a raid as Scarlet and Violet do. Update National Dex with either game to add
these scenes. Raids need them: until all ten are there, the option stays off and cannot be switched on. The rifts themselves need nothing from Scarlet or Violet.

For the full Terastal faint sequence, update National Dex with Scarlet or Violet and keep the game’s audio
folder beside its archives. The importer reads each form’s collapse clips together so an airborne start
cannot lead into a ground loop from a different stance. Full playback uses the trainer’s hand attachment,
the matching ball model and the return effects. Reimport to add the jewel particles, camera effects and
the transition from the trainer’s return gesture to the waiting pose. Older imports with the return clip
play it to the end before control returns to the battle. If a matching ball is unavailable, including Park Ball,
the battle uses the base game’s recall. The ball sound comes from Scarlet and Violet’s own sound bank.

Reimport with an updated Scarlet or Violet dump to prepare the presentation data for moves 827 through 919. Keep the original audio folder alongside the archive. The importer reads skill events from the Wwise bank and resolves their embedded and streamed sounds. It reports missing skill audio if the bank is absent.

The player stores move timelines, camera and animation commands, scene bindings, particle banks, compiled shader bundles and sound events under `NatDex/Moves`. A full Violet run used about 680 MiB for these files. A species filter still prepares the full set of moves.

Reimport with the updated shader converter to regenerate move bundles. Previously converted bundles do not contain the new checks for invalid vertex positions. The player checks mesh indices and vertex channels before drawing. An incompatible layout leaves the move with its existing presentation.

Playback can select local timelines for all 93 move IDs. Single battles cover 92. Dragon Cheer uses its partner track in doubles.
Matcha Gotcha checks which opponents took damage before playing their reactions. With Commander active,
Order Up selects the sequence for the Tatsugiri inside Dondozo. The move has its own model, materials
and eye animation for each of the three forms. Scarlet and Violet supply one color scheme per form for
this move, even when the partner is shiny. Older imports can use the partner’s battle materials until you
update the National Dex. Updating also fixes the move category so the ally boost can run.

Tera Blast selects the scene for the attacker's active Tera type and falls back to Normal when none is active. Fickle Beam follows the damage roll, and Malignant Chain uses the original link animation and visibility tracks. Some poses, impact effects and camera positions still need in-game verification.

Reimport Hard Press and Shed Tail to generate their model shaders. Hard Press's metal plates reflect the battle arena itself, as Scarlet / Violet lights them with the area's own reflection probe: the first time a battle needs it, Lustre renders the arena (without the Pokémon, trainers, particles or the move) into a small cube, a few faces a frame over the frames the move spends loading anyway, and lights the plates with it and with the arena's sun. The Terastal crystal and the Tera Orb take the same probe. One capture serves the whole battle until the arena's light changes. Brilliant Diamond / Shining Pearl arenas have no reflection probe of their own; the capture point (midway between the battlers for a move, the Terastallizing Pokémon for its crystal and orb) is a Lustre choice. Its forward pass runs without the source game’s shadow atlas. Shed Tail spends half the user’s maximum HP rounded up, checks for a healing berry, and makes a substitute with one quarter of the user’s maximum HP rounded down on the user itself, with its animation and Scarlet and Violet’s own line (imported from your dump, all languages; without it the game shows the Substitute line). The user then leaves through Baton Pass’s entry, which hands over the substitute alone: stat changes and conditions stay behind and are cleared. The move fails if the user cannot pay the cost and survive, already has a substitute, has no eligible teammate, or is paired by Commander.

In single battles, Headlong Rush, Mighty Cleave, Blood Moon, Aqua Step, Psyblade, Electro Shot, Psyshield Bash, Stone Axe, Springtide Storm, Raging Fury, Esper Wing, Sandsear Storm, Order Up, Ice Spinner, Torch Song, Raging Bull, Rage Fist, Bitter Blade, Comeuppance, Matcha Gotcha, Burning Bulwark, Aqua Cutter, Dire Claw, Power Shift, Barb Barrage, Shelter, Triple Arrows, Infernal Parade, Ceaseless Edge, Bleakwind Storm, Wildbolt Storm, Victory Dance, Fillet Away, Kowtow Cleave, Ruination, Armor Cannon, Axe Kick, Lumina Crash, Jet Punch, Spicy Extract, Population Bomb, Salt Cure, Doodle, Make It Rain, Snowscape, Trailblaze, Chilling Water, Syrup Bomb and Psychic Noise read local Scarlet or Violet timelines, particle banks, shaders and sound events. Population Bomb selects a separate timeline for each hit confirmed by the battle. Electro Shot selects its charge and firing tracks separately. Blood Moon anchors the beam to the orb. During an impact pause, the affected imported model holds its pose while the camera, particles and sound keep playing. Aqua Cutter leaves the battle camera active. Dire Claw uses the target’s effect attachment for its close-up. Imported battlers use the corresponding Scarlet or Violet attack and damage clips when available. The move importer keeps both physical attacks and a separate ranged attack. Sustained attacks such as Blood Moon play their own opening, repeat the loop until the timeline releases it, then play the closing motion. Other battlers retain their existing motion clips. Rerun conversion to generate the move shaders, attachment points and motion files.

Scarlet / Violet move timelines can name attachment points a Brilliant Diamond / Shining Pearl model does not have. Such a point uses the model's own effect point of the same name (the second ranged-attack point is its second shoot point), otherwise the first point of the same kind. Left and right hands and feet stay separate. A cue that names the battler itself follows that battler. A point no model has but which is one letter away from a real one, such as `eff_centor01` in one camera cue, uses the real point (a Lustre fit; how Scarlet / Violet resolves such a name is not known). The log names any point still missing. Fickle Beam now plays on Brilliant Diamond / Shining Pearl models, and Gigaton Hammer's camera shake now plays. A point that only the timeline places (moved onto a battler, then aimed at by other cues, as in Hydrapple's Fickle Beam) is made as an empty marker for the move.

A move's rim light (RimBlend) is composited as in Scarlet / Violet's light pass: the lit body keeps the rest of its own light, and the rim colour times its intensity is mixed in by the rim weight, so a strong rim brightens toward a pale wash instead of painting the edges a flat colour. The rim fades toward the underside by the rim decay of Paldea's open-world light (the same in every open-world area); a layer from before output version 5 has no such value, so its rims stay even until it is updated (by itself from the remembered dump folders, or by importing it again).

Imported models are in metres and are drawn at scale 1, as Luminescent draws its own. The import measures each model in its battle idle and fills four size values from it: `BattleAjustHeight` (effects and camera offsets around the battler) and `ContestSize` with the classes Luminescent's own rows use, `BodySize` (the distance a walking partner keeps) from half the length, and the factor of the Pokédex size comparison, which draws anything taller than 1.9 m at 1.9 m and the player smaller by the same factor. Luminescent's finished rows for forms of older species keep their values. Mega forms use their real size on the field; the transformation scene keeps Legends Z-A's sizes for its shots. Height and weight come from Legends Z-A, Scarlet/Violet or Sword/Shield, in that order, and Scarlet/Violet's Pokédex lines replace Luminescent's filler for No. 906 to 1010. Nothing is made smaller to fit the battle stage. While a battler of at least 2.9 m height or 5.5 m length is cut off or fills the picture in one of the game's own battle shots, the camera steps back along its view, then widens its lens; a shot that looks up turns to keep its aim (option `battle.stepback`, on by default). Floor reflections and Primal weather follow the stepped view; photo mode keeps the camera to itself. Transformations, crowns and Order Up with a Tatsugiri keep their composed shots. Contests and the sticker preview have a fixed frame, so Dondozo keeps its fitted 3.5 m there.

Reimport to supply per-form battle sizes and repair missing host prefabs for imported forms such as Enamorus and Paldean Tauros.  Camera cuts keep the attacker and hit targets visible unless a move explicitly hides them. This applies to Dondozo during Order Up and Archaludon during Electro Shot. In doubles, a move can hide the other battlers and additional trainers. The camera and particle tracks switch sides when an opponent attacks. Finizen and Zero Form Palafin keep their swimming motion above the solid battlefield.

Fillet Away and Victory Dance rotate around their authored pivots. Victory Dance currently uses linear timing for its spin. Kowtow Cleave keeps its camera distance within the timeline’s minimum and maximum values. Ruination can reuse an effect name on the defender while the first instance fades on the attacker.

Scarlet and Violet particles can bounce or disappear on contact with a local or world floor. The emitter controls the height, rebound, speed loss and bounce count. The player also applies timed velocity changes, displacement curves and attraction fields. Random scatter uses a separate visual random stream, so individual particles can land in different places on each platform.

Playback is partial. Some highlights are overbright and some procedural trails still lack layers. The battle uses the existing Luminescent sequence when the target arrangement is unsupported or the required resources are unavailable.
