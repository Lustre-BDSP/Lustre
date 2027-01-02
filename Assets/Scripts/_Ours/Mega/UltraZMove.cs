// PC platform layer: signature Z-Moves and trainer-local use limits.
#if !SWITCH
using System.Runtime.CompilerServices;
using Dpr.Battle.Logic;
using Pml;

namespace Mega
{
    public static class UltraZMove
    {
        public const WazaNo Base = WazaNo.FOTONGEIZAA;
        public const WazaNo Light = WazaNo.TENKOGASUMETUBOUNOHIKARI;
        // Private EffectByPos range, separate from the move's own presentation.
        public const ushort StatusGesture = 19640;
        public const ushort StatusReturn = StatusGesture+18;
        public const ushort CalledAttack = StatusReturn+1;

        // A trainer can Burst and spend Z-Power on a later turn. Neither
        // switching Pokemon nor starting a new selection replenishes it.
        sealed class Uses
        {
            public uint Mask;
            public BTL_POKEPARAM PendingUser;
            public WazaNo PendingMove;
            public readonly System.Collections.Generic.Dictionary<byte,ulong> Redirects=new();
        }
        static readonly ConditionalWeakTable<MainModule, Uses> battles = new();

        // Held crystals use the bag's elemental order, which differs from
        // the battle type order. The duplicate key items never match.
        static bool Matches(int item,int type) => (item,type) switch
        {
            (776,0) or (777,9) or (778,10) or (779,12) or (780,11) or (781,14) => true,
            (782,1) or (783,3) or (784,4) or (785,2) or (786,13) or (787,6) => true,
            (788,5) or (789,7) or (790,15) or (791,16) or (792,8) or (793,17) => true,
            _=>false
        };

        /// <summary>One of Ultra Sun's Z-Moves (its move numbers), a type's or a signature one.</summary>
        internal static bool IsZMove(WazaNo move) => (int)move is >=622 and <=658 or >=695 and <=703 or 719 or >=723 and <=728;

        internal static int GestureType(int item)
        {
            for (int type=0;type<18;type++)
                if (Matches(item,type)) return type;
            return -1;
        }

        /// <summary>The type crystal that makes this damaging move a Z-Move (0: none does), its power and its type.</summary>
        public static int CrystalFor(WazaNo move,out int power,out int type)
        {
            power=ZPower(move).power;
            var data=Pml.WazaData.WazaDataSystem.Get(move);
            type=data.type;
            if (power==0 || data.damageType==0) return 0;
            for (int item=776;item<=793;item++)
                if (Matches(item,type)) return item;
            return 0;
        }

        public static uint Power(WazaNo move,WazaNo original,uint fallback,BTL_POKEPARAM attacker=null)
        {
            if (!MegaOptions.Z || (int)move is <622 or >657) return fallback;
            var source=original;
            var z=ZPower(original);
            // A move called by a status Z-Move: the Z-Move takes its power from the called move.
            if (z.result!=(int)move && attacker!=null && attacker==calledUser) z=ZPower(source=calledBase);
            if (z.result!=(int)move) return fallback;
            PcPlatform.PcTest.Probe("z_power_"+(int)move+"_"+z.power);
            if (MegaTable.ZPower((int)source).power==0) PcPlatform.PcTest.Probe("z_new_power");
            return (uint)z.power;
        }

        /// <summary>The type Z-Move a move turns into and its power: Ultra Sun's row; with the Lustre extension (MegaOptions.NewMoveZ)
        /// also a damaging move Ultra Sun has no row for (one added after it), as its type's Z-Move (622 + 2 x type, + 1 when
        /// special) with the power Ultra Sun's own data gives: the base-power steps for one hit; for multi-hit the group with the
        /// same hits and power per hit when its moves agree, else the step for the power per hit; the variable-power group of its
        /// Gen 7 counterparts. A variable-power move with no agreeing group, a status move or a Max Move: no Z-Move.</summary>
        static (int result,int power) ZPower(WazaNo move)
        {
            var z=MegaTable.ZPower((int)move);
            // 757-774: the Max Moves, never a Pokemon's own move.
            if (z.power!=0 || !MegaOptions.NewMoveZ || (int)move is <=728 or (>=757 and <=774)) return z;
            var data=Pml.WazaData.WazaDataSystem.Get(move);
            if (data.damageType is not (1 or 2) || data.type>=18 || data.basePP==0) return default;
            int power=data.power<=1 ? MegaTable.ZVariable((int)move)
                // Multi-hit: Ultra Sun's matching group, else the step per hit.
                : data.hitCountMax>1 && MegaTable.ZHits(data.power,data.hitCountMin,data.hitCountMax) is int matched and >0 ? matched
                : MegaTable.ZStep(data.power);
            return power==0 ? default : (622+2*data.type+data.damageType-1,power);
        }

        // Ultra Sun applies a status Z-Move's effect for the ORIGINAL move before the called-move event, then
        // turns a damaging called move into its own Z-Move (GetZenryokuWazaNo on the called move, whatever the crystal).
        static BTL_POKEPARAM calledUser;
        static WazaNo calledBase, calledZ;

        /// <summary>Right before the called-move event of every move: a pending status Z spends the Z-Power and applies its
        /// effect and texts here, before "X used Metronome!" (and before the move's own message for any other status move).
        /// True when the move is a status Z-Move.</summary>
        /// <summary>Ultra Sun ends the user's Illusion
        /// before every Z effect, damaging or status. Same commands as BDSP's Section_FromEvent_BreakIllusion.</summary>
        static void BreakIllusion(ServerCommandPutter put,BTL_POKEPARAM user)
        {
            if (!user.IsFakeEnable()) return;
            byte id=user.GetID();
            put.FakeDisable(id);
            put.Act_FakeDisable(id);
            put.Act_ChangeForm(id);
            put.PublishClientInformation_AppeardPokemon(user);
            put.Message_Set((ushort)BTL_STRID_SET.Illusion_Break,id);
            PcPlatform.PcTest.Probe("z_illusion_break");
        }

        public static bool StartStatus(Section_WazaExecStart section,BTL_POKEPARAM user,WazaNo original)
        {
            calledUser=null;
            if (!MegaOptions.Z || !battles.TryGetValue(section.m_pMainModule,out var pending) ||
                pending.PendingUser!=user || pending.PendingMove!=original || Upgrade(user,original)!=original) return false;
            var uses = battles.GetOrCreateValue(section.m_pMainModule);
            uses.Mask |= 1u << MainModule.PokeIDtoClientID(user.GetID());
            uses.PendingUser=null;
            BreakIllusion(section.m_pServerCmdPutter,user);
            // Ultra Sun selects the trainer sequence by the original
            // move's type, even when the move subsequently calls another move.
            int type=Pml.WazaData.WazaDataSystem.Get(original).type;
            if ((uint)type<18) section.m_pServerCmdPutter.EffectByPos(user,(ushort)(StatusGesture+type));
            bool texts=MegaBattle.ZTexts();
            StatusBonus(section,user,MegaTable.ZStatus((int)original),texts);
            // The localized bonus line runs during the aura. Hold the next
            // command until the camera returns, even without imported texts.
            if ((uint)type<18) section.m_pServerCmdPutter.EffectByPos(user,StatusReturn);
            if (texts)
            {
                Say(section.m_pServerCmdPutter,BTL_STRID_SET.ZenryokuPower,user.GetID());
                PcPlatform.PcTest.Probe("z_texts");
            }
            PcPlatform.PcTest.Probe("status_z_used");
            return true;
        }

        /// <summary>The move a status Z-Move called: a damaging one becomes its Z-Move (NULL: keep the called move).</summary>
        public static WazaNo UpgradeCalled(BTL_POKEPARAM user,WazaNo original,WazaNo called)
        {
            if (called==WazaNo.NULL || Pml.WazaData.WazaDataSystem.Get(called).damageType==0) return WazaNo.NULL;
            var z=ZPower(called);
            if (z.power==0) return WazaNo.NULL;
            calledUser=user; calledBase=called; calledZ=(WazaNo)z.result; calledOriginal=original;
            PcPlatform.PcTest.Probe("called_z");
            return calledZ;
        }
        static WazaNo calledOriginal;

        // AuraReqWaza_*: "X will change <move> chosen by Metronome to its Z-Move!". Nature Power's own handler already says
        // which move it turned into, so it keeps that line alone.
        static int CalledText(WazaNo original) => original switch
        {
            WazaNo.YUBIWOHURU => BTL_STRID_SET.AuraReqWaza_Yubiwohuru,
            WazaNo.OUMUGAESI => BTL_STRID_SET.AuraReqWaza_Oumugaesi,
            WazaNo.NEKONOTE => BTL_STRID_SET.AuraReqWaza_Nekonote,
            WazaNo.SAKIDORI => BTL_STRID_SET.AuraReqWaza_Sakidori,
            WazaNo.NEGOTO => BTL_STRID_SET.AuraReqWaza_Negoto,
            WazaNo.MANEKKO => BTL_STRID_SET.AuraReqWaza_Manekko,
            _ => 0
        };

        static WazaNo Upgrade(BTL_POKEPARAM user, WazaNo original)
        {
            if (user.GetItem() is >=776 and <=793)
            {
                var z=ZPower(original);
                var basis=Pml.WazaData.WazaDataSystem.Get(original);
                if (basis.damageType==0 && basis.basePP>0 && Matches(user.GetItem(),basis.type))
                {
                    if (MegaTable.IsZStatus((int)original)) return original;
                }
                if (z.power==0) return WazaNo.NULL;
                var result=Pml.WazaData.WazaDataSystem.Get((WazaNo)z.result);
                if (!Matches(user.GetItem(),basis.type) || result.type!=basis.type ||
                    result.damageType!=basis.damageType || result.damageType==0 || result.basePP==0)
                    return WazaNo.NULL;
                return (WazaNo)z.result;
            }
            // Keep the original USUM installation format working.
            if (user.GetHenshinMonsNo()==800 && user.GetFormNo()==3 && user.GetItem()==923 && original==Base &&
                (MegaTable.FindGimmick(800,1,user.GetItem(),null,out var burst) ||
                 MegaTable.FindGimmick(800,2,user.GetItem(),null,out burst)) &&
                burst.kind==MegaTable.Kind.Ultra && burst.toForm==3) return Light;

            // The Z source uses the copied species when transformed.
            foreach (var row in MegaTable.Rows)
            {
                if (row.kind!=MegaTable.Kind.Signature || row.species!=user.GetHenshinMonsNo() ||
                    row.fromForm!=user.GetFormNo() || row.item!=user.GetItem() || row.move!=(int)original) continue;
                // Every signature Z-Move of the personal rows. Its effect is its row's data (Stoked Sparksurfer's paralysis,
                // 10,000,000 Volt Thunderbolt's critical rank, Clangorous Soulblaze's stat boost and targets, Extreme
                // Evoboost's +2 to all five stats) plus the handler Ultra Sun's move table gives it (MegaBattle.ZHandlers):
                // a fixed-damage one (power 1, Guardian of Alola) needs that handler, a status one a stat change in its row.
                var attack=(WazaNo)row.result;
                var data=Pml.WazaData.WazaDataSystem.Get(attack);
                if (data.basePP>0 && (data.damageType!=0 ? data.power>1 || MegaBattle.HasZHandler(attack) : data.rankEffType1!=0))
                    return attack;
            }
            return WazaNo.NULL;
        }

        public static bool Available(MainModule main, BTL_POKEPARAM user, WazaNo selected=WazaNo.NULL)
        {
            // Ultra Sun refuses a transformed Pokemon only when the
            // form it copied is a Mega, Primal or Ultra Burst form
            // (its form tests are false unless transformed).
            if (!MegaOptions.Z || main==null || user==null || user.IsDead()
                || user.HENSIN_Check() && MegaTable.IsGimmickForm(user.GetHenshinMonsNo(),user.GetFormNo(),true)
                || !MegaOptions.MultiGimmick && NatDex.TeraCommands.IsTerastallized(user)
                || !MegaTable.IsCrystal(user.GetItem())) return false;
            byte client=MainModule.PokeIDtoClientID(user.GetID());
            if (client>=32 || (battles.TryGetValue(main,out var uses) && (uses.Mask & (1u<<client))!=0)
                || !MegaBattle.TrainerMayZ(main,client)) return false;
            for (byte slot=0;slot<user.WAZA_GetCount();slot++)
            {
                var move=user.WAZA_GetID(slot);
                if (move==WazaNo.NULL || (selected!=WazaNo.NULL && selected!=move) || user.WAZA_GetPP(slot)==0) continue;
                if (Upgrade(user,move)!=WazaNo.NULL) return true;
            }
            return false;
        }

        // Force and forbid together are unused by the regular command path.
        // Forbid keeps the G conversion disabled even for a refused request.
        public static WazaNo Resolve(PokeAction action, Section_WazaExecStart section)
        {
            var original = PokeAction.GetWazaID(action);
            var request = action.actionParam_Fight;
            if (battles.TryGetValue(section.m_pMainModule,out var previous)) previous.PendingUser=null;
            if (original == WazaNo.NULL || !request.forbidGWaza || !request.forceGWaza ||
                action.bpp == null || MainModule.PokeIDtoClientID(action.bpp.GetID()) != action.clientID ||
                !Available(section.m_pMainModule, action.bpp,original)) return original;
            // Keep the original slot on the action for PP and Pressure.
            var upgraded=Upgrade(action.bpp,original);
            if (upgraded==original)
            {
                // The action keeps the base ID. Only a confirmed Z request
                // may apply the bonus when execution reaches the announcement.
                var uses=battles.GetOrCreateValue(section.m_pMainModule);
                uses.PendingUser=action.bpp;
                uses.PendingMove=original;
            }
            return upgraded;
        }

        internal static bool Redirects(MainModule battle,byte user,ulong turn) =>
            battles.TryGetValue(battle,out var uses) && uses.Redirects.TryGetValue(user,out var stamp) && stamp==turn;

        // Ultra Sun registers effect 5 on a position. BDSP's
        // position array ends before 5, so use a server-only event factor.
        // Only the ordinary view and recovery commands reach the clients.
        const ushort ZHealingMark=0xF911;
        static EventFactor.EventHandlerTable[] healingTable;
        static bool AddHealing(EventSystem events,BtlPokePos slot)
        {
            if (slot==BtlPokePos.POS_NULL ||
                Dpr.Battle.Logic.Handler.Pos.IsRegistered(events,(BtlPosEffect)ZHealingMark,slot)) return false;
            healingTable??=new[] {
                new EventFactor.EventHandlerTable(EventID.MEMBER_IN,ReceiveHealing),
                new EventFactor.EventHandlerTable(EventID.AFTER_MOVE,ReceiveHealing),
                new EventFactor.EventHandlerTable(EventID.TURN_END,ExpireHealing)
            };
            return events.AddFactor(EventFactorType.POS,ZHealingMark,EventPriority.POS,0,
                (byte)slot,healingTable,(byte)healingTable.Length)!=null;
        }

        static void ExpireHealing(in EventFactor.EventHandlerArgs args,byte slot)=>Common.RemoveFactor(args);

        // Ultra Sun heals HP only, with its own animation and
        // message. Moving into the slot also counts. Consume even at full HP.
        static void ReceiveHealing(in EventFactor.EventHandlerArgs args,byte slot)
        {
            byte id=(byte)Common.GetEventVar(args,EventVar.Label.POKEID);
            if (Common.PokeIDtoPokePos(args,id)!=(BtlPokePos)slot) return;
            Common.RemoveFactor(args);
            var entrant=Common.GetPokeParam(args,id);
            if (entrant.IsHPFull() || entrant.IsDead()) return;
            var view=new Section_FromEvent_AddViewEffect.Description {
                effectNo=(ushort)BtlEff.BTLEFF_IYASINONEGAI_KAIHUKU,
                pos_from=(BtlPokePos)slot, pos_to=BtlPokePos.POS_NULL
            };
            if (MegaBattle.ZTexts())
            {
                view.afterMessage.Setup(BtlStrType.BTL_STRTYPE_SET,BTL_STRID_SET.AuraEffect_FriendHPRecover_Receive);
                view.afterMessage.AddArg(id);
            }
            Common.AddViewEffect(args,view);
            Common.RecoverHP(args,new Section_RecoverHP.Description {
                userPokeID=id,targetPokeID=id,
                recoverHP=(ushort)(entrant.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP)-entrant.GetValue(BTL_POKEPARAM.ValueID.BPP_HP))
            });
        }

        // skipHealBlock: the Z heal itself (Ultra Sun's skips the Heal Block
        // check). The Z-Memento replacement heal keeps the ordinary checks.
        internal static bool RestoreHP(Section section,BTL_POKEPARAM user,bool skipHealBlock=false)
        {
            var desc=new Section_RecoverHP.Description {
                userPokeID=user.GetID(), targetPokeID=user.GetID(),
                recoverHP=(ushort)user.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP),
                isDisplayRecoverEffect=true, isSkipFailCheckSP=skipHealBlock
            };
            var result=new Section_RecoverHP.Result();
            section.m_pSectionContainer.GetSection_RecoverHP().Execute(result,in desc);
            return result.isRecovered;
        }

        // A SET message with the user first, so BattleStr picks the _Y/_E/_T variant.
        static void Say(ServerCommandPutter put,int strID,params int[] args)=>put.Message_SetEx((ushort)strID,(uint)args.Length,args);

        // Ultra Sun: the effect changes the user and names ONE message, AuraEffect_None when
        // nothing changed, then shows it with the Z aura and adds ZenryokuPower. The rank
        // change has no stat animation and no standard message. Data prepared before the
        // Z texts were imported keeps the standard messages and animation (MegaBattle.ZTexts).
        static void StatusBonus(Section_WazaExecStart section,BTL_POKEPARAM user,int effect,bool texts)
        {
            var put=section.m_pServerCmdPutter;
            byte id=user.GetID();
            int message=BTL_STRID_SET.AuraEffect_None;
            int[] args={id};
            // No rank-change events either, so no Contrary, Simple, Mirror Armor or reactions to a stat change. A stat
            // already at +6 is left as it is.
            bool Raise(int stat,int amount)
            {
                if (!user.IsRankEffectValid((BTL_POKEPARAM.ValueID)stat,amount)) return false;
                put.RankEffect(user,(Pml.WazaData.WazaRankEffect)stat,amount,0,!texts,
                    texts ? RankEffectViewType.DISABLE : RankEffectViewType.ENABLE);
                return true;
            }
            // Curse heals Ghost users and raises Attack for other types.
            if (effect==30) effect=user.IsMatchType(7) ? 27 : 1;
            if (effect is >=1 and <=21)
            {
                int stat=1+(effect-1)/3, amount=1+(effect-1)%3;
                if (Raise(stat,amount)) { message=BTL_STRID_SET.AuraEffect_Rankup_ATK; args=new[]{id,stat,amount}; }
            }
            else if (effect is >=22 and <=24)
            {
                // Five stats by +1, +2 or +3 (Ultra Sun's MULTI5 loop over stats 1-5), one message for all of them.
                int amount=effect-21;
                bool any=false;
                for (int stat=1;stat<=5;stat++) any|=Raise(stat,amount);
                if (any) { message=BTL_STRID_SET.AuraEffect_Rankup_Multi5; args=new[]{id,amount}; }
            }
            // Effect 25 sets Focus Energy's flag (contflag 9) and does nothing when it is already set; effect 26 raises every
            // lowered stat to neutral. Both go through server commands, so the client copy, the AI and a link partner see them.
            else if (effect==25)
            {
                if (!user.CONTFLAG_Get(ContFlag.CONTFLG_KIAIDAME))
                {
                    put.SetContFlag(user,ContFlag.CONTFLG_KIAIDAME);
                    message=BTL_STRID_SET.AuraEffect_Rankup_Critical;
                    if (!texts) put.Message_Set(user,(ushort)BTL_STRID_SET.KiaiDame);
                }
            }
            else if (effect==26)
            {
                if (user.IsRankEffectDowned()) { put.RecoverRank(id); message=BTL_STRID_SET.AuraEffect_RankRecover; }
            }
            else if (effect==27)
            {
                if (RestoreHP(section,user,skipHealBlock:true)) message=BTL_STRID_SET.AuraEffect_HPRecover;
            }
            else if (effect is 28 or 29)
            {
                var main=section.m_pMainModule;
                if (effect==29)
                {
                    // Ultra Sun: a failed factor registration still spends Z-Power,
                    // but gets the ordinary AuraEffect_None message and no redirection.
                    if (MegaBattle.AddZRedirect(section.m_pEventSystem,id))
                    {
                        var turn=section.m_pBattleEnv.GetBattleCounter().Get(BattleCounter.UniqueCounter.BATTLE_TURN_COUNT);
                        battles.GetOrCreateValue(main).Redirects[id]=turn;
                        message=BTL_STRID_SET.AuraEffect_Konoyubitomare;
                    }
                }
                else
                {
                    var slot=main.PokeIDtoPokePos(section.m_pBattleEnv.GetPokeCon(),id);
                    if (AddHealing(section.m_pEventSystem,slot))
                        message=BTL_STRID_SET.AuraEffect_FriendHPRecover;
                }
            }
            if (texts) Say(put,message,args);
        }

        public static void Announce(Section_WazaExecStart section, BTL_POKEPARAM user, WazaNo original, WazaNo move)
        {
            if (MegaOptions.Z && user==calledUser && move==calledZ && original==calledOriginal)
            {
                int text=CalledText(original);
                if (text!=0 && MegaBattle.ZTexts()) Say(section.m_pServerCmdPutter,text,user.GetID(),(int)calledBase);
                if ((int)move is >=622 and <=657)
                    section.m_pServerCmdPutter.EffectByPos(user,(ushort)(CalledAttack+(int)move-622));
                return;
            }
            if (!MegaOptions.Z || move==WazaNo.NULL || Upgrade(user,original)!=move) return;
            // A status Z-Move was resolved at StartStatus (before the called-move event), as Ultra Sun does.
            if (original==move) return;
            // This point is reached after the inability-to-act checks, before
            // target-side failure checks. An immobilized user retains the use.
            var uses = battles.GetOrCreateValue(section.m_pMainModule);
            uses.Mask |= 1u << MainModule.PokeIDtoClientID(user.GetID());
            uses.PendingUser=null;
            BreakIllusion(section.m_pServerCmdPutter,user);
            // A damaging Z-Move has no Z effect: "surrounded itself with its Z-Power!" (Ultra Sun's fallback message).
            if (MegaBattle.ZTexts())
            {
                Say(section.m_pServerCmdPutter,BTL_STRID_SET.AuraEffect_None,user.GetID());
                Say(section.m_pServerCmdPutter,BTL_STRID_SET.ZenryokuPower,user.GetID());
                PcPlatform.PcTest.Probe("z_texts");
            }
            PcPlatform.PcTest.Probe(move==Light ? "ultra_z_used" : (int)move is >=622 and <=657 ? "type_z_used" : "signature_z_used");
            if (MegaBattle.Trace) UnityEngine.Debug.Log("[Mega] Z-Power spent, move " + move + ", base move " + original);
        }
    }
}
#endif
