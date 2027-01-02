# Roadmap

What is being built, what comes later, and what is already in Lustre. The plans are goals, not promises: there are no dates, and the order can
change. Last updated on January 1, 2027.

| | |
|---|---|
| [In progress: 1.2.0](#in-progress-120) | playing together, raids, a Tera type for each Pokémon |
| [In progress: phones](#in-progress-iphone-and-android) | iPhone and Android versions |
| [Planned](#planned) | what comes later |
| [Added](#added) | what the versions so far brought |

**Anyone who wants to work on something here is very welcome.** Open an issue first and say what you have in mind, so that two people don't
do the same work; [CONTRIBUTING.md](../CONTRIBUTING.md) has the rules for pull requests.

Two rules hold for everything: a new feature is an option, with the original game's behaviour as the default, and no game files or game
code go into the repository. Everything from other games comes from the player's own copies.

## In progress: 1.2.0

**Built, being tested**

- **Team Up:** fight wild Pokémon and Trainers together with another player.
- **Shared wild Pokémon:** players in the same place see and meet the same ones.
- **Emotes** to talk to each other in the field.
- **Raids at distortion rifts** in Luminescent Platinum, alone or with others, normal or hard. They need the National Dex with Scarlet or Violet.
- **A Tera type for each Pokémon** in Luminescent Platinum. It stays when the Pokémon evolves, and you see it on its summary.
- **Tera Shards** to change that type, in a pocket of their own in the Bag.
- **Wild Terastallized Pokémon** that glow in the field. Break the crystal first, then you can catch them, and they keep their type. Very rarely one
  is Stellar.
- **How rare Alphas and wild Terastallized Pokémon are:** a setting for each, from very rare to very often.
- **Shiny odds for Luminescent Platinum** too, with rarer steps down to 1 in 32768.
- **Signs and numbers:** shiny and Alpha signs beside the name in battle, an Alpha sign in the Boxes, and IVs and EVs on the summary, each an option.
- **Caught Alphas with red eyes,** as an option.
- **Options that belong to another one** stand under it, set in, and only while that one is on.
- **RecompLauncher:** it can open the game you played last, and "Start by itself" works there.

## In progress: iPhone and Android

Both exist as early test builds and are not released yet. **Prepare for a phone** in the options already lets you get your files ready.

To work on them: [PORTING_ANDROID.md](PORTING_ANDROID.md) and [PORTING_IOS.md](PORTING_IOS.md) say how they are built and what has not been tried yet, and
[HybridCLR-Lustre](https://github.com/Lustre-BDSP/HybridCLR-Lustre) holds the part that runs the game's code there. Neither has run on a real phone so far.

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
| **1.1.1**, December 31, 2026 | Fixes: National Dex Pokémon on the Pokédex's habitat maps, models whose parts stayed behind, touch and mouse, screens wider than 16:9, and Pokémon that are missing from a later import are kept safe |
| **1.1.0**, December 30, 2026 | A Mac version, music from other games, day and night with a moving sun, Trainers that Mega Evolve, use Z-Moves or Terastallize, new menus, RecompLauncher |
| **1.0.1 to 1.0.3** | Fixes, most of them for Windows |
| **Lustre 1**, December 25, 2026 | The game on Linux and Windows, Luminescent Platinum and other mods, the National Dex, Mega Evolution, Z-Moves, the Terastallization preview, distortion rifts, multiplayer, Alphas, the Nuzlocke rules and the randomizer |

[Release notes](RELEASE_NOTES.md) · [every feature](FEATURES.md)
