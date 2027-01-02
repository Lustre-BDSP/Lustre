# Game features

`Assets/Scripts/_Ours`

## Cheats

- `CheatService.cs`: cheats. Ported from MatheusAugustoGarcia/uDPR commit 8def419990 "Cheats menu introduction" (MIT License, Copyright (c) 2026 pkdec): its CheatService and ...
- `TrainerCaptureCheat.cs`: Battle-scoped snapshots: opponent HP/reflection and toggling cannot alter them

## Lumi

- `Abilities.cs`: Luminescent Platinum support: the abilities Luminescent adds to the battle handler tables
- `BattleSetup.cs`: Luminescent Platinum support: wild / trainer battle setup, the level-capped EXP formula, escape rules, affection, the EXP Share switch and the battle counter
- `Encounters.cs`: Luminescent Platinum support: wild encounter slots and rates
- `EvCmd.cs`: Luminescent Platinum support: Luminescent's extra event-script commands, its in-game trade data, its surf check and the helpers its Switch code carried along
- `ItemsUI.cs`: Luminescent Platinum support: item behaviour and the bag / box / shop / Underground item screens
- `LevelCap.cs`: Luminescent Platinum support: the level cap (by badges and story progress)
- `LumiMode.cs`: Luminescent Platinum support: the switch
- `Moves.cs`: Luminescent Platinum support: Luminescent's restored and changed moves, Hidden Power's shown type, escape/switch and move selection checks, Leek, Thief, Exp
- `PartyUI.cs`: Luminescent Platinum support: the party menu's move reminder and name rater entries
- `Rendering.cs`: Luminescent Platinum support: the pass-through shader for the depth of field and FXAA image effects
- `SaveDex.cs`: Luminescent Platinum support: Luminescent's save layout (packed Pokedex up to 3944 entries, packed trainer win/searcher bits for 5656 trainers, the import of vanilla and ...
- `ShinyOdds.cs`: The option "Shiny odds" (PcGameOptions "shiny"), for the unmodded games and for Luminescent
- `StatueTypes.cs`: Lustre extension for Luminescent (option "statues", off by default): the types of a Secret Base's statues count in the hideaways again
- `Toggles.cs`: Luminescent Platinum's switches, and the same extras for the unmodded game

## Mega

- `BattleBond.cs`: the original knockout-triggered Battle Bond
- `FantinaGift.cs`: Hearthome Gym's Mega Ring and Gengarite, given while the National Dex' Mega table is loaded (everything they do depends on it; the option "Mega Evolution" may be off)
- `GimmickBag.cs`: National Dex: the Mega Stones, Primal orbs, Z-Crystals and the Z-Power Ring in the Bag, for as long as the story has no places for them, and the pocket of the Tera ...
- `GimmickBar.cs`: The bar above the move list that shows what the Pokemon may do besides its move (MegaUi): the sign of R, the name of what is chosen, and a symbol for each option
- `GimmickChoice.cs`: The move list's choice between Mega Evolution, Ultra Burst, Z-Moves and Terastallization, without the game's types, so that it can be tested by itself ...
- `MegaBattle.cs`: Mega Evolution (Luminescent mode): the battle side
- `MegaOptions.cs`: Mega Evolution and Z-Moves (Luminescent mode): their options (PcGameOptions "mega", "zmoves")
- `MegaTable.cs`: Mega Evolution (Luminescent mode): the table of battle-only form changes a held item or a move triggers
- `MegaUi.cs`: Mega Evolution, Ultra Burst, Z-Moves and Terastallization in the battle's move list (Luminescent mode): what the Pokemon may do, which of it is chosen, and the request ...
- `PcTestLines.cs`: -pcinput commands for the battle's text lines
- `PcTestMega.cs`: -pcinput commands for the Mega Evolution tests
- `PcTestRules.cs`: -pcinput commands for the battle-rule tests: whole turns chosen by script and the battle's state set and read between them, so one battle can check many rules
- `TrainerGimmicks.cs`: Trainers use the battle gimmicks (PcGameOptions "mega.trainers", "zmoves.trainers", "tera.trainers"; all off by default)
- `UltraZMove.cs`: signature Z-Moves and trainer-local use limits

## Multiplayer

- `MpAndroidLan.cs`: Multiplayer on Android: hearing LAN sessions (docs/MULTIPLAYER_SECURITY.md rule 1)
- `MpBattle.cs`: Multiplayer stage 4: a link battle between two players in the overworld - this player's side (MpDeal carries the invite). docs/MULTIPLAYER_SECURITY.md "Stage 4 design"
- `MpBeacon.cs`: Multiplayer: LAN sessions (docs/MULTIPLAYER_SECURITY.md rules 1 + 7, "Session design")
- `MpCertService.cs`: Multiplayer: the host's certificate service on the session port + 1, UDP (docs/MULTIPLAYER_SECURITY.md, "Session design")
- `MpChat.cs`: Multiplayer stage 3: chat and the session feed - the network half (MpChatBox draws it)
- `MpChatBox.cs`: Multiplayer stage 3: the chat box and feed (MpChat is the network half)
- `MpClock.cs`: Multiplayer: the time of day in a session
- `MpContent.cs`: Multiplayer: the game content players must share (docs/MULTIPLAYER_SECURITY.md, "Session rules")
- `MpDeal.cs`: Multiplayer stage 4: invites and deals between two players in the overworld - the network half (MpTalk asks and answers in the field, MpTrade drives the trade). ...
- `MpDoors.cs`: Multiplayer: the doors other players walk through open and close here too
- `MpEmote.cs`: Multiplayer: emotes - one of the game's own balloons above a player, for everyone near them
- `MpHeal.cs`: Multiplayer stage 4: another player healing at a Pokemon Center is shown - display only
- `MpIdentity.cs`: Multiplayer: this player's identity - a key pair made once and kept (docs/MULTIPLAYER_SECURITY.md, "Host approval")
- `MpJoinCode.cs`: Multiplayer: the join code a host hands out for direct-address play (docs/MULTIPLAYER_SECURITY.md, "Session design"). :/ e.g. 203.0.113.7:7777/K5QG2M3XJ7A4C9VF2T8RWE6YBN ...
- `MpJoinNotice.cs`: Multiplayer: the host hears that a first-time joiner is waiting (docs/MULTIPLAYER_SECURITY.md, "Host approval")
- `MpKnownPlayers.cs`: Multiplayer: the players a host has allowed or blocked (docs/MULTIPLAYER_SECURITY.md, "Host approval")
- `MpLooks.cs`: Multiplayer stage 3: other players' REAL outfits in the game's own link play - Union Room, Colosseum, Underground
- `MpPeerData.cs`: Multiplayer: checks of what another player's game sends before this game uses it (docs/MULTIPLAYER_SECURITY.md rules 3 + 5, "Stage 2 design")
- `MpProfiles.cs`: Multiplayer: the host's settings and saved profiles of them (docs/MULTIPLAYER_SECURITY.md, "Profiles")
- `MpProtocol.cs`: Multiplayer: the session layer's messages (docs/MULTIPLAYER_SECURITY.md, "Session design" + "Host approval")
- `MpRaidData.cs`: Multiplayer raids: what goes over the wire about one raid (NatDex.RaidSpec), and the checks of it
- `MpRaidLeave.cs`: Raids with other players: somebody goes away in the middle, or does not answer any more
- `MpRaidLobby.cs`: Multiplayer raids: who comes along. The starter asks at the tear (their team, or everybody near), the others see one row and join with A and one Pokemon; the starter may ...
- `MpRaidSelfTest.cs`: The self-test of a raid on the wire (MpTeamSelfTest runs it): everything that can be behind a tear goes there and back, and what RaidSpec.Make cannot have made is ...
- `MpRandomizer.cs`: Multiplayer: the wild Pokemon randomizer in a session
- `MpRooms.cs`: Multiplayer stage 2: rooms inside the session - what the game's own link play (Union Room, Colosseum, Underground, contests: its Pia sessions) runs in ...
- `MpRuleRecords.cs`: Multiplayer: the sums over this game's own tables that MpTeamRules compares
- `MpRules.cs`: Multiplayer: the session's rules for the optional features (docs/MULTIPLAYER_SECURITY.md, "Session rules")
- `MpSavedSessions.cs`: Multiplayer: the sessions this player joined, to join them again without a new code (docs/MULTIPLAYER_SECURITY.md, "Saved sessions")
- `MpSelfTest.cs`: Multiplayer: checks of the session layer's parsers and keys with bad input (docs/MULTIPLAYER_SECURITY.md rule 8), and the tampered join requests a test joiner can send ...
- `MpSession.cs`: Multiplayer: a session - hosting, joining, the host's approval of joiners (docs/MULTIPLAYER_SECURITY.md: rules 1-4, "Host approval", "Session design")
- `MpSessionCert.cs`: Multiplayer: the host's per-session certificate for Unity Transport's DTLS (docs/MULTIPLAYER_SECURITY.md, "Session design")
- `MpTalk.cs`: Multiplayer stage 4: talking to another player in the overworld - the field half of MpDeal
- `MpTalkWords.cs`: What the boxes between two players say (MpTalk, MpDeal, MpBattle, MpTrade), in the game's language
- `MpTeam.cs`: Multiplayer teams: who is teamed up, and the setting-up of a battle several players fight on one side - the network half (MpTeamField asks and answers in the field, ...
- `MpTeamBattle.cs`: Multiplayer team battles: the battle itself, on every machine of it. docs/MULTIPLAYER_SECURITY.md "Team battles"; backported from uDPRE's Team Up (PcTeamBattle), with ...
- `MpTeamCheck.cs`: Multiplayer: the rule check before a link battle (MpTeamRules says what is compared and why). docs/MULTIPLAYER_SECURITY.md "Different games in one battle"
- `MpTeamData.cs`: Multiplayer team battles: what goes over the wire about the people and the foes of one battle, and the checks of it. docs/MULTIPLAYER_SECURITY.md "Team battles"
- `MpTeamField.cs`: Multiplayer team battles in the field: an encounter is held back while the team is asked, the others answer, and a battle for one becomes a battle for the team
- `MpTeamResult.cs`: Multiplayer team battles: what each player keeps
- `MpTeamRules.cs`: Multiplayer: whether two games that were imported from different source games give the Pokemon of a battle the same rules - the part without the game's own types (sums, ...
- `MpTeamSelfTest.cs`: The self-test of the team battle messages (MpSelfTest runs it): what a side and the foes may look like, and malformed input for every message in both directions. ...
- `MpTeamTurns.cs`: Multiplayer team battles: what belongs to one person while the battle runs
- `MpText.cs`: Multiplayer: text from other players is inert (docs/MULTIPLAYER_SECURITY.md rule 6)
- `MpTownmap.cs`: Multiplayer stage 3: the other players on the Town Map
- `MpTrade.cs`: Multiplayer stage 4: a trade between two players in the overworld - this player's side (MpDeal carries it, the host decides). docs/MULTIPLAYER_SECURITY.md "Stage 4 ...
- `MpTradeJournal.cs`: Multiplayer: the record of a trade on its way, as a file (MpTrade has the rules for it)
- `MpWardrobe.cs`: Multiplayer stage 3: the wardrobe table - every character a player can wear, in one order that is the same on every game of a session (MpContent's check makes the mod ...
- `MpWild.cs`: Multiplayer: the visible wild Pokemon (PcRoaming) shared by everybody in the same area
- `MpWildHost.cs`: Multiplayer: the host's register of the visible wild Pokemon a session shares, and the frames of MpWild
- `MpWildTest.cs`: The part of MpSelfTest for the shared visible wild Pokemon: every frame of MpWild whole, cut, too long and random, and three players played through the host's register ...
- `MpWire.cs`: Multiplayer: bounded reads and writes of network bytes (docs/MULTIPLAYER_SECURITY.md rule 3)
- `MpWorld.cs`: Multiplayer stage 3: world presence - every player of the session sees the others walking in the overworld (docs/MULTIPLAYER_SECURITY.md)
- `MpWorldAvatars.cs`: Multiplayer stage 3: world presence, the field half (MpWorld is the network half)
- `NoAutoListen.cs`: Multiplayer security, rule 1 (docs/MULTIPLAYER_SECURITY.md): nothing listens unless the player asks for it

## Nuzlocke

- `NzBattle.cs`: Nuzlocke mode, battle side: refusing balls / items / moves in the battle UI, healing-item counting, forced Set style, EXP clamping at the level cap, must-capture, and ...
- `NzCore.cs`: Nuzlocke mode: settings, run state and the per-Pokemon mark
- `NzField.cs`: Nuzlocke mode, field side: starting and ending the run, the per-frame step (dead Pokemon boxed or released, marked Pokemon out of the party, held items, starter ...
- `NzRules.cs`: Nuzlocke rules: encounter kind of a battle, area keys and place names, species data (personal params, evolution family, generation, dupes clause), catch refusals, the ...
- `NzText.cs`: Nuzlocke mode: raw (non-msbt) text in the game's own message windows
- `NzUi.cs`: Nuzlocke mode: the menu side - nickname forcing in the Pokedex register screen, field item refusals, Rare Candy under the level cap, shop filtering, box withdraw ...

## Player/Animation

- `SceneTween.cs`: A serialized scene action backed by the standard DOTween engine
- `SceneTweenLifecycle.cs`: Keeps local tween playback independent of activation, with disposal at GameObject destruction

## Player

- `AssemblyInfo.cs`: Lustre.Player: the player's own assembly - the first-run screen, the converter, the mods layer, the data folder, the command line (and next: the code generator and the ...

## Player/Music

- `MusicDeck.cs`: A track on an AudioSource of its own, with fades
- `MusicLevels.cs`: Music from other games: how loud the player's own files (and a mod's) are, so that a remix mastered loud plays as loud as everything else
- `MusicLibrary.cs`: Music from other games: everything the player has to choose from, and what was chosen
- `MusicSources.cs`: Music from other games: the readers there are
- `MusicTrack.cs`: One track of a game, a line of tracks.tsv

## Player/Music/N3ds

- `AacBooks.cs`: The number tables of AAC (ISO/IEC 14496-3): the twelve Huffman books and the widths of the frequency bands
- `AacDecoder.cs`: A decoder for AAC-LC (ISO/IEC 14496-3), one packet at a time
- `AacTrack.cs`: Plays AAC: .aac files (ADTS), .m4a / .mp4 files (see Mp4Sound) and the tracks of X and Y as Lustre keeps them
- `CtrStream.cs`: Plays the streams (.bcstm) and waves (.bcwav) of 3DS games: 4-bit DSP and IMA ADPCM and plain samples, with their loop
- `Mp4Sound.cs`: Finds the AAC sound in an .m4a / .mp4 file (ISO/IEC 14496-12), whole or in pieces (fragmented, as video sites hand it out)
- `N3dsJukebox.cs`: The titles of the tunes of Pokémon Super Mystery Dungeon, read from the player's copy
- `N3dsMusic.cs`: Music of the Nintendo 3DS games: X and Y, Omega Ruby and Alpha Sapphire, Sun and Moon, Ultra Sun and Ultra Moon, and Pokémon Super Mystery Dungeon
- `N3dsNames.cs`: Music of the Nintendo 3DS games: what the pieces are called and when they play
- `N3dsPlaces.cs`: Finds out in the player's copy where a 3DS game plays which music: the table of its places says the music of each, its texts what the places and the kinds of trainers ...
- `N3dsRom.cs`: Reads the files of a 3DS game in place: out of a decrypted copy (.3ds / .cci, .cxi / .ncch) or an unpacked folder
- `N3dsSoundList.cs`: The list of sounds of a 3DS game (.bcsar): which stream file each number plays, and in X and Y where it loops

## Player/Music/Nds

- `DseSynth.cs`: Music of Pokémon Mystery Dungeon: Explorers of Sky: the player
- `NdsArchive.cs`: A sound archive.
- `NdsDse.cs`: One entry of an instrument: which wave sounds for these keys, how high, how loud, and its envelope (numbers of the table of times)
- `NdsMusic.cs`: Music of the Nintendo DS games: HeartGold / SoulSilver, Platinum (with Diamond and Pearl's own versions), Diamond / Pearl, Black / White, Black 2 / White 2 and the three ...
- `NdsNames.cs`: Music of the Nintendo DS games: what the pieces are called and when they play
- `NdsStore.cs`: Music of the Nintendo DS games: the file Lustre keeps (one per game, ".ldsm")
- `NdsSynth.cs`: Music of the Nintendo DS games: the player

## Player/Music

- `OwnMusic.cs`: The songs of the game itself (Brilliant Diamond, Shining Pearl), to be chosen for other places and battles too, or to have a playlist with them

## Player/Music/Switch

- `CeltSound.cs`: Music of the Switch games: Opus as Let's Go and Legends
- `LmtFile.cs`: Music of the Switch games: the file a track is kept in (.lmt)
- `LmtReader.cs`: Music of the Switch games: plays a score (LmtFile)
- `SwitchMusic.cs`: Music of the Switch games: Sword / Shield, Let's Go, Legends
- `SwitchNames.cs`: Music of the Switch games: what a piece is called and when it is heard
- `SwitchSound.cs`: Music of the Switch games: the sounds as the games have them, decoded piece by piece
- `VorbisSound.cs`: Music of the Switch games: Wwise Vorbis, packet by packet
- `WwiseMusicBank.cs`: Music of the Switch games: what a Wwise sound bank says about its music
- `WwiseMusicTree.cs`: Music of the Switch games: from a bank's nodes to pieces of music

## Randomizer

- `PcNoLevels.cs`: "No levels mode" (Pokemon Infinite Fusion's; the game option "nolevels", every game): every Pokemon's stats - the player's and every opponent's - are worked out at one ...
- `PcRandomizer.cs`: PC: the wild Pokemon randomizer (which Pokemon appear where is randomized; set up in the start menu)

## Species

- `CommanderPair.cs`: Commander in doubles.
- `FormAbilities.cs`: The abilities that change their Pokemon's form in battle, and the form changes that come with a move or a held item
- `FormChanges.cs`: National Dex: form changes outside battle that the game does not know
- `FormItemTable.cs`: National Dex: which items make a Pokemon's forms, and whether the player has one already
- `FormItems.cs`: National Dex: the Bag items that change a party member's form and that the game's own Bag does not know - fusing and separating (the data
- `FormItemsBattle.cs`: National Dex: what the later games' form items do in battle
- `Fusion.cs`: National Dex: fused Pokemon (Kyurem with Reshiram or Zekrom, Necrozma with Solgaleo or Lunala, Calyrex with Glastrier or Spectrier)
- `Gen8Moves.cs`: National Dex mod: the Sword/Shield expansion moves (#797-826) BDSP has rows for but no battle handler
- `Gen9Abilities.cs` (80 kB): National Dex mod: the Gen 9 abilities (#268-310) for the battle engine
- `Gen9Evolve.cs`: National Dex mod: Scarlet / Violet's evolution methods that have a counterpart here (2026-11-27). 52 / 53 (Tandemaus -> Maushold, level 25 from the route's level) and 57 ...
- `Gen9Moves.cs` (70 kB): National Dex mod: the Gen 9 moves (#827-919) for the battle engine
- `LaterItems.cs`: National Dex: held items the original battle does not know
- `MonsLimit.cs`: the species limit. The last species number comes from the loaded personal data: the end of the base-species block at its start (row i holds species i, i = 1..End; form ...
- `NatDexAbilityRepair.cs`: National Dex mod: abilities an older import left out
- `NatDexBattleText.cs`: National Dex mod: battle lines that a newer game has and BDSP's text table does not
- `NatDexCries.cs`: National Dex mod (2026-11-28, tools/cries.py): the cries Luminescent's sound bank lacks - #1011..1025 and Bloodmoon Ursaluna from the player's Violet dump, and events ...
- `NatDexEvolveOptions.cs`: National Dex mod: two evolution options
- `NatDexFossils.cs`: National Dex mod (2026-11-28): the Gen 5-8 fossils revive at the Oreburgh Mining Museum
- `NatDexIcons.cs`: National Dex mod: item icons the game's sprite atlas does not have (2026-11-27
- `NatDexMissing.cs`: National Dex mod: a Pokemon of the save whose species or form the installed import does not have - the import came from an older copy of a game, from fewer games, or was ...
- `NatDexWild.cs`: National Dex mod: its own wild Pokemon per zone, beside Luminescent's encounter slots (no incense items or the like are needed, as the encounter code itself can be ...
- `RaidBattle.cs`: Raids: the start and the end of the battle
- `RaidLook.cs`: Raids: Scarlet/Violet's own scenes for what a raid does (the shield, the cheers, the boss's actions, its fall, the defeat), when the player's National Dex holds them ...
- `RaidMaker.cs`: Raids: the boss out of any Pokemon of a tear, and the computer partners that suit it
- `RaidRules.cs`: Raids: the rules during the battle, on the machine that runs the battle server
- `RaidSpec.cs`: Raids: what one raid is made of - everything that has to be the same in every game that takes part
- `RaidTable.cs`: Raids: four trainers against one boss
- `RaidTear.cs`: Raids: starting one at an open distortion rift - how strong, with which Pokemon - and what stops it before it begins
- `RaidText.cs`: Raids: the lines of the battle in the player's language (the words
- `RaidUi.cs`: Raids: the player's menu and what a raid shows on screen
- `RaidView.cs`: Raids: what BDSP's battle view lacks for five battlers and four trainers
- `RevivalChoice.cs`: National Dex mod: Revival Blessing's choice
- `RiftFloor.cs`: National Dex, distortion rifts: the wide floor of a visit in place of the room's walkway (a large platform)
- `RiftItem.cs`: National Dex: the key item of the distortion rifts (name, text and number
- `RiftOutside.cs`: National Dex, distortion rifts: the place where the player opened the tear, as one picture all round (2048 x 1024, the horizon in its middle), for the sky behind the ...
- `RiftRoom.cs`: National Dex: behind a distortion rift - a visit to the Distortion Room (D10R0902) and the Pokemon that waits there
- `RiftSky.cs`: National Dex, distortion rifts: what surrounds the platform of a visit - a sky of our own (Udpr/RiftSky) with the place where the player opened the tear woven into it, ...
- `RiftTear.cs`: National Dex: a distortion rift as it is seen - a floating tear in space
- `Rifts.cs`: National Dex: distortion rifts - tears that open across Sinnoh after the Champion, with Pokemon of later generations behind them
- `TeraBattle.cs`: Own one per battle. Party IDs survive switching, field slots do not
- `TeraCommands.cs`: opt-in offline battle preview for Terastallization
- `TeraShards.cs`: National Dex: Tera Shards. Fifty of a type change a Pokemon's own Tera type (TeraTypes) to it
- `TeraSummary.cs`: National Dex: a Pokemon's own Tera type on the first page of its summary, as the games' symbol of it at the end of the row with its types (m278)
- `TeraTypeRecord.cs`: National Dex: the Tera type a Pokemon has of its own, in four bytes of its record that nothing else uses (docs/DEVELOPMENT.md, "Space in the save file"), and the type of ...
- `TeraTypes.cs`: National Dex: the Tera type each Pokemon has of its own (TeraTypeRecord: where it is kept)
- `TeraWild.cs`: National Dex: wild Pokemon that are Terastallized from the start, the wild Tera Pokemon of Scarlet and Violet
- `TeraWildBattle.cs`: National Dex: the fight against a wild Terastallized Pokemon (TeraWild), after Scarlet and Violet: it stands in its crystal from the first moment, without a scene; while ...
- `TeraWildLook.cs`: National Dex: how a wild Terastallized Pokemon looks in battle
- `TeraWildRules.cs`: Wild Tera Pokemon: the rules. Pure C#: no Unity, no game types (tools/tests/TeraTypeChecks.cs)
- `ZukanFormEx.cs`: National Dex mod: per-form Pokedex flags for every species with forms (the base game's rules - a form, sex and shiny look unlock when seen)
- `ZukanWorkEx.cs`: the Pokedex entries of species past the save's fixed 493-entry arrays (monsno 494..MonsLimit.End), kept in a side file next to the save (.dexex) so the save itself keeps ...

## Wwise

- `PcWwiseLinuxOutput.cs`: Linux: Wwise's main output through ALSA instead of PulseAudio - the Wwise side (in Wwise's own assembly, beside PcWwisePlatform.cs)
- `PcWwisePlatform.cs`: Where Wwise finds the game's sounds, and on Linux one sound bank folder for every PC build: the hook Wwise provides in AkBasePathGetter
