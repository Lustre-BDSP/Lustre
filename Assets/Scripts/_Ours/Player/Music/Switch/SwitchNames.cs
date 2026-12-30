// Music of the Switch games: what a piece is called and when it is heard. Owned code; nothing of UnityEngine.
//
// A bank has no names, only their numbers (WwiseMusicBank.Hash). The games name their music by a few habits - bgm, then where (field, facility, battle, demo ...), then a number or a word -
// so the table below spells the names out, their numbers are looked for in the player's own copy, and what is found there says which piece is meant. The titles are our words; names of
// places are read from the copy where it has them as plain text files ("@label": Sword / Shield and Legends: Arceus).
//
// A line: the kind, then "name title; name title". A name may be left without its beginning (play_bgm_, play_); "a+b": both on the same way to the piece; "ev_{01-20}" is twenty
// names, and # in the title the number. The special ones stand first (see Of). Equal titles are numbered later, the longest piece first.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcMusic
{
    internal sealed class SwitchNames
    {
        const string Jingles = @"
Jingle me_or_st_item_get Item received; me_or_st_poke_get Pokémon caught; me_or_st_lvup Level up; me_or_lvup Level up; me_or_st_waza_get Move learned; me_or_st_kaifuku Healed; me_or_st_bp_get Battle Points received
Jingle me_or_st_tamago_get Egg received; me_or_st_badge_get Badge received; me_or_st_charrange_clear Challenge passed
Jingle me_or_st_rating_lv{1-5} Rating #; me_or_st_eat{1-5} Curry rating #";

        const string SwordShield = @"
BattleSpecial or_vs_vs11_head Battle: tournament, beginning; or_vs_vs11+excite Battle: tournament, the last Pokémon; or_vs_vs11+normal Battle: tournament
BattleGym or_vs_vs05+excite Battle: Gym Leader, the last Pokémon; or_vs_vs05+normal Battle: Gym Leader; or_vs_vs05+head Battle: Gym Leader, beginning
BattleWild or_vs_vs01 Wild battle
BattleTrainer or_vs_vs03 Trainer battle
BattleRival or_vs_vs04 Battle: Hop; or_vs_vs21 Battle: Hop, the last one; or_vs_vs08 Battle: Marnie; or_vs_vs23 Battle: Marnie 2; or_vs_vs09 Battle: Bede; ri_vs_vs27 Battle: Klara; ri_vs_vs28 Battle: Avery
BattleTeam or_vs_vs06 Battle: Team Yell; or_vs_rtower Battle: Rose Tower
BattleTeamBoss or_vs_vs07 Battle: Team Yell's captain; or_vs_vs13 Battle: Oleana; or_vs_vs15 Battle: Rose
BattleChampion or_vs_vs16 Battle: the Champion
BattleSpecial or_vs_vs02_get Max Raid Battle: catching; or_vs_vs02 Max Raid Battle
BattleSpecial ri_vs_vs26+head Battle: Mustard 2, beginning; ri_vs_vs26 Battle: Mustard 2; ri_vs_vs25 Battle: Mustard; ri_vs_vs35 Battle: Peony; ri_vs_tower01 Battle: Tower of Darkness; ri_vs_tower02 Battle: Tower of Waters
BattleLegend or_vs_vs14 Battle: Zacian and Zamazenta; or_vs_vs17 Battle: Eternatus; or_vs_vs19 Battle: Eternatus 2; or_vs_vs18 Battle: Eternatus 3; or_vs_vs20 Battle: in the fog
BattleLegend ri_vs_vs30 Battle: Calyrex; ri_vs_vs31 Battle: Glastrier or Spectrier; ri_vs_vs32 Battle: Calyrex 2; ri_vs_vs33 Battle: legendary Pokémon; ri_vs_vs34 Battle: legendary Pokémon 2; ri_vs_vs36 Battle: legendary Pokémon 3
BattleFacility or_vs_vs22 Battle: Battle Tower
BattleSpecial ri_vs_vs{25-39} Battle # (Expansion Pass)
Route or_fi_r10+road @PLACENAME_Z_R1001_01|Route 10; or_fi_r10+top @PLACENAME_Z_R1001_01|Route 10
Town or_fi_t{01-07} @PLACENAME_Z_T#01_01|Town #; ri_fi_t09 @PLACENAME_Z_WR0302_01|Snow village; or_fi_c{01-03} @PLACENAME_Z_C#01_01|City #
Building or_fc_t08stadium @PLACENAME_Z_T0801_01|Town 8; or_fc_c02under @PLACENAME_Z_D0601_01|Under the second city; or_fc_c03stadium01 @PLACENAME_Z_PL0101_01|Champion's stadium; or_fc_c03stadium02 @PLACENAME_Z_PL0101_01|Champion's stadium
PokemonCenter or_fc_pokecen+birthday Pokémon Center: birthday; or_fc_pokecen Pokémon Center
Building or_fc_boutique Boutique; or_fc_salon Hair salon; or_fc_hotel Hotel; or_fc_labo Laboratory; or_fc_station Railway station; or_fc_btt Battle Tower; or_fc_stadium_front Stadium: outside; or_fc_studium+intro Stadium: entrance; or_fc_c03tower Rose Tower; or_fc_studium Stadium: Gym challenge; or_fc_stadium_c02fromt Stadium: outside
Building ri_fc_dojyo @PLACENAME_Z_WR0201_I0101_01|Dojo; ri_fc_tower01 @PLACENAME_Z_WR0201_I0201_01|Tower 1; ri_fc_tower02 @PLACENAME_Z_WR0201_I0301_01|Tower 2
Cave or_fi_d01 @PLACENAME_Z_D0101_01|Forest; or_fi_d02 @PLACENAME_Z_D0201_01|Mine; or_fi_d04 @PLACENAME_Z_D0401_01|Dark forest; ri_fi_d0901 @PLACENAME_Z_D0901_01|Lair; ri_fi_shrine @PLACENAME_Z_WR0309_01|Shrine; ri_fi_wr01_cave Isle of Armor: caves; ri_fi_wr02_cave Crown Tundra: caves
Route or_fi_r{01-10} Route #; ri_fi_wr01 Isle of Armor; ri_fi_wr02 Crown Tundra; or_fi_wr01 Wild Area; or_fi_wr02 Wild Area
Encounter or_fc_stake Trainer encounter 6; or_ey_eye{01-20} Trainer encounter #
Scene or_wn_win01_get Victory: Pokémon caught; or_wn_win03_gst Victory: Gym Leader; or_wn_win{01-09} Victory #; ri_wn_win{01-09} Victory # (Expansion Pass); or_dm_demo010 Opening scenes; or_dm_demo{011-300} Scene #
Scene or_ps_ps{01-40} Character or event music #; ri_ps_ps{01-40} Character or event music # (Expansion Pass); ri_fi_ps{01-20} Character or event music # (Expansion Pass)
Other or_st_sys07_01 System music 7; or_st_sys07_02 System music 7; or_st_sys{01-40} System music #; ri_sys{01-40} System music #";

        const string LetsGo = @"
BattleWild vs_wild Wild battle
BattleTrainer vs_trainer_master Battle: Master Trainer; vs_trainer Trainer battle
BattleGym vs_gymleader Battle: Gym Leader
BattleChampion vs_champ Battle: Champion
BattleSpecial capture_hokaku_go_park Catching Pokémon: GO Park; capture_hokaku Catching Pokémon; hokaku Catching Pokémon
Encounter eye_rocket Encounter: Team Rocket; eye_boy Encounter: boy; eye_girl Encounter: girl; shisen01 Trainer encounter
Scene win_win1 Victory: trainer; win1 Victory: trainer; win_win2 Victory 2; win2 Victory 2; win_win3 Victory: Gym Leader
Town masara Pallet Town; tokiwa Viridian City; nibi Pewter City; hanada Cerulean City; kuchiba Vermilion City; tamamushi Celadon City; shion Lavender Town
Route road{1-25} Route #; champ_road Victory Road
Cave otukimi Mt. Moon; poke_tower Pokémon Tower; ajito Team Rocket's hideout
Building gym Gym; labo Laboratory; game_corner Game Corner; st_anne S.S. Anne; sylph Silph Co.; go_park GO Park; ohkido Professor Oak; poke_house House
PokemonCenter pokecen Pokémon Center
Surf naminori Surfing
Bicycle cycling Cycling Road
Title opening Title screen; demo_opening Opening
Credits ending Credits; demo_ending The end
Scene annai Show the way; shinka Evolution; koukan Trade; present Mystery Gift; dendouiri Hall of Fame; musashi_kojiro Jessie and James; demo_garagara Marowak; demo_partner Partner; demo_pika Partner 2; demo Scene; friend_shop Shop
Other language Choosing the language; box Connecting
Jingle jingle_item_get Item received; jingle_poke_get_go Pokémon caught: GO Park; jingle_poke_get_short Pokémon caught 2; jingle_poke_get Pokémon caught; jingle_gym_batch_get Badge received; jingle_shinkaome Evolution complete; jingle_level_up Level up; jingle_kaifuku Healed; jingle_system_com_001_matching Partner found";

        const string Arceus = @"
BattleWild vs_nora+vs_type_oyabun+battle_on Battle: alpha Pokémon; vs_nora+battle_on Wild battle
BattleTrainer vs_trainer10_01+battle_trainer_on Trainer battle: special; vs_trainer_02+battle_trainer_on Trainer battle 2; vs_trainer_01+battle_trainer_on Trainer battle; vs_trainer_03+battle_trainer_on Trainer battle
BattleTrainer vs_trainer10_01 Trainer battle: special, beginning or end; vs_trainer_{01-03} Trainer battle, beginning or end
Jingle vs_nora Battle: end
BattleTrainer ha_fi_cmn_natural_disaster+battle_trainer_on Trainer battle: under a strange sky; ha_fi_cmn_natural_disaster+battle_trainer_ready Trainer battle: under a strange sky, beginning or end; ha_fi_cmn_natural_disaster+battle_trainer_end Trainer battle: under a strange sky, beginning or end
BattleSpecial vs_boss_mid Battle: boss on the way; vs_boss_cmn+nushi_defenseless_on Battle: noble Pokémon, defenceless; vs_boss_cmn Battle: noble Pokémon, waiting; vs_boss_02 Battle: noble Pokémon
BattleLegend vs_boss_{01-06} Boss battle #
Town ha_fi_area00_s01 @PLACENAME_AREA00|Village; ha_fi_area00 @PLACENAME_AREA00|Village; ha_fi_area06 @PLACENAME_AREA06|Hidden place
Building area00_inside Jubilife Village: indoors; ha_fi_area01_s01 Fieldlands: a place inside; ha_fi_area02_s01 Mirelands: a place inside; ha_fi_area04_s01 Highlands: a place inside; ha_fi_area05_s01 Icelands: a place inside
Route ha_fi_area01_r{01-30} @PLACENAME_AREA01_R#|Area 1, place #; ha_fi_area02_r{01-30} @PLACENAME_AREA02_R#|Area 2, place #; ha_fi_area03_r{01-30} @PLACENAME_AREA03_R#|Area 3, place #; ha_fi_area04_r{01-30} @PLACENAME_AREA04_R#|Area 4, place #; ha_fi_area05_r{01-30} @PLACENAME_AREA05_R#|Area 5, place #
Route ha_fi_cmn_night Night; ha_fi_cmn_morning Morning
Route bgm_area{01-05} @PLACENAME_AREA#|Area #; ha_fi_area{01-05}_day @PLACENAME_AREA#|Area #
Route ha_fi_cmn_wormhole Space-time distortion; ha_fi_cmn_natural_disaster Under a strange sky; ha_fi_cmn_caution Danger near; ha_fi_cmn_silence_outside First catch; ha_fi_cmn_d Caves
Other ha_fi_cmn_mini_game Minigame; ha_sys_result Research report; ha_sys_mysterygift Mystery Gift
Title ha_sys_first_game_start New game; ha_sys_title_clear Title screen (after the story)
Credits ha_sys_ending Credits
Scene ha_sys_evolution_intro Evolution, beginning; ha_sys_evolution Evolution; ha_sys_trade Trade; ha_ev_d{001-300} Scene #; ha_ev_cmn_{01-20} Story music #; ha_ev_main_070110 Story music: a long talk";

        const string ArceusJingles = @"
Jingle me_ha_sys_evo_ok Evolution complete; me_ha_sys_evo Evolution, jingle; me_ha_sys_trade Trade, jingle; me_ha_ev_kaifuku Healed; me_ha_ev_stay Rested; me_ha_sys_skill_learn Move learned; me_ha_sys_skill_shop Move learned 2; me_ha_sys_skill_training Move learned 3
Jingle me_ha_sys_gameover Defeat; me_ha_sys_lvup Level up; me_ha_sys_rankup Rank up";

        const string VioletJingles = @"
Jingle me_ti_st_pokeget Pokémon caught; me_ti_st_lvup Level up; me_ti_st_skill_learn Move learned; me_ti_st_kaifuku Healed; me_ti_st_evolution Evolution complete; me_ti_st_trade Trade complete; me_ti_st_get_ribbon Ribbon received; me_ti_st_get_gift Gift received; me_ti_st_get_reward Reward received; me_ti_st_get_comp Collection complete
Jingle me_ti_st_eat_bad Picnic: a poor meal; me_ti_st_eat_normal Picnic: a fair meal; me_ti_st_eat_good Picnic: a good meal; me_ti_st_birthday Birthday
Jingle me_ti_st_start_a Challenge: start; me_ti_st_start_b Challenge: start; me_ti_st_start_c Challenge: start; me_ti_st_start_d Challenge: start; me_ti_st_clear_a Challenge passed; me_ti_st_clear_b Challenge passed; me_ti_st_clear_c Challenge passed; me_ti_st_clear_d Challenge passed; me_ti_st_ev_legend Legendary Pokémon, jingle";

        const string ZaJingles = @"
Jingle me_ik_st_m_{01-20} Fanfare #; me_ik_st_s_{01-20} Short fanfare #";

        const string ScarletViolet = @"
BattleTrainer vs_select_type_01 Trainer battle; vs_select_type_25 Battle: Academy Ace Tournament; vs_select_type_15 Battle: Director Clavell; vs_select_type_36 Battle: Blueberry Academy trainer; vs_select_type_08 Battle: Arven
BattleWild vs_select_type_02 Wild battle; vs_select_type_03 Wild battle: South Province; vs_select_type_04 Wild battle: West Province; vs_select_type_05 Wild battle: East Province; vs_select_type_06 Wild battle: North Province; vs_select_type_21 Wild battle: Area Zero; vs_select_type_22 Wild battle: Area Zero 2
BattleWild vs_select_type_28 Wild battle: Kitakami; vs_select_type_35 Wild battle: Terarium; vs_select_type_57 Wild battle: Terarium 2; vs_select_type_41 Wild battle: Pokémon of Kanto; vs_select_type_47 Wild battle: Pokémon of Hoenn; vs_select_type_54 Wild battle: Pokémon of Galar
BattleRival vs_select_type_07 Battle: Nemona; vs_select_type_19 Battle: Nemona, the last one; vs_select_type_29 Battle: Carmine; vs_select_type_30 Battle: Kieran; vs_select_type_32 Battle: Kieran 2; vs_select_type_38 Battle: Champion Kieran
BattleGym vs_select_type_10 Battle: Gym Leader
BattleElite vs_select_type_17 Battle: Elite Four; vs_select_type_37 Battle: Elite Four of the BB League
BattleChampion vs_select_type_18 Battle: Top Champion Geeta
BattleTeam vs_select_type_12 Battle: Team Star; vs_select_type_13 Battle: raid on a Team Star base
BattleTeamBoss vs_select_type_14 Battle: Team Star boss; vs_select_type_16 Battle: Cassiopeia
BattleSpecial vs_select_type_09 Tera Raid Battle; vs_select_type_11 Battle: Titan Pokémon; vs_select_type_23 Battle: the AI professor; vs_select_type_24 Battle: the last guardian; vs_select_type_34 Battle: Bloodmoon Ursaluna
BattleLegend vs_select_type_20 Battle: Treasures of Ruin; vs_select_type_31 Battle: the Loyal Three; vs_select_type_33 Battle: Ogerpon; vs_select_type_39 Battle: Terapagos; vs_select_type_40 Battle: Terapagos 2; vs_select_type_42 Battle: Raikou; vs_select_type_43 Battle: Entei; vs_select_type_44 Battle: Suicune
BattleLegend vs_select_type_45 Battle: Lugia; vs_select_type_46 Battle: Ho-Oh; vs_select_type_48 Battle: legends of Hoenn; vs_select_type_49 Battle: legends of Unova; vs_select_type_50 Battle: Reshiram; vs_select_type_51 Battle: Zekrom; vs_select_type_52 Battle: Kyurem; vs_select_type_53 Battle: legends of Alola; vs_select_type_55 Battle: legends of Galar; vs_select_type_56 Battle: Pecharunt; su2_vs_do+vs_do_on Battle: legendary Pokémon
Town clubroom_10 Cabo Poco; clubroom_11 Los Platos; clubroom_12 Alfornada; clubroom_13 Medali; clubroom_14 Artazon; clubroom_15 Montenevera; clubroom_16 Mesagoza; clubroom_17 Cascarrafa; clubroom_18 Levincia; clubroom_22 Mossui Town; clubroom_27 Castelia City; clubroom_28 Jubilife Village
Route clubroom_01 Savanna Biome; clubroom_02 Coastal Biome; clubroom_03 Canyon Biome; clubroom_04 Polar Biome; clubroom_05 South Province; clubroom_06 West Province; clubroom_07 East Province; clubroom_08 North Province; clubroom_09 Asado Desert, walking; clubroom_19 Asado Desert; clubroom_20 Casseroya Lake; clubroom_21 Kitakami
Scene clubroom_23 Festival of Masks; clubroom_24 The opening act; clubroom_25 Greetings; clubroom_26 The interview
BattleGym vs_gym_introduction Battle: Gym Leader, introduction; vs_gym_battle_pre Battle: Gym Leader, before; vs_gym_battle_transition Battle: Gym Leader, change; vs_gym_transform_off+vs_gym_on Battle: Gym Leader, Terastallizing
Scene vs_gym_win Victory: Gym Leader; ti_wn_trainer Victory: trainer; vs_trainer_win Victory: trainer; vs_ns_win Victory: Titan Pokémon; ti_wn_raid Victory: Tera Raid Battle; vs_tomokko_win Victory; vs_kamenoni_win Victory: Ogerpon; vs_s1_side02_win Victory: Bloodmoon Ursaluna; team_rush_clear Victory: Team Star base; vs_boss01_win Victory: the AI professor; type_bbcp+vs_trainer_finish Victory: Champion Kieran; ti_wn_cmn Victory
BattleTeam ti_vs_team_rush_wild+team_rush_ready Raid on a Team Star base: before
BattleTeamBoss ti_vs_team_boss Battle: Team Star boss, beginning or end
BattleSpecial vs_boss02_demo Battle: the last guardian, beginning; vs_ns_ready Battle: Titan Pokémon, before; boss_mid_cap Battle: Treasures of Ruin, caught
BattleLegend su2_vs_kodaigame Battle: Terapagos, a part; su1_vs_kamenoni Battle: Ogerpon, a part
BattleElite ti_vs_trainer_exc_sdc02+type_4kings Battle: Elite Four of the BB League, beginning
PokemonCenter ti_fc_pokecen Pokémon Center
Building ti_fc_gym_front Gym building; ti_fc_pl02 Terarium: a place inside; ti_fc_pl11 A place inside
Other ti_fi_minigame_koori Gym test: Ice; ti_fi_gym_training_koori Gym test: Ice; ti_fi_gym_training_mushi Gym test: Bug; ti_fi_gym_training_esper Gym test: Psychic; ti_fi_minigame_esper Gym test: Psychic; ti_fi_gym_training_ghost Gym test: Ghost; ti_fi_gym_test_denki Gym test: Electric; ti_fi_gym_training_mizu Gym test: Water; ti_fi_gym_test_success Gym test passed; ti_fi_minigame_mushi Gym test: Bug
Other 4kings_challenge_a Elite Four trial 1 (Blueberry Academy); 4kings_challenge_b Elite Four trial 2 (Blueberry Academy); 4kings_challenge_c Elite Four trial 3 (Blueberry Academy); 4kings_challenge_d Elite Four trial 4 (Blueberry Academy); su1_st_oniballoon Balloon game
Encounter vs_trainer_eye Trainer encounter
Town north_town North Province: a town; south_town South Province: a town; east_t04 East Province: a town; east_t07 East Province: a town; east_c03 East Province: a city; west_t05 West Province: a town; west_t06 West Province: a town; west_c02 West Province: a city; south_t09 South Province: a town; south_c01 Mesagoza: the Academy; t01_field Cabo Poco; sdc01_town Kitakami: the town; sdc02_town Terarium: the Academy; bb_sch_lively Blueberry Academy; bb_sch_quiet Blueberry Academy
Cave a_w23_d10 Area Zero: deep inside; a_w23_field Area Zero; cave_m_in Caves; cave_s_in Caves
Route north_lake Casseroya Lake; north_mountain North Province: mountains; north_field North Province; east_forest East Province: forest; east_mountain East Province: mountains; east_field East Province; west_desert Asado Desert; west_mountain West Province: mountains; west_field West Province; south_d0401 South Province: riding or caves; south_field South Province; r01_field The first path; field_sdc01+sdc01_su106 Kitakami: a cave; field_sdc01 Kitakami; field_sdc02 Terarium
Scene ti_st_evolution_main Evolution; ti_st_cooking Cooking; ti_st_eat Eating; su1_st_photo_{01-09} Taking photos #; su1_st_field_work Survey in Kitakami; first_awake_on First start
Scene ti_ev_cmn_{01-20} Story music #; ti_ev_exc_{01-20} Special story music #; su1_ev_cmn_{01-20} Story music # (Kitakami); su1_ev_exc_{01-20} Special story music # (Kitakami); su2_ev_cmn_{01-20} Story music # (Blueberry Academy); su2_ev_exc_{01-20} Special story music # (Blueberry Academy); su2_ev_s2_sub_010 Story music: side story (Blueberry Academy)
Scene d{010-999} Scene #; d{010-999}_ev Scene #
Other ti_st_01_a System music 1; ti_st_01_b System music 1; ti_st_{01-20} System music #; su2_st_{01-20} System music # (Blueberry Academy)";

        const string LegendsZa = @"
BattleTrainer ik_vs_select_01 Trainer battle; ik_vs_select_04 Battle: strong trainer; ik_vs_select_09 Battle: Canari; ik_vs_select_11 Battle: Ivor; ik_vs_select_12 Battle: Corbeau; ik_vs_select_14 Battle: Jacinthe
BattleWild ik_vs_select_02 Wild battle; ik_vs_select_07 Battle: alpha Pokémon; ik_vs_select_10 Wild battle: the sewers; ik_vs_select_20 Wild battle: the sewers 2; ik_vs_select_15 Wild battle: Lysandre Labs; ik_vs_select_24 Wild battle: Lysandre Labs 2; ik_vs_select_26 Wild battle: Hyperspace Lumiose; ik_vs_select_27 Battle: alpha Pokémon of Hyperspace Lumiose; ik_vs_select_34 Wild battle: Pokémon of Hoenn
BattleRival ik_vs_select_03 Battle: Team MZ; ik_vs_select_17 Battle: Team MZ, the last one
BattleGym ik_vs_select_28 Battle: Korrina
BattleTeam ik_vs_select_16 Battle: Team Flare Nouveau
BattleTeamBoss ik_vs_select_22 Battle: Lysandre
BattleSpecial ik_vs_select_06 Battle: rogue Mega Evolution; ik_vs_select_18 Battle: Lumiose City in danger; ik_vs_select_19 Battle: Ange Floette
BattleLegend ik_vs_select_08 Battle: Zygarde (10 %); ik_vs_select_13 Battle: Zygarde (50 %); ik_vs_select_23 Battle: Zygarde (complete); ik_vs_select_21 Battle: legendary Pokémon; ik_vs_select_25 Battle: Mewtwo; ik_vs_select_29 Battle: Darkrai; ik_vs_select_30 Battle: Mega Darkrai; ik_vs_select_31 Battle: super-ancient Pokémon; ik_vs_select_32 Battle: Primal Reversion; ik_vs_select_33 Battle: Mega Rayquaza; ik_vs_select_35 Battle: legendary Pokémon of Unova
Scene vs_boss_01_win Victory: Mega Evolution; vs_boss_02_win_{010-100} Victory: Zygarde; vs_tr_win_cmn Victory: trainer
BattleTrainer vs_trainer_sa Trainer battle: Hyperspace Lumiose
BattleSpecial vs_boss_sa Battle: Mega Evolution of Hyperspace Lumiose; vs_boss_03_phase_01+vs_boss_03_battle Battle: the last one, part 1; vs_boss_03_phase_03+vs_boss_03_battle Battle: the last one, part 3; vs_boss_03_phase_02+vs_boss_03_battle Battle: the last one, part 2; vs_boss_03 Battle: the last one, a part
PokemonCenter placement+pokecen_in Pokémon Center
Building placement+t2_in Lysandre Labs; placement+t1_i{001-030}_in Inside a building #; placement+t1_i004_d_in Inside a building 4; sa_shop Shop
Cave placement+t3_in The sewers
Route placement+zone_wild_in Wild zone; placement+zone_wild_out Wild zone, outside; placement+zone_battle_in Battle Zone; placement_sa+t4_in+area_type_battle Hyperspace Lumiose: battles; placement_sa+t4_in Hyperspace Lumiose; sa_fi_t4_sp Hyperspace Lumiose: a special place; vs_wild_strong_off Wild battle, waiting
Town placement+night_time Lumiose City (night); placement+day_time Lumiose City (day)
Other net_battle Link battle; ik_st_photo_{01-09} Taking photos #
Scene ik_ev_cmn_{01-20} Story music #; ik_ev_cmn_04+ev_cmn04_loop Story music 4; ik_ev_cmn_04 Story music 4, end; ik_ev_exc_01+exc01_loop Special story music 1; ik_ev_exc_01 Special story music 1, end; ik_ev_exc_01_02 Special story music 1; sa_ev_exc_10_01 Special story music 10 (Hyperspace Lumiose); sa_ev_exc_10_02 Special story music 10 (Hyperspace Lumiose); ik_st_03_sd9110 Evolution or trade; ik_ev_exc_{02-20} Special story music #; sa_ev_cmn_{01-20} Story music # (Hyperspace Lumiose); sa_ev_exc_{01-20} Special story music # (Hyperspace Lumiose)
Scene d{001-099} Scene #; d033_a Scene 33; sa_d{100-199} Scene # (Hyperspace Lumiose); ik_ps_{01-20} Character or event music #; sa_ps_{01-20} Character or event music # (Hyperspace Lumiose)
Other ik_st_{01-20} System music #; sa_st_{01-20} System music # (Hyperspace Lumiose)";

        // (this game's names are a map's number, from the days of its first version, and day or night; maps with the same music have one title together)
        const string DiamondPearl = @"
BattleWild ba001 Wild battle
BattleTrainer ba002 Trainer battle
BattleGym ba003 Battle: Gym Leader
BattleRival ba004 Battle: Barry
BattleTeam ba005 Battle: Team Galactic
BattleTeamBoss ba006 Battle: Team Galactic Commander; ba007 Battle: Cyrus
BattleElite ba014 Battle: Elite Four
BattleChampion ba008 Battle: Cynthia
BattleLegend ba009 Battle: Uxie, Mesprit and Azelf; ba010 Battle: Dialga and Palkia; ba011 Battle: Arceus; ba015+origin Battle: Giratina (Origin Forme); ba012 Battle: Giratina, Heatran, Regigigas, Darkrai; ba018 Battle: Mewtwo, Lugia, Ho-Oh, Rayquaza; ba017 Battle: legendary Pokémon of Kanto, Johto and Hoenn
BattleSpecial ba013 Battle music 13
Scene ba101 Victory: wild Pokémon; ba102 Victory: Trainer; ba103 Victory: Gym Leader; ba104 Victory: Elite Four; ba105 Victory: Champion; ba106 Victory: Team Galactic
Scene ginga_true Team Galactic strikes
Scene ev001 Hall of Fame; ev007 Event at Lake Verity; ev008 Event at the Spear Pillar 1; ev009 Event at the Spear Pillar 2; ev011+arc_on The Azure Flute; ev011 Event at the Hall of Origin; ev012 The adventure begins; ev013 Event at home; ev{002-006} Event music #
Encounter ev201 Encounter: Youngster, Camper, Bug Catcher; ev202 Encounter: Lass, Picnicker; ev203 Encounter: Twins, School Kid, Tuber; ev204 Encounter: Aroma Lady, Beauty, Parasol Lady; ev205 Encounter: Hiker, Rancher; ev206 Encounter: Ace Trainer, Veteran, Dragon Tamer; ev207 Encounter: Black Belt, Battle Girl, Psychic, Guitarist; ev208 Encounter: Scientist, Collector; ev209 Encounter: Rich Boy, Lady, Gentleman; ev210 Encounter: Artist, Poké Fan, Clown, Worker; ev211 Encounter: Cyclist, Bird Keeper, Skier; ev212 Encounter: Fisherman, Sailor; ev213 Encounter: Team Galactic; ev214 Encounter: Elite Four; ev215 Encounter: Champion
Town t01_day Twinleaf Town (day); t01_night Twinleaf Town (night); t02_day Sandgem Town (day); t02_night Sandgem Town (night); t03_day Floaroma Town (day); t03_night Floaroma Town (night); t04_day Solaceon Town, Pastoria City (day); t04_night Solaceon Town, Pastoria City (night); t05_day Eterna City, Celestic Town (day); t05_night Eterna City, Celestic Town (night); t06_day Fight Area, Survival Area (day); t06_night Fight Area, Survival Area (night); t07_day Resort Area, Valor Lakefront, Route 213 (day); t07_night Resort Area, Valor Lakefront, Route 213 (night)
Town c01_day Jubilife City (day); c01_night Jubilife City (night); c02_day Canalave City (day); c02_night Canalave City (night); c03_day Oreburgh City (day); c03_night Oreburgh City (night); c05_day Hearthome City (day); c05_night Hearthome City (night); c07_day Veilstone City (day); c07_night Veilstone City (night); c08_day Sunyshore City (day); c08_night Sunyshore City (night); c09_day Snowpoint City (day); c09_night Snowpoint City (night); c10_day Pokémon League (day); c10_night Pokémon League (night)
Route r201_day Routes 201, 202 and 219 (day); r201_night Routes 201, 202 and 219 (night); r203_day Routes 203, 204 and 218 (day); r203_night Routes 203, 204 and 218 (night); r205_day Route 205, Valley Windworks (day); r205_night Route 205, Valley Windworks (night); r206_day Routes 206, 207, 208, 220 and 221 (day); r206_night Routes 206, 207, 208, 220 and 221 (night); r209_day Routes 209, 212 and 222 (day); r209_night Routes 209, 212 and 222 (night)
Route r210_day Routes 210, 211, 214, 215, 223 and 224 (day); r210_night Routes 210, 211, 214, 215, 223 and 224 (night); r216_day Routes 216 and 217, Acuity Lakefront (day); r216_night Routes 216 and 217, Acuity Lakefront (night); r225_day Routes 225, 226 and 227 (day); r225_night Routes 225, 226 and 227 (night); r228_day Routes 228, 229 and 230 (day); r228_night Routes 228, 229 and 230 (night)
Cave d28_cave Caverns of the lakes; d01 Oreburgh Mine, Iron Island; d05 Mt. Coronet; d05r0114_d05r0115 Spear Pillar; d05r0116_d05r0117 Hall of Origin; d09 Victory Road; d12 Oreburgh Gate, Ravaged Path, Wayward Cave; d16 Stark Mountain; d25 Old Chateau, Turnback Cave; r209r0101 Eterna Forest, Lost Tower, Solaceon Ruins, Snowpoint Temple; ug Grand Underground
Route d10 Great Marsh, Ramanas Park; d11 Amity Square; ginga_false Lake Verity, Lake Valor and Lake Acuity
Building c01r0201 Jubilife TV; c05r1101 Contest hall; t02r0101 Rowan's laboratory; gym Pokémon Gym; fs Poké Mart; gms Global Wonder Station; d26 Team Galactic's headquarters; d26r0107 Team Galactic's headquarters: a special room; c10r0101 Pokémon League: inside; b_bou002+limited Clothes shop, special; b_bou002+nomal Clothes shop
BattleFacility d31 Battle Tower
PokemonCenter pc_day Pokémon Center (day); pc_night Pokémon Center (night)
Bicycle bicycle Bicycle
Surf b_oth005 Surfing
Title b_oth001 Opening; b_oth002 Title screen
Credits b_oth004 Credits
Scene b_oth003 Professor Rowan; b_oth007 Mystery Gift; m_fi011 Evolution; m_fi004 Field music 4; b_ope004 Minigame music; nazo_a Mystery music A; nazo_b Mystery music B
Other b_con_title Contest: title; b_con_easy Contest: easy; b_con_difficult Contest: hard; b_con_visual Contest: visual; b_con{002-008} Contest music #";

        const int Few = 3;
        static readonly uint OldSound = WwiseMusicBank.Hash("ds_on");

        static readonly string[] Beginnings = { "", "play_bgm_", "play_" };

        readonly List<(uint[][] names, MusicKind kind, string title)> rules = new List<(uint[][], MusicKind, string)>();
        readonly Dictionary<string, string> places;
        /// <summary>Its bank has all sounds of the game, and all music a second time in the sound of the first version: only what has a name is music.</summary>
        internal bool Two { get; }

        /// <summary>Sword / Shield and Legends: Arceus: the names of their places, for the titles.</summary>
        internal const string Places = "bin/message/English/script/place_name";

        internal SwitchNames(string game, string root)
        {
            Add(game switch { "swsh" => SwordShield + Jingles, "lgpe" => LetsGo, "pla" => Arceus + ArceusJingles, "sv" => ScarletViolet + VioletJingles, "plza" => LegendsZa + ZaJingles, OwnMusic.Id => DiamondPearl, _ => "" });
            Two = game == OwnMusic.Id;
            places = game is "swsh" or "pla" ? ReadTexts(Path.Combine(root, Places)) : new Dictionary<string, string>();
        }

        void Add(string table)
        {
            foreach (string line in table.Split('\n'))
            {
                string l = line.Trim();
                int gap = l.IndexOf(' ');
                if (gap < 0) continue;
                var kind = (MusicKind)Enum.Parse(typeof(MusicKind), l.Substring(0, gap));
                foreach (string entry in l.Substring(gap + 1).Split(';'))
                {
                    string e = entry.Trim(), names = e.Substring(0, e.IndexOf(' ')), title = e.Substring(e.IndexOf(' ') + 1);
                    int open = names.IndexOf('{');
                    if (open < 0) { Rule(names, kind, title); continue; }
                    int dash = names.IndexOf('-', open), close = names.IndexOf('}', open);
                    string from = names.Substring(open + 1, dash - open - 1);
                    for (int i = int.Parse(from), to = int.Parse(names.Substring(dash + 1, close - dash - 1)); i <= to; i++)
                    {
                        string digits = i.ToString("D" + from.Length);
                        // (in a place's label the number stays as it is written; in our words it is a plain one)
                        int bar = title.IndexOf('|');
                        Rule(names.Substring(0, open) + digits + names.Substring(close + 1), kind,
                            title[0] == '@' ? title.Substring(0, bar).Replace("#", digits) + title.Substring(bar).Replace("#", i.ToString()) : title.Replace("#", i.ToString()));
                    }
                }
            }
        }

        void Rule(string names, MusicKind kind, string title)
        {
            var all = names.Split('+');
            var sets = new uint[all.Length][];
            for (int i = 0; i < all.Length; i++) sets[i] = Array.ConvertAll(Beginnings, b => WwiseMusicBank.Hash(b + all[i]));
            rules.Add((sets, kind, title));
        }

        /// <summary>In how many pieces' ways a name is.</summary>
        readonly Dictionary<uint, int> seen = new Dictionary<uint, int>();

        /// <summary>To be told before the first title is asked for.</summary>
        internal void Know(List<Piece> pieces)
        {
            var one = new HashSet<uint>();
            foreach (var p in pieces)
            {
                one.Clear();
                foreach (var way in p.Ways) one.UnionWith(way);
                foreach (uint n in one) seen[n] = seen.TryGetValue(n, out int k) ? k + 1 : 1;
            }
        }

        /// <summary>
        /// The entry of the table that fits one of the ways to the piece, or null: the first one with a name only a few pieces have, else the one with the rarest name. (A game sets a
        /// place in general and then the music in particular: the place's name leads to many pieces and is not what they are.)
        /// </summary>
        internal (MusicKind kind, string title)? Of(Piece piece)
        {
            var known = Search(piece);
            return Two && known is var (kind, title) && piece.Ways.Exists(w => w.Contains(OldSound)) ? (kind, title.EndsWith(")") ? title.Substring(0, title.Length - 1) + ", DS sound)" : title + " (DS sound)") : known;
        }

        (MusicKind kind, string title)? Search(Piece piece)
        {
            (MusicKind, string)? best = null;
            int bestCount = int.MaxValue;
            foreach (var (names, kind, title) in rules)
                foreach (var way in piece.Ways)
                {
                    int rarest = int.MaxValue;
                    foreach (var set in names)
                    {
                        int count = 0;
                        foreach (uint n in set) if (way.Contains(n) && seen.TryGetValue(n, out int k) && (count == 0 || k < count)) count = k;
                        if (count == 0) { rarest = 0; break; }
                        rarest = Math.Min(rarest, count);
                    }
                    if (rarest == 0) continue;
                    if (rarest <= Few) return (kind, Title(title));
                    if (rarest < bestCount) { bestCount = rarest; best = (kind, Title(title)); }
                }
            return best;
        }

        string Title(string title)
        {
            if (title[0] != '@') return title;
            int bar = title.IndexOf('|');
            return places.TryGetValue(title.Substring(1, bar - 1), out string name) ? name : title.Substring(bar + 1);
        }

        // ------------------------------------------------ the games' texts

        /// <summary>label -> text of one of the game's text files (name.dat with the texts, name.tbl with their labels). What cannot be read is left out: a title is not worth an error.</summary>
        static Dictionary<string, string> ReadTexts(string file)
        {
            var texts = new Dictionary<string, string>();
            try
            {
                var info = new FileInfo(file + ".dat");
                if (!info.Exists || info.Length > 4 << 20 || !File.Exists(file + ".tbl") || new FileInfo(file + ".tbl").Length > 4 << 20) return texts;
                byte[] d = File.ReadAllBytes(file + ".dat"), t = File.ReadAllBytes(file + ".tbl");
                var labels = new ByteCursor(t, 4, t.Length - 4);
                int count = Math.Min(labels.Count(10), BitConverter.ToUInt16(d, 2)), lines = checked((int)BitConverter.ToUInt32(d, 12));
                var name = new StringBuilder();
                for (int i = 0; i < count; i++)
                {
                    labels.Skip(8);
                    name.Clear();
                    for (int n = labels.U16(); n > 0; n--) { byte b = labels.U8(); if (b != 0) name.Append((char)b); }
                    string label = name.ToString();
                    var line = new ByteCursor(d, checked(lines + 4 + 8 * i), 8);
                    int at = checked(lines + (int)line.U32()), length = line.U16();
                    var c = new ByteCursor(d, at, 2 * length);
                    ushort key = (ushort)(0x7c89 + 0x2983 * i);
                    name.Clear();
                    bool plain = true;
                    for (int k = 0; k < length; k++)
                    {
                        char ch = (char)(c.U16() ^ key);
                        key = (ushort)(key << 3 | key >> 13);
                        if (ch == 0) break;
                        plain &= ch >= ' ';                         // (16: a variable)
                        name.Append(ch);
                    }
                    if (plain && name.Length is > 0 and < 60) texts[label] = name.ToString().Trim();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or OverflowException) { }
            return texts;
        }
    }
}
