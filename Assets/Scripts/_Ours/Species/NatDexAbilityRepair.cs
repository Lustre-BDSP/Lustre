#if !SWITCH
// National Dex mod: abilities an older import left out. Until output 48 the import gave Commander (279), Cud Chew (291) and Poison
// Puppeteer (310) to nobody: their holders got another ability of their species. A Pokemon keeps its ability's number and its slot in the
// save, so one caught before keeps the stand-in. After a save has loaded, a Pokemon whose slot now holds one of the three gets it. The
// slot is the Pokemon's own (a Tatsugiri with its hidden ability keeps Storm Drain). Paldean Wooper and female Basculegion had the
// abilities of their species' other form until then, male Basculegion Basculin's until output 51: they get their slot's as well. Nothing else is touched, and the game's next save
// writes it.
using Pml.PokePara;

namespace NatDex
{
    public static class AbilityRepair
    {
        static bool Late(int ability) => ability is Gen9Abilities.COMMANDER or Gen9Abilities.CUD_CHEW or Gen9Abilities.POISON_PUPPETEER;

        static bool Repair(PokemonParam p)
        {
            if (p == null || p.IsNull() || Missing.Keeps(p)) return false;      // (the table would answer with its species' first form)
            byte slot = p.GetTokuseiIndex();
            int own = CalcTool.GetTokuseiNo(p.GetMonsNo(), p.GetFormNo(), slot);
            bool copied = ((int)p.GetMonsNo(), (int)p.GetFormNo()) is (194, 1) or (902, 0) or (902, 1);
            if (own == 0 || !Late(own) && !copied || (int)p.GetTokuseiNo() == own) return false;
            p.SetTokuseiIndex(slot);
            return true;
        }

        static bool s_waits;
        /// <summary>A save has been read. The game reads it before its tables of species: the check waits for them.</summary>
        public static void SaveLoaded()
        {
            if (s_waits) return;
            s_waits = true;
            UnityEngine.Application.onBeforeRender += WhenReady;
        }
        static void WhenReady()
        {
            if (Pml.Personal.PersonalSystem.m_alldata == null) return;
            UnityEngine.Application.onBeforeRender -= WhenReady;
            s_waits = false;
            Run();
        }

        // the party and the boxes of the save in PlayerWork
        static void Run()
        {
            int seen = 0, changed = 0;
            try
            {
                var party = PlayerWork.playerParty;
                for (uint i = 0; i < party.GetMemberCount(); i++, seen++)
                    if (Repair(party.GetMemberPointer(i))) changed++;
                var boxed = new PokemonParam();
                for (int tray = 0; tray < Dpr.Box.BoxPokemonWork.TRAY_MAX; tray++)
                    for (int pos = 0; pos < Dpr.Box.BoxPokemonWork.TRAY_POKE_MAX; pos++)
                    {
                        Dpr.Box.BoxPokemonWork.GetPokemon(boxed, tray, pos);
                        if (boxed.IsNull()) continue;
                        seen++;
                        if (!Repair(boxed)) continue;
                        Dpr.Box.BoxPokemonWork.UpdatePokemon(boxed, tray, pos);
                        changed++;
                    }
            }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("[NatDex] abilities of the save not checked: " + e); }
            UnityEngine.Debug.Log("[NatDex] abilities: " + seen + " Pokemon checked, " + changed + " got the ability their slot was missing");
        }
    }
}
#endif
