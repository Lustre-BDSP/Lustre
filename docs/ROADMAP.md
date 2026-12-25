# Roadmap

What we would like to do after the first release. These are goals, not promises: there are no dates, and the order can change.
**Anyone who wants to work on one of them is very welcome.** Open an issue first and say what you have in mind, so that two people don't
do the same work; [CONTRIBUTING.md](../CONTRIBUTING.md) has the rules for pull requests.

Two rules hold for everything: a new feature is an option, with the original game's behaviour as the default, and no game files or game
code go into the repository. Everything from other games comes from the player's own copies.

## Make Mega Evolution, Z-Moves and Terastallization part of the game

They work in battle today, but as a proof of concept: the game is not balanced for them, and most of their items are simply in the Bag. You don't
have to be a programmer to help here: a good list of who should have what, and where, is half the work.

- **Places for the items:** where to find each Mega Stone, the Red and Blue Orb, the Z-Crystals and the Z-Power Ring, at a point in the story that
  fits. For now the National Dex puts them all in the Bag.
- **Trainers that use them:** stones, crystals and Tera types for Gym Leaders, the Elite Four, the Champion and the rival, and an opponent
  AI that knows when to use a Z-Move or to Terastallize. A switch for each, off by default.
- **Balance:** levels, teams and rewards with these features in mind.
- **Three groups of options** instead of one: Mega Evolution, Z-Moves and Terastallization, each with its own switch.
- **Terastallization beyond the preview:** a Tera type for each Pokémon, the Tera Orb and its recharging, opponents, Double Battles and link
  battles.
- The status effects some Z-Moves still lack.

## The rebalance of the National Dex

- The later Pokémon got [their balance](NATIONAL_DEX.md#the-rebalance) mostly by rule, all at once, and it is not final. **What is missing is
  play:** which Pokémon are too strong, too weak or dull? Say so in an issue, with what you would change and why.
- A switch for playing with the official values instead.

## More to discover

- Riding Pokémon, mass outbreaks, wild Pokémon that call for help, a Poké Radar with more to find.
- Battle music from the other games you own.
- Seasons that change how Sinnoh looks and which Pokémon appear.
- Visits to other regions, made from your own copies of their games.
- Real-time battles in the style of Legends: Z-A, as an option. This is an idea so far.

## Technical

- Sorting the source: splitting the largest files and folders, so that it is easier to find your way around.
- A dedicated server for multiplayer.
- Mods with code of their own, through a small and stable interface.
- **The Mac version** (Apple silicon), the first thing after this release: it runs, but needs testing on real Macs, also the conversion of the
  game and the National Dex import.
- More testing on Windows, and on NVIDIA and Intel graphics cards. Reports help as much as code.
- **iPhone and Android versions**, after the Mac. Both exist as early test builds.
