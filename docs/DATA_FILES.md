# Lustre's data files

Everything Lustre makes from a game lies in one file per game or import, in `data/`:

| File | What is in it | Made by |
|---|---|---|
| `Brilliant Diamond.lustre` (or `Shining Pearl.lustre`) | the prepared game: bundles, sounds, movies, the generated code, and under `source/` the two files that code is made from (not in a file for a phone, nor in one made for a Mac on another computer) | the first start, `--prepare` |
| the other edition's name | its movies; everything else is the same data | adding the other edition |
| `Luminescent Platinum.lustre` | the game mod; under `originals/` the 20 files of it that the National Dex import reads unconverted (`LumiOriginals.cs`), which the game never opens | the Mods page, `--mod` |
| `National Dex.lustre` | the National Dex import | its page, `--natdex-*` |

Deleting a file removes what it holds. A game's file can be used on another computer with the same system: put it into `data/`, or choose it on
the first start ("I have a prepared file..."), which moves it into `data/` or leaves it where it is. Lustre checks that it was made for
this system and by this version (its facts, and the game's code in it), then puts the code in place and starts; the game's dump is not needed. Other mods stay ordinary folders in `mods/`, laid out
like the inside of a data file.

A **phone** gets everything as such files from a computer: also each mod and character pack (`<title>.lustre`, kind `mod`) and the music of each game (`Music of <game>.lustre`,
kind `music`; the phone unpacks it into its music folder and deletes the file). `PcPreparedFile` looks at the facts, not at the name, reads every byte of it first (of the
game's own big file only the index) and puts each where it belongs; `PcFits` compares the platform and the texture formats a mod's `mod.json` names with this device, for mods in every form and on every system. The computer's list is
`PcPhoneThings`, the run `PcPhoneRun` (`--prepare --for <system> --data <folder> --for-list <file>`).

A game's file that is damaged in itself (cut off by a copy that broke off, or with a list of contents that cannot be read) is made again: the
first page says so, and after "Convert and play" has found the player's dump usable the file is called `Brilliant Diamond.damaged` until the new
one is whole; then it is deleted. A file that cannot be opened just now, or that a newer Lustre made, is left as it is.

A bundle that is missing or damaged in a file that is whole otherwise stops the running game with a page that says so (`PcBrokenGame`; a mod's bundle, or one the
game's catalog does not name, does not). "Make it again" writes the note `Brilliant Diamond.repair` beside the file; the next start asks for the player's copy. Before anything is changed,
`PackMend` compares every entry with its checksum, those of the small file beside it too (the page says "Checking your prepared game...", and it can be stopped). What
fails, what the note names and what is missing is taken out and made again, the rest stays; the game's code counts as one piece. A
sound or a movie is the player's own file: its bytes go back into the same place (nothing new would find room in the first 4 GB, where Wwise reads). What the small file brought goes into the big one,
which is the newer of the two afterwards. If more than a third is damaged, by size or by number, and there is room for a second game, it is made from the start like a file that is
damaged in itself. If nothing is wrong (the disk did not give a file once), the page says so and nothing is changed. A prepared game that lacks bundles the
catalog names is completed the same way when the player's copy is chosen for an update.

What brings this page, and what does not: an ordinary start checks the file's list of contents, not the 8 GB behind it. While the game runs, a bundle is compared with its
checksum only when the engine cannot open it at all (its header or its list of blocks is damaged). Damage further inside, in the data of a texture for example, opens all the
same: the engine writes a line like "unable to read texture data" into the log, the picture is wrong or missing, and no page comes. "Make it again" finds it, but only once
something else brought the page up; `tools/data_files.py verify <file>` finds it at any time.

## Is the player's copy whole?

Before anything is made, `GameFiles` looks for every file the game needs, and a copy that lacks some is refused with their number (the first names are in the log). What
belongs to a whole copy comes from the game's own data: the bundles from the records of its catalog (`StreamingAssets/AssetAssistant/Dpr.bin`), the sound banks from
`Wwise_IDs.h`, the streamed sounds from the banks. Nothing in the data lists the movies and the four files next to `StreamingAssets`: their names are in the code. That makes
17,603 files. A file that the list of its folder lacks is asked for by its name first (a program that shows a Linux disk on Windows left thousands out): if it opens, it is used.
A `.nup` file, and a folder chosen with a phone's chooser, have one list only: what is not in it is missing.

The game's lists also name files that no copy has, because the game never loads them (compared with whole copies of both games, v1.3.0):

- 9 of the catalog's 13,660 bundles, the makers' tools. The rule: a name that begins with `debug/` or ends in `viewer`. They are `assetviewer/viewer`, `debug/networktest`,
  `debug/scenes/debug_battle_boot`, `debug_contest_boot`, `debug_digfossil_boot` and `debug_gms_boot`, `scenes/messageviewer`, `debug/battle/battle_view_text_ui` and
  `debug/gms_testdatas`.
- 141 of the 837 sound banks. The rule: sounds of battles this game does not have (names that begin with `EG` or `ET0`, or end in `_G` or `_G_FC`, and `EE326`), and of moves
  without a sound of their own here (`EW` and the move's number: `GameFiles.NoMoves`).

A file is larger than 4 GB, so the disk cannot be FAT32 (exFAT and NTFS are fine): Lustre says so before it begins, and also when there is too
little room. A `data/` folder of an early test version, with loose files, is neither used nor changed; Lustre says that too.

There is one format, one reader and no second mode with loose files.

## The small file

A phone gets its game file from another computer, and a Mac can. What changes from one version of Lustre to the next is little: the game's code, the
shaders, a few bundles the converter makes differently. So a new version for them comes with a small file, `Brilliant Diamond update.lustre`
(some 70 MB), which lies beside the big one (5.5 GB and more). The big one stays and is never written to.

- When Lustre opens the big file, it lays the small one over it (`PackUpdate.cs`): entries and facts of the small file win, and everything that
  reads prepared data sees one game. Wwise reads the big file itself, so a small file never has sounds; when a sound changes, the whole file is needed.
- The two must belong together. The fact `base` of the small file is a checksum over the path, length and checksum of everything the big file
  has, except what the small one brings (its entries) or drops (`without`). Another big file is refused: nothing is laid over it, and the first page says that
  a newer big one is needed.
- The big file counts alone when it was made later than the small one (`converted`), so a whole new file also works beside an old small one.
- The first page takes both in any order, one after the other, says which one is missing, and checks every byte of the small one first. A small
  file that lies beside the big one chosen comes along. The small file takes the place of an older one in one step (`InPlace.cs`).

`--prepare --for mac | ios | android --data <folder>` writes it itself, beside the big one (`PackUpdate.Make`), and so does the menu: Options,
Prepare for a phone. The first run writes both files and notes in `<folder>/.locks/<game>.entries` what the big one holds, for that is what the
device gets. A later run brings both up to date there, and its small file has everything that differs from that note: the device needs only the
small one, however many versions it left out. When a sound differs, or more than a quarter of the game, it says that both have to be copied and
notes the new one.

Mods and the National Dex get a small file in the same way (`<title> update.lustre`, with the facts `for` = `mod` and the mod's `id`). It holds only what differs. When the
big one has not changed much since the phone got it, that is under 1 MB.

By hand a game's is made with `tools/data_files.py split <new whole file> <small file> <older whole file> ...`: it takes the code, the bundles with shaders,
`Lustre/resources.bundle` and all that differs from the older files, so that it fits each of them. Of an older file its list is enough
(`data_files.py sums`, about 2 MB): keep that of every game file that was handed out.

## In code

`PcConvert.PackFile` (`Assets/Scripts/_Ours/Player/Converter/PackFile.cs`) reads and writes one data file.
`PcConvert.PackFiles` and `PcConvert.PackFolders` have the methods of `System.IO.File` and `Directory` and take paths *through* a
data file as if it were a folder: `data/Brilliant Diamond.lustre/AssetAssistant/Dpr/shaders`. Code that reads or writes prepared
data starts with

```csharp
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;
```

For real files they do what `System.IO` does. They have what the player needs, not everything: of `File` `Exists`, `OpenRead`, `OpenText`,
`Create`, `CreateText`, `Copy`, `Move`, `Delete`, `GetLastWriteTimeUtc`, `AppendAllText`, `ReadLines` and `Read`/`Write` with `AllBytes`,
`AllText`, `AllLines`; of `Directory` `Exists`, `GetFiles`, `EnumerateFiles`, `GetDirectories`, `CreateDirectory`, `Move`, `Delete`. Other calls
(`File.Open`, say) do not compile and have to be written with these. The rest:

- Bundles: `PcPlatform.PcBundles.Load(path)` / `LoadAsync(path)`. Unity opens the bundle where it lies in the file.
- What takes nothing but a real file (Unity's video player, a DLL): `PackFiles.OnDisk(path, folder)` gives a copy in `cache/`.
- Writing: `PackFiles.MountForWriting(file)`, then write as usual, then `PackFiles.Mount(file).Commit()`; `PackFiles.Close(file)` ends
  it. Readers see nothing of it before the commit. But leaving the commit out takes nothing back: what was put completely is taken over by the
  next one who opens the file for writing, so that a preparation that was stopped goes on where it was. Removals and facts do need the commit.
  One program writes a file at a time (`<file>.lock`).
- Going on later: a long import puts its work into steps (`ImportSteps.Do`). After a step's files comes an entry `.steps/<name>` with their checksums. The next run keeps what
  such marks name, removes the rest and passes over those steps. The marks are gone from the finished file.
- The places are in `PcConvert.DataPlaces` (set by `PcPaths.SetPlaces`).

## Facts

Each file carries named texts. The common ones:

| Fact | Meaning |
|---|---|
| `kind` | `game`, `edition` (the other edition's movies), `mod`, `music` (one game's, for a phone) or `update` (the small file of a game or mod) |
| `id` | the mod's or the music's id |
| `for` | a small file: the kind of the big one, when that is not a game |
| `title` | the name shown |
| `ready` | `1` once everything is in it. Without it the file is one still being made, and is not loaded |
| `source` | format, platform and texture formats the data was made for: a difference means making it again |
| `release` | the game's file: the release number of the newest Lustre that worked on it. One that is higher than its own tells an older Lustre to leave the file alone |
| `shaders` | the shader converter that made its shaders: a difference means making the bundles in `shader bundles` again |
| `shader bundles` | the bundles with shaders, one per line |
| `sound room` | the start of the file is kept for sounds up to this offset |
| `import from`, `settled` | an unfinished National Dex: what it is made from; it is whole and only has to be installed (nothing put after that commit is taken over) |
| `home colours`, `clip blobs`, `resources` | versions of the parts that can be brought up to date on their own |

The same mod made by two people need not be the same file byte by byte: `Lustre/mod.json` has the time, and the numbers Unity tells GPU programs apart by depend on
what the user folder converted before (`cache/shader numbers.bin`). Nothing compares files between players: a session compares the mods' ids and versions, and a small file only has to fit
the big one of the same computer.

## For tests and development

`tools/data_files.py` lists, reads, replaces, removes and checks entries, sets facts, and turns a folder into a data file and back.
It is separate code for the same format (`tools/tests/test_data_files.py` holds the two against each other).

## A file that is open is not touched

Unity and Wwise keep the files they read from open, and on Windows nobody can write, replace, rename or delete such a file then. (Unity shares
it for reading only; when it finds somebody writing already it opens it another way. So it depends on who is first, and one good run proves
nothing.) Two rules follow:

- While a preparation is due, nothing is opened in the data file that will be written (`PcResources.PreparationDue`).
- An import again and a deleted mod do not touch the old file while the game runs (`InPlace.cs`). The finished file gets a name beside it,
  `National Dex.next.lustre` (`.next2` and so on for one more), and is the installed one from then on. A deleted mod leaves
  `.National Dex.lustre.gone`, a small file with the number up to which its files count as deleted. The next start makes one file of it again,
  before anything is opened and only when no other window uses the folder (`DataUse`). When nobody has the old file open, that happens at once.

The locks of the data folder (a preparation or an import running, windows that use it) lie in `data/.locks/`, so that two copies of Lustre with
one data folder (`--data`) meet there. The files stay, empty; a lock ends with the program that holds it.

What a mod is used for and its place among the others, changed on the Mods page, stand in `settings.ini` (`mods_changed`).

**`LUSTRE_WINDOWS_FILES=1`** makes Linux and macOS as strict: writing, replacing or deleting a data file that Unity or Wwise has open fails with
the same error. Use it in every test run.

`--loose <folder>` lays loose files over the data files for one run: `<folder>/Brilliant Diamond.lustre/AssetAssistant/...` wins over
the entry with that path (the folder has the data file's whole name). Sounds as well: they are then packed together in `cache/`.

## The format

All numbers are little-endian; every offset is counted from the start of the file, in 64 bits.

| Where | What |
|---|---|
| 0 | a Wwise file package table (`AKPK`), so that Wwise reads the sounds in place; at most 256 KB |
| 256 KB, 260 KB | two header slots of 4 KB |
| 264 KB on | entries, each after its label; indexes among them |

**Header slot** (112 bytes): `LUSTRE1\0`, version i32 = 1, 0 i32, sequence i64, index offset i64, index length i64, SHA-256 of the index,
end of the used part i64, SHA-256 of the 80 bytes before. The slot with the higher sequence number counts. A commit writes the data, then
the new index, makes both reach the disk, and then writes the older slot: before that moment the old state counts, after it the new one.

A later form of the container keeps the place of the two slots, their first eight bytes and the version after them. An older Lustre knows by these alone
that the file is a newer one's, leaves it as it is and says so.

**Index**: `LIDX`, version i32 = 1, number of facts i32, number of entries i32; the facts as pairs of texts, sorted; then for each entry its
path, offset i64, length i64, the first 16 bytes of its SHA-256, and its time (.NET ticks, UTC). Texts are UTF-8 after their length as a
7-bit-encoded integer. Paths use `/`, keep their case and are found in any case.

**Label** (64 bytes before an entry, and before an index): `LABL` or `LIDX`, path length i32, data offset i64, data length i64, the 16 bytes of the
hash, the sequence number of the commit before it i64, its own number since that commit i64 (from 1 on), the first 8 bytes of the SHA-256 of
all that and the path; the path follows.

**After a stop.** What was written after the last commit lies in rows without gaps, label after label: one row from the start of each free
place, one from the end of the used part. The next writer walks them, takes labels with the current sequence number, checks each entry, and
keeps those up to the first number that is missing or not whole. So an entry that is kept is preceded by everything written before it,
whether the program was killed or the power went and the disk had written some blocks and not others. Then it commits. Facts, removals and
new names are not in the labels: they count from a commit on, and a commit lets entries that are being written finish first.

**Places**: bundles begin at a multiple of 4,096 bytes (at 16, opening them took twice as long), sounds at a multiple of 64, everything
else at 16. Wwise computes positions in 32 bits: every sound lies in the first 4 GB, so the sounds go in first, and a writer refuses one
that would not. An import whose sounds come last keeps room for them at the start (`KeepRoomForSounds`; the fact `sound room` says up to
where). An entry that becomes a sound by a new path is written again when it does not lie where Wwise can read it.

**Space**: what an update replaces is free after the commit. New data goes into free places first, and free space at the end goes back to the
disk.
