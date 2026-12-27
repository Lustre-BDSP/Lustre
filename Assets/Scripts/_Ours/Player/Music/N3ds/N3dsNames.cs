// Music of the Nintendo 3DS games: what the pieces are called and when they play. Owned code.
//
// The games name their music with abbreviations, mostly Japanese words. The lines below say in our words what such a name means; where a tune plays comes from the
// player's own copy (N3dsPlaces). What no line knows keeps its name as the title: nothing is guessed.
//
// In a title, @ stands for the places or trainers found in the copy ("@Town theme 1": the text behind it when none were found; "Gym (@)": without the brackets
// then), and a name ending in # stands for all with a number there, which goes to the # of the title.
using System;
using System.Collections.Generic;

namespace PcMusic
{
    internal static class N3dsNames
    {
        const string Any = @"
Title title_01 Title screen; pokemon_theme Opening
Credits ending Credits; ending01 Credits; ending02 Credits 2; ending2 Credits 2; epilogue Epilogue; epilogue2 Epilogue 2; epilogue3 Epilogue 3
Scene starting Beginning; starting2 Beginning 2; istarting Beginning, short; shinka Evolution; shinka01 Evolution; shinka02 Evolution 2; shinka_intro Evolution begins; koukan Trade; dendouiri Hall of Fame
Scene wifi_present Mystery Gift; gts Global Trade System; random_match Battle Spot; miracle_trade Wonder Trade; game_sync Game Sync; pokemon_link Pokémon Link
Scene e_tsureteke Come along; e_tsureteke1 Come along; e_tsureteke2 Come along 2; e_handsome Looker; e_handsome_02 Looker 2; demo_opening Opening scene
Scene win1 Victory: wild Pokémon; win2 Victory: trainer; win3 Victory: Gym Leader and Elite Four; win5 Victory: Champion
Scene e_# Event #; demo_# Cutscene #
Encounter eye_# Encounter: @trainer theme #; eye# Encounter theme #
Bicycle bicycle Bicycle
Surf naminori Surfing; diving Diving
Town t_# @Town theme #; c_# @City theme #
Route r_a @Route theme 1; r_b @Route theme 2; r_c @Route theme 3; r_d @Route theme 4; r_e @Route theme 5; r_f @Route theme 6; r_g @Route theme 7; r_# @Route theme #
Cave d_# @Cave theme #; d_champroad Victory Road
PokemonCenter pokecen Pokémon Center
Building fs Poké Mart; gym Gym; labo Professor's laboratory; gate Route gates; boutique Boutique; salon Hair salon; sushi Sushi restaurant; hotel Hotel; bd_# Building theme #; battle_house Battle Maison; safari Safari Zone; ajito @Hideout
BattleWild vs_norapoke Wild battle; vs_norapoke_sg Wild battle
BattleTrainer vs_trainer Trainer battle; vs_trainer_sg Trainer battle; vs_trainer_pss Trainer battle over the network
BattleGym vs_gymleader Battle: Gym Leader; vs_gymleader_sg Battle: Gym Leader
BattleElite vs_shitenno Battle: Elite Four; vs_shitenno_sg Battle: Elite Four
BattleSpecial vs_secret_01 Special battle
Other sp_menu Super Training: menu; sp_gamestart Super Training: start; sp_stage Super Training 1; sp_stage_02 Super Training 2; sp_clear Super Training: cleared; sp_gameover Super Training: game over; thinking Thinking
Jingle me_kaifuku Pokémon healed; me_lvup Level up; me_item Item received; me_keyitem Key item received; me_shinkaome Evolution complete; me_badge Badge received; me_waza Move learned; me_acce Accessory received
Jingle me_kinomi Berry received; me_wasure Move forgotten; me_dressup_# New outfit #; me_hyouka# Rating #; me_tamago_get Egg received; me_bpget Battle Points received; me_item_mystery Mystery item; me_massage Massage
Jingle me_pokemon_flute Poké Flute; me_quest Request; me_quiz_# Quiz #; me_sp_stage_open Super Training: new stage; me_train Train; me_o_power O-Power; me_mega_stone Mega Stone received; me_# Jingle #";

        const string Kalos = @"
Town c_02 Lumiose City; c_09 Kiloude City
Cave d_champroad Victory Road
Building ajito Lysandre Labs; m_tower Tower of Mastery; pokemon_league Pokémon League; safari Friend Safari; pvd_studio PR Video Studio; battle_house Battle Maison and Battle Chateau
Route yagi Skiddo ride; yagi2 Skiddo ride 2
Scene shinka Evolution begins; e_doctor Professor Sycamore; e_flare Team Flare; e_champ Champion Diantha; demo_legend_x Cutscene: Xerneas; demo_legend_y Cutscene: Yveltal; demo_weapon_x Cutscene: the ultimate weapon (X); demo_weapon_y Cutscene: the ultimate weapon (Y)
Scene e_tip_# Hint #; win4 Victory: Team Flare
Encounter eye_flare Encounter: Team Flare
BattleRival vs_rival Battle: Calem, Serena and friends
BattleGym vs_gymleader2 Battle: Korrina at the Tower of Mastery
BattleTeam vs_flare Battle: Team Flare
BattleTeamBoss vs_flare_boss Battle: Lysandre
BattleChampion vs_champ Battle: Champion Diantha
BattleLegend vs_legend Battle: Xerneas, Yveltal and Zygarde; vs_special_01 Battle: Mewtwo, Articuno, Zapdos and Moltres
Other pvd_# PR Video #; poketore Poké Radar; poketore_fever Poké Radar: long chain";

        const string Hoenn = @"
Town c_07 Ever Grande City
Cave d_champroad Victory Road; d_09 Victory Road 2; sora Sky Pillar; sora02 Sky Pillar 2; island Southern Island
Building museum Oceanic Museum; school Trainers' School; art_gallery Lilycove Museum; contest_lobby Contest Hall; karakuri Trick House; legend_room Legend room (@); battle_resort Battle Resort; secret_zone Secret Base
Route sky Soaring; sky2 Soaring 2
Scene shinka Evolution begins; e_haruka May; e_yuuki Brendan; e_aqua_magma Team Aqua and Team Magma; e_aq_mg_l Archie and Maxie; e_shitenno Before the Elite Four; e_champ Champion Steven; e_higana Zinnia; demo_track Cutscene: truck
Scene win3 Victory: Gym Leader and Elite Four; win4 Victory: Team Aqua and Team Magma; win5 Victory: Champion; win2 Victory: trainer
Encounter eye_magma Encounter: Team Magma; eye_aqua Encounter: Team Aqua
BattleRival vs_rival_sg Battle: May and Brendan
BattleTeam vs_aqua_magma Battle: Team Aqua and Team Magma
BattleTeamBoss vs_aqua_magma_leader Battle: Archie and Maxie
BattleChampion vs_champ_sg Battle: Champion Steven
BattleSpecial vs_higana Battle: Zinnia
BattleFacility vs_bfrontier Battle: Battle Chatelaines
BattleLegend vs_legend_sg Battle: Rayquaza; vs_legend_02_sg Battle: Primal Kyogre and Primal Groudon; vs_special_02 Battle: Regirock, Regice and Registeel; vs_houou Battle: Ho-Oh; vs_lugia Battle: Lugia
BattleLegend vs_suikun Battle: Raikou, Entei and Suicune; vs_uxie Battle: Uxie, Mesprit and Azelf; vs_dialga Battle: Dialga and Palkia; vs_heatran Battle: Heatran and Regigigas; vs_giratina Battle: Giratina
BattleLegend vs_cobalion Battle: Cobalion, Tornadus and their companions; vs_zekrom Battle: Reshiram, Zekrom and Kyurem; vs_deoxys Battle: Deoxys
Other contest Contest; contest2 Contest 2; contest_result Contest: result; contest_champ Contest: winner
Jingle me_secretitem Secret Base item; me_danlvup Rank up; me_con_ribbon2 Contest ribbon; me_ball Ball";

        const string Alola = @"
Town t01 Iki Town (day); t01_n Iki Town (night); t02 Paniola Town (day); t02_n Paniola Town (night); t03 Po Town; t04 Seafolk Village (day); t04_n Seafolk Village (night)
Town c# @City theme # (day); c#_n @City theme # (night); croyal Royal Avenue; harbor Harbours; lilii_fes Iki Town: festival; festa_d Festival Plaza (day); festa_n Festival Plaza (night); pisland_d Poké Pelago (day); pisland_n Poké Pelago (night)
Route r01 Route 1; r_06 Poni Island; farm Paniola Ranch; desert Haina Desert; canyon Vast Poni Canyon; pokeride01 Poké Ride; pokeride02 Poké Ride 2; battletree Battle Tree; hole Ultra Space
Cave d01 @Cave theme 1; cave @Caves; endcave @Resolution Cave; ruin Ruins of the Tapu; lake01 Altars of the Sunne and the Moone; islandfes Trial sites (@); champroad Mount Lanakila
Building base Aether Bases; labo01 Professor Kukui's laboratory; labo02 Laboratories (@); school Trainers' School; malasada Malasada Shop; market01 Royal Avenue: market; market02 Thrifty Megamart; studium Battle Royal Dome
Building megafloat01 Aether Paradise; megafloat02 Aether Paradise 2; megafloat03 Aether Paradise 3; league01 Pokémon League: outside; league02 Pokémon League
Scene e_doctor Professor Kukui; e# Event #; e#_01 Event #, part 1; e#_02 Event #, part 2; demo# Cutscene #; demo_renrakusen Cutscene: ferry; demo_sd9200 Cutscene 9200; e_05 Event 5 (from X and Y)
Scene festa_event Festival Plaza: mission; festa_eventend Festival Plaza: mission ends; refre Pokémon Refresh
Scene win1 Victory: wild Pokémon; win2 Victory: trainer; win3 Victory: Island Kahuna and Elite Four; win4 Victory: Team Skull; win5 Victory: Aether Foundation; win6 Victory: Champion; win7 Victory 7; win8 Victory: Battle Royal
Scene win9 Victory: Totem Pokémon; win1_st Victory: wild Pokémon, short start; win2_st Victory: trainer, short start; win3_st Victory: Island Kahuna and Elite Four, short start; win4_st Victory: Team Skull, short start
Scene win5_st Victory: Aether Foundation, short start; win6_st Victory: Champion, short start; win7_st Victory 7, short start; win8_st Victory: Battle Royal, short start; win9_st Victory: Totem Pokémon, short start
BattleSpecial vs_norapoke_02 Battle: Totem Pokémon; vs_redgreen Battle: Red and Blue
BattleGym vs_giver Battle: Island Kahuna
BattleRival vs_friend Battle: Hau; vs_rival Battle: Gladion
BattleTeam vs_scull Battle: Team Skull; vs_scullelite Battle: Plumeria; vs_ether Battle: Aether Foundation
BattleTeamBoss vs_scullboss Battle: Guzma; vs_mother Battle: Lusamine; vs_motherbeast Battle: Lusamine, second form
BattleChampion vs_champ Battle: the Champion's title
BattleLegend vs_beast Battle: Ultra Beasts; vs_legend Battle: Tapu Koko, Lele, Bulu and Fini; vs_special01 Battle: Solgaleo, Lunala and Necrozma
BattleFacility vs_broyal Battle Royal
Jingle me_finder_update Poké Finder: new version; me_finder_update_f Poké Finder: last version; me_chime Chime; me_festa_failure Festival Plaza: mission failed; me_festa_success Festival Plaza: mission cleared; me_festa_lvup Festival Plaza: rank up
Jingle me_festa_newshop Festival Plaza: new shop; me_festa_newshop_nc Festival Plaza: new shop 2; me_festa_uranai Festival Plaza: fortune; me_oyasumi Good night; me_resort_finish Poké Pelago: done; me_syoukan Summoned; me_zygarde Zygarde Cell";

        // (what Ultra Sun and Ultra Moon added has mj_ in front, and stands beside the older pieces)
        const string UltraAlola = @"
BattleWild mj_vs_norapoke Wild battle; vs_norapoke Wild battle (from Sun and Moon)
BattleTrainer mj_vs_trainer Trainer battle; vs_trainer Trainer battle (from Sun and Moon)
BattleChampion mj_vs_champ Battle: Hau for the Champion's title; vs_champ Battle: the Champion's title (from Sun and Moon)
BattleTeam mj_vs01 Battle: Team Rainbow Rocket; mj_vs07 Battle: Ultra Recon Squad
BattleTeamBoss mj_vs02 Battle: Giovanni; mj_vs03 Battle: Archie and Maxie; mj_vs04 Battle: Cyrus; mj_vs05 Battle: Ghetsis; mj_vs06 Battle: Lysandre
BattleLegend mj_vs08 Battle: Dusk Mane and Dawn Wings Necrozma; mj_vs09 Battle: Ultra Necrozma; mj_vsdivezone01 Battle: Mewtwo; mj_vsdivezone02 Battle: Articuno, Zapdos and Moltres; mj_vsdivezone03 Battle: Latias and Latios
BattleLegend mj_vsdivezone04 Battle: Kyogre, Groudon and Rayquaza; mj_vsdivezone05 Battle: Regirock, Regice and Registeel; mj_vsdivezone06 Battle: Ho-Oh; mj_vsdivezone07 Battle: Lugia; mj_vsdivezone08 Battle: Raikou, Entei and Suicune
BattleLegend mj_vsdivezone09 Battle: Uxie, Mesprit and Azelf; mj_vsdivezone10 Battle: Dialga and Palkia; mj_vsdivezone11 Battle: Heatran, Regigigas and Cresselia; mj_vsdivezone12 Battle: Giratina
BattleLegend mj_vsdivezone13 Battle: Cobalion, Tornadus and their companions; mj_vsdivezone14 Battle: Reshiram, Zekrom and Kyurem; mj_vsdivezone16 Battle: Xerneas, Yveltal and Zygarde
Town mj_m01 Ultra Megalopolis
Route mj_m04 Ultra Crater; mj_m05 Ultra Desert; mj_m06 Ultra Forest; mj_m07 Ultra Jungle; mj_m09 Ultra Space Wilds
Cave mj_m03 Ultra Plant; mj_m08 Ultra Ruin; mj_e02 Team Rocket's Castle
Surf mj_s02 Mantine Surf beaches
Building mj_g01 Kantonian Gym; mj_s01 Building (@)
Scene mj_e# Event # (Ultra); mj_ev5050_m Event 5050 (M); mj_ev5050_s Event 5050 (S); mj_ev5080_m Event 5080 (M); mj_ev5080_s Event 5080 (S)
Other mj_vsdivezone15 Ultra Space battle 15; mj_s03 Special theme (@); mj_sys01 System theme 1; mj_sys02 System theme 2";

        // Super Mystery Dungeon. Most titles come from the copy (N3dsJukebox); these are for the tunes its jukebox leaves out, and for a copy whose titles cannot be read.
        // What ends in "old" is called that by the game itself.
        const string MysteryDungeon = @"
Title sys_main_theme Main theme; sys_topmenu Main menu; sys_opening Opening; eve_titlecatch Title theme
Credits eve_staffcredit Credits; eve_epilogue Epilogue
Cave dun_# Dungeon theme #; dun_#_old Dungeon theme # (old); dun_01_2_old Dungeon theme 1, part 2 (old)
Cave dun_10_2_old Dungeon theme 10, part 2 (old); dun_25_2_old Dungeon theme 25, part 2 (old)
Town eve_odayaka_01 Serene Village; eve_odayaka_02 Serene Village (night); eve_waiwaitown_01 Lively Town
Town map_tairiku_kaze Air Continent; map_tairiku_kiri Mist Continent; map_tairiku_kusa Grass Continent; map_tairiku_suna Sand Continent; map_perippaatou Pelipper Island
Building dun_shop Kecleon shop; eve_konohananoie Nuzleaf's house; eve_gakkou_# School #
BattleSpecial dun_monsterhouse Monster house; eve_boss_# Boss battle #; eve_boss_01_old Boss battle 1 (old); eve_boss_darkmatter_# Battle: Dark Matter #; eve_boss_hyoushoku_# Battle: Bittercold #
BattleLegend eve_boss_02_rock Battle: legendary bosses; eve_boss_03 Battle: Entei; eve_boss_04_old Battle: legendary Pokémon; eve_boss_densetsu Battle: legendary bosses 2; eve_boss_iberutaru Battle: Yveltal
BattleLegend eve_boss_kyuremu Battle: Kyurem; dlc_002 Battle: Rayquaza; dlc_024 Battle: Dialga
Scene dun_steal Thief in the shop; eve_bossappear Boss appears; eve_clear Cleared; eve_comical Comical; eve_dogfight Dogfight; eve_goodnight Good night; eve_metamorphosis Metamorphosis; eve_metamorphosis_02 Metamorphosis 2
Scene eve_offensiv_02 Offensive 2; eve_toride Fortress; eve_zetsubou_return Despair returns; eve_universe_# Universe #; eve_ending_# Ending #; eve_ending_05_mix Ending 5, mix; eve_fear_# Fear #; eve_calm_# Calm #
Scene eve_calm_#_old Calm # (old); eve_fuon_# Unrest #; eve_fuon_#_old Unrest # (old); eve_nazo_# Mystery #; eve_nazo_#_old Mystery # (old)
Scene eve_okusoko_# Depths #; eve_okusoko_#_old Depths # (old); eve_tension_# Tension #; eve_tension_#_old Tension # (old); eve_pokemon_no_chikara Power of the Pokémon
Scene eve_pokemon_no_chikara_# Power of the Pokémon #; eve_children_# Children #; eve_chousadan_# Expedition Society #; eve_tabidachi_# Departure #; eve_zannen_# Disappointment #; eve_theme_partner_# Partner #
Scene eve_theme_darkmatter_# Dark Matter #; eve_theme_lifetree_# Tree of Life #; eve_akirameruna Never give up; eve_bokutachiha_toberu We can fly; eve_chukei On the way; eve_happy Happy; eve_henshin Transformation
Scene eve_henshin_after After the transformation; eve_kibounotobira Door of hope; eve_kibounotobira_intro Door of hope, beginning; eve_kodaimoji Ancient letters; eve_kokuhaku Confession; eve_konosekaide In this world
Scene eve_kyomunosekai World of nothingness; eve_kyuuchi In a tight spot; eve_nanikagachigau Something is wrong; eve_sad Sad; eve_sanseijuu The three sacred beasts; eve_scenery Scenery; eve_shinpi Mystic; eve_todoku Reaching
Scene eve_yowakutemo_agaku Weak, but struggling on
Other sys_menu Menu; sys_minigame_# Minigame #
Jingle me_dungeon_open Dungeon found; me_evolution Evolution; me_evolution_enemy Evolution of an enemy; me_evt_ta_dah Ta-dah; me_evt_v_echo V-echo; me_evt_v_fanfare V-fanfare; me_gameclear Game cleared; me_gameover Game over
Jingle me_information Information; me_item_important Important item received; me_levelup Level up; me_minigame_bad Minigame: bad; me_minigame_soso Minigame: so-so; me_minigame_good Minigame: good; me_minigame_perfect Minigame: perfect
Jingle me_party Party; me_rankup Rank up; me_reward Reward; me_seeyou See you; me_waza Move learned; me_wind_limit_# Wind in the dungeon #";

        static readonly Dictionary<string, Dictionary<string, (MusicKind kind, string title)>> Tables = new Dictionary<string, Dictionary<string, (MusicKind, string)>>
        {
            ["xy"] = Read(Any, Kalos), ["oras"] = Read(Any, Hoenn), ["sm"] = Read(Any, Alola), ["usum"] = Read(Any, Alola, UltraAlola), ["psmd"] = Read(MysteryDungeon),
        };

        static Dictionary<string, (MusicKind, string)> Read(params string[] texts)
        {
            var d = new Dictionary<string, (MusicKind, string)>(StringComparer.Ordinal);
            foreach (string text in texts)
                foreach (string line in text.Split('\n'))
                {
                    int s = line.IndexOf(' ');
                    if (s < 0) continue;
                    var kind = (MusicKind)Enum.Parse(typeof(MusicKind), line.Substring(0, s));
                    foreach (string item in line.Substring(s + 1).Split(';'))
                    {
                        string e = item.Trim();
                        int t = e.IndexOf(' ');
                        if (t > 0) d[e.Substring(0, t)] = (kind, e.Substring(t + 1));
                    }
                }
            return d;
        }

        /// <summary>A stream's name from its file: "stream/BGM_XY_T_01.dspadpcm.bcstm" -> "bgm_xy_t_01".</summary>
        public static string Id(string file)
        {
            int from = file.LastIndexOf('/') + 1, to = file.IndexOf('.', from);
            string name = file.Substring(from, (to < 0 ? file.Length : to) - from).ToLowerInvariant();
            var c = name.ToCharArray();
            for (int i = 0; i < c.Length; i++) if (!(c[i] >= 'a' && c[i] <= 'z' || c[i] >= '0' && c[i] <= '9' || c[i] == '_' || c[i] == '-')) c[i] = '_';
            return new string(c);
        }

        // the part that says something: without what it is (bgm) and the game's mark; of Ultra Sun and Ultra Moon the mark stays
        static string Word(string id)
        {
            if (id.StartsWith("strm_", StringComparison.Ordinal)) id = id.Substring(5);
            bool jingle = id.StartsWith("me_", StringComparison.Ordinal);
            string w = jingle ? id.Substring(3) : id.StartsWith("bgm_", StringComparison.Ordinal) ? id.Substring(4) : id;
            foreach (string mark in new[] { "xy_", "sg_", "nj_" }) if (w.StartsWith(mark, StringComparison.Ordinal)) { w = w.Substring(3); break; }
            return jingle ? "me_" + w : w;
        }

        /// <summary>Silence, noises and trials of the makers: not music.</summary>
        public static bool Left(string id)
        {
            string w = Word(id);
            return id.StartsWith("se_", StringComparison.Ordinal) || w == "silence" || w.StartsWith("test", StringComparison.Ordinal) || w.StartsWith("me_test", StringComparison.Ordinal);
        }

        public static void Describe(string game, string id, N3dsPlaces places, out string title, out MusicKind kind)
        {
            string word = Word(id), number = null;
            var table = Tables[game];
            if (!table.TryGetValue(word, out var known))
            {
                // the same with # for one of its numbers
                for (int from = 0; from < word.Length && number == null; from++)
                {
                    int end = from;
                    while (end < word.Length && word[end] >= '0' && word[end] <= '9') end++;
                    if (end == from) continue;
                    if (table.TryGetValue(word.Substring(0, from) + "#" + word.Substring(end), out known)) number = word.Substring(from, end - from).TrimStart('0');
                    from = end;
                }
                if (number == null) { if (places == null || !places.Titles.TryGetValue(id, out title)) title = word; kind = word.StartsWith("me_", StringComparison.Ordinal) ? MusicKind.Jingle : MusicKind.Other; return; }
            }
            kind = known.kind;
            if (places != null && places.Titles.TryGetValue(id, out title)) return;
            title = Place(known.title, Where(id, kind, places));
            if (number != null) title = title.Replace("#", number.Length == 0 ? "0" : number);
        }

        static string Place(string title, string where)
        {
            int at = title.IndexOf('@');
            if (at < 0) return title;
            if (at > 0 && title[at - 1] == '(') return where == null ? title.Substring(0, at - 2) : title.Replace("@", where);
            if (where == null) return title.Remove(at, 1);
            int mark = title.IndexOf(" (", at, StringComparison.Ordinal);   // "(day)" stays
            return title.Substring(0, at) + where + (mark < 0 ? "" : title.Substring(mark));
        }

        // not worth a title: they come with several tunes
        static readonly HashSet<string> Common = new HashSet<string>
            { "Pokémon Trainer", "Leader", "Leaders", "Elite Four", "Champion", "Secret Base Trainer", "Secret Base Expert", "Teammates", "Driver", "Owner" };

        static string Where(string id, MusicKind kind, N3dsPlaces places)
        {
            if (places == null) return null;
            if (kind == MusicKind.Encounter)
            {
                if (!places.Trainers.TryGetValue(id, out var all)) return null;
                var two = new List<string>();
                foreach (string t in all) if (two.Count < 2 && !Common.Contains(t)) two.Add(t);
                return two.Count == 0 ? null : string.Join(" and ", two);
            }
            if (!places.Places.TryGetValue(id, out var names) && !places.Nights.TryGetValue(id, out names)) return null;
            var routes = new List<int>();
            var others = new List<string>();
            foreach (string n in names)
                if (n.StartsWith("Route ", StringComparison.Ordinal) && int.TryParse(n.Substring(6), out int r)) routes.Add(r);
                else if (HasLetter(n)) others.Add(n.Replace('’', '\''));
            // a town's tune also plays in a house at a route, a route's in a corner of a cave: what it is for comes first and is enough
            if (kind == MusicKind.Route && routes.Count > 0) others.Clear();
            else if (others.Count > 0) routes.Clear();
            if (routes.Count > 0) others.Add(Routes(routes));
            if (others.Count == 0) return null;
            if (others.Count == 1) return others[0];
            if (others.Count > 3) return others[0] + ", " + others[1] + " and others";
            string last = others[others.Count - 1];
            others.RemoveAt(others.Count - 1);
            return string.Join(", ", others) + " and " + last;
        }

        static bool HasLetter(string s) { foreach (char c in s) if (char.IsLetter(c)) return true; return false; }

        // "Routes 4 to 7 and 22"
        static string Routes(List<int> numbers)
        {
            numbers.Sort();
            if (numbers.Count == 1) return "Route " + numbers[0];
            var parts = new List<string>();
            for (int i = 0; i < numbers.Count;)
            {
                int end = i;
                while (end + 1 < numbers.Count && numbers[end + 1] == numbers[end] + 1) end++;
                if (end - i >= 2) parts.Add(numbers[i] + " to " + numbers[end]);
                else for (int k = i; k <= end; k++) parts.Add(numbers[k].ToString());
                i = end + 1;
            }
            string last = parts[parts.Count - 1];
            parts.RemoveAt(parts.Count - 1);
            return "Routes " + (parts.Count == 0 ? last : string.Join(", ", parts) + " and " + last);
        }
    }
}
