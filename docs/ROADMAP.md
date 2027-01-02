# Roadmap

What is being built, what comes later, and what is already in Lustre. The plans are goals, not promises: there are no dates, and the order can
change. Last updated on January 2, 2027.

| | |
|---|---|
| [In progress: iPhone](#in-progress-iphone) | the iPhone and iPad version, and more testing on Android |
| [Planned](#planned) | what comes later |
| [Added](#added) | what the versions so far brought |

**Anyone who wants to work on something here is very welcome.** Open an issue first and say what you have in mind, so that two people don't
do the same work; [CONTRIBUTING.md](../CONTRIBUTING.md) has the rules for pull requests.

Two rules hold for everything: a new feature is an option, with the original game's behaviour as the default, and no game files or game
code go into the repository. Everything from other games comes from the player's own copies.

## In progress: iPhone

The Android app is out since 1.2.0 and needs more testing on more phones. The iPhone and iPad version is being tested and is not released yet.
**Prepare for a phone** in the options makes the files for both.

To work on them: [PORTING_ANDROID.md](PORTING_ANDROID.md) and [PORTING_IOS.md](PORTING_IOS.md) say how they are built and what has not been tried yet, and
[HybridCLR-Lustre](https://github.com/Lustre-BDSP/HybridCLR-Lustre) holds the part that runs the game's code there. On Android the game was played on one real device so far, an AYN Thor; on an iPhone not yet.

## Planned

### Make Mega Evolution, Z-Moves and Terastallization part of the game

They work in battle today, but as a proof of concept: the game is not balanced for them, and most of their items are simply in the Bag. You don't
have to be a programmer to help here: a good list of who should have what, and where, is half the work.

- **Places for the items:** where to find each Mega Stone, the Red and Blue Orb, the Z-Crystals and the Z-Power Ring, at a point in the story that
  fits. For now the National Dex puts them all in the Bag.
- **Trainers that use them:** there is a switch for each now, off by default, and Lustre picks what fits a team by rule. A hand-made choice for
  each important battle would be better, and an opponent AI that waits for the right moment.
- **Balance:** levels, teams and rewards with these features in mind.
- **Terastallization:** the Tera Orb and its recharging, and your own Double Battles and link battles.
- The status effects some Z-Moves still lack.

### The rebalance of the National Dex

- The later Pokémon got [their balance](NATIONAL_DEX.md#the-rebalance) mostly by rule, all at once, and it is not final. **What is missing is
  play:** which Pokémon are too strong, too weak or dull? Say so in an issue, with what you would change and why.
- A switch for playing with the official values instead.

### More in the Pokédex

For the next version, as options ([issue 24](https://github.com/Lustre-BDSP/Lustre/issues/24)):

- **Pokédexes of the other regions**, beside Sinnoh's and the National one.
- **Which forms you have caught:** a Rattata you caught no longer counts as its Alolan form, in the Pokédex and beside a wild Pokémon's name.
- **Which ones you have caught as a shiny, an Alpha or a shiny Alpha.**

### More to discover

- Riding Pokémon, mass outbreaks, wild Pokémon that call for help, a Poké Radar with more to find.
- **Radiant shinies:** a rare second kind of shiny with a gleam of its own, and colour packs that players can add.
- Seasons that change how Sinnoh looks and which Pokémon appear.
- Visits to other regions, made from your own copies of their games.
- Real-time battles in the style of Legends: Z-A, as an option. This is an idea so far.

### Technical

- Sorting the source: splitting the largest files and folders, so that it is easier to find your way around.
- A dedicated server for multiplayer.
- Mods with code of their own, through a small and stable interface.
- More testing on Macs, above all of the later parts of the game.
- More testing on Windows, and on NVIDIA and Intel graphics cards. Reports help as much as code.

## Added

| Version | The biggest additions |
|---|---|
| **1.2.1**, January 2, 2027 | For Linux: it starts on the Steam Deck and on other processors without AVX-512 |
| **1.2.0**, January 2, 2027 | An Android version, Team Up and shared wild Pokémon in multiplayer, raids at distortion rifts, a Tera type for each Pokémon with Tera Shards and wild Terastallized Pokémon, how rare Alphas are, shiny odds for Luminescent Platinum, more for the randomizer |
| **1.1.1**, December 31, 2026 | Fixes: National Dex Pokémon on the Pokédex's habitat maps, models whose parts stayed behind, touch and mouse, screens wider than 16:9, and Pokémon that are missing from a later import are kept safe |
| **1.1.0**, December 30, 2026 | A Mac version, music from other games, day and night with a moving sun, Trainers that Mega Evolve, use Z-Moves or Terastallize, new menus, RecompLauncher |
| **1.0.1 to 1.0.3** | Fixes, most of them for Windows |
| **Lustre 1**, December 25, 2026 | The game on Linux and Windows, Luminescent Platinum and other mods, the National Dex, Mega Evolution, Z-Moves, the Terastallization preview, distortion rifts, multiplayer, Alphas, the Nuzlocke rules and the randomizer |

[Release notes](RELEASE_NOTES.md) · [every feature](FEATURES.md)
