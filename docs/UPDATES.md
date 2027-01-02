# Updates: what a player keeps

From the first release on, an update of Lustre or of a mod takes along everything a player has, and going back a version damages nothing.
Three rules follow for every change:

1. **Something newer than this version knows is left as it is.** It is not deleted, not written over and not started anew. The player reads "made by a
   newer version of Lustre, please update".
2. **What is not known is kept.** A line, a setting or a part of a file that a newer version added is written back when the file is written.
3. **Nothing is found by a name that can change.** Saves hang on the game's id, not on a title.

## What there is

| What | Where | Its number | A newer Lustre with an older one | An older Lustre with a newer one |
|---|---|---|---|---|
| Form of the folder | `saves/Lustre.ini` | `layout` 1 | steps, one number at a time (below) | does not start: update. Nothing is touched, except that the launcher writes its own line, the window's size, into `settings.ini` as after every run |
| Which save folder is whose | `saves/Lustre.ini`, `folder.<game id>` | - | found by the id, whatever the title is now; two that fit: the player is asked | the same; lines it does not know stay |
| Save and backup save | `saves/<game>/SaveData.bin`, `Backup.bin` | the game's own | as it is; the form does not change | the same |
| Per-form Pokédex, steps, rifts | `<save>.dexex` | format 2 (and `DXEX` 1) | reads 1 and up | newer format: that save is not started. New parts are kept |
| Nuzlocke run | `<save>.nuzlocke` | `NZLK` 1 | reads 1 and up | newer version: that save is not started. New lines are kept |
| Fused Pokémon | in the save (DEVELOPMENT.md) | 1 | reads 1 and up | kept; fusing and separating are refused |
| A Pokémon's Tera type | in its record (DEVELOPMENT.md) | 1 | reads 1 and up; nothing stored: one of its own types | kept; one of its own types counts, and it cannot be changed |
| Randomizer | `saves/<game>/randomizer.txt` | none, `key=value` | a missing key has its default | unknown keys are kept |
| Backups, earlier saves, exported saves | `saves/<game>/backups`, `earlier saves`, `saves/exported` | those of the saves in them | as they are | a newer one is not imported |
| Settings, key bindings, the window (engine prefs), remembered dump folders | `settings.ini` | none, `key=value` | a missing key has its default | unknown lines are kept |
| Prepared game, game mods, National Dex | `data/*.lustre` | container 1, `format`, `release`; `mod.json` `format` 1; the National Dex's `output` | brought up to date; the National Dex again from the remembered dumps, or the player is asked | not used and not touched: update |
| Other mods | `mods/<title>/` | `mod.json` `format` 1 | as they are; if the format had to change: import again, and a page says so | not used, and a page says so |
| Where each mod was imported from | `settings.ini`, `mod_source_<id>` | - | for a version that has to import a mod again | kept |
| Character choices | `settings.ini`, `outfits_<game>` | - | by the id of the character pack | the same |
| Player identity | `saves/Multiplayer/identity.key` | `udpr-identity-v1` | reads v1 | no online play: update. No new player is made |
| Friends, blocked players | `saves/Multiplayer/known_players.txt` | none, one line each | as they are | unknown words and lines are kept |
| Host settings and profiles | `saves/Multiplayer/profiles.txt` | none, `name=value` | as they are | unknown settings and lines are kept |
| Saved sessions, remembered passwords | `saves/Multiplayer/sessions.txt` | `version` 1 | reads 1 and up | not used and not touched, and the player is told to update; unknown words and lines are kept |
| Unfinished trade | `saves/Multiplayer/trade.journal`, `.2` ... | 1 | settled at the next chance | kept, and the player is told to update |
| Wonder cards, screenshots | `gifts/`, `screenshots/` | the game's form, PNG | as they are | the same |

`cache/` and `logs/` hold nothing that is missed.

The answer to "which save is this game's?" is kept in `saves/Lustre.ini`. Whoever chose the wrong one deletes the lines `folder.<game id>` and
`not.<game id>` there; nothing was moved.

Between two players: versions with another `MpProtocol.Version` cannot play together. Both say "another version" (the list of sessions, joining by
code); of a message with another version only its number is read.

**Known weakness:** in Luminescent saves the 16 bytes that pair a `.dexex` with its save are always the same. If somebody swaps `SaveData.bin` by hand
and leaves the `.dexex`, the record of the other save is used. The menu's import, restore and delete move the files together. A checksum of the save
in a new part of the `.dexex` could settle it.

## Changing something

- **A new setting, line or key:** nothing else to do. Older versions keep it.
- **A new part in the `.dexex`:** a mark of its own, a version, a length, then the content (`ZukanFormEx`). Older versions keep it. A change to what is
  there: raise `Format`.
- **A new kind of line in the `.nuzlocke`:** a new first word. A change to a line that is there: raise `Version`.
- **A place or a file changes its form:** raise `PcFolder.Layout` and add a `Step` from the number before. It names what it changes (that is copied to
  `saves/` first), works on the folder it is given, and leaves alone what already has its new form. It is done whole or not at all; the copy stays as
  `saves/before layout <n>`. Data files are too big for that: they have numbers of their own.
- **Item, form, move and zone numbers** that Lustre adds are in people's saves. A number that was released keeps its meaning.
- **Mods that are played as games** have a fixed id and title in `ModImport` (`Known`, `Overhauls`). A new version of the mod gets the same id.
- **A file of Luminescent that the National Dex import reads newly:** add it to `LumiOriginals.Bundles`. Luminescent imports from before lack it, so
  their folder is used or asked for until the mod is imported again.
- **The game's code changes** (every version): nothing to do. It is made again from the two files that `PcPrepare.Keep` puts into the prepared game
  (`source/main`, `source/global-metadata.dat`), without a question.
- **Converted game data changes** (`PcData.Format`, the shader converter's identity, `PcPrepare.HomeVersion`): this needs the player's copy of the
  game, which many no longer have. So only when it is worth it, and the page has to say what gets better (`PcPrepare.Improves` for what the player
  can do without).
- **An import gets better:** raise `NatDexImport.OutputVersion` with a line in `OutputChanges`, or the game's number in `MusicSources.readers` with
  what is better. The start menu's **Updates** page shows these words, so they are written for players.
- **Every release:** raise `PcFolder.Release`, set the version in `native/windows_launcher/VERSION` (and run `build.sh` there), and tag the released
  commit `release-<version>`, such as `release-1.1.0`. `release.py` refuses a number that is out.
  A fix that changes nothing in the folder or the data (1.0.1 and 1.0.2 of Lustre 1) keeps the number: `release.py --fixes 1`, tag `release-1.0.1`.

`tools/tests/test_updates.py` opens a folder as the first release leaves it (`first_release.json`, made-up content). That file is never changed after
the release: it is what people have. It also checks every line of the table that does not need the game itself.
