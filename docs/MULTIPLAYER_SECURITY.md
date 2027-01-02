# Multiplayer security rules

Players should not have to worry about attackers because of bad coding practice. This file is the baseline every multiplayer
change is held to (a LAN / online session with world presence, trades and battles on Netcode for GameObjects + Unity
Transport). A change that cannot meet a rule says so here, with why, before it is merged.

Packages: Netcode for GameObjects 3.2.1 (patched, see [Netcode receive limits](#netcode-receive-limits)) with Unity Transport
7.0.0, on CoreCLR desktop players. The `udpr` names in the protocol (message ids, certificate name, signed strings) are fixed
identifiers and stay.

## Threat model

- **Who:** anyone who can send packets to a player's machine - other people on the same LAN (cafés, dorms, events), anyone on
  the internet when a host opens a port for direct-address play, and a modified game client in a session.
- **What they want:** run code on a player's machine; crash or freeze the game; corrupt or wipe a save; steal or clone
  Pokémon; learn a player's IP address, system or account details beyond what joining needs; spam or harass in chat; listen in
  on or tamper with session traffic.
- **Out of scope:** cheating against oneself in single player (the game is moddable on purpose). In a session, the host's game
  is the authority; a malicious host can lie about the shared world, but must never be able to harm a joiner's machine or save.

## Rules

### 1. Nothing listens unless the player asks for it
- No socket is opened at start-up. Hosting, joining and LAN browsing are explicit player actions; leaving a session closes
  every socket it opened.
- No library may open listeners behind our back, checked by a test (a player run with no session must have no open UDP/TCP
  port). Netcode for GameObjects 3.0 brings Netcode for Entities, whose start-up bootstrap would listen on UDP 7979 on all
  interfaces (an idle server for its own ECS networking, unused by NGO unless the experimental UNIFIED_NETCODE mode is on):
  `ClientServerBootstrap.AutoConnectPort = 0` at the first start-up hook (Udpr.Multiplayer.NoAutoListen). UNIFIED_NETCODE
  stays off.
- RPCs: permissions only through `[Rpc(..., InvokePermission = ...)]`. NGO 3.0 no longer enforces the obsolete
  `RequireOwnership`; every RPC that changes state names its permission explicitly.
- The host binds the port the player chose (default 7777); LAN browsing uses one beacon port and only while the browser or
  a hosted session is open.

### 2. Encrypted and authenticated traffic
- All session traffic runs over Unity Transport's DTLS (NGO `UnityTransport` secure mode). No plain-text game traffic.
- The host makes a fresh key pair and self-signed certificate per session. Joiners pin it: the join code (direct address) and
  the LAN beacon carry the certificate fingerprint, and a joiner refuses a server whose certificate does not match. A LAN
  beacon is unauthenticated, so the browser shows the host's name and a short fingerprint the players can compare out loud.
- Host approval: nobody joins without the host's say. The first time a player joins, the host gets a
  prompt (name, trainer look, short player id; Allow / Deny / Block) and the joiner waits; once allowed, that player is
  remembered until the host removes them, and later joins - after leaving, reconnecting, or in a later session - need no
  prompt. Players are recognised by a key pair their game makes once and keeps (never by name or IP address). See "Host
  approval" below.
- Optional session password: checked in NGO connection approval through a challenge (HMAC over a host nonce), never sent in
  the clear and never stored by the host beyond the session.
- Version / content check in approval: game version, protocol version and the game (vanilla / which mod) must match;
  mismatches are refused with a clear reason, before any game data is exchanged.

### 3. Never trust the network
- Every message is parsed with explicit, bounded reads (`FastBufferReader.TryBeginRead` / `ReadValueSafe`): a declared length
  is checked against what arrived and against a per-message maximum before anything is allocated. No unbounded arrays,
  strings or recursion from network data.
- No polymorphic or reflective deserialization from the network: no BinaryFormatter, no `Type.GetType` / `Activator` /
  `JsonUtility` into arbitrary types, no message names used to pick code beyond a fixed table. Message ids map to a closed set
  of handlers.
- Network data never becomes a file path, a URL, a shell argument, a scene name or an asset bundle name, and never reaches
  `PcSettingsIni`, save files or the mod loader directly.
- Values are range-checked against the game's own limits before use (species / form / move / item ids, levels, stats, zone
  ids, grid positions, counts). Out-of-range data drops the message and (when repeated) the connection - it never throws into
  the game's code.
- Exceptions in a handler are caught at the dispatch boundary, logged once, and count as a protocol violation.

### 4. The host is the authority; clients only request
- Clients send intents ("I move here", "I offer this Pokémon", "I pick this move"); the host validates and broadcasts the
  outcome. A client never writes another player's state.
- Positions: the host checks speed and zone (no teleporting, no positions outside the zone's grid).
- Rate limits per connection and per message kind (movement, chat, invites, trade offers); excess is dropped, sustained abuse
  disconnects. Caps on players per session, objects per player and bytes per second.
- Timeouts for every wait on another player (trade confirm, battle turn, invite answer); a timeout cancels cleanly for both.

### 5. Pokémon and saves are protected
- A Pokémon received in a trade or battle is rebuilt from its data by the game's own `PokemonParam` code and validated
  (checksum, species / form / moves / item / ability ids in range, level 1..100, EVs / IVs in range, no egg flags where not
  allowed, nickname / OT name length and characters) before it can touch the party or boxes. Invalid data cancels the trade for
  both sides.
- Trades are two-phase: both players confirm the final pair, and each applies the exchange only on the host's commit. A
  disconnect before the commit leaves both saves as they were, and a journaled trade is applied at most once.
- They are not fully atomic. If the commit reaches one player but is lost on the way to the other, the first player completes
  the trade; the second keeps their own Pokémon and completes it only by rejoining that same session while the host still runs
  it and still remembers the deal (the host keeps at most 512 committed deals per session and forgets all of them when that
  fills up). If they do not, the second player's Pokémon ends up in both saves and the first player's given Pokémon in neither
  (details under MpTrade below). Nobody loses a Pokémon they did not agree to give.
- Nothing from the network writes the save directly; changes go through the game's own work classes and its normal save flow.

### 6. Chat and names are inert text
- Player names and chat are plain text: length-limited, control characters removed, TextMeshPro rich-text tags escaped
  (`<noparse>`), no links opened, no sprite / font tags. Profanity filtering is optional; mute / block per player is always
  available, and the host can kick.

### 7. Privacy
- Only what is needed is shared: in-game name, trainer appearance and the session data itself. No OS user name, machine name,
  file paths, hardware ids, account ids or save metadata.
- IP addresses are visible only to the host (as transport requires) and are not shown to other joiners; logs record no chat
  contents and no addresses at all (Unity keeps the previous run's log as Player-prev.log) - a join is logged by name, player id
  and reason only.
- Our log lines must use UnityEngine.Debug: the game's global Debug class compiles every plain Debug.Log to nothing (all
  multiplayer logs, refusals included, would be silently lost.
- The LAN beacon carries only the session's display name, player count, game id, protocol version and certificate
  fingerprint.
- Of a message with another protocol version only its mark and that number are read, and only our own words are shown ("another version"). A
  certificate request of another version is answered with six bytes: this version's number. It is not authenticated and decides nothing.

### 8. Dependencies and code
- Only first-party Unity packages (NGO, Unity Transport) plus our code; versions pinned in `packages-lock.json`; updates
  reviewed for security notes.
- `unsafe` code, native pointers and `Marshal` are not used in multiplayer code.
- Every message handler has a test with malformed input (truncated, oversized, out-of-range, wrong state) and a fuzz run
  in the test harness; a session test checks rules 1 and 2 (no open ports outside a session, encrypted traffic).

## The game's own link play over the session
- The game reaches the network only through Pia natives (PcPia stubs on PC) and the INL1 layer above them; no game code calls
  Pia directly. Needed: a subset - ~45 PiaPlugin natives (init, join process / join-random, create / browse / join /
  open / close / update session, status, events, properties, constant ids, RTT, kick, Transport Reliable + Unreliable) and 16
  INL1 IlcaNetNative.INLpia* natives (station index from constant id, ...). Never called by the game (checked): Clone, Sync,
  Reckoning, BroadcastReliable, Stream - they stay stubs. Battles run their own lockstep over Reliable transport.
- Pia sessions become ROOMS inside the running MpSession: only approved,
  encrypted members; no new ports. The host keeps the rooms (game mode, attributes, open / closed, max players, the Link Code
  as the room password - checked like the session password, never sent in the clear) and assigns station indexes. A
  station's constant id is a random 64-bit number per room (not the player id: no cross-session tracking).
- Transport: a frame = kind (reliable / unreliable), the game's port (0 station, 1..N player slots), destination (a station or
  all), payload <= 1024 bytes (PacketReader's buffer). Clients send to the host; the host relays to the room and STAMPS the
  sender from the connection (no impersonation). Receive queues per (port, kind) bounded in count and bytes; an oversize or
  over-quota frame is DROPPED and counted, never left blocking a queue; a frame from a non-member is dropped.
- What the game then parses and what we check before it sees it:
  - every message: size <= the receive buffer; the sender's station index valid.
  - ~80 message structs through Marshal.PtrToStructure into a fixed-size buffer (memory-safe: ANetData copies at most its
    size) - their VALUES are unchecked: validators per message type where a value indexes or sizes something.
  - Pokemon (328 bytes) received in Union Room trades (UnionRoomManager ~1410) and battle team selection
    (BattleMatchingManager ~1042, its index unchecked): rebuilt and validated by the game's own PokemonParam code (rule 5)
    before use; an invalid one cancels the exchange for both.
  - battle messages' clientId / commPos (Client.cs ~295-351): range-checked.
  - secret bases (30 statues), names, positions / floats, single-byte indexes, session event station indexes: range-checked;
    names through MpText.
  - PacketReader.ReadObjectOut (an object deserializer) has no caller; it must stay unreachable from the network.

## Link play checks
- MpPeerData: another player's Pokemon (Union Room trade: UnionRoomManager.RecivePokeData; battle team: BattleMatchingManager.
  ReceiveSelectPokemonData) is rebuilt by the game's own code and refused on: wrong size, failed checksum (the game marks it a
  bad egg), numbers no game has (species > 4095, form > 127, move > 8191, ball > 63), level outside 1..100, more
  experience than level 100 needs, more than 3 PP ups, ability / nature / Mint nature / sex / language out of range, EVs > 252 or total > 510,
  IVs > 31, names longer than 12 or with control / format characters. Battle team entries also: slot < 6, team size 1..6,
  stickers <= 20 with ids < 200. Refused -> this player leaves the room: the exchange ends for both, nothing reaches the party.
- Sound data of a Pokemon this game does not have (a species, form, move, item, Ability or ball of a game this player did not import:
  MpLack) is no violation and no strike, but goes no further either (all of its other values are checked first, and only what needs this
  game's table of the species is left out; a ball alone is no obstacle to a battle): see "Different games in one battle or trade". There is no
  check whether a species can have its moves, Ability or machines: what another import allows is not this game's to judge.
- Link battles (Dpr.Battle.Logic.Net.Client): the command copies into native memory are bounded - PacketReader.ReadBytes(byte*,
  len, index) refuses index + size > len (int - uint is computed as long: no wrap). Unchecked managed indexes guarded:
  clientId (command buffers, 4) and commPos (server-version tables) out of range -> ErrorKind.Inconsistent, the battle's own
  error, instead of an exception in the network update.
- Not checked yet: Underground secret bases (statues, names, positions), contests, names shown in the Union Room's messages and
  the other message types the game parses.

## Different games in one battle or trade (protocol version 6)
Every player's National Dex layer is made from their own games, so two players with the same mods can hold different values (Legends:
Z-A gives Medicham another Attack than Sword / Shield) or different species. They may join, see each other and trade; the Mega table's
hash is no longer part of the content list. What matters is compared when it matters:
- **Link battles** (MpTeamCheck; overworld, Union Room, Colosseum, so every kind the game's team choice leads to): when all teams are in,
  each side sends the room its list: a tag naming the teams, one 32-bit sum over the rules of every battle (Struggle, Mega Evolution on
  with a table, the Key Stone), and four for each Pokemon: values (stats, types, Abilities, weight, growth, whether it can evolve; also of
  the forms it can take in battle by itself), moves (their whole rows; with Metronome or Nature Power the whole list; with a crowned
  Zacian's or Zamazenta's Iron Head also the move it becomes), item, and what
  Mega Evolution, Primal Reversion, Ultra Burst and Z-Moves make of it with what it holds. Machine lists, height, prices and the
  like are not in it. All equal: the battle goes on. Otherwise both sides find the same differences in the same lists, tell
  which Pokemon and what about it, and return to the team choice. No answer within 20 s: the player leaves the room.
- **Frames** (MpRooms TRules / RRules, MpTeamRules): at most 446 bytes; read with exact counts (1..24 entries, station < 16, slot < 6, no
  slot twice, no byte left over). The host checks the frame, stamps the sender's station id and passes it to the same room only; 30
  per 30 s per sender, strikes for bad or too many ones. A receiver keeps one list per station and compares only one whose tag
  names the present teams.
- **A Pokemon the other game lacks:** its receiver answers "not in my game" with slot, tag and what is missing (one byte), and does not
  keep the Pokemon. The owner's game believes it only for its own present team and returns to its team choice.
- **Trades:** each game works a Pokemon out by its own tables, so different values stop nothing: both games send their sums for the pair
  (MpDeal TSums, bound to deal, round and the two offers) and both players read one line before the last OK. The receiver answers TLacks when its game
  lacks something of the offer; both choose again. The host only passes these on (its own game may lack the Pokemon and that
  is not a fault of the sender); they count towards the deal's 200 messages. The received Pokemon's stats are calculated anew by the
  receiver's game (the 328 core bytes carry none). In the Union Room a Pokemon the other game lacks ends the trade, with the reason for both.
- **What it is not:** a sum is what the peer says. A modified game can send any list; it then runs apart from the other in its own
  battle, as it could before, and the battle's bounds and errors above hold. Nothing else is decided by a sum.
- The Pokemon of others in the world, on the healing machine and in the chat feed may be of a species this game lacks: numbers
  within the limits pass, and nothing (the feed: the number) is shown for them.

## Trades, battles, healing and invites in the overworld
- Talking: A facing another player's avatar (within 1.6 units, field idle) -> "<name>. What would you like to do?" (Trade, and
  Battle once built) -> an invite (MpTalk, MpDeal). The invited player is asked in the field's message box when idle; a
  question the host dropped closes by itself; the inviter's "Waiting for <name>..." withdraws the invite when closed.
- The host coordinates every deal (rule 4; MpDeal): an invite is refused unless both are members, not the same, neither is in
  a deal, both stand within 6 units in one zone by the positions the HOST last accepted from them (MpWorld.HostNear), and the
  inviter is within its rate (2 s apart, 5 a minute). Timeouts: 60 s for an answer, 90 s for a step one player is waiting on,
  10 minutes with no message at all. A member leaving cancels its deal (before the commit). Deal ids are random 32-bit.
- Trades (MpTrade) use the game's own trade box (BoxWindow network-trade mode) and trade demo. An offer is the Pokemon's
  328-byte core data, checked by the host and by the receiver with the game's own code (MpPeerData, rule 5); a bad one
  cancels the deal and strikes the sender. "Choose again" clears both offers and bumps the deal's round; an offer or a
  forwarded offer from an older round is dropped (an offer crossing a "choose again" can never be shown or traded).
- Two phases (rule 5): Agree names both offers by SHA-256 (a stale agree matches nothing); both agreed -> the box's last OK;
  Confirm -> both confirmed -> the host commits and sends RCommit to both at once; nothing can cancel it after that. Each
  player checks that its offer still lies unchanged in its place (a Shaymin the box itself turned back to Land Forme counts as
  unchanged) and that the received Pokemon is sound - else it cancels instead of confirming - and
  journals (<Lustre folder>/saves/Multiplayer/trade.journal, a fixed path) before confirming and again on the commit; applies
  only on RCommit, as the Union Room's TradeStateModel.ReplacePoke (owner info, Pokedex, ball capsule, trade evolution);
  saves; deletes the journal once the save is written. A crash after the commit is finished from the journal on the next
  load (only if the given Pokemon is still in its place, so never twice). A player whose RCommit was lost asks the host
  when back in the same session (by its certificate hash) - committed deals are kept by id with both players' identities,
  at most 512 per session (MpDeal.MaxCommittedKept: when full, all are forgotten and an earlier deal is then answered "not
  committed") - and applies only on "committed"; anywhere else the journal is dropped and they keep their own Pokemon. The one window left:
  RCommit reaching one player but not the other (a link dropping in that instant) - the other keeps their Pokemon and has
  the received one only if they rejoin that session while the host still remembers the deal; nobody loses a Pokemon they did not agree to give.
- Logs name slots and deal ids, never a Pokemon's data or a chat line.
- Battles (MpBattle): the inviter picks Single or Double; the host makes an 8-digit room code (CSPRNG, no modulo bias) and
  sends it to the two players only. The inviter makes a private 2-player room (MpRooms via PcPia: a Pia session with that
  code as its password) and reports ready (TReady); only then does the host tell the other to join (RGo) - two players
  making the room at once would end in two rooms. Then the game's own Union-style BattleMatchingManager (rules, team, the
  battle, result, "battle again?") runs in the field; its team checks (MpPeerData.BattleTeamEntry) and the battle's own
  bounds stay as in stage 2. A battle deal has no timeouts once under way (the room handles a player going); if the room
  ends under the matching screen and it does not close by itself within 12 s, it is closed (BattleMatchingManager.
  PcForceFinish) and the player gets the field back. Link battles change nothing that is kept (party, items, save).
- Mega Evolution in a link battle (Luminescent mode, when the Mega table names a Key Stone): each player's "I have the Key
  Stone" goes with its own battle invite / yes (one byte, from its own connection); the host passes each to the other player
  only (RStart), never one player's to someone else. Both players' battle servers then decide every Mega request by the same
  two answers (Mega.MegaBattle.TrainerMay: this player's own for its trainer, the other's as passed on) - never this
  machine's bag for the other trainer - so a peer that skips its move list's check is refused on both sides alike and the
  battle stays in step. The Key Stone item itself comes from the Mega table and is compared before the battle (above). A
  modified game can still claim a Key Stone (the Limit below); trainer AI needs none. Protocol version 2.
- Protocol version 3: bit 1 of that Key Stone byte was reserved and unused. Protocol version 8: it is the Z-Power Ring, which
  Z-Moves and Ultra Burst need (Mega.MegaBattle.TrainerMayZ), carried, passed on and decided exactly like the Key Stone. Any
  bit above bit 1 is still refused as a bad invite / answer.
- Protocol version 4: Revival Blessing asks its player for a fainted Pokemon (NatDex.RevivalChoice). It uses the switch request the
  battle already sends, with the asking positions in a byte that was unused, and the ordinary answer: no new message and nothing
  longer. Every battle server checks the answer itself (a fainted member of that player's own party, no Egg) and otherwise
  revives the first fainted one, so a bad or late answer cannot revive anything else. An older build would open a switch screen
  for it, hence the new version: it is refused at the version check.
- Protocol version 5: an Alpha Pokémon walking behind its player. The world profile's shiny byte carries it as bit 1 (bit 0 shiny);
  anything above is refused as before. The option is a Match option: with it off, neither side sends or shows it.
- Real outfits in link battles (overworld, Union Room and Colosseum alike): the VS screen
  (UIBattleMatching.LoadCharacterModel) and the battle's trainers (BattleMatchingManager.GoBattle) take each other player's
  look from their world-presence profile (MpLooks.ForBattle), not their dress number read through this game's slots: the
  dress this game shows their character with, or - for a pack character no slot here holds - a spare dress of this game
  whose BATTLE model reads the pack's file while the matching runs (PcCharacters.Borrow; never this player's own dress,
  never a slot given to someone; returned at FinishMatching / session end). No file name or path comes from the network.
- Healing (MpHeal): the heal script's four machine commands (_POKECEN_PUT_BALL, _PC_RECOVER_ANM, _POKECEN_CLEAR_BALL and
  the nurse's _OJIGI) also send a small event (what, slot 0..5, ball id 1..27; a put also carries the monitor icon's
  species / form - no icon when this game does not have it - sex, shiny type and egg flag; nothing else of the Pokemon) to the host, which passes it only to players
  in the same zone (by host-accepted positions), 30 per 10 s per sender, strikes for bad frames. Receivers play it on their
  OWN machine and monitor (balls - the model loaded first, in order - icons, glow, clear) and their nurse turns to the machine, back to that
  player's avatar, and bows; only while their own field runs no event; leftover balls are cleared after 15 s. Display only:
  nothing of the receiver's party, save or scripts changes.
- Emotes (MpEmote): a player sends two bytes (type, the emote 0..11) and the host passes three on (type, the sender's slot by its
  connection, the emote) to the players in the same area within 40 units, by the positions it last accepted. Any other length or number
  is refused and struck, more than 8 in 10 s are dropped and struck, 20 strikes end the connection; nothing is passed on for a player who is
  away or gone quiet. A player shows one only on an avatar it already shows and not from a player it muted. It is the game's own balloon
  for a second: no text, nothing kept.
- Shared visible wild Pokemon (MpWild, MpWildHost; only with Visible wild Pokemon on): the host keeps the register - every one has an id, its
  data, an owner (the player whose game moves it) and perhaps a holder (the player battling it) - and decides everything; the others ask.
  Closed table, every frame read whole and refused at any other length:

  | From a player | Content | The host accepts it when |
  |---|---|---|
  | Enter | area | it is the area of the player's last accepted state (kept until it is; then the area's Pokemon are sent once) |
  | Leave | - | always |
  | Offer | nonce, 2 flag bits, home, direction, 328 bytes | the player is in that area; home within 36 units of it; fewer than "Visible at once" within 30 units, fewer than 160 in all; one Alpha or Terastallized one within 60; not both at once, and a type of its own only where the session has wild Tera Pokémon (refused, not struck); the data sound (MpPeerData) and that of a wild one: no Egg, no nickname, no effort values, no event mark, not fused; at most 30 in 10 s |
  | Moves | clock, 1-16 times id, position, direction, clip, 2 flag bits | it owns the one named and nobody holds it (else that entry is skipped: it may have changed hands on the way); within 60 units of it and no faster than 12 units a second |
  | Gone / Give | id | it owns it and nobody holds it |
  | Touch | id | nobody holds it, the player holds no other, stands in that area within 8 units and is not in a battle. Again from the holder: the time before the battle begins anew, 60 s at most |
  | End | id, gone or not | it holds it |

  From the host: Add, Refused, Moves, Owner, Held, Gone, No, Clear, each read whole with the same limits; a player keeps at most 160 and checks the
  data again before it makes a model or a battle of it. 40 frames a second and player, more are dropped and struck; 50 strikes end the
  connection. Positions are finite and within the map's limits; numbers of clips are used only inside the model's own list.
- Every wait of it ends: an offer after 5 s, a touch after 3 s (a yes that comes later is given back), a held one whose holder is not in a battle
  after 10 s, one whose holder is gone at once. A holder that vanishes takes it along, so that nothing can be caught twice by pulling the plug.
- What a modified game can still do: offer any sound Pokemon as a wild one, as it could trade one, and say that a battle is lost that was won. What
  a player catches gets that player's own trainer data by the game's own code, as always. Nothing of a save, a file or a name is in any of these frames.
- The wild Pokemon randomizer (MpRandomizer): in a
  session everyone uses the HOST's randomizer (PcRandomizer) so players travelling together meet the same Pokemon. The host
  sends one fixed 18-byte frame (type + a 17-byte record: format 2, mode 0..2, degree 25..500 or 1000, four flag bits,
  starters 0..2, a 64-bit seed, wild / trainer level percent -50..100, fully-evolved level 0 or 20..100) to each player as it joins; only the host sends it (a frame from a player is logged and
  dropped on the host; a player reads frames from the server id only and of exactly that size). Every value is checked to its
  range and a bad record is refused whole, never clamped (PcRandomizer.Unpack); a resend within 5 s is ignored. Nothing is
  read but the record - no text, no file name. The player's save and its randomizer.txt are never touched; its own
  randomizer comes back when the session ends. A host can choose any seed - that only picks which Pokemon appear, which the
  host's shared world decides anyway.
- The time of day (MpClock): in a session everybody has the HOST's. The host sends one fixed 6-byte frame (type, the second of the day
  0..86399, the minutes of play a day takes 10..1440) to each player as it joins, when it changes its option and once a minute; a player
  reads frames from the server id only and of exactly that size, and a value out of range is refused whole. It is a time of day, no date:
  what happens once a day, the day of the week and the save stay with the player's own real date, so a host cannot give or take a day. The
  most a host can do is let a guest's berries grow at the pace of its own day. The player's own clock comes back when the session ends.

## Team battles: two players on one side
Players in a team meet wild Pokémon and Trainers together (behaviour backported from uDPRE's Team Up; messages and checks are
Lustre's own). `udpr.team`, one closed table; the session host decides who is in a team and who is in a fight.

- **Consent.** A team starts with an invite and a yes (MpDeal, kind Team); every single battle asks again, and only the player's own
  press joins. A team ends when a member leaves it or the session.
- **The host makes the fight:** its number, its private room code (cryptographic random) and the list of its people. The sender of
  every message is the connection's own slot, never a field. Messages from outside the fight, for another step or a second time are dropped.
- **What is sent:** Offer (kind, foes' species and levels, trainer numbers), Answer, Side (each player's own party, checked like a
  link battle's team, plus level limits and caps, seven yes / no rules such as the Key Stone, the Terastallization choice (0..21), and a Pokédex bitmap - all range-checked, used for this battle only), Spec (from the leader:
  arena, weather, foes; foes are checked like a traded Pokémon since one may be caught; numbers only, no asset names or text), Ready /
  Go, Loaded / Begin, Learnt (a Pokémon's four moves; only its owner, only moves it can hold), Used (an item its owner reserved that turn).
  All frames fit the 8 KiB limit; each has a maximum of its own and must end exactly.
- **Results are not sent.** Each player keeps what their own battle client was shown by the battle's own commands, applied to their own
  Pokémon only (matched by personality and trainer number): no message can change a party, bag, money or box.
  Won, lost, drawn or run is read from the battle's ending command (size and range checked); any other value, or none, counts as a lost link.
- **A lost link** ends the battle for both: what each had before it stays, no blackout, nothing gained except a Pokémon the player had
  caught already. No machine takes over the battle.
- **Waits:** an answer 12 s (the prompt shows 10), setting the battle up 45 s, entering the room 30 s, a choice in the battle 180 s, a member who is
  busy close by 60 s; each ends in "battle alone" for the leader or, in the battle, in the game's own choice.
- **Rates:** offers 2 s apart and 12 a minute, other messages 120 a minute; 20 refused messages and a client is disconnected.
- **Different games:** sides carry the rule sums link battles compare; a difference or a Pokémon one game lacks means the leader battles alone
  and both are told why.
- **An own Pokémon the player's import lacks** (NatDex.Missing): with one in the party no battle is shared, asked or answered, and the player reads why. In a raid it cannot be
  chosen; the others of the party can.
- **A Pokémon's own Tera type** (protocol version 14) travels in four bytes of the 328 that the original game leaves empty. They are no reason to refuse a Pokémon: only a sound
  record (its mark, a type that exists, its check value) counts, and anything else is as if nothing were stored. So no value from outside becomes a type the tables lack. Every
  game works out the type itself, and it is part of the sums that team battles compare before they begin. The self-test tries every value of each of the four bytes.
- **Doors** (protocol version 15) are one bit in a player's state: "the door my script works on stands open". It names no door. Each game looks for one itself, at most 3 units
  from where that player stands in the same area, and only plays that door's own opening and closing with their sounds: no lock, flag or warp changes, and a door this player
  is going through is left alone. A door stays open for at least 0.4 seconds, so a sender that flips the bit cannot make it rattle; a muted player's doors open without a sound;
  a player who leaves or whose states stop coming holds none open.
- **Terastallization.** The leader's machine takes a request only for a Pokémon of the person who sent it, once a battle, into the type of the choice
  that came with that person's side; the other machines take the same type from the same side and the moment from the leader's battle.
- **A shared visible wild Pokémon** (MpWild) stays held by the leader while the partner is asked: the leader asks for it again every 3 s, which the
  host allows for 60 s in all. If the host has given it back meanwhile there is no battle. Caught or beaten by either person it is gone for everybody.
- **Invites on the Players page** are answered only after they have been on the screen for 0.6 s; an earlier press starts that wait over.

## Raids

A raid with other players is a fight of `udpr.team` (above) with another kind: the same table, steps, limits and strikes, and everything said there holds. What is different:

- **Who is asked.** The starter chooses: the team, or everybody near (same zone, within 40 units by the host's own positions, not busy). No invite comes before it, so an
  offer is only a row on the screen, four a minute from one starter at most, and nothing happens without the asked player's own press and choice of a Pokémon.
- **The lobby** lasts 30 s. The host tells the starter who joined, cannot join or stepped back (a kind, a slot, a number of people 1..4). The starter may begin sooner or call it off,
  whoever joined may step back. Four people are the most; whoever says yes later is told that it is full.
- **The raid scenes are a condition.** Nobody is in a raid whose National Dex lacks the scenes of Scarlet or Violet. Each game asks its own files before it offers or says
  yes, and each side carries the word "I have them"; the host takes nobody in without it. It is only a word: a modified game that says so falsely shows no scenes, and nothing
  on the other machines waits for it.
- **A side** is one Pokémon, healed, a copy: two or none refuse the side.
- **The description of a raid** (difficulty, the Pokémon behind the tear, computer partners, Terastallization yes or no) is made by the starter's game after all sides are there. The
  host and every guest check it: a species and form that can be behind a tear, the difficulty's level, enough perfect IVs, no training, moves it learns by that level, an item
  its kind can hold in the wild; partners of the known list, each class once, with their own moves, one in every place that is left, no more and no fewer; Terastallization exactly when
  the sides say so. Every Pokémon goes through the check that trades use. One wrong value refuses the whole raid.
- **What follows from it** (the boss's moves, HP, Terastal type, its extra move) every game works out itself; what the starter's game says is only compared. Turns, shield,
  extra actions and cheers are rules of the difficulty: their sum is part of the rule sums. A difference is nobody's fault: there is no shared raid, and both are told.
- **During the battle** the starter's machine decides. A choice (move, cheer, own Terastallization) is a request for one's own Pokémon; it checks cheers left, charge and
  move list. A cheer the rules refuse is a turn waited.
- **The catch** happens in each player's own game: the copy is the Pokémon of the description that was checked at the start, the ball is the one this player threw and leaves this player's
  bag. Room for it is checked before joining. No message can put anything else into a save, and the party is untouched by a raid.
- **When it cannot be shared** (nobody joined, somebody left while it was set up, different games) the starter plays it with computer partners; the others stay where they are.
- **Somebody goes away in the middle** (quits, crashes, loses the network): every machine sees their place in the room become empty, no message is needed and none is believed: "I leave"
  counts only for the one who says it. The starter's machine lets the computer play that place from the request that was still open. The one who left has what they had before.
- **Nobody speaks for somebody else.** In a battle of `udpr.team` a choice is taken only from the station of that person, and the battle's commands only from the starter's.
- **A lost link** (one's own, the starter's, the session host's) ends the raid: each has what they had before, no blackout, and the tear stays open. If the starter's game had already said
  that the raid is won, the catch counts: it is made in each player's own game, from the description checked at the start.
- **Waits before the battle:** the lobby 30 s, setting up 75 s, entering the room 60 s; each ends in a raid with computer partners for the starter and in the field for the others.
- **Waits in the battle:** a choice 59 s, then the game chooses; after two missed ones 5 s until that player presses something. Everybody else is ready and a machine has not answered for
  90 s: the starter's machine takes it out of the room, the computer plays on. Nothing from the starter's machine for 240 s: the link counts as lost. The ball 30 s, then the one
  under the cursor is thrown.

## Weaknesses to avoid

- No oversize packet may stay at the head of a queue, sizes are re-checked when relaying, receive queues are bounded and a frame
  from an unknown sender is dropped.
- A session password never leaves the machine, not even as a hash: inside DTLS the joiner answers the host's random nonce with
  HMAC-SHA256(key = PBKDF2(password, session salt), nonce), checked in constant time, one attempt per nonce, a few tries per
  address per minute.
- Session traffic is never plain text or unauthenticated (the certificate request and the LAN beacon, which come before a
  session, are covered under Session design).

## Host approval
- **Player identity.** On first multiplayer use the game makes a key pair (ECDSA P-256 where the runtime has it, else RSA
  2048) and keeps it in `<Lustre folder>/saves/Multiplayer/identity.key` (owner-only file permissions; never sent anywhere). The player id
  is the SHA-256 of the public key; the UI shows its first 64 bits as four groups (e.g. `3F9A-07C2-...`), which players can
  compare out loud.
- **Proof, not claims.** In connection approval (inside DTLS) the joiner sends its public key and a signature over
  `"udpr-join-v1" | host nonce | session certificate SHA-256 | protocol version`. The host checks the signature before anything
  else: a copied id, name or old message is useless (the nonce is fresh and single use; the certificate hash ties the proof to
  this session, so it cannot be relayed to another host).
- **Known player** (id in the host's list) -> admitted without a prompt (the session password, if one is set, still applies).
  **Blocked** -> refused with the generic reason, no prompt. **Unknown** -> NGO pending approval: the host gets the prompt;
  the joiner sees "Waiting for the host"; no answer in 60 s = refused. Allow -> admitted and saved; Deny -> refused (asks again
  next time, after a 60 s cool-down for that address); Block -> refused and saved as blocked.
- **Prompt spam:** one pending request per address and per id, at most 3 pending in total (more are refused at once), a
  cool-down after a deny or timeout, and the per-address attempt limits above. A prompt never steals input in a battle or a
  menu: it waits for the field (or shows on the Multiplayer menu's Host page); the 60 s count from the request.
- **Stored on the host:** `<Lustre folder>/saves/Multiplayer/known_players.txt` - id, the name shown at approval, the date; blocked ids
  likewise. No IP addresses. Removing an entry is immediate (a removed player who is connected stays until they leave).
- **Files of another version** (docs/UPDATES.md): an identity that is damaged is put aside and the player is told; one of a newer Lustre, or one
  that cannot be opened, is left alone and there is no online play until it can be read: never silently a new player. Lines and words in the
  lists that this version does not know are written back, so that going back a version loses no block.
- **Where it is managed:** a new Multiplayer button in the X menu (host / join / LAN, known and blocked players, the player's
  own id). Not in Options.
- What it proves: the same game install (key) as before - not a real-world identity. The first approval is the host's call,
  which is why the prompt shows the id and look and not just the name.

## Saved sessions
The Join page keeps the sessions a player joined: up to 30 favourites and the last 10 others (MpSavedSessions). Every hosting has a fresh certificate,
so an old join code is worth nothing; what lasts is the host's identity (identity.key).
- **Learnt inside DTLS.** After a join by code or LAN beacon that worked, the host sends a Welcome to the player it let in: its public key, the
  session's name, and a signature over the join request's nonce and the certificate's SHA-256. Only then is the session saved, with the address and
  port that were used.
- **Proved before anything is sent.** To join again, the player's game fetches the certificate as always and then asks for a proof: its own nonce, the
  nonce the host has just given out, and a mark, SHA-256(`"udpr-mark-v1"` | the saved public key | both nonces). The host signs
  `"udpr-host-v1" | protocol version | kind | both nonces | certificate SHA-256 | password flag | salt`. If that holds for the saved key, DTLS is pinned
  to the certificate. If it does not, nothing more is sent: no join request, no password proof. The page says that the host there is not the one
  that was saved and that a new join code settles it (a friend with a new installation has a new identity too).
- **One key, separate purposes.** Join requests begin with `"udpr-join-v1"`, host proofs with `"udpr-host-v1"`; Welcome and proof differ in the kind
  byte. No signature is good for another purpose.
- **Who learns what.** A host proves itself only for a mark, and only somebody who knows its public key can make one: a stranger cannot ask who hosts at
  an address. A mark seen on the way is no use at another address, because that host gave out another nonce.
- **No amplifier, little work.** Proof requests have the size of the others and are longer than any answer; the rate limits are shared with them. A
  proof needs a nonce this address has just received, so a false sender address gets none. At most 4 proofs a second; beyond that there is no answer,
  the player's game asks again and in the end says "busy", never "another host".
- **Passwords** are remembered only if the player says so (off at every join), and only after they worked: the PBKDF2 key for this host's salt, not the
  text. The host's salt stays until it sets a password again. With another salt, or after a refusal, the kept key is deleted and the player is asked.
- **`saves/Multiplayer/sessions.txt`** is owner-only and never logged. Whoever reads it learns where the player's friends host, and with a remembered
  key can pass that host's password check (the host still asks before it lets a new identity in) and can try to guess the password behind it
  offline. It does not contain the password itself, which may be used elsewhere.
- **Known limits.** Everybody whom a host ever let in can recognise that host again at any address they can reach, also after it blocked them; so can
  somebody who could read the traffic between the two while a proof was sent (a P-256 signature gives its public key away). A new identity
  (deleting identity.key) ends that, and friends then need a new code and a new yes.

## Session rules
- **Content must match:** the game (Brilliant Diamond and Shining Pearl are one: the same data), the game mod whose code runs
  and every data mod in load order, each with its version (MpContent; game id "vanilla" or "m-" + a hash of that list). Which games
  the National Dex was imported from is not part of it ("Different games in one battle or trade").
- **Every game option has a multiplayer class** (PcGameOptions.Def.Mp; a new option must say): Personal (never checked:
  difficulty, Nuzlocke, comfort, livelier followers, distortion rifts), Cheat (every cheat.*; a cheat used earlier in the run counts - its effects stay), Boost
  (shiny odds, Poké Radar perfect IVs), Match (what both sides must do the same way: No levels mode, visible wild Pokémon and
  its two settings, Alpha Pokémon, wild Tera Pokémon, Mega Evolution). The host chooses whether cheats (default no) and boosts (default yes) are allowed; Match
  values must equal the host's. The rules are fixed when hosting starts.
- **Match values hold for the whole session:** the code that uses a Match option reads the session's value
  (PcGameOptions.EffectiveIndex: the host's at hosting, a joiner's as admitted), not the option as it is now, and the
  option's row is greyed out with the reason while hosting or joined (the Y reset and the save leave it alone). So a value
  changed during the session - in the menu or any other way - cannot make the two sides disagree; it applies after leaving.
- **Told, not just refused:** the certificate service also answers an info request (same padded size, no nonce) with the
  game id, the content list (at most 16 parts) and the rules, so a joiner checks itself before connecting and says what
  differs ("the host has X 2.1, you have X 2.0" / "Every ball catches: the host does not allow cheats"). The host checks
  again at approval (reason "game" / "rules"). This reveals the host's mod list and rules to anyone who can reach its port -
  accepted: it is what joining needs, and nothing personal.
- **Limit:** a modified game can report anything. These checks keep ordinary players to the host's rules; they are not a
  security boundary. What protects players is that nothing from another game is trusted (rules 3-5: traded Pokémon are
  validated on their own).

## Profiles and the Multiplayer menu
- Everything is set in the X menu's Multiplayer menu, a page of its own over the field (PcMultiplayerScreen): Host / Join / Players /
  Profiles. The host settings are kept when the page is left or hosting starts; Y on the Host page is the defaults, Y again undoes it.
  Up to 10 named profiles of the host settings.
- The LAN list's port is open only while the Join page is shown and there is no session (rule 1; ListenLan / Hush).
- Allow / Deny / Block goes to the joiner the page shows: a press in the first 0.6 s after another one took their place does nothing
  (Settled), so an Allow, which is remembered for good, never reaches someone who has just appeared under the cursor. Invites likewise.
- Allowing, blocking and forgetting a remembered player takes effect at once. Forgetting asks "Sure?" for a saved session, as does saving
  over or deleting a profile.
- <Lustre folder>/saves/Multiplayer/profiles.txt is owner-only. A session password is never stored: the keyboard's text becomes a random
  salt + PBKDF2-SHA256 key at once and the text is dropped; the host checks joiners against that key (the salt goes to joiners
  in the certificate reply, as before). Someone who reads the file can join that host's sessions with the key, but does not
  learn the password (which may be used elsewhere).
- A first-time joiner never interrupts the host: the chat feed says who is waiting and a pinned row counts
  down (MpJoinNotice); the host answers on the menu's Host page (Allow / Deny / Block; Allow = remembered), which opens on
  that page while someone waits. Nothing takes the host's input. The wait is 60 s from the request (NGO's approval wait is
  75 s); a host who doesn't answer in time (a long battle) - the joiner is told the host did not answer and can try again.
- Invites (battle / trade) to a player never interrupt them either: a feed line and a pinned
  countdown (MpTalk); the answer is the Players page's Invite row (Accept / Decline), or the same two after
  talking to the inviter (MpTalk.Asked: for the invite shown there only). Decline goes at once; Accept is sent when the
  player is back in the field, so nothing starts under an open menu. The host still checks every invite (MpDeal: reach, rate,
  one deal per player, 60 s answer wait).
- Text from other players (names, LAN session names) is shown through MpText: tags escaped in TextMeshPro rows, '<' '>' as
  look-alikes in message boxes.

## Phones
- The Multiplayer menu works by touch: a tap is A on what it touches (a value's arrows step it), a tap on a tab opens the page, and a
  sideways swipe turns it, one page a swipe (PcTouchControls, PcMenuScreen.SwipesFrom). The keys named at the bottom (paste a code, clear a
  password, defaults) can be tapped too.
- Android: broadcasts (the LAN list) reach an app only with a Wi-Fi multicast lock - held only while the LAN list is open
  (MpAndroidLan). The app declares INTERNET, ACCESS_WIFI_STATE and CHANGE_WIFI_MULTICAST_STATE (setup/lib/android_app.py);
  without the last, the lock is refused (logged) and only join codes work. Not yet tried on a phone.
- iPhone: the system asks before an app talks to its local network; LustreProductIos writes the sentence it shows
  (NSLocalNetworkUsageDescription). Sending and hearing broadcasts also needs Apple's multicast entitlement
  (com.apple.developer.networking.multicast; [TN3179](https://developer.apple.com/documentation/technotes/tn3179-understanding-local-network-privacy)),
  which Apple grants on request. Lustre's app does not have it, so on an iPhone no beacon is sent and the beacon port is never opened
  (PcTarget.LanList): the Join page leads with the host's code, which needs no such permission.
- A phone that leaves the game (home button) stops its network. For less than 30 s the session goes on: what the others sent meanwhile arrives in
  one go, and the host's limits per second count for the seconds it missed too (MpSession.Behind, at most 60 s, for the 2 s after), so that
  nobody is struck or dropped for that. After 30 s (the transport's timeout) the others see that player leave; the returning game ends its
  connections at once as well instead of waiting for its own timeout.
- A session that ends without the player's doing (the host left, the connection was lost) is said in the chat box, not only on the Multiplayer page.

## Session design
- Hosting makes a fresh key pair + self-signed certificate (CN `udpr-session`, valid for the session, key never written to
  disk) and starts NGO's UnityTransport in secure mode (`SetServerSecrets`).
- A joiner first sends one small UDP request to the host's port + 1 ("cert?"); the host answers with its certificate (public)
  and a fresh 32-byte nonce bound to the requester's address (60 s, single use). The joiner hashes the certificate and
  compares it with the fingerprint it already has - from the join code (direct address) or the LAN beacon - and refuses on a
  mismatch. It then connects with `SetClientSecrets("udpr-session", <that certificate>)`: DTLS only completes against that
  exact certificate (pinned).
- A saved session has no fingerprint: there the certificate must be signed by the saved host ("Saved sessions").
- Join code: address, port and the first 128 bits of the certificate's SHA-256, in one copyable string.
- Approval data (inside DTLS): protocol version, game id, the session-rules values (Session rules), the nonce, the identity public key + signature (Host approval), and - with a session password -
  HMAC-SHA256(PBKDF2-SHA256(password, session salt, 100k), nonce). The host checks version / game, nonce freshness and
  single use, the HMAC in constant time; per-address attempt limits; reasons returned are generic ("refused" / "version").
- The "cert?" responder answers only while hosting, rate-limits per address, and its reply is no larger than the request
  times a small factor plus the certificate (no amplification: requests must be padded to a minimum size).

### Netcode receive limits

The Netcode package in `Packages/` is patched to check framing, buffer lengths, observer lists and version tables before it
allocates from those counts; rejection messages leave out packet payloads
([details and licence](../Packages/com.unity.netcode.gameobjects/LUSTRE-PATCH.md)).

On top of that, a connection accepts only messages that belong to the current direction and join phase. Named messages have an
8 KiB limit and tighter limits in their handlers. Network object spawns and RPCs are rejected. Blocking a player who is
connected ends their session.
