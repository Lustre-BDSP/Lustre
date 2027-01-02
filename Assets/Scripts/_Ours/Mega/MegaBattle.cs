#if !SWITCH
// Mega Evolution (Luminescent mode): the battle side. Written for Lustre; some rules and the
// signature Z-Moves' effects come from reading what Ultra Sun does.
//
// Request: the move list (MegaUi) or the trainer AI sets bit 30 of the FIGHT action (BTL_ACTION_PARAM.fight_ultraBurstFlag, never
//   used by the game; it travels unchanged in link battles' action data; with the forbid bit beside it Terastallization, GimmickChoice).
// Store: after Section_StoreActions made the turn's actions, the host reads every client's FIGHT instructions again and, for the
//   first flagged one of each client that is still allowed (the option, the table, the gimmick not used yet), adds a GStart action
//   (category 5, OperationPriority.G_START: after switches and items, before moves; PokeActionContainer skips GStart for Sucker
//   Punch). BDSP never makes GStart itself (GMode.CanStartG is always false), so with the option on every GStart is ours.
// Run: Section_ProcessActionCore.Execute branches early for it (the action marked done, as the method does first; no
//   ActProcStart / ActProcEnd events, no TURNFLG_ACTION_* flags):
//   "MegaEvoStart" message, Section_FromEvent_FormChange (kept on switching out; the ability comes with the form), the ability's
//   handlers swapped when it changed (none under Gastro Acid), Mega Gengar's Telekinesis cured, then PermFlag 7 on the Pokémon.
// Once per battle per trainer: PermFlag 7 (GIMMICK_DONE) on any member of the client's party. PermFlags are cleared only at setup
//   and the command is mirrored to every client, so the move list sees it too. Mega and Ultra Burst share it; Z-Moves
//   (UltraZMove) and Terastallization (TeraCommands, PermFlag 6) count apart, as Ultra Sun counts Mega and Z apart.
// One gimmick per Pokemon (Lustre rule, an extension of Ultra Sun's Mega/Z rule; option "mega.multigimmick" lifts it):
//   a Terastallized Pokemon cannot Mega Evolve or use a Z-Move; TeraCommands refuses the other direction.
// Revert: native. Faint resets the form (BDSP's Clear_ForDead), battle end writes defaultFormNo back (POKECON.ReflectToPP).
//
// Message arguments (the importer re-indexes the added texts' tags to them): MegaEvoStart / RayquazaStart / UltraBurstStart:
//   0 the Pokémon (picks the _Y / _E / _T variant; a trainer tag 10 = its trainer), 1 the Key Stone item ("<Pokémon> is reacting to
//   <trainer>'s <Key Stone>!"; argument 2 is the held stone, which Ultra Sun's and Z-A's lines name and Let's Go's do not);
//   MegaEvo / Rayquaza / UltraBurst: 0 the Pokémon, 1 the Pokémon again (the species tag reads the battler's species).
using System;
using Dpr.Battle.Logic;
using Pml;
using Pml.WazaData;

namespace Mega
{
    public static class MegaBattle
    {
        public const BTL_POKEPARAM.PermFlag GIMMICK_DONE = (BTL_POKEPARAM.PermFlag)7;

        // BTL_STRID_SET (labels the importer adds to ss_btl_set)
        const ushort STR_MEGA_START = 1572, STR_MEGA = 1576, STR_RAYQUAZA_START = 1680, STR_RAYQUAZA = 1684,
                     STR_ULTRA_START = 1950, STR_ULTRA = 1954,
                     STR_ALPHA = 1674, STR_OMEGA = 1677;                  // Primal Reversion: Kyogre (Alpha), Groudon (Omega)

        const int GENGAR = 94, GRENINJA = 658, KYOGRE = 382;

        /// <summary>The client has used its one gimmick of the battle.</summary>
        public static bool GimmickUsed(POKECON pokecon, byte clientID)
        {
            var party = pokecon?.GetPartyData(clientID);
            if (party == null)
                return false;
            byte n = party.GetMemberCount();
            for (byte i = 0; i < n; i++)
            {
                var m = party.GetMemberData(i);
                if (m != null && m.PERMFLAG_Get(GIMMICK_DONE))
                    return true;
            }
            return false;
        }

        static bool KnowsMove(BTL_POKEPARAM bpp, int move)
        {
            byte n = bpp.WAZA_GetCount_Org();
            for (byte i = 0; i < n; i++)
                if ((int)bpp.WAZA_GetID_Org(i) == move)
                    return true;
            return false;
        }

        /// <summary>The Pokémon can Mega Evolve / Ultra Burst now (its gimmick row; not whether its trainer still may).</summary>
        public static bool Eligible(BTL_POKEPARAM bpp, out MegaTable.Row row)
        {
            row = default;
            if (bpp == null || bpp.IsDead() || bpp.HENSIN_Check()
                || !MegaOptions.MultiGimmick && NatDex.TeraCommands.IsTerastallized(bpp))
                return false;
            return MegaTable.FindGimmick(bpp.GetMonsNo(), bpp.GetFormNo(), bpp.GetItem(), m => KnowsMove(bpp, m), out row) && MegaOptions.Allows(row.kind);
        }

        /// <summary>The trainer of this client may use the table's Key Stone (the battle server's check, on every side of a link
        /// battle alike): no Key Stone row - yes; trainer AI - yes (no bag); the player in a local battle - their own bag; a link
        /// battle - each human trainer's Key Stone as it went with the battle's invite / yes (MpBattle.KeyStoneOf: this player's
        /// own for its client, the other player's as the session host passed it on), never this machine's bag for someone else.
        /// So a link peer that skips the move list's check still needs a Key Stone, and both servers refuse the same request.</summary>
        public static bool TrainerMayMega(MainModule main, byte clientID) => TrainerMay(main, clientID, false);

        /// <summary>The same for Z-Moves and Ultra Burst: the Z-Power Ring, as in Ultra Sun (a table from before its row: the Key
        /// Stone, which stood for both).</summary>
        public static bool TrainerMayZ(MainModule main, byte clientID) => TrainerMay(main, clientID, MegaTable.ZRingItem != 0);

        /// <summary>What this row's change needs: Ultra Burst the Z-Power Ring, a Mega Evolution the Key Stone.</summary>
        public static bool TrainerMay(MainModule main, byte clientID, in MegaTable.Row row) =>
            row.kind == MegaTable.Kind.Ultra ? TrainerMayZ(main, clientID) : TrainerMayMega(main, clientID);

        static bool TrainerMay(MainModule main, byte clientID, bool zRing)
        {
            if (!zRing && MegaTable.KeyStoneItem == 0 || main == null)
                return true;
            bool link = main.GetCommMode() != BtlCommMode.BTL_COMM_NONE;
            if (!link)
                return clientID != main.GetPlayerClientID() || (zRing ? MegaTable.PlayerHasZRing() : MegaTable.PlayerHasKeyStone());
            if (main.GetClientPlayerData(clientID) == null)
                return true;                        // (no player behind it: an AI trainer)
            if (Udpr.Multiplayer.MpTeamBattle.InBattle) return Udpr.Multiplayer.MpTeamBattle.Gear(clientID, zRing);
            bool mine = clientID == main.GetPlayerClientID();
            return zRing ? Udpr.Multiplayer.MpBattle.ZRingOf(mine) : Udpr.Multiplayer.MpBattle.KeyStoneOf(mine);
        }

        /// <summary>Eligible, and its trainer has not used the gimmick yet.</summary>
        public static bool CanMega(POKECON pokecon, BTL_POKEPARAM bpp)
        {
            return MegaOptions.On && bpp != null && Eligible(bpp, out _)
                && !GimmickUsed(pokecon, MainModule.PokeIDtoClientID(bpp.GetID()));
        }

        // ---- host: Section_StoreActions.Execute (exit) ----

        /// <summary>LUSTRE_MEGA_TRACE=1: log each step of a request (tests, bug reports).</summary>
        public static readonly bool Trace = Environment.GetEnvironmentVariable("LUSTRE_MEGA_TRACE") == "1";

        static bool zTexts;
        /// <summary>The Z-Power battle texts come from Let's Go at the Mega import; data prepared before that import added them
        /// has no such labels, and BattleStr would show its first line instead. Checked once the battle texts are loaded.</summary>
        public static bool ZTexts()
        {
            if (zTexts) return true;
            var file = Dpr.Message.MessageManager.Instance?.GetMsgFile("ss_btl_set");
            var line = file?.GetTextDataModel(BTL_STRID_SET.LABEL[BTL_STRID_SET.ZenryokuPower]);
            return zTexts = line != null && !line.IsLabelNull;
        }

        public static void OnStoreActions(Section_StoreActions self, PokeActionContainer container, SVCL_ACTION instructions, byte only)
        {
            if (Trace)
            {
                var sb = new System.Text.StringBuilder("[Mega] trace store: client " + only + " on " + MegaOptions.On + " container " + (container != null) + " instructions " + (instructions != null));
                for (byte c = only; instructions != null && c == only; c++)
                {
                    byte k = SVCL_ACTION.GetNumAction(instructions, c);
                    for (byte i = 0; i < k; i++)
                        sb.Append(" | c" + c + "." + i + " raw " + SVCL_ACTION.Get(instructions, c, i).raw.ToString("x"));
                }
                UnityEngine.Debug.Log(sb.ToString());
            }
            if (container == null || instructions == null)
                return;
            var main = self.m_pMainModule;
            PcPlatform.PcTest.FoeActions(main, container);
            NatDex.RaidRules.Store(main, instructions, only);
            bool mega = MegaOptions.On;
            if (!mega && !NatDex.TeraCommands.Enabled(main)) return;
            var pokecon = self.m_pBattleEnv.m_pokecon;
            for (byte client = only; client == only; client++)       // (called per client)
            {
                if (!main.IsExistClient(client))
                    continue;
                byte n = SVCL_ACTION.GetNumAction(instructions, client);
                for (byte i = 0; i < n; i++)
                {
                    BTL_ACTION_PARAM p = SVCL_ACTION.Get(instructions, client, i);
                    if (p.fight_ultraBurstFlag)
                        UnityEngine.Debug.Log("[Mega] host: client " + client + " action " + i + " cmd " + (int)BTL_ACTION.GetAction(in p) + " poke " + p.gen_pokeID + " requests a transformation");
                    if (BTL_ACTION.GetAction(in p) != BtlAction.BTL_ACTION_FIGHT || !p.fight_ultraBurstFlag)
                        continue;
                    // (ownership and range first: GetPokeParam indexes its table unchecked, and a link peer sends what it likes)
                    byte pokeID = p.gen_pokeID;
                    var bpp = pokeID < PokeID.NUM && MainModule.PokeIDtoClientID(pokeID) == client ? self.GetPokeParam(pokeID) : null;
                    // (which transformation: GimmickChoice.Write; Terastallization only in a battle on this machine)
                    bool tera = NatDex.TeraCommands.Enabled(main)
                        && GimmickChoice.Read(p.fight_ultraBurstFlag, p.fight_forbidGWaza, p.fight_forceGWaza) == Gimmick.Tera;
                    MegaTable.Row row = default;
                    if (bpp == null || !(tera ? NatDex.TeraCommands.May(main, bpp) && NatDex.TeraCommands.Eligible(main, pokecon, bpp)
                                              : mega && Eligible(bpp, out row) && !GimmickUsed(pokecon, client)))
                    {
                        UnityEngine.Debug.Log("[Mega] request of poke " + pokeID + " (client " + client + ") refused");
                        continue;
                    }
                    if (!tera && !TrainerMay(main, client, in row))
                    {
                        UnityEngine.Debug.Log("[Mega] request of poke " + pokeID + " (client " + client + ") refused: no "
                            + (row.kind == MegaTable.Kind.Ultra ? "Z-Power Ring" : "Key Stone"));
                        PcPlatform.PcTest.Probe("mega_nokeystone");
                        continue;
                    }
                    var action = new PokeAction();
                    var g = default(BTL_ACTION_PARAM);
                    g.g_start_cmd = (byte)BtlAction.BTL_ACTION_G_START;
                    g.g_start_pokeID = pokeID;
                    if (self.setupPokeAction_FromClientInstruction(action, in g, client))
                    {
                        action.actionParam_Fight.forbidGWaza = tera;        // (read back in OnProcessAction; a GStart has no move)
                        container.Add(in action);
                    }
                    else
                        UnityEngine.Debug.Log("[Mega] host: no action made for poke " + pokeID);
                    break;      // one per client per turn
                }
            }
        }

        // ---- host: Section_ProcessActionCore.Execute (entry_skip) ----

        public static bool OnProcessAction(Section_ProcessActionCore self, PokeAction action)
        {
            // Dondozo may have joined after commands were selected.
            if (NatDex.CommanderPair.Hidden(action?.bpp))
            {
                action.fDone = true;
                return true;
            }
            if (Trace && action != null)
                UnityEngine.Debug.Log("[Mega] trace process: category " + action.actionCategory + " poke " + action.bpp?.GetID() + " done " + action.fDone);
            if (action == null || action.actionCategory != PokeActionCategory.GStart)
                return false;
            bool tera = action.actionParam_Fight.forbidGWaza && NatDex.TeraCommands.May(self.m_pMainModule, action.bpp);
            if (!tera && !MegaOptions.On) return false;
            // the method's own first steps: done once (Section_ProcessUnfinishedAction loops until every action is done - without
            // this the GStart action came back for ever and the battle hung, 2026-12-13), nothing for a fainted / absent Pokémon
            if (action.fDone)
                return true;
            action.fDone = true;
            var bpp = action.bpp;
            if (bpp == null || bpp.IsDead() || !self.m_pBattleEnv.GetPosPoke().IsExist(bpp.GetID()))
                return true;
            // only its own trainer's Pokémon: the game's own G path (createPokeAction_G, fight_gFlag) makes a GStart for any
            // pokeID a client names, so a link peer could spend the other side's Mega
            if (action.clientID != MainModule.PokeIDtoClientID(bpp.GetID()))
                return true;
            if (tera)
                NatDex.TeraCommands.Start(self, bpp);
            else
                Run(self, bpp);
            return true;
        }

        static void Run(Section self, BTL_POKEPARAM bpp)
        {
            var pokecon = self.m_pBattleEnv.m_pokecon;
            if (bpp == null || !Eligible(bpp, out var row) || GimmickUsed(pokecon, MainModule.PokeIDtoClientID(bpp.GetID()))
                || !TrainerMay(self.m_pMainModule, MainModule.PokeIDtoClientID(bpp.GetID()), in row))
                return;
            byte id = bpp.GetID();
            var put = self.m_pServerCmdPutter;
            bool ultra = row.kind == MegaTable.Kind.Ultra, rayquaza = row.move != 0;

            // the start line ("... is reacting to <trainer>'s <Key Stone>!"); a Mega's names the Key Stone item, so it waits for the
            // table's keystone row (the Rayquaza and Ultra Burst lines name none)
            if (ultra || rayquaza || MegaTable.KeyStoneItem != 0)
            {
                var start = new StrParam();
                start.Setup(BtlStrType.BTL_STRTYPE_SET, ultra ? STR_ULTRA_START : rayquaza ? STR_RAYQUAZA_START : STR_MEGA_START);
                start.AddArg(id);
                start.AddArg(MegaTable.KeyStoneItem);
                // Ultra Sun's and Z-A's start lines also name the held stone (argument 2); Let's Go's ignore it.
                if (!ultra && !rayquaza) start.AddArg(bpp.GetItem());
                put.Message(in start);
            }

            int oldAbility = bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI);
            var desc = new Section_FromEvent_FormChange.Description();
            desc.pokeID = id;
            desc.formNo = (byte)row.toForm;
            desc.isDontResetFormByOut = true;
            desc.isEnableInCaseOfDead = false;
            desc.isDisplayTokuseiWindow = false;
            desc.isDisplayChangeEffect = true;      // BtlEff 7 (ee008) with the model reload and the message (false would drop those
                                                    // too: a quieter effect is the view's, step 5)
            desc.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, ultra ? STR_ULTRA : rayquaza ? STR_RAYQUAZA : STR_MEGA);
            desc.successMessage.AddArg(id);
            desc.successMessage.AddArg(id);         // (the species tag names this battler's species: BattleStr takes a Pokémon ID)
            var result = new Section_FromEvent_FormChange.Result();
            self.m_pSectionContainer.m_section_FromEvent_FormChange.Execute(result, in desc);
            if (bpp.GetFormNo() != row.toForm)
            {
                UnityEngine.Debug.Log("[Mega] poke " + id + " did not change form");
                return;
            }
            UnityEngine.Debug.Log("[Mega] poke " + id + " species " + row.species + " form " + row.fromForm + " -> " + row.toForm);

            SwapAbility(self, bpp, oldAbility);

            if (row.species == GENGAR && bpp.CheckSick(WazaSick.WAZASICK_TELEKINESIS))
                put.CureSick(bpp, WazaSick.WAZASICK_TELEKINESIS, out _);
            put.SetPermFlag(bpp, GIMMICK_DONE);
            if (row.species == GRENINJA && row.fromForm == 1)     // D10: no Ash form after a Revive
                put.SetPermFlag(bpp, BTL_POKEPARAM.PermFlag.PERMFLAG_KIZUNAHENGE_DONE);
            PcPlatform.PcTest.Probe("mega_evolved");
        }

        /// <summary>The new form's ability: the battle keeps the old one through a form change (BTL_POKEPARAM.ChangeForm resets
        /// stats and weight only), but the source PokemonParam already has the new form, so its ability (the same ability slot in
        /// the new form's row) is set with the game's ChangeTokusei command, between the handler removal and addition, without the
        /// ability banner (and not under Gastro Acid). The new ability's CHANGE_TOKUSEI_AFTER handlers run (Primordial Sea /
        /// Desolate Land start their weather there).</summary>
        static void SwapAbility(Section self, BTL_POKEPARAM bpp, int oldAbility)
        {
            byte id = bpp.GetID();
            var src = bpp.GetSrcData();
            int newAbility = src != null ? (int)src.GetTokuseiNo() : oldAbility;
            if (newAbility == 0 || newAbility == oldAbility || bpp.CheckSick(WazaSick.WAZASICK_IEKI))
                return;
            var ev = self.m_pEventLauncher;
            var put = self.m_pServerCmdPutter;
            ev.Event_ChangeTokuseiBefore(id, (TokuseiNo)oldAbility, (ushort)newAbility);
            put.RemoveTokuseiHandler(id);
            put.ChangeTokusei(id, (TokuseiNo)newAbility);
            put.AddTokuseiHandler(id);
            ev.Event_ChangeTokuseiAfter(id);
            if (Trace)
                UnityEngine.Debug.Log("[Mega] trace ability: poke " + id + " " + oldAbility + " -> " + newAbility + ", weather now "
                    + self.m_pBattleEnv?.m_fieldStatus?.GetWeather());
            var after = new Section_AfterTokuseiChanged_Item.Description();
            after.poke = bpp;
            after.prevTokusei = (TokuseiNo)oldAbility;
            after.nextTokusei = (TokuseiNo)newAbility;
            self.m_pSectionContainer.m_section_AfterTokuseiChanged_Item.Execute(new Section_AfterTokuseiChanged_Item.Result(), in after);
        }

        // ---- Primal Reversion: Item.handler_Aiironotama_Shinka / handler_Beniironotama_Shinka (exit; empty in BDSP) ----

        /// <summary>The orbs' MEMBER_IN_EVO handler, after MEMBER_IN as in Ultra Sun (the Red Orb's handler is on event 0xcb):
        /// entry hazards and every switch-in ability see the base form first. The new ability's CHANGE_TOKUSEI_AFTER handlers
        /// start the Primal weather.</summary>
        public static void OnOrbSwitchIn(in EventFactor.EventHandlerArgs args, byte pokeID)
        {
            if (!MegaOptions.Mega || args == null || Common.GetEventVar(args, EventVar.Label.POKEID) != pokeID)
                return;
            TryPrimal(args.pSectionContainer.m_section_FromEvent_FormChange, Common.GetPokeParam(args, pokeID));
        }

        /// <summary>Ultra Sun's Drought and Drizzle start no weather for a form-0 Groudon or
        /// Kyogre holding its orb: it reverts right after, and its Primal weather replaces it.</summary>
        public static bool SkipOrbWeather(in EventFactor.EventHandlerArgs args, byte pokeID)
        {
            if (!MegaOptions.Mega || args == null)
                return false;
            var bpp = Common.GetPokeParam(args, pokeID);
            return bpp != null && !bpp.HENSIN_Check()
                && MegaTable.FindPrimal(bpp.GetMonsNo(), bpp.GetFormNo(), bpp.GetItem(), out _);
        }

        // Waza.Add's handler lookup: a signature Z-Move's handler from Ultra Sun's move table (Light That Burns the Sky shares
        // Photon Geyser's), every other move's from BDSP's table.
        internal static Dpr.Battle.Logic.Handler.Waza.HandlerGetFunc ZHandlers(WazaNo move) =>
            (MegaOptions.Z ? SignatureHandlers(move) : null) ?? Dpr.Battle.Logic.Handler.Waza.getHandlerGetFunc(move);
        internal static bool HasZHandler(WazaNo move) => SignatureHandlers(move) != null;

        /// <summary>The handler Ultra Sun's move table gives a signature Z-Move, null for one
        /// it gives none (its row's data is its whole effect). Where Ultra Sun points a Z-Move at the same handler as an
        /// ordinary move, this is BDSP's handler for that move; the three with effects of their own are written below for BDSP's engine, to the same effect.</summary>
        static Dpr.Battle.Logic.Handler.Waza.HandlerGetFunc SignatureHandlers(WazaNo move) => (int)move switch
        {
            696 => Dpr.Battle.Logic.Handler.Waza.ADD_Fumituke,      // as Stomp, Body Slam, Dragon Rush, Heavy Slam
            698 => ADD_GuardianOfAlola,
            703 => ADD_GenesisSupernova,
            723 => Dpr.Battle.Logic.Handler.Waza.ADD_PhotonGeyser,  // as Photon Geyser
            724 or 725 => Dpr.Battle.Logic.Handler.Waza.ADD_MeteorDrive, // as Sunsteel Strike, Moongeist Beam
            727 => ADD_SplinteredStormshards,
            728 => Dpr.Battle.Logic.Handler.Waza.ADD_GensiNoTikara, // as Ancient Power (and 702 in both games)
            _ => null
        };

        static EventFactor.EventHandlerTable[] guardianOfAlola, genesisSupernova, splinteredStormshards;

        // Guardian of Alola: at WAZA_DMG_PROC1 (in Ultra Sun as Super Fang's), fixed damage of 3/4 of the
        // target's HP, at least 1.
        static EventFactor.EventHandlerTable[] ADD_GuardianOfAlola() => guardianOfAlola ??= new[] {
            new EventFactor.EventHandlerTable(EventID.WAZA_DMG_PROC1, (in EventFactor.EventHandlerArgs args, byte pokeID) =>
            {
                if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != pokeID) return;
                var target = Common.GetPokeParam(args, (byte)Common.GetEventVar(args, EventVar.Label.POKEID_DEF));
                ushort damage = Dpr.Battle.Logic.Handler.Waza.common_CalcFixDamageByDefenderHp(target, 3, 4);
                Common.RewriteEventVar(args, EventVar.Label.FIX_DAMAGE, damage);
                Common.RewriteEventVar(args, EventVar.Label.FIX_DAMAGE_FLAG, 1);
                PcPlatform.PcTest.Probe("z_guardian");
            }) };

        // Genesis Supernova: at DAMAGEPROC_END_HIT_L1 (in Ultra Sun as Plasma Fists'), unless Sheer Force dropped the added
        // effect, Psychic Terrain starts for 5 turns when it is not already up (BDSP's terrain-move
        // helper does the same).
        static EventFactor.EventHandlerTable[] ADD_GenesisSupernova() => genesisSupernova ??= new[] {
            new EventFactor.EventHandlerTable(EventID.DAMAGEPROC_END_HIT_L1, (in EventFactor.EventHandlerArgs args, byte pokeID) =>
            {
                if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) == pokeID && Common.GetEventVar(args, EventVar.Label.TIKARAZUKU_FLG) != 0) return;
                Dpr.Battle.Logic.Handler.Waza.handler_common_GroundSet(args, pokeID, BtlGround.BTL_GROUND_PHYCHO);
                if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) == pokeID && Common.GetGround(args) == BtlGround.BTL_GROUND_PHYCHO)
                    PcPlatform.PcTest.Probe("z_supernova_terrain");
            }) };

        // Splintered Stormshards: at DAMAGEPROC_END_HIT_L1, ends the terrain when one is up.
        static EventFactor.EventHandlerTable[] ADD_SplinteredStormshards() => splinteredStormshards ??= new[] {
            new EventFactor.EventHandlerTable(EventID.DAMAGEPROC_END_HIT_L1, (in EventFactor.EventHandlerArgs args, byte pokeID) =>
            {
                if (Common.GetEventVar(args, EventVar.Label.POKEID_ATK) != pokeID || !Common.CheckFieldEffect(args, EffectType.EFF_GROUND)) return;
                var desc = new Section_FromEvent_FieldEffect_Remove.Description();
                desc.effect = EffectType.EFF_GROUND;
                if (Common.RemoveFieldEffect(args, desc)) PcPlatform.PcTest.Probe("z_stormshards_terrain");
            }) };

        // Z-Destiny Bond / Z-Grudge: Ultra Sun registers a Z-effect factor of its own BEFORE the move
        // runs, so the redirection holds even when the move then fails (Destiny Bond twice in a row). Its TEMPT_TARGET handler
        // calls the Follow Me helper with priority 4 and cause 3: one above WAZA_2, so it beats Follow Me, Rage
        // Powder and Spotlight. The factor stays (sticky, one per Pokemon); the turn stamp limits it to the Z turn.
        const ushort ZRedirectMark = 0xF910;
        static EventFactor.EventHandlerTable[] zRedirectTable;
        internal static bool AddZRedirect(EventSystem events, byte pokeID)
        {
            var c = events.m_pBattleEnv.GetEventFactorContainer();
            for (var f = c.SeekFactor(EventFactorType.WAZA, pokeID); f != null; f = c.GetNextFactor(f, false))
                if (f.GetSubID() == ZRedirectMark) return true;
            zRedirectTable ??= new[] { new EventFactor.EventHandlerTable(EventID.TEMPT_TARGET, ZRedirect) };
            var factor = events.AddFactor(EventFactorType.WAZA, ZRedirectMark, EventPriority.WAZA, 0, pokeID, zRedirectTable,
                (byte)zRedirectTable.Length);
            if (factor == null) return false;
            factor.SetWorkValue(6, 1);     // Handler.Waza.WORKIDX_STICK: the factor outlives the move
            return true;
        }

        static void ZRedirect(in EventFactor.EventHandlerArgs args,byte pokeID)
        {
            var turn=args.pBattleEnv.GetBattleCounter().Get(BattleCounter.UniqueCounter.BATTLE_TURN_COUNT);
            if (UltraZMove.Redirects(args.pMainModule,pokeID,turn))
            {
                Common.KonoyubiTomare_TemptTarget(args,pokeID,(TemptTargetPriority)4,TemptTargetCause.OTHER);
                PcPlatform.PcTest.Probe("z_redirect");
            }
        }

        // Check the held orb directly so Magic Room and Embargo cannot suppress reversion.
        // Wild holders qualify and this never spends the trainer's gimmick.
        static void TryPrimal(Section self, BTL_POKEPARAM bpp)
        {
            if (bpp == null || bpp.IsDead() || bpp.HENSIN_Check()
                || !MegaTable.FindPrimal(bpp.GetMonsNo(), bpp.GetFormNo(), bpp.GetItem(), out var row))
                return;
            byte pokeID = bpp.GetID();
            int oldAbility = bpp.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI);
            var desc = new Section_FromEvent_FormChange.Description();
            desc.pokeID = pokeID;
            desc.formNo = (byte)row.toForm;
            desc.isDontResetFormByOut = true;
            desc.isEnableInCaseOfDead = false;
            desc.isDisplayTokuseiWindow = false;
            desc.isDisplayChangeEffect = true;
            desc.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, row.species == KYOGRE ? STR_ALPHA : STR_OMEGA);
            desc.successMessage.AddArg(pokeID);
            self.m_pSectionContainer.m_section_FromEvent_FormChange.Execute(new Section_FromEvent_FormChange.Result(), in desc);
            if (bpp.GetFormNo() != row.toForm)
            {
                UnityEngine.Debug.Log("[Mega] poke " + pokeID + " did not revert");
                return;
            }
            UnityEngine.Debug.Log("[Mega] poke " + pokeID + " species " + row.species + " Primal Reversion, form " + row.fromForm + " -> " + row.toForm);
            SwapAbility(self, bpp, oldAbility);
            PcPlatform.PcTest.Probe("primal_reverted");
        }

        // ---- the Primal weathers in the view: BattleWeatherSystem.Request(BtlWeather, onChanged) (entry_skip) ----

        // The view only has six table entries. Clear any ordinary weather
        // through its own API, then draw the separate local field layers.
        public static bool WeatherRequest(Dpr.Battle.View.Systems.BattleWeatherSystem self, BtlWeather weather,
            Action<Dpr.Battle.View.Systems.BtlvWeather, Dpr.Battle.View.Systems.BtlvWeather> onChanged)
        {
            if (self == null) return false;
            int kind = weather switch
            {
                BtlWeather.BTL_WEATHER_STORM => 5,
                BtlWeather.BTL_WEATHER_DAY => 6,
                BtlWeather.BTL_WEATHER_TURBULENCE => 7,
                _ => 0
            };
            PcPlatform.PcPrimalWeather.Set(kind);
            if (kind == 0) return false;
            self.Request(Dpr.Battle.View.Systems.BtlvWeather.BTLV_WEATHER_NONE, onChanged);
            PcPlatform.PcTest.Probe("primal_weather_view");
            return true;
        }

        // ---- trainer AI: BTL_CLIENT.buildActionParamFromAiResult_Fight (exit) ----

        /// <summary>What a trainer asks for beside the move (TrainerGimmicks.Wanted); wild Pokémon never.</summary>
        public static void OnAiFight(BTL_CLIENT client, ref BTL_ACTION_PARAM actionParam, BTL_POKEPARAM actPoke)
        {
            if (Trace)
                UnityEngine.Debug.Log("[Mega] trace ai: on " + MegaOptions.On + " poke " + (actPoke != null ? actPoke.GetMonsNo() + "/" + actPoke.GetFormNo() + " item " + actPoke.GetItem() : "-")
                    + " competitor " + client.m_mainModule?.GetCompetitor() + " can " + (actPoke != null && CanMega(client.m_pBattleEnv?.m_pokecon, actPoke)));
            if (actPoke == null || client.m_pBattleEnv == null)
                return;
            NatDex.RaidRules.PartnerAct(client, ref actionParam, actPoke);
            var main = client.m_mainModule;
            if (main == null || main.GetCompetitor() == BtlCompetitor.BTL_COMPETITOR_WILD
                && !(NatDex.RaidBattle.Partner(main, client.m_myID) && BTL_ACTION.GetAction(in actionParam) == BtlAction.BTL_ACTION_FIGHT))
                return;
            var wanted = TrainerGimmicks.Wanted(client, in actionParam, actPoke);
            if (wanted == Gimmick.None)
                return;
            GimmickChoice.Write(wanted, out bool burst, out bool forbid, out bool force);
            actionParam.fight_ultraBurstFlag = burst;
            actionParam.fight_forbidGWaza = forbid;
            actionParam.fight_forceGWaza = force;
            UnityEngine.Debug.Log("[Mega] trainer's poke " + actPoke.GetID() + " asks for " + wanted);
        }

        // ---- BattleStr.MakeStringSet (entry_skip) ----

        /// <summary>The success lines carry two Pokémon tags (the Pokémon, then its species), so the game's automatic choice took the
        /// two-battler path (mkstr_set_poke2: the second argument read as another battler, variants offset by both sides). They are
        /// one-Pokémon lines with the usual four variants: made as mkstr_set_default makes them. Any other line: the game's own.</summary>
        public static bool MakeStringSet(BattleStr self, int strID, int[] args, out Dpr.Message.MessageTextParseDataModel result)
        {
            result = null;
            if (!MegaOptions.On || self == null || args == null || args.Length < 1)
                return false;
            if (strID == NatDex.CommanderPair.Message)
            {
                var file = self.GetMsgFile(BattleStr.MsgSrcID.SET);
                string suffix = self.get_setStrID((byte)args[0], 0) switch { 1 => "_Y", 2 => "_E", 3 => "_T", _ => "" };
                result = file.GetTextDataModel("BTL_STRID_SET_ShireiTou" + suffix);
                if (result == null || result.IsLabelNull)
                    return true;
                try
                {
                    self.registerWords(file, result, args);
                    result.ApplyFormat();
                }
                finally { file.ClearWordParam(); }
                return true;
            }
            if (strID != STR_MEGA && strID != STR_RAYQUAZA && strID != STR_ULTRA)
                return false;
            result = self.mkstr_set_default(self.GetMsgFile(BattleStr.MsgSrcID.SET), strID, args);
            return true;
        }

        // ---- AI script commands IF_MEGAEVOLVED / IF_CAN_MEGAEVOLVE (exit; 0 in BDSP) ----

        public static long AiIfMegaEvolved(AiScriptCommandHandler handle, long[] args, long value)
        {
            if (!MegaOptions.On || args == null || args.Length < 1)
                return value;
            var bpp = handle.GetBppByAISide((uint)args[0]);
            return bpp != null && MegaTable.IsGimmickForm(bpp.GetMonsNo(), bpp.GetFormNo()) ? 1 : 0;
        }

        public static long AiIfCanMegaEvolve(AiScriptCommandHandler handle, long[] args, long value)
        {
            if (!MegaOptions.On || args == null || args.Length < 1)
                return value;
            var bpp = handle.GetBppByAISide((uint)args[0]);
            return CanMega(handle.m_pBattleEnv.m_pokecon, bpp) ? 1 : 0;
        }

        // ---- Common.CheckUnbreakablePokeItem (exit): a Mega Stone stays with its own species ----

        public static bool Unbreakable(ushort monsno, ushort item, bool value)
        {
            return value || (MegaOptions.Uses(item) && MegaTable.IsBoundItem(monsno, item));
        }
    }
}
#endif
