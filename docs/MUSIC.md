# Music from other games and of your own

Lustre can play other music in place of the game's: from other Pokémon games you have, from your own files, or from a mod. Nothing is changed
until you choose it, and nothing is downloaded or comes with Lustre.

The game's own songs can be chosen as well - Cynthia's battle song for every Gym Leader, or a town of your own choice for all routes. They are
there by themselves: Lustre lists them once from your prepared game, in about a minute while you do something else, and plays them from it, so
they take no room. They are the songs of Brilliant Diamond and Shining Pearl also when you play a mod with other music.

## Where the music comes from
**Start menu, Music** (or, while you play, **Music** in the X menu - the same pages):
- **Import a game** - choose your own copy of another game: the folder with its files for a Nintendo Switch game, the game file for a
  Nintendo 3DS or Nintendo DS game. Each game is imported on its own, so you only take the ones you want. Lustre looks through it first and
  shows what kinds of songs it has, with how many and about how much space they take: import all of them, **Battles only**, or just the
  kinds you switch on. To change that later, import the game again with another choice; the new import takes the place of the old one.
  It can be deleted again on the same page.
- **My files** - makes the folder `music` beside your saves and shows where it is. Put `.mp3`, `.ogg`, `.wav`, `.m4a`, `.aac` or `.mp4`
  files into it. A file that is louder than the games' music is turned down to it. The folder has a folder for each kind of moment, `Wild
  battles` or `Towns` for example: what lies there also plays at that moment with **Shuffle**.

### Your own files
```
music/
    any song.mp3            listed under Songs, for you to choose
    Wild battles/           each of these also plays with Shuffle at its moment
    Trainer battles/
    Rival battles/
    Gym Leader battles/
    Elite Four battles/
    Champion battle/
    Team Galactic battles/
    Team Galactic boss battle/
    Legendary battles/
    Victory/
    Towns/
    Routes/
    Caves/
    Buildings/
    Pokemon Center/
    Bicycle/
    Title screen/
    My remixes/             a folder with any other name: listed under Songs
```
Lustre looks one folder deep; a folder inside one of these is not read. A song's name in the menu is its file name.

### Room the games' music takes
| Game | Room its music takes |
|---|---|
| Let's Go, Pikachu! and Let's Go, Eevee! | 190 MB |
| Sword and Shield | 650 MB |
| Legends: Arceus | 380 MB |
| Scarlet and Violet | 970 MB |
| Legends: Z-A | 690 MB |
| X and Y | 135 MB |
| Omega Ruby and Alpha Sapphire | 315 MB |
| Sun and Moon | 410 MB |
| Ultra Sun and Ultra Moon | 505 MB |
| Pokémon Super Mystery Dungeon | 525 MB |
| Diamond and Pearl (not tested), Platinum | 3 MB |
| HeartGold and SoulSilver | 2 MB |
| Black and White | 6 MB |
| Black 2 and White 2 | 25 MB |
| Pokémon Ranger, Shadows of Almia, Guardian Signs | 2 to 5 MB |
| Pokémon Mystery Dungeon: Explorers of Sky | 3 MB |

One game of a pair is enough: both have the same music. A Nintendo 3DS copy must be a decrypted one; Lustre does not decrypt anything. The songs of
Nintendo DS games are played from their notes and instruments, a little cleaner than the DS itself does.
Some instruments of Explorers of Sky are heard without their vibrato.

## When it plays
Every kind of moment has its own setting: wild battles, Trainers, the rival, Gym Leaders, the Elite Four, the Champion, Team Galactic and its boss,
Legendary Pokémon, victory, towns, routes, caves, buildings, the Pokémon Center, the bicycle and the title screen.

- **Original** - the game's own song (default).
- **My songs** - the ones you chose for it. One song plays every time; with several, one of them by chance.
- **Shuffle** - any song of that kind from the game itself and all the games you imported, and your own files in that moment's folder. A second
  version of a song (the DS sound of this game, the 8-bit ones of HeartGold and SoulSilver, the short starts of Sun and Moon) is left out; you
  can still choose it yourself.

Under **All songs** every game is sorted by kind - wild battles, towns, routes, story scenes and so on - and **All games** has the songs of all of them
together. There you can listen to everything and choose for which moments a song is used. A change is heard at once. The settings are also in the game's options, under Music.

**Song names: On** shows a song's name and its game for a moment when it starts (off at first; the game's original music is shown without a name).
While you play, **Next song** on the Music page goes to another song when the place you are in has several (Shuffle, or more than one of My songs).

The song of a town or route stops for a battle and goes on afterwards. Music that belongs to a story scene, an evolution or a contest is always the
game's own, because the scene is timed to it. In multiplayer everybody hears their own choice.

## For mods
A mod can bring music. Its files go into `romfs/Data/StreamingAssets/Music/`, with a list `songs.tsv` beside them. Each line has two or three
columns, separated by tabs: when the song plays, the file, and its name.

    # when	file	name
    Wild	wild_remix.ogg	Wild battle remix
    song:BA008	champion.mp3	Champion
    song:C01	jubilife.ogg	Jubilife City

- A moment: `Wild`, `Trainer`, `Rival`, `Gym`, `Elite`, `Champion`, `Team`, `TeamBoss`, `Legend`, `Victory`, `Town`, `Route`, `Cave`,
  `Building`, `PokemonCenter`, `Bicycle` or `Title`. Several lines for the same moment: one of them by chance.
- One song of the game: `song:` and its code. Places are named as the game numbers them: `C01` to `C11` for cities, `T01` to `T07` for
  towns, `R201` to `R230` for routes, `D01` to `D31` for caves and other dungeons. Battles are `BA001` to `BA018`, victories `BA101` to
  `BA106`.

What the player chose comes before what a mod brings.
