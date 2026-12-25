# The committed port (tools/editlayer/ported)

The edit layer's ported changes to game methods, as the build reads them: the result of porting uDPR's and this project's
edits once (2026-12-11), now our own source. The build reads no uDPR or game source and needs no uDPR checkout. Every file holds our own statements, or uDPR's (MIT, pkdec), at the place a game method
was changed. No game method body is here.

| | |
|---|---|
| `hooks/src/<stem>.cs` + `hooks/descriptors/<stem>.tsv` | one hook file per changed game method: the statements uDPR / this project put in, and where they attach (`replace`, `entry_skip`, `exit`, ...) |
| `hooks/ported.tsv` | which game method each hook file covers (the inline-lift targets derive from it) |
| `hooks/moved_members.tsv`, `hooks/rejected.tsv` | members moved to another type; edits the porter could not turn into hooks (reviewed) |
| `added/src/added_<Type>_<n>.cs` + `added/descriptors/` | members uDPR / this project added to game types |
| `held_out.tsv` | what was removed because it repeated game code, until a clean-room version exists |
| `reviewed_overlap.tsv` | files that share some code with the game (single calls, enum lists), reviewed as our own |

## Rules
- **No game code.** A changed method's file holds only the change: an exit hook takes the original's value (`__value`) instead of
  restating the original's expression; a member that would be an edited copy of a game method goes to `held_out.tsv` and the
  clean-room protocol (`docs/cleanroom/PROTOCOL.md`) - its clean version comes back as an `added(clean)` row in
  `../cleanroom/cleanroom_shipped.tsv`, then its `held_out.tsv` row is deleted.
- **Check before every commit** that touches this folder, with a private reference of the game's code (your own dump's generated
  code, decompiled to one line per statement: `--game-lines`, or a folder of C# per type: `--game-view`):

      python3 tools/editlayer/port_check.py --metadata <your dump's global-metadata.dat> --game-lines <private game lines tsv>

  It fails on any file here or in `../manual` sharing more code with its type's game code than `reviewed_overlap.tsv` allows,
  and on any game text in the edit layer's code: a literal found in the game's string literal table is written as
  `global::PcPlatform.PcGameText.Lit(<index>)` (`../gametext/literals.py --fix` converts them).
- **Clean-room rows win.** A key that a clean-room row (`replace(clean)` / `remove(clean)`) or `../closed_edits.tsv` takes over
  drops its hook files here at build time; nothing in this folder needs editing for that.
- A held-out member breaks the build of the code that calls it until its clean version lands.
