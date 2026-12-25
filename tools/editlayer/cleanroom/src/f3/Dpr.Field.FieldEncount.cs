// Clean-room implementation of Dpr.Field.FieldEncount.PcRollSymbol(bool) (ours), written only from
// the clean-room fast 3 spec and its interface.

namespace Dpr.Field
{
    public partial class FieldEncount
    {
        /// <summary>Ours (visible wild Pokemon): rolls one wild Pokemon from the current zone's land or surfing table the way a
        /// random encounter picks it, without any encounter-rate test. Null = nothing rolled.</summary>
        public static global::Dpr.Field.EncountResult PcRollSymbol(bool water)
        {
            if (global::Lumi.LumiMode.On)
            {
                return global::Lumi.Encounters.PcRollSymbol_EncounterSlots(water);
            }

            global::Pml.PokeParty party = global::PlayerWork.playerParty;
            // Ours: the member count is checked before the lead is taken.
            if (party.GetMemberCount() == 0)
            {
                return null;
            }

            global::ZoneID zoneId = global::PlayerWork.zoneID;
            global::XLSXContent.FieldEncountTable.Sheettable encData = global::GameManager.GetFieldEncountData(zoneId);
            if (encData == null)
            {
                return null;
            }

            // Ours: no visible wild Pokemon while walking with a partner (no double battle).
            if (global::FlagWork.GetSysFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_PAIR))
            {
                return null;
            }

            global::Pml.PokePara.PokemonParam lead = party.GetMemberPointer(0);
            global::Dpr.Field.FieldEncount.ENC_FLD_SPA spa = default(global::Dpr.Field.FieldEncount.ENC_FLD_SPA);
            SetSpaStruct(lead, encData, ref spa); // SprayCheck stays off: a Repel never cancels this roll

            global::Dpr.Field.EncountResult result = new global::Dpr.Field.EncountResult();
            bool safari = global::PlayerWork.GetSytemFlag(global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.SYS_FLAG_SAFARI_MODE);
            result.Type = safari ? global::Dpr.Field.EncountResult.BtlType.Safari : global::Dpr.Field.EncountResult.BtlType.Single;

            global::MonsLv[] table;
            int location;
            if (!water)
            {
                result.BattleBG = global::GameManager.mapInfo[(int)zoneId].BattleBg[0];
                bool zenkoku = global::ZukanWork.GetZenkokuFlag();

                table = new global::MonsLv[ENC_MONS_NUM_MAX];
                global::MonsLv[] ground = encData.ground_mons;
                if (ground == null || ground.Length < ENC_MONS_NUM_MAX)
                {
                    return null;
                }

                // A copy: the zone data itself is never changed.
                for (int i = 0; i < ENC_MONS_NUM_MAX; i++)
                {
                    table[i] = ground[i];
                }

                switch (global::GameManager.currentPeriodOfDay)
                {
                    case global::PeriodOfDay.Daytime:
                    case global::PeriodOfDay.Evening:
                        table[TIME_ENC_1] = encData.day[0];
                        table[TIME_ENC_2] = encData.day[1];
                        break;
                    case global::PeriodOfDay.Night:
                    case global::PeriodOfDay.Midnight:
                        table[TIME_ENC_1] = encData.night[0];
                        table[TIME_ENC_2] = encData.night[1];
                        break;
                    // Morning: the base ground entries stay.
                }

                if (IsTairyouHassei())
                {
                    table[GENE_ENC_1] = encData.tairyo[0];
                    table[GENE_ENC_2] = encData.tairyo[1];
                }

                // Trophy Garden: the hill-back zone test is made whether or not the Dex flag is set.
                bool hillBack = global::ZoneWork.IsHillBackZone(zoneId);
                if (zenkoku && hillBack
                    && global::Dpr.EvScript.EvDataManager.Instanse.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FV_R212AR0103_RICH) != 0)
                {
                    // Only the species change; the levels stay.
                    table[SP_ENC_1].monsNo = global::GameManager.GetUrayamaMonsNo(global::EncountDataWork.GetUrayamaIndex(0));
                    table[SP_ENC_2].monsNo = global::GameManager.GetUrayamaMonsNo(global::EncountDataWork.GetUrayamaIndex(1));
                }

                switch (global::PlayerWork.DoubleSlot)
                {
                    case global::DoubleSlot.Ruby:
                        table[AGB_ENC_1] = encData.gbaRuby[0];
                        table[AGB_ENC_2] = encData.gbaRuby[1];
                        break;
                    case global::DoubleSlot.Sapphire:
                        table[AGB_ENC_1] = encData.gbaSapp[0];
                        table[AGB_ENC_2] = encData.gbaSapp[1];
                        break;
                    case global::DoubleSlot.Emerald:
                        table[AGB_ENC_1] = encData.gbaEme[0];
                        table[AGB_ENC_2] = encData.gbaEme[1];
                        break;
                    case global::DoubleSlot.Fire:
                        table[AGB_ENC_1] = encData.gbaFire[0];
                        table[AGB_ENC_2] = encData.gbaFire[1];
                        break;
                    case global::DoubleSlot.Lerf:
                        table[AGB_ENC_1] = encData.gbaLeaf[0];
                        table[AGB_ENC_2] = encData.gbaLeaf[1];
                        break;
                    // None: nothing changes.
                }

                SetSfariMonster(safari, zenkoku, ref table);
                location = GROUND_ENCOUNT;
            }
            else
            {
                result.BattleBG = global::GameManager.mapInfo[(int)zoneId].BattleBg[1];
                // Used directly: not copied, not altered by time / swarm / cartridge.
                table = encData.water_mons;
                if (table == null || table.Length == 0)
                {
                    return null;
                }

                location = WATER_ENCOUNT;
            }

            if (!SetEncountData(lead, global::FishingRod.None, spa, table, location,
                    global::Dpr.Battle.Logic.BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, ref result))
            {
                return null;
            }

            if (result.Enemy == null || result.Enemy.Length == 0 || result.Enemy[0] == (global::Pml.MonsNo)0)
            {
                return null;
            }

            LastProc(ref result, ref spa);
            return result;
        }
    }
}
