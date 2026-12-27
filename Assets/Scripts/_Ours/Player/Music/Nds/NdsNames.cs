// Music of the Nintendo DS games: what the pieces are called and when they play. Owned code.
//
// The games name their music with abbreviations, mostly Japanese words. The lines below say in our words what such a part of a name means ("gymreader" -> Gym
// Leader); a name is put together from its parts (kind of place + number, season, day or night, 8-bit version). What no line knows keeps its name as the title and
// is Other: nothing is guessed.
using System;
using System.Collections.Generic;

namespace PcMusic
{
    internal static class NdsNames
    {
        // a line: kind, then "part Title; part Title"
        const string Any = @"
Title title Title screen; title00 Title screen; pokemon_theme Opening; gf_logo Game Freak logo
Credits ending Credits; ending2 The end; bld_ending Credits; theend The end; staffroll Credits
Scene starting Start; starting2 Start 2; shinka Evolution; koukan Trade; e_dendouiri Entering the Hall of Fame; dendo Hall of Fame; e_tsureteke1 Come along; e_tsureteke2 Come along 2; tsureteke Come along
Scene wifi_access Connecting; wifi_present Mystery Gift; present Mystery Gift; guruguru Spin Trade; gts Global Trade Station; wifilobby Wi-Fi lobby; wifiunion Union Room; wifigame Wi-Fi Plaza games; wifiparade Wi-Fi Plaza parade; e_shirona Cynthia; e_handsome Looker; e_n N; e_g_cis Ghetsis; e_new_g_cis Ghetsis
Scene e_rival Rival appears; e_support Support; e_doctor Professor Juniper; e_doctor2 Professor Juniper 2; e_plasma Team Plasma; e_sage The Seven Sages; e_7_sage The Seven Sages 2; e_inishie Ancient times; e_emotion Emotion; e_trouble Trouble; e_last Farewell; e_opening Opening scene; e_champion Champion Alder; e_kanransya Ferris wheel
Scene win1 Victory: wild Pokémon; win2 Victory: trainer; winbrain Victory: Frontier Brain
Bicycle bicycle Bicycle
Surf naminori Surfing; diving Diving
Building fs Poké Mart; gym Gym; labo Professor's laboratory; bld_gtc Global Terminal; bld_bld_gtc Global Terminal; glterminal Global Terminal; game Game Corner; bld_game Game Corner; gate Gates; bf_factory Battle Factory; bf_stage Battle Hall; bf_castle Battle Castle; bf_roulette Battle Arcade; wifitower Wi-Fi battle tower; battletower Battle Tower; battletower2 Battle Tower 2; bf_towwer Battle Tower
PokemonCenter pokecen Pokémon Center; pokesen Pokémon Center; pc_01 Pokémon Center (day); pc_02 Pokémon Center (night)
BattleWild vs_norapoke Wild battle; ba_poke Wild battle; vs_tsuyopoke Wild battle: strong Pokémon
BattleTrainer vs_trainer Trainer battle; ba_train Trainer battle; vs_trainer_s Trainer battle 2; vs_trainer_m Trainer battle 3; vs_trainer_wifi Trainer battle (Wi-Fi); vs_wcs Battle: World Championships
BattleGym vs_gymreader Battle: Gym Leader; vs_gymleader Battle: Gym Leader; ba_gym Battle: Gym Leader; battlesuperior Battle: Gym Leader's last Pokémon
BattleRival vs_rival Battle: rival; ba_rival Battle: rival
BattleFacility vs_subway_trainer Battle: Battle Subway; ba_brain Battle: Frontier Brain; ba_tower Battle: Battle Tower
BattleSpecial battlepinch Battle: low HP
Jingle me_asa A new morning; me_lvup Level up; me_item Item received; me_keyitem Key item received; me_pokeget Pokémon caught; me_shinkaome Evolution complete; me_badge Badge received; me_waza Move learned; me_acce Accessory received; me_wasure Move forgotten; me_kinomi Berry received; me_tamago_get Egg received; me_bpget Battle Points received
Jingle me_hyouka1 Rating 1; me_hyouka2 Rating 2; me_hyouka3 Rating 3; me_hyouka4 Rating 4; me_hyouka5 Rating 5; me_hyouka6 Rating 6";

        const string HeartGold = @"
Town t_wakaba New Bark Town; c_yoshino Cherrygrove City and Mahogany Town; c_kikyou Violet City and Olivine City; t_hiwada Azalea Town and Blackthorn City; c_kogane Goldenrod City; c_enju Ecruteak City; c_tanba Cianwood City
Town c_kuchiba Vermilion City; c_yamabuki Saffron, Pewter and Viridian City; c_hanada Cerulean City and Fuchsia City; t_chion Lavender Town; c_tamamushi Celadon City; t_masara Pallet Town; t_guren Cinnabar Island
Route champroad Indigo Plateau; safari_road Safari Zone gate
Cave d_tokiwanomori3 Viridian Forest; d_kouen National Park; to_madatsubomi1 Sprout Tower; d_chikatsuuro Union Cave; d_chikatsuuro_phc Union Cave 2; d_unknown_iseki Ruins of Alph; to_yaketa Burned Tower; to_suzu Bell Tower; to_toudai Lighthouse; d_ajito Team Rocket's hideout; d_koorinonuke Ice Path; ryuunoana Dragon's Den; d_iwayama Rock Tunnel and Mt. Mortar; d_champroad Victory Road; d_shinto Sinjoh Ruins; safari_field Safari Zone
Building utsugi_rabo Professor Elm's laboratory; kaburenjou Kimono Dance Theater; ohkido_rabo Professor Oak's laboratory; safari_house Safari Zone Gate house; kousokusen S.S. Aqua; pt_entr Pokéathlon Dome
Scene ohkido Professor Oak; e_rival1 Rival appears; e_rival2 Rival leaves; taikaimae Before the Bug-Catching Contest; taikai Bug-Catching Contest; kaidenpa Strange radio signal; senkyo Team Rocket occupies the Radio Tower; senkyo_r Team Rocket occupies the Radio Tower 2; e_linear Magnet Train; otsukimi_event Clefairy dance at Mt. Moon
Scene hue Poké Flute; e_minaki Eusine; ibuki Clair; win2_not_fan Victory: trainer 2; win3 Victory: Gym Leader; e_support_m Ethan; e_support_f Lyra; gameatari Game Corner: win; e_maiko_mai Dance of the Kimono Girls; e_maiko_theme Kimono Girls; e_houou Ho-Oh appears; e_lugia Lugia appears; e_g_pichu Spiky-eared Pichu; e_arceus Arceus
Other radio_jingle Radio: station jingle; radio_komoriuta Radio: lullaby; radio_march Radio: march; radio_unknown Radio: Unown; aikotoba Radio: password show; radio_r_101 Radio: Hoenn (Route 101); radio_r_201 Radio: Sinnoh (Route 201); radio_trainer Radio: trainers; radio_pt Radio: Pokéathlon; radio_variety Radio: variety show
Other pt_open Pokéathlon: opening; pt_title Pokéathlon: title; pt_game Pokéathlon: event; pt_gamef Pokéathlon: final event; pt_result Pokéathlon: result; pt_end Pokéathlon: closing; pt_end_field Pokéathlon: closing 2; pt_victory Pokéathlon: victory
Encounter eye_j_shoujo Encounter: girl (Johto); eye_j_shounen Encounter: boy (Johto); eye_j_ayashii Encounter: suspicious trainer (Johto); eye_bouzu Encounter: sage; eye_maiko Encounter: Kimono Girl; eye_rocket Encounter: Team Rocket; eye_k_shoujo Encounter: girl (Kanto); eye_k_shounen Encounter: boy (Kanto); eye_k_ayashii Encounter: suspicious trainer (Kanto)
BattleWild vs_norapoke_kanto Wild battle (Kanto)
BattleTrainer vs_trainer_kanto Trainer battle (Kanto)
BattleGym vs_gymreader Battle: Johto Gym Leader; vs_gymreader_kanto Battle: Kanto Gym Leader
BattleTeam vs_rocket Battle: Team Rocket
BattleChampion vs_champ Battle: Champion Lance and Red
BattleLegend vs_suicune Battle: Suicune; vs_entei Battle: Entei; vs_raikou Battle: Raikou; vs_houou Battle: Ho-Oh; vs_lugia Battle: Lugia; vs_kodai Battle: Kyogre, Groudon and Rayquaza
Jingle me_mushitori1 Bug-Catching Contest: first; me_mushitori2 Bug-Catching Contest: second; me_mushitori3 Bug-Catching Contest: third; me_cardgame1 Card game: won; me_cardgame2 Card game: lost; me_pokegear_regist Number registered; me_gonin Five; me_pt_new Pokéathlon: new record; me_pt_resultg Pokéathlon: result jingle; me_pt_special Pokéathlon: special; me_pt_victory Pokéathlon: victory jingle; me_roulette Battle Arcade: roulette; me_castle Battle Castle: jingle; me_minigame Minigame";

        const string Platinum = @"
Town town01 Twinleaf Town; town02 Sandgem Town; town03 Floaroma Town; town04 Solaceon Town and Pastoria City; town05 Celestic Town; city01 Jubilife City; city02 Canalave City; city03 Oreburgh City; city04 Eterna City; city05 Hearthome City; city06 Pastoria City; city07 Veilstone City; city08 Sunyshore City; city09 Snowpoint City; city10 Pokémon League; city11 Fight Area and Survival Area
Route road_a Routes 201 and 202; road_b Routes 203, 204 and 218; road_c Routes 205 and 211; road_d Routes 206 to 208; road_e Routes 209 and 212; road_f Routes 210, 214 and 215; road_snow Routes 216 and 217; road_bza Routes 228 and 229; road_bzb Battle Zone route; town06 Routes 225 and 227; town07 Route 213 and Resort Area
Cave tankou The Underground; hatanige The Underground: flag; d_01 Victory Road; d_02 Eterna Forest and Solaceon Ruins; d_03 Old Chateau; d_04 Oreburgh Mine and Iron Island; d_05 Oreburgh Gate and Wayward Cave; d_06 Stark Mountain; d_hardmt Stark Mountain; d_ryayhy Lake caverns; d_kouen Amity Square; d_safari Great Marsh; d_lake The three lakes; d_mount1 Mt. Coronet; d_mount2 Spear Pillar; pl_d_giratina Distortion World; aus Hall of Origin
Building d_agito Team Galactic's headquarters; d_ginlobby Team Galactic's Eterna building; d_league Pokémon League, inside; bld_dendo Hall of Fame; bld_legend Legend; kenkyujo Professor Rowan's laboratory; bld_con Contest Hall; bld_tv Jubilife TV; piano Piano; audio Audio
Scene opening Beginning; tv_housou TV programme; the_event01 Event 1; the_event02 Event 2; the_event03 Event 3; the_event04 Event 4; the_event05 Event 5; fue Azure Flute; the_riv Rival; the_boy Lucas; the_girl Dawn; the_akagi Cyrus; ev_dendo1 Entering the Hall of Fame; bld_ev_dendo2 Hall of Fame 2; ev_legend Legendary Pokémon appears; kusagasa Poké Radar; kinomi1 Making Poffins; kinomi2 Making Poffins 2; ev_gira Giratina appears; ev_gira2 Giratina appears 2; handsome Looker
Scene winpoke Victory: wild Pokémon; wintrain Victory: trainer; wintgym Victory: Gym Leader; winchamp Victory: Champion; winginga Victory: Team Galactic; winakagi Victory: Cyrus; wintenno Victory: Elite Four
Other slot Slot machine; slot_atari Slot machine: win; slot_ooatari Slot machine: jackpot; con_test Contest; co_dress Contest: dressing up; co_kawai Contest: cute; co_kashi Contest: smart; co_utsuk Contest: beautiful; co_takuma Contest: tough; co_kakko Contest: cool; co_kekka Contest: result; co_fanfa Contest: winner; mtkakko Contest 2: cool; mtkashi Contest 2: smart; mtkawa Contest 2: cute; mttakma Contest 2: tough; mtutsuk Contest 2: beautiful
Encounter eye_boy Encounter: boy; eye_kid Encounter: youngster; eye_fight Encounter: fighter; eye_ginga Encounter: Team Galactic; eye_lady Encounter: lady; eye_mount Encounter: hiker; eye_rich Encounter: rich trainer; eye_enka Encounter: singer; eye_mys Encounter: mysterious trainer; eye_elite Encounter: elite trainer; eye_girl Encounter: girl; eye_sport Encounter: athlete; eye_fun Encounter: cheerful trainer; eye_tenno Encounter: Elite Four; eye_champ Encounter: Champion Cynthia; eyebrain Encounter: Frontier Brain
BattleElite ba_tenno Battle: Elite Four
BattleChampion ba_chanp Battle: Champion Cynthia
BattleTeam ba_ginga Battle: Team Galactic; ba_ginga3 Battle: Team Galactic Commander
BattleTeamBoss ba_akagi Battle: Cyrus
BattleLegend ba_dpoke1 Battle: Uxie, Mesprit and Azelf; ba_dpoke2 Battle: Dialga and Palkia; ba_secret1 Battle: Arceus; ba_secret2 Battle: legendary Pokémon; ba_gira Battle: Giratina; ba_regi Battle: Regirock, Regice and Registeel
Jingle gonin Five; tv_end TV programme ends; fanfa1 Fanfare 1; fanfa2 Fanfare 2; fanfa3 Fanfare 3; fanfa4 Fanfare 4; fanfa5 Fanfare 5; fanfa6 Fanfare 6; badge Badge received; pocketch Pokétch received; waza Move learned; acce Accessory received; wasure Move forgotten; asa A new morning; kinomi Berry received; report Saved; title01 Title screen, short; fro Battle Frontier; pointget3 Battle Points received; winmini2 Minigame won; don2 Fanfare 7; pl_town02 Sandgem Town, short";

        const string Unova = @"
Title title01 Title screen 2; film Opening film
Town t_01 Nuvema Town; t_02 Accumula Town; t_03 Anville Town; t_04 Lacunosa Town; t_05 Undella Town; t_05_sp Undella Town; t_06 Floccesy Town; t_07 Lentimas Town; c_01 Striaton City; c_02 Nacrene City; c_03 Castelia City; c_04 Nimbasa City; c_05 Driftveil City; c_5_new Driftveil City; c_06 Mistralton City; c_07 Icirrus City; c_08_b Opelucid City (Black); c_08_w Opelucid City (White); c_10_b Black City; c_10_w White Forest; c_12 Aspertia City; c_13 Virbank City; c_14 Humilau City; rezo_rizo Join Avenue
Route r_a Route 1; r_b Routes 2 and 3; r_c Routes 4, 5 and 16; r_d Routes 6, 7 and 18; r_e Routes 11 to 15; r_f Route 10; r_19 Routes 19 and 20; r_22 Routes 21 and 22; r_23 Route 23; h_01 Skyarrow Bridge; h_02 Driftveil Drawbridge; h_03 Tubeline Bridge; h_04 Village Bridge; h_05 Marvelous Bridge; h_06 Marine Tube; kemonomichi Hidden Grotto
Cave d_01 Dreamyard and Pinwheel Forest; d_02 Chargestone Cave; d_03 Twist Mountain; d_04 Relic Castle; d_05 Dragonspiral Tower; d_06 Lostlorn Forest and Abundant Shrine; d_07 Dragonspiral Tower, top; d_champroad Victory Road; d_22 Floccesy Ranch; d_23 Virbank Complex; d_gesui Castelia Sewers; d_24_w Reversal Mountain (White); d_24_b Reversal Mountain (Black); d_25 Strange House; d_regi Underground Ruins; d_uma Cave of Being; kazan Reversal Mountain, volcano; mugen_lobby_b Black Tower, entrance; mugen_lobby_w White Treehollow, entrance; mugen_d_b Black Tower; mugen_d_w White Treehollow; palace Entralink; palace2 Entralink 2
Building gym_c05 Driftveil Gym; ground_gym_01 Driftveil Gym; erectric_gym_01 Nimbasa Gym; erectric_gym_02 Nimbasa Gym 2; insect_gym_01 Castelia Gym; poisone_gym_00 Virbank Gym; poisone_gym_01 Virbank Gym 2; flight_gym_01 Mistralton Gym; water_gym_01 Humilau Gym; dragon_gym_01 Opelucid Gym; gear_station Gear Station; battle_subway Battle Subway; palpark Poké Transfer Lab; pleasure_boat Royal Unova; united_nations Unity Tower; pokemon_league Pokémon League; pokemon_league2 Pokémon League 2; n_castle_bridge Bridge to N's Castle; n_castle N's Castle; d_n_castle N's Castle; n_room N's room; d_n_room N's room; msl_field Musical Theater; wbt_lobby World Tournament: lobby; wbt_ground World Tournament: arena; pw_land Pokéstar Studios
Building d_27_f_ajito Plasma Frigate; d_27_l_ajito Plasma Frigate 2; d_27_g_ajito Plasma Frigate 3
Scene e_gl_union Global union; e_n_castle N's Castle rises; e_legend_born_b The legendary dragon awakens (Black); e_legend_born_w The legendary dragon awakens (White); e_legend_come_b The legendary dragon comes (Black); e_legend_come_w The legendary dragon comes (White); e_friend Friends; e_sound_designer Sound designer; e_epirogue Epilogue; e_epirogue_w Epilogue (White); e_epilogue Epilogue 2; game_sync Game Sync; wcs World Championships; win3 Victory 3; win4 Victory 4; win5 Victory 5; win6 Victory 6; win_wbt Victory: World Tournament; wbt_fanfare World Tournament: fanfare
Scene e_cheren Cheren; e_beru Bianca; e_n_swan N; e_hue Hugh; e_achroma Colress; dark_trinity The Shadow Triad; e_c08_ice Opelucid City frozen; ev_gianthole_01 Giant Chasm; ev_gianthole_02 Giant Chasm 2; ev_gianthole_03 Giant Chasm 3; data_conv Memory Link; japarade Parade; fes Festival mission
Scene demo_opening Opening scene; demo_ship The ship; demo_flight The flight; demo_union_00 The dragons unite 1; demo_union_01 The dragons unite 2; demo_union_02 The dragons unite 3; demo_union_03b The dragons unite 4 (Black); demo_union_03w The dragons unite 4 (White); demo_ajito_ship The Plasma Frigate; demo_frigate The Plasma Frigate 2
Other msl_dressup Musical: dressing up; msl_before Musical: before the show; msl_01 Musical 1; msl_02 Musical 2; msl_03 Musical 3; msl_04 Musical 4; pw_filming Pokéstar Studios: filming; lcg_01 Minigame 1; lcg_02 Minigame 2
Encounter eye_plasma Encounter: Team Plasma; eye_neo_plasma Encounter: Neo Team Plasma; eye_dancer Encounter: dancer; eye_clown Encounter: clown
BattleElite vs_shitenno Battle: Elite Four
BattleChampion vs_champ Battle: Champion Alder; vs_iris Battle: Champion Iris; vs_shirona Battle: Cynthia
BattleTeam vs_plasma Battle: Team Plasma; vs_neo_plasma Battle: Neo Team Plasma; vs_elite_plasma Battle: Neo Team Plasma 2
BattleTeamBoss vs_n Battle: N; vs_n_2 Battle: N, the last battle; vs_swan_n Battle: N; vs_g_cis Battle: Ghetsis; vs_new_g_cis Battle: Ghetsis; vs_achroma Battle: Colress
BattleRival vs_hue Battle: Hugh
BattleSpecial vs_banjirou Battle: Benga; vs_wbt Battle: World Tournament
BattleGym vs_rg_leader World Tournament: Kanto Gym Leaders; vs_gs_leader World Tournament: Johto Gym Leaders; vs_rs_leader World Tournament: Hoenn Gym Leaders; vs_dp_leader World Tournament: Sinnoh Gym Leaders
BattleChampion vs_rg_champ World Tournament: Kanto Champion; vs_gs_champ World Tournament: Johto Champion; vs_rs_champ World Tournament: Hoenn Champion; vs_dp_champ World Tournament: Sinnoh Champion; vs_bw_champ World Tournament: Unova Champion
BattleLegend vs_shin Battle: Reshiram; vs_mu Battle: Zekrom; vs_rai Battle: Kyurem; vs_movepoke Battle: Tornadus, Thundurus and Landorus; vs_setpoke Battle: Cobalion, Terrakion and Virizion; vs_kyuramu Battle: White Kyurem; vs_kyuromu Battle: Black Kyurem; vs_dplegend Battle: Heatran; vs_uma Battle: Uxie, Mesprit and Azelf; vs_regi Battle: Regirock, Regice, Registeel and Regigigas
Jingle me_aishou_h Compatibility: high; me_aishou_m Compatibility: middle; me_aishou_l Compatibility: low; me_aishou_kidou Compatibility check; me_mission_start Mission start; me_mission_clear Mission cleared; me_mission_failed Mission failed; me_item_mystery Mystery item; me_call Incoming call; me_call_long Incoming call, long; me_quiz Quiz; me_del_power Pass Power; me_lcg_01 Minigame: jingle 1; me_lcg_02 Minigame: jingle 2; me_lcg_03 Minigame: jingle 3; me_lcg_04 Minigame: jingle 4; me_md_fan01 Medal 1; me_md_fan03 Medal 2; me_md_fan04 Medal 3; me_key_open Key; me_otamaro Tympole; me_avenue_01 Join Avenue 1; me_avenue_02 Join Avenue 2; me_avenue_03 Join Avenue 3; me_zukan_01 Pokédex 1; me_zukan_02 Pokédex 2; me_pokewood Pokéstar Studios: jingle";

        const string Ranger = @"
Title title Title screen; title_arrange10 Title screen, short; title10 Title screen, short; eve_title Title screen; eve_title_short Title screen, short; title_mini Title screen, short; title_01 Title film 1; title_02 Title film 2; title01 Title screen (sequenced); introduction Introduction; opening_01 Opening 1; opening_02 Opening 2
Credits eve_staffroll Credits; eve_ending1 Ending 1; eve_ending2 Ending 2
BattleWild capture01 Capture 1; capture02 Capture 2; first_capture First capture; cap_normal Capture; cap_bgm01 Capture 1; cap_bgm02 Capture 2
BattleFacility colocapture Capture Arena: capture; fld_colocapture Capture Arena: capture
BattleTeam gogo_capture Capture: Go-Rock Squad 1; gogo_capture2 Capture: Go-Rock Squad 2; gogo_capture3 Capture: Go-Rock Squad 3; cap_nappers Capture: Pokémon Pinchers
BattleTeamBoss gogoboss_final Go-Rock Squad's boss, final; cap_nappers_leader Capture: leader of the Pokémon Pinchers; cap_edward Capture: Edward 1; cap_edward02 Capture: Edward 2
BattleLegend legend_capture Capture: legendary Pokémon; cap_legendpoke Capture: legendary Pokémon
BattleSpecial human_capture Capture: person; finalcapture01 Final capture 1; finalcapture02 Final capture 2; finalcapture03 Final capture 3; cap_yami2 Capture: darkness 1; cap_yami3 Capture: darkness 2; cap_yami4 Capture: darkness 3; cap_net_boss_01 Capture: mission boss 1; cap_net_boss_02 Capture: mission boss 2; cap_net_boss_03 Capture: mission boss 3; cap_yoroi Capture: armour; cap_teaparty Capture: tea party
Town city City; town Town; jungletown Jungle town; harbor Harbour; fld_kokonamura Cocona Village; fld_nanamemura Nanameruma; fld_aquaresort Aqua Resort
Route forest01 Forest; jungle Jungle; island Island; fld_ride Riding; sky_free Flying; sky_event_01 Flying: event; fld_sea01 Sea
Cave volcano Volcano; volcano2 Volcano 2; cave Cave; fld_cave Cave; mountain Mountain; temple Temple; fld_ruin Ruins; fld_tower Tower
Building factory Factory; submarine Submarine; fld_submarine Submarine; hideout Hideout; ranger_base Ranger Base; colosseum Capture Arena; fld_hospital Hospital; fld_skyfortress Sky Fortress; fld_skyfortress_out Sky Fortress, outside; fld_unionship Union ship
Scene ranger_test Ranger test; trouble Trouble; fld_trouble Trouble; eve_trouble2 Trouble 2; tension Tension; fld_tension Tension; fld_horror Horror; rival Rival; gogodan Go-Rock Squad; gogoleader Go-Rock Squad's leaders; gogoboss Go-Rock Squad's boss; gogo_shitappa Go-Rock Squad's grunts; gogo_band Go-Rock Quads' band; eve_gogo_band Go-Rock Quads' band; eve_darkrival Dark rival; eve_pianosolo Piano solo; piano_solo Piano solo; eve_egg Egg; egg Egg
Scene eve_legendpoke Legendary Pokémon; eve_partner Partner; eve_yoroi Armour; eve_nappers Pokémon Pinchers; eve_nappers_leader Leader of the Pokémon Pinchers; eve_serious Serious; eve_panic Panic; eve_teaparty Tea party; menu Menu; gameover Game over; eve_gameover Game over; result Result; eve_result Result; highscore High score; eve_highscore High score
Jingle fanfare01 Fanfare 1; fanfare02 Fanfare 2; eve_fanfare02 Fanfare 2; encount Encounter 1; encount02 Encounter 2; fld_encount Encounter; cap_bridge Capture: interlude; cap_end Capture: done; first_cap_jingle First capture: start; mission_start Mission start; eve_mission_start Mission start; mission_clear Mission clear; eve_missionclear Mission clear; mission_bridge Mission: interlude; eve_mission_bridge Mission: interlude; mission_receive Mission received; eve_mission_receive Mission received
Jingle solve Solved; eve_solve Solved; itemget Item received; eve_itemget Item received; levelup_fanfare Level up; eve_levelup_fanfare Level up; powerup_fanfare Power up; browsercomplete Browser complete; eve_brows_complete Browser complete; save_bridge Saving; com_save Saving; save Saving; eve_stone_get Stone received; eve_poke_change Partner changed; cap_levelup Level up; brows_comp_01 Browser complete; eve_minititle Chapter title; pichu_01 Pichu; encount_01 Encounter";

        // Mystery Dungeon: Explorers of Sky, by the number of the piece (its names are cut off after 15 letters)
        const string Sky = @"
Title 1 Opening; 2 Main menu; 64 Title music 2; 92 Title screen 2; 93 Title screen 3; 130 Title screen
Town 9 Treasure Town; 129 Pelipper Island; 177 Shaymin Village
Building 3 Marowak Dojo; 7 Wigglytuff's Guild; 8 Wigglytuff's Guild 2; 10 At home; 12 Kecleon Shop; 138 Wigglytuff's Guild 3; 159 Spinda's Café
Cave 21 Beach Cave; 22 Drenched Bluff; 23 Mt. Bristle; 24 Waterfall Cave; 25 Apple Woods; 26 Craggy Coast; 27 Side Path; 28 Mt. Horn; 29 Foggy Forest; 30 Steam Cave; 31 Upper Steam Cave; 32 Amp Plains
Cave 33 Far Amp Plains; 34 Northern Desert; 35 Quicksand Cave; 36 Quicksand Pit; 37 Crystal Cave; 38 Crystal Crossing; 39 Chasm Cave; 40 Dark Hill; 41 Sealed Ruin; 42 Sealed Ruin, the pit; 43 Dusk Forest
Cave 44 Deep Dusk Forest; 45 Dungeons 2; 46 Brine Cave; 47 Lower Brine Cave; 48 Hidden Land; 49 Hidden Highland; 50 Temporal Tower; 51 Temporal Spire; 52 Mystifying Forest; 53 Blizzard Island
Cave 54 Surrounded Sea; 55 Dungeons 1; 56 Aegis Cave; 57 Concealed Ruins; 58 Mt. Travail; 59 Inside the nightmare; 60 Miracle Sea; 61 Treeshroud Forest; 62 Dark Crater; 63 Deep Dark Crater
Cave 94 Murky Forest; 95 Sky Peak: cave; 96 Southern Jungle; 97 Sky Peak: coast; 98 Spring Cave; 99 Lower Spring Cave; 108 Temporal Pinnacle; 139 Boulder Quarry; 140 Spring Cave, the depths; 141 Star Cave
Cave 142 Deep Star Cave; 143 Limestone Cavern; 144 Deep Limestone Cavern; 145 Dungeons 3; 146 Fortune Ravine; 147 Fortune Ravine, the depths; 148 Barren Valley; 149 Dark Wasteland; 150 Spacial Cliffs
Cave 151 Dark Ice Mountain; 152 Icicle Forest; 153 Vast Ice Mountain; 154 Vast Ice Mountain, the peak; 155 Sky Peak: forest; 156 Sky Peak: prairie; 157 Sky Peak: snowfield; 158 Sky Peak: last pass
Cave 161 Illusion Stone Chamber
BattleSpecial 11 Monster House; 13 Outlaw; 15 Battle: boss; 17 Battle: Dusknoir
BattleLegend 16 Battle: Primal Dialga; 18 Battle: legendary Pokémon; 123 Battle: Palkia
Scene 5 Mission complete; 6 Personality test; 14 Deep inside; 69 Evening on the beach; 70 Good night; 71 Quiet scene; 72 The day ends; 73 Funny scene; 74 Unease; 75 Dark powers; 76 Alarm; 77 The Time Gears
Scene 78 The Time Gears 2; 79 Dimensional Scream; 80 The dark future; 81 The paralyzed planet; 82 Crossing time; 83 Fate decides; 84 Peace returns; 85 Farewell; 86 Hope for peace; 87 Separation; 88 Memories come back
Scene 91 Epilogue; 121 Hurrying home; 122 Far apart; 131 Warm moment; 132 Into the dark; 133 Danger comes closer; 134 Team Skull; 135 Compassion; 136 Behind the dream; 137 Something is wrong; 160 Ludicolo's dance
Scene 162 Disbelief; 163 The Defend Globe; 164 The Defend Globe, ending; 165 Team Charm; 166 Team Charm appears; 178 Team Charm 2; 199 Team Charm 3; 200 Team Charm 4; 201 Team Charm 5; 167 A life begins
Scene 168 A living soul; 169 Pride; 170 Sunrise; 171 The new world; 172 Thinking of friends; 174 No miracle; 175 Words on the wind; 176 Happy exploring
Credits 89 Credits, beginning; 90 Credits; 173 Credits 2
Other 4 Guess the footprint
Jingle 19 Defeated; 20 Dungeon cleared; 65 Minigame: result 1; 66 Minigame: result 2; 67 Minigame: result 3; 68 Minigame: result 4; me0 A new dungeon; me1 Level up; me2 Rank up; me3 Goodbye; me4 Reward
Jingle me5 Party; me6 A new dungeon 2; me7 Information; me8 Evolution; me9 Important item";

        /// <summary>Of Explorers of Sky: wind, water, fire and the like that go on in the background, one of them twice.</summary>
        static readonly string[] SkySounds = { "0", "112", "115", "116", "120", "124", "me10", "me11", "me12", "me13" };

        static readonly string[] Seasons = { "_sp", " (spring)", "_su", " (summer)", "_au", " (autumn)", "_wi", " (winter)" };
        static readonly string[] Times = { "_d", " (day)", "_n", " (night)" };

        /// <summary>Not music, or only a stand-in the game never plays; whole names or, with a star, beginnings.</summary>
        static readonly string[] Left =
        {
            "se_*", "pv*", "dummy*", "silence*", "aif_*", "end", "bgmoff", "mute", "test_*", "p_start", "p_end", "fight0101", "me_end", "me_02", "opening_title_*", "p_opening_title_*",
            "msl_dl_*", "dmy*", "tgt_*", "map_*", "hv_*", "cap_gattai*", "cap_charge*", "cap_gameover*", "cap_anime*", "cap_delta*", "stone_*",
        };

        static readonly Dictionary<string, Dictionary<string, (MusicKind, string)>> Tables = new Dictionary<string, Dictionary<string, (MusicKind, string)>>
        {
            ["hgss"] = Read(Any, HeartGold), ["platinum"] = Read(Any, Platinum), ["dp"] = Read(Any, Platinum), ["bw"] = Read(Any, Unova), ["b2w2"] = Read(Any, Unova),
            ["ranger1"] = Read(Any, Ranger), ["ranger2"] = Read(Any, Ranger), ["ranger3"] = Read(Any, Ranger), ["pmdsky"] = Read(Sky),
        };

        static Dictionary<string, (MusicKind, string)> Read(params string[] texts)
        {
            var d = new Dictionary<string, (MusicKind, string)>();
            foreach (var text in texts)
                foreach (var line in text.Split('\n'))
                {
                    int s = line.IndexOf(' ');
                    if (s < 0) continue;
                    var kind = (MusicKind)Enum.Parse(typeof(MusicKind), line.Substring(0, s));
                    foreach (var item in line.Substring(s + 1).Split(';'))
                    {
                        var e = item.Trim();
                        int t = e.IndexOf(' ');
                        if (t > 0) d[e.Substring(0, t)] = (kind, e.Substring(t + 1));
                    }
                }
            return d;
        }

        /// <summary>The stable name of a piece: the game's own without what all of them begin with.</summary>
        public static string Id(string symbol)
        {
            var b = new System.Text.StringBuilder();
            foreach (char c in symbol.ToLowerInvariant()) b.Append(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.' ? c : '_');
            return Cut(Cut(b.ToString(), "seq_"), "bgm_");
        }

        /// <summary>Title and kind of a piece of Explorers of Sky by its file ("bgm0021") and the name inside it; false when it is no music.</summary>
        public static bool Explorers(string file, string symbol, out string title, out MusicKind kind)
        {
            title = file; kind = MusicKind.Other;
            bool jingle = file.StartsWith("me", StringComparison.Ordinal);
            if (!int.TryParse(file.Substring(jingle ? 2 : Math.Min(3, file.Length)), System.Globalization.NumberStyles.None, null, out int number)) return false;
            string n = (jingle ? "me" : "") + number;
            if (Array.IndexOf(SkySounds, n) >= 0) return false;
            if (Tables["pmdsky"].TryGetValue(n, out var known)) { (kind, title) = known; return true; }
            if (symbol.StartsWith("B_ENV_", StringComparison.Ordinal) || symbol.StartsWith("B_SE_", StringComparison.Ordinal)) return false;
            title = "\"" + symbol + "\"";
            if (jingle) kind = MusicKind.Jingle;
            return true;
        }

        /// <summary>Whether these are the names of Diamond and Pearl's sound archive: nearly all of their music, and nothing of Platinum's own.</summary>
        public static bool IsDiamond(string[] symbols)
        {
            int known = 0;
            foreach (string s in symbols)
            {
                if (s == null) continue;
                if (s.StartsWith("SEQ_PL_", StringComparison.OrdinalIgnoreCase)) return false;
                if (Describe("dp", s, out string title, out _) && title[0] != '"') known++;
            }
            return known >= 120;
        }

        static string Cut(string s, string head) => s.Length > head.Length && s.StartsWith(head, StringComparison.Ordinal) ? s.Substring(head.Length) : s;

        /// <summary>Title and kind of a piece; false when it is no music (sounds, cries, stand-ins).</summary>
        public static bool Describe(string game, string symbol, out string title, out MusicKind kind)
        {
            title = null; kind = MusicKind.Other;
            bool stream = symbol.StartsWith("STRM_", StringComparison.OrdinalIgnoreCase);
            if (!stream && !symbol.StartsWith("SEQ_", StringComparison.OrdinalIgnoreCase)) return false;
            string n = stream ? symbol.Substring(5).ToLowerInvariant() : Id(symbol);
            if (stream && !n.StartsWith("title", StringComparison.Ordinal)) return false;
            bool platinum = n.StartsWith("pl_", StringComparison.Ordinal);
            var table = Tables[game];
            if (stream && game == "b2w2") n = "film";
            if (!table.ContainsKey(n)) n = Cut(Cut(Cut(Cut(n, "gs_"), "pl_"), "sw_"), "fan_");
            // HeartGold and SoulSilver have most of their music a second time in the sound of the first games
            string end = "";
            if (game == "hgss" && n.StartsWith("p_", StringComparison.Ordinal) && !Listed(n)) { n = n.Substring(2); end = " (8-bit)"; }
            if (Listed(n) || game == "hgss" && end == "" && n == "title01") return false;
            if (game == "platinum" && platinum && n == "bicycle") end = " (Platinum)";
            if (table.TryGetValue(n, out var known)) { (kind, title) = known; }
            else if (game == "hgss" && Route(n, out title)) kind = MusicKind.Route;
            else if (Number(n, "eye_", out int number)) { title = "Trainer encounter " + number; kind = MusicKind.Encounter; }
            else if (n.StartsWith("pw_scenario_", StringComparison.Ordinal) && n.Length == 16) { title = "Pokéstar Studios: film " + (n[13] - '0') + (n[15] == 'l' ? ", end" : ""); }
            else if (Number(n, "fld_bgm", out number)) title = "Field " + number;
            else if (Number(n, "fld_net_", out number)) title = "Ranger Net mission " + number;
            else
            {
                var ends = game == "platinum" || game == "dp" ? Times : Seasons;
                for (int i = 0; i < ends.Length && title == null; i += 2)
                    if (n.EndsWith(ends[i], StringComparison.Ordinal) && table.TryGetValue(n.Substring(0, n.Length - ends[i].Length), out known)) { (kind, title) = known; end = ends[i + 1] + end; }
            }
            if (title == null)
            {
                title = n.Replace('_', ' ');
                title = "\"" + char.ToUpperInvariant(title[0]) + title.Substring(1) + "\"";
                if (Id(symbol).StartsWith("me_", StringComparison.Ordinal) || Id(symbol).StartsWith("fan_", StringComparison.Ordinal)) kind = MusicKind.Jingle;
            }
            title += end;
            if (stream && n != "film" && !n.StartsWith("title_0", StringComparison.Ordinal)) title += " (recorded)";
            return true;
        }

        static bool Listed(string n) => Array.Exists(Left, l => l[l.Length - 1] == '*' ? n.StartsWith(l.Substring(0, l.Length - 1), StringComparison.Ordinal) : n == l);

        static bool Number(string n, string head, out int number)
        {
            number = 0;
            return n.StartsWith(head, StringComparison.Ordinal) && int.TryParse(n.Substring(head.Length), System.Globalization.NumberStyles.None, null, out number);
        }

        /// <summary>HeartGold: "r_(place)_(route whose music it is)".</summary>
        static bool Route(string n, out string title)
        {
            title = null;
            var p = n.Split('_');
            if (p.Length != 3 && !(p.Length == 4 && p[3] == "phc") || p[0] != "r" || !int.TryParse(p[2], out int route)) return false;
            title = "Route " + route;
            return true;
        }
    }
}
