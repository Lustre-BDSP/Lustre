#if !SWITCH
// Tests of the option "Shiny odds" (PcTest op "shiny"): Pokemon are made the game's own ways and the shiny ones counted.
//   shiny count <value index> <source> <how many> <1 in>   the option at that value; the count must fit the odds named (4.5 standard deviations)
//     sources: wild | alpha | ug1 | ug2 (the Underground, outside and in its bonus time) | egg | eggabroad | eggcharm | eggboth |
//              radar<chain> (patches of grass) | mystery (Mystery Gift, colour open) | script (the script command that gives a Pokemon)
//   shiny fixed <value index> <how many>    always shiny, never shiny, and a set colour stay what they are
//   shiny seeds <how many>                  Pokemon made from a saved seed are the same at the game's own odds and at the rarest
//   shiny default <value index>             the option nobody changed stands there
using System;
using System.Reflection;
using Pml;
using Pml.PokePara;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static bool ShinyStep(string[] a)
        {
            var def = PcGameOptions.Find(global::Lumi.ShinyOdds.Key);
            int usual = PcGameOptions.DefaultOf(PcMods.Game, def);
            string what = string.Join(" ", a);
            try
            {
                switch (a[1])
                {
                    case "count":
                    {
                        PcGameOptions.Set(PcMods.Game, def.Key, I(a[2]));
                        int n = I(a[4]);
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        int rare = ShinyCount(a[3], ref n);
                        double p = 1.0 / I(a[5]), sigma = Math.Sqrt(n * p * (1 - p));
                        Check(n > 0 && n * p >= 25 && Math.Abs(rare - n * p) <= 4.5 * sigma, what + " (" + def.Values[I(a[2])].label + "): " + rare + " of " + n + " = 1 in " + (rare > 0 ? n / rare : 0)
                            + ", expected " + (n * p).ToString("F0") + " +- " + sigma.ToString("F0") + ", " + clock.ElapsedMilliseconds + " ms");
                        break;
                    }
                    case "fixed":
                    {
                        PcGameOptions.Set(PcMods.Game, def.Key, I(a[2]));
                        int always = 0, never = 0, set = 0, n = I(a[3]);
                        for (int i = 0; i < n; i++)
                        {
                            PokemonParam Make(ulong colour) => new PokemonParam(new InitialSpec { monsno = MonsNo.ZIGUZAGUMA, level = 5, id = 0x12345678, rareRnd = colour });
                            if (Make(InitialSpec.INIT_SPEC_RARE_TRUE).IsRare()) always++;
                            if (Make(InitialSpec.INIT_SPEC_RARE_FALSE).IsRare()) never++;
                            uint colour = CalcTool.CorrectColorRndForRare(0x12345678, (uint)UnityEngine.Random.Range(1, int.MaxValue));
                            if (Make(colour).GetRareRnd() == colour) set++;
                        }
                        Check(always == n && never == 0 && set == n, what + ": " + always + " always shiny, " + never + " never shiny ones shiny, " + set + " set colours kept");
                        break;
                    }
                    case "seeds":
                    {
                        int n = I(a[2]), rare = 0, other = 0;
                        for (int i = 1; i <= n; i++)
                        {
                            uint Colour() => global::Dpr.EncountTools.CreateFixPokeParam(MonsNo.EMURITTO, 50, 0, 255, 65535, Sick.NONE, (ulong)i * 2654435761ul, 3).GetRareRnd();
                            PcGameOptionsQuiet(def, usual); uint one = Colour();
                            PcGameOptionsQuiet(def, 0); uint two = Colour();
                            if (one != two) other++;
                            if (global::Dpr.EncountTools.CreateFixPokeParam(MonsNo.EMURITTO, 50, 0, 255, 65535, Sick.NONE, (ulong)i * 2654435761ul, 3).IsRare()) rare++;
                        }
                        Check(other == 0 && rare > 0, what + ": " + other + " differ, " + rare + " shiny");
                        break;
                    }
                    case "default":
                        Check(usual == I(a[2]) && PcGameOptions.Index(PcMods.Game, def.Key) == usual, what + ": " + def.Values[usual].label);
                        return true;
                }
            }
            finally { PcGameOptions.Set(PcMods.Game, def.Key, usual); }
            return true;
        }

        // the option's value without the line in settings.ini each time
        static void PcGameOptionsQuiet(PcGameOptions.Def d, int index) => PcGameOptions.ForTest(PcMods.Game, d, index);

        static int ShinyCount(string source, ref int n)
        {
            int rare = 0;
            switch (source)
            {
                case "wild":
                case "alpha":
                {
                    PokeParty party = null;
                    for (int i = 0; i < n; i++)
                    {
                        party = global::Dpr.EncountTools.CreateSimpleParty(MonsNo.ZIGUZAGUMA, 5, MonsNo.NULL, 1, party);
                        if (source == "alpha") PcAlphas.Make(party.GetMemberPointer(0));
                        if (party.GetMemberPointer(0).IsRare()) rare++;
                    }
                    return rare;
                }
                case "ug1":
                case "ug2":
                {
                    var lottery = new global::Dpr.UnderGround.UgPokeLottery();
                    var make = (Func<MonsNo, byte, PokemonParam>)Delegate.CreateDelegate(typeof(Func<MonsNo, byte, PokemonParam>), lottery,
                        typeof(global::Dpr.UnderGround.UgPokeLottery).GetMethod("CreatePokemonParam_by_Tokusei", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
                    for (int i = 0; i < n; i++) if (make(MonsNo.ZIGUZAGUMA, (byte)(source == "ug2" ? 2 : 1)).IsRare()) rare++;
                    return rare;
                }
                case "egg":
                case "eggabroad":
                case "eggcharm":
                case "eggboth":
                {
                    var mother = new PokemonParam(new InitialSpec { monsno = MonsNo.ZIGUZAGUMA, level = 5, sex = (ushort)Sex.FEMALE });
                    var father = new PokemonParam(new InitialSpec { monsno = MonsNo.ZIGUZAGUMA, level = 5, sex = (ushort)Sex.MALE });
                    if (source == "eggabroad" || source == "eggboth") father.SetLangId(mother.GetLangId() == 2 ? 3u : 2u);
                    var random = new global::Pml.Local.RandomGenerator();
                    random.Initialize((ulong)UnityEngine.Random.Range(1, int.MaxValue));
                    var setting = new EggGenerator.Setting { IDNo = 0x12345678, parentName = "TEST", haveItem_HIKARUOMAMORI = source == "eggcharm" || source == "eggboth", randFunc = max => random.GetRand(max) };
                    for (int i = 0; i < n; i++) if (EggGenerator.CreateEgg(father, mother, setting).IsRare()) rare++;
                    return rare;
                }
                case "mystery":
                {
                    var names = new global::DPData.MysteryGift.NameInfo[9];
                    var gift = new global::DPData.MysteryGiftPokemonData
                    {
                        nickNames = names, parentNames = names, skillIDs = new ushort[4], eggSkillIDs = new ushort[4], ribbonIds = new byte[16], twoRibbonIds = new byte[16],
                        monsNo = (ushort)MonsNo.ZIGUZAGUMA, level = 5, sex = 3, seikaku = 255, tokusei = 3, isRare = 1, captureBallId = 4,
                        hpRandom = 255, attackRandom = 255, defenseRandom = 255, agilityRandom = 255, spAttackRandom = 255, spDefenseRandom = 255,
                    };
                    for (int i = 0; i < n; i++) if (global::MysteryGiftWork.CreatePokemonParam(gift).IsRare()) rare++;
                    return rare;
                }
                case "script":
                {
                    // _ADD_POKEMON with a party of one: each new one is looked at and taken away again
                    const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                    var scripts = global::Dpr.EvScript.EvDataManager.Instanse;
                    var field = typeof(global::Dpr.EvScript.EvDataManager).GetField("_evArg", any);
                    var add = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), scripts, typeof(global::Dpr.EvScript.EvDataManager).GetMethod("EvCmdAddPokemon", any));
                    global::EvData.Aregment Number(int x) => new global::EvData.Aregment { argType = global::EvData.ArgType.Float, data = BitConverter.ToInt32(BitConverter.GetBytes((float)x), 0) };
                    object before = field.GetValue(scripts);
                    var party = PlayerWork.playerParty;
                    int slot = (int)party.GetMemberCount();
                    if (slot > 5) { n = 0; return 0; }
                    field.SetValue(scripts, new[] { default, Number((int)MonsNo.ZIGUZAGUMA), Number(5), Number(0), new global::EvData.Aregment { argType = global::EvData.ArgType.Work, data = 1 } });
                    try
                    {
                        for (int i = 0; i < n; i++)
                        {
                            add();
                            if (party.GetMemberPointer((uint)slot).IsRare()) rare++;
                            party.RemoveMember((uint)slot);
                        }
                    }
                    finally { field.SetValue(scripts, before); }
                    return rare;
                }
                default:
                {
                    if (!source.StartsWith("radar", StringComparison.Ordinal)) { n = 0; return 0; }
                    uint chain = (uint)I(source.Substring(5));
                    int patches = 0;
                    for (int i = 0; patches < n && i < n; i++)
                    {
                        global::Dpr.Field.SwayGrass.rensa_count = chain;
                        Vector2Int grid = Player.gridPosition;
                        if (global::Dpr.Field.SwayGrass.LotSwayGrass(ref grid, Player.Height) < 0) break;
                        foreach (var g in global::Dpr.Field.SwayGrass.PcTest_GrassData)
                            if (g != null && g.enable) { patches++; if (g.random_iro == 0) rare++; }
                    }
                    global::Dpr.Field.SwayGrass.SwayGrass_InitSwayGrass();
                    n = patches;
                    return rare;
                }
            }
        }
    }
}
#endif
