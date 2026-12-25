// Authored server doubles for the real table loader and Z-Move command path.
using System;
using System.IO;
using Dpr.Battle.Logic;
using Mega;
using Pml;

namespace PcPlatform
{
    public static partial class PcMods
    {
        internal static string Path;
        public static string ModFilePath(string name) => Path;
    }
    public static class PcTest { public static void Probe(string name) {} }
}
namespace Pml
{
    public enum WazaNo { NULL, FOTONGEIZAA, TENKOGASUMETUBOUNOHIKARI, YUBIWOHURU=118, OUMUGAESI=119, NEGOTO=214, NEKONOTE=274, SAKIDORI=382, MANEKKO=383 }
    namespace WazaData
    {
        public enum WazaRankEffect { NONE }
        public static class WazaDataSystem
        {
            public static (int power,int damageType,int basePP,int type,int hitCountMin,int hitCountMax,int rankEffType1) Get(WazaNo id) => (int)id switch
            {
                40 or 41 or 42 => (0,0,1,0,0,0,0),
                174 or 288 => (0,0,5,7,0,0,0),
                702 => (0,0,1,0,0,0,8),
                698 or 703 => (1,2,1,17,0,0,0),
                >=622 and <=657 => (1,(int)id%2==0 ? 1 : 2,1,((int)id-622)/2,0,0,0),
                // Later moves with no Ultra Sun row (NewMoves): one-hit special Electric, 2-5 hits (a group), 2 hits (no group), variable power
                // with and without a group, a status move, a Max Move.
                879 => (100,2,5,12,0,0,0),
                799 => (25,1,20,15,2,5,0),
                751 => (50,1,10,15,2,2,0),
                912 => (1,1,10,8,0,0,0),
                900 => (1,1,10,0,0,0,0),
                901 => (0,0,10,0,0,0,0),
                760 => (10,1,10,0,0,0,0),
                _ => (100,1,1,0,0,0,0)
            };
        }
    }
}
public static class BTL_STRID_SET { public const int KiaiDame=1410, ZenryokuPower=1688, AuraEffect_None=1692,
    AuraEffect_Rankup_Critical=1696, AuraEffect_Rankup_ATK=1700, AuraEffect_Rankup_Multi5=1784, AuraEffect_RankRecover=1796,
    AuraEffect_HPRecover=1800, AuraEffect_FriendHPRecover=1804, AuraEffect_FriendHPRecover_Receive=1808, AuraEffect_Konoyubitomare=1812,
    AuraReqWaza_Yubiwohuru=1816, AuraReqWaza_Oumugaesi=1820, AuraReqWaza_Nekonote=1828, AuraReqWaza_Sakidori=1832,
    AuraReqWaza_Negoto=1836, AuraReqWaza_Manekko=1840, Illusion_Break=646; }
namespace Dpr.Battle.Logic
{
    public static class ItemData { public static bool HaveItem(ushort item) => true; }
    public class MainModule
    {
        public static byte PokeIDtoClientID(byte id)=>id;
        public BtlPokePos PokeIDtoPokePos(object party,byte id)=>(BtlPokePos)id;
    }
    public class BattleCounter
    {
        public enum UniqueCounter { BATTLE_TURN_COUNT }
        public ulong Get(UniqueCounter key)=>12;
    }
    public class BattleEnv
    {
        public BattleCounter GetBattleCounter()=>new();
        public object GetPokeCon()=>null;
    }
    public class Section_WazaExecStart : Section {}
    public class Section { public BattleEnv m_pBattleEnv=new(); public MainModule m_pMainModule=new(); public SectionContainer m_pSectionContainer=new();
        public ServerCommandPutter m_pServerCmdPutter=new(); public EventSystem m_pEventSystem=new(); }
    public enum BtlPokePos { POS_NULL=4 }
    public enum BtlPosEffect { }
    public enum EventFactorType { POS }
    public enum EventPriority { POS }
    public enum EventID { MEMBER_IN,AFTER_MOVE,TURN_END }
    public enum BtlEff { BTLEFF_IYASINONEGAI_KAIHUKU=80 }
    public enum BtlStrType { BTL_STRTYPE_SET }
    public class EventVar { public enum Label { POKEID } }
    public class EventFactor
    {
        public class EventHandlerArgs { public EventSystem system; public BTL_POKEPARAM entrant; public BtlPokePos slot; }
        public delegate void Run(in EventHandlerArgs args,byte slot);
        public class EventHandlerTable
        {
            public readonly EventID id;
            public readonly Run run;
            public EventHandlerTable(EventID id,Run run){this.id=id;this.run=run;}
        }
    }
    public class EventSystem
    {
        public bool acceptsFactor=true;
        public string trace="";
        public EventFactor.EventHandlerTable[] handlers;
        public byte position;
        public EventFactor AddFactor(EventFactorType kind,ushort mark,EventPriority priority,uint sub,byte slot,
            EventFactor.EventHandlerTable[] table,byte count)
        {
            if (!acceptsFactor) return null;
            handlers=table;
            position=slot;
            return new EventFactor();
        }
        public void Fire(EventID id,byte slot,BTL_POKEPARAM entrant)
        {
            if (handlers==null) return;
            var args=new EventFactor.EventHandlerArgs { system=this,slot=(BtlPokePos)slot,entrant=entrant };
            foreach (var h in handlers) if (h.id==id) h.run(args,position);
        }
    }
    namespace Handler
    {
        public static class Pos
        {
            public static bool IsRegistered(EventSystem events,BtlPosEffect mark,BtlPokePos slot)=>
                events.handlers!=null && events.position==(byte)slot;
        }
    }
    public class Section_FromEvent_AddViewEffect
    {
        public class Description
        {
            public ushort effectNo;
            public BtlPokePos pos_from,pos_to;
            public Message afterMessage=new();
        }
        public class Message
        {
            public ushort id;
            public byte arg;
            public void Setup(BtlStrType type,ushort value)=>id=value;
            public void AddArg(byte poke)=>arg=poke;
        }
    }
    public static class Common
    {
        public static void RemoveFactor(EventFactor.EventHandlerArgs args)=>args.system.handlers=null;
        public static byte GetEventVar(EventFactor.EventHandlerArgs args,EventVar.Label label)=>args.entrant.GetID();
        public static BtlPokePos PokeIDtoPokePos(EventFactor.EventHandlerArgs args,byte id)=>args.slot;
        public static BTL_POKEPARAM GetPokeParam(EventFactor.EventHandlerArgs args,byte id)=>args.entrant;
        public static void AddViewEffect(EventFactor.EventHandlerArgs args,Section_FromEvent_AddViewEffect.Description view)=>
            args.system.trace+=$"{view.effectNo}:{(byte)view.pos_from}:{view.afterMessage.id}:{view.afterMessage.arg};";
        public static void RecoverHP(EventFactor.EventHandlerArgs args,Section_RecoverHP.Description hp)=>
            args.system.trace+=$"{hp.targetPokeID}+{hp.recoverHP};";
    }
    public enum ContFlag { CONTFLG_KIAIDAME=9 }
    // Z boosts change the rank directly (no Section_RankEffect events): the putter records them.
    public class ServerCommandPutter
    {
        public readonly System.Collections.Generic.List<ushort> effects=new();
        public readonly System.Collections.Generic.List<int> presentation=new();
        public void EffectByPos(BTL_POKEPARAM user,ushort effect)
        {
            effects.Add(effect);
            presentation.Add(effect);
        }
        public int[] stages=new int[8];
        public void RankEffect(BTL_POKEPARAM target,Pml.WazaData.WazaRankEffect effect,int volume,ushort item,bool std,RankEffectViewType view)=>
            stages[(int)effect]+=volume;
        public void SetContFlag(BTL_POKEPARAM poke,ContFlag flag)=>poke.focus=true;
        public void Message_Set(BTL_POKEPARAM poke,ushort id) {}
        public System.Collections.Generic.List<int> messages=new();
        public void Message_SetEx(ushort id,uint count,int[] args)
        {
            messages.Add(id);
            presentation.Add(id);
        }
        public bool RecoverRank(byte id)=>true;
        public void Message_Set(ushort id,int arg)=>messages.Add(id);
        public void FakeDisable(byte id) {}
        public void Act_FakeDisable(byte id) {}
        public void Act_ChangeForm(byte id) {}
        public void PublishClientInformation_AppeardPokemon(in BTL_POKEPARAM poke) {}
    }
    public enum RankEffectViewType { ENABLE, DISABLE }
    public class SectionContainer
    {
        public Section_RankEffect rank=new();
        public Section_RankEffect GetSection_RankEffect()=>rank;
        public readonly Section_RecoverHP recovery=new();
        public Section_RecoverHP GetSection_RecoverHP()=>recovery;
    }
    public class Section_RankEffect
    {
        public class Description
        {
            public byte atkPokeID;
            public BTL_POKEPARAM pTarget;
            public int volume;
            public bool bMigawariThrew,fStdMsg;
            public Pml.WazaData.WazaRankEffect effect;
            public RankEffectViewType effectViewType;
        }
        public class Result {}
        public int[] stages=new int[8];
        public void Execute(Result result,in Description d)=>stages[(int)d.effect]+=d.volume;
    }
    public class Section_RecoverHP
    {
        public class Description { public byte userPokeID,targetPokeID; public ushort recoverHP; public bool isDisplayRecoverEffect,isSkipFailCheckSP; }
        public class Result { public bool isRecovered; }
        public Description requested;
        public void Execute(Result result,in Description d) { requested=d; result.isRecovered=true; }
    }
    public class BTL_POKEPARAM
    {
        public enum ValueID { BPP_MAX_HP, BPP_HP=13 }
        public int hp=100;
        public bool IsHPFull()=>hp==100;
        public int GetValue(ValueID id)=>id==ValueID.BPP_HP ? hp : 100;
        public bool ghost;
        public bool IsMatchType(byte type)=>ghost && type==7;
        public bool focus;
        public bool CONTFLAG_Get(ContFlag flag)=>focus;
        public bool IsRankEffectValid(ValueID stat,int volume)=>true;
        public bool IsRankEffectDowned()=>false;
        public int species=42,form=1,item=794;
        public bool tera;
        public byte client,pp=1;
        public WazaNo move=(WazaNo)27;
        public bool IsDead()=>false;
        public bool HENSIN_Check()=>false;
        public bool IsFakeEnable()=>false;
        public int GetMonsNo()=>species;
        public int GetHenshinMonsNo()=>species;
        public int GetFormNo()=>form;
        public int GetItem()=>item;
        public byte GetID()=>client;
        public byte WAZA_GetCount()=>1;
        public WazaNo WAZA_GetID(byte slot)=>move;
        public byte WAZA_GetPP(byte slot)=>pp;
    }
    public class PokeAction
    {
        public (bool forbidGWaza,bool forceGWaza) actionParam_Fight=(true,true);
        public BTL_POKEPARAM bpp=new();
        public byte clientID;
        public static WazaNo GetWazaID(PokeAction action)=>action.bpp.move;
    }
}
namespace NatDex
{
    public static class TeraCommands { public static bool IsTerastallized(Dpr.Battle.Logic.BTL_POKEPARAM user)=>user.tera; }
}
namespace Mega
{
    public static class MegaOptions { public static bool On=true, NewMoveZ, MultiGimmick; }
    public static class MegaBattle
    {
        public static bool Trace=false;
        public static bool ZTexts()=>true;
        public static bool AddZRedirect(EventSystem events,byte pokeID)=>events.acceptsFactor;
        public static bool TrainerMayMega(MainModule main,byte client)=>true;
        public static bool Ring=true;
        public static bool TrainerMayZ(MainModule main,byte client)=>Ring;
        public static bool HasZHandler(Pml.WazaNo move)=>(int)move==698;
    }
}
internal static class ZMoveChecks
{
    internal static void Run()
    {
        string path=Path.GetTempFileName();
        try
        {
            File.WriteAllText(path,"zpower\t0\t0\t0\t0\t27\t622\t125\n"+
                "zstatus\t0\t0\t0\t0\t40\t4\n"+
                "zstatus\t0\t0\t0\t0\t41\t28\n"+
                "zstatus\t0\t0\t0\t0\t42\t29\n"+
                "zstatus\t0\t0\t0\t0\t174\t30\n"+
                "zstatus\t0\t0\t0\t0\t288\t29\n"+
                "signature\t42\t1\t0\t794\t27\t695\n"+
                "signature\t43\t0\t0\t795\t28\t696\n"+
                "signature\t785\t0\t0\t801\t717\t698\n"+
                "signature\t151\t0\t0\t806\t94\t703\n"+
                "signature\t133\t0\t0\t805\t387\t702\n"+
                "mega\t384\t0\t1\t0\t620\n"+
                "zring\t0\t0\t0\t933\t0\n"+
                "crystal\t0\t0\t0\t776\t0\n"+
                "crystal\t0\t0\t0\t794\t0\n"+
                "later\t1\t2\t3\t4\t5\n"+
                "ultra\t800\t1\t3\t923\t0\n");
            PcPlatform.PcMods.Path=path;
            if (MegaTable.ZRingItem!=933 || string.Join(",",MegaTable.Crystals())!="776,794")
                throw new Exception("The Z-Power Ring and the Z-Crystals of the table");
            if (MegaTable.Rows.Count!=9 || MegaTable.FindGimmick(42,1,794,_=>true,out _) ||
                MegaTable.IsGimmickForm(42,0) || !MegaTable.IsBoundItem(42,776) ||
                MegaTable.IsBoundItem(42,807) || MegaTable.FindGimmick(384,0,794,_=>true,out _) ||
                !MegaTable.FindGimmick(384,0,0,_=>true,out _))
                throw new Exception("Crystal and transformation eligibility must stay separate");
            var status=new Section_WazaExecStart();
            var request=new PokeAction();
            var owner=request.bpp;
            owner.item=776;
            owner.move=(WazaNo)40;
            var stages=status.m_pServerCmdPutter.stages;
            // A status Z resolves at the called-move event (StartStatus), before the move's message (Announce).
            void ExecuteStatus()
            {
                var move=UltraZMove.Resolve(request,status);
                UltraZMove.StartStatus(status,owner,owner.move);
                UltraZMove.Announce(status,owner,owner.move,move);
            }
            UltraZMove.Resolve(request,status);
            request.actionParam_Fight=(false,false);
            ExecuteStatus();
            if (stages[2]!=0 || !UltraZMove.Available(status.m_pMainModule,owner))
                throw new Exception("Cancelled status request carried into ordinary move");
            request.actionParam_Fight=(true,true);
            ExecuteStatus();
            ExecuteStatus();
            if (stages[2]!=1 || UltraZMove.Available(status.m_pMainModule,owner))
                throw new Exception("Status bonus must apply exactly once");
            if (string.Join(",",status.m_pServerCmdPutter.messages)!="1700,1688")
                throw new Exception("A status Z shows its AuraEffect line, then ZenryokuPower, once");
            if (string.Join(",",status.m_pServerCmdPutter.presentation)!=$"{UltraZMove.StatusGesture},1700,{UltraZMove.StatusReturn},1688")
                throw new Exception("The bonus text belongs inside the status gesture and only the next line waits for return");
            status=new Section_WazaExecStart();
            UltraZMove.Resolve(request,status);
            UltraZMove.StartStatus(status,owner,owner.move);
            var copied=UltraZMove.UpgradeCalled(owner,owner.move,(WazaNo)27);
            UltraZMove.Announce(status,owner,owner.move,copied);
            if ((int)copied!=622 || string.Join(",",status.m_pServerCmdPutter.effects)!=
                $"{UltraZMove.StatusGesture},{UltraZMove.StatusReturn},{UltraZMove.CalledAttack}")
                throw new Exception("A called attack needs one status gesture and one attack-only marker");
            status=new Section_WazaExecStart();
            owner.move=(WazaNo)41;
            ExecuteStatus();
            var entrant=new BTL_POKEPARAM {client=2,hp=36};
            foreach (var trigger in new[]{EventID.MEMBER_IN,EventID.AFTER_MOVE})
            {
                var events=status.m_pEventSystem;
                events.Fire(trigger,1,entrant);
                if (events.trace!="" || events.handlers==null)
                    throw new Exception("Z healing must wait for the correct position");
                events.Fire(trigger,0,entrant);
                events.Fire(trigger,0,entrant);
                if (events.trace!="80:0:1808:2;2+64;" || events.handlers!=null)
                    throw new Exception("Z healing must queue the view and message before the missing HP, once");
                status=new Section_WazaExecStart();
                ExecuteStatus();
            }
            var full=status.m_pEventSystem;
            full.Fire(EventID.MEMBER_IN,0,new BTL_POKEPARAM {client=3});
            full.Fire(EventID.AFTER_MOVE,0,entrant);
            if (full.trace!="" || full.handlers!=null)
                throw new Exception("Full HP still consumes the position effect");
            status=new Section_WazaExecStart();
            ExecuteStatus();
            var expired=status.m_pEventSystem;
            expired.Fire(EventID.TURN_END,0,null);
            expired.Fire(EventID.MEMBER_IN,0,entrant);
            if (expired.trace!="" || expired.handlers!=null)
                throw new Exception("A failed switch cannot heal a later turn");
            status=new Section_WazaExecStart();
            status.m_pEventSystem.acceptsFactor=false;
            ExecuteStatus();
            if (string.Join(",",status.m_pServerCmdPutter.messages)!="1692,1688" ||
                UltraZMove.Available(status.m_pMainModule,owner))
                throw new Exception("Refused position effect must spend Z-Power without announcing a heal");
            status=new Section_WazaExecStart();
            owner.move=(WazaNo)42;
            ExecuteStatus();
            var main=status.m_pMainModule;
            if (!UltraZMove.Redirects(main,0,12) || UltraZMove.Redirects(main,0,13) ||
                UltraZMove.Redirects(main,1,12) || string.Join(",",status.m_pServerCmdPutter.messages)!="1812,1688")
                throw new Exception("Z attention escaped its turn or owner");
            status=new Section_WazaExecStart();
            status.m_pEventSystem.acceptsFactor=false;
            ExecuteStatus();
            main=status.m_pMainModule;
            if (UltraZMove.Redirects(main,0,12) || UltraZMove.Available(main,owner) ||
                string.Join(",",status.m_pServerCmdPutter.messages)!="1692,1688")
                throw new Exception("Failed Z attention registration must spend Z-Power without redirecting or announcing success");
            owner.item=789;
            owner.move=(WazaNo)174;
            owner.hp=40;
            foreach (bool ghost in new[]{false,true})
            {
                status=new Section_WazaExecStart();
                owner.ghost=ghost;
                ExecuteStatus();
                var commands=status.m_pServerCmdPutter;
                var recovery=status.m_pSectionContainer.recovery.requested;
                if (commands.effects.Count!=2 || commands.effects[0]!=UltraZMove.StatusGesture+7 ||
                    commands.effects[1]!=UltraZMove.StatusReturn ||
                    commands.stages[1]!=(ghost ? 0 : 1) || (recovery!=null)!=ghost ||
                    ghost && (!recovery.isSkipFailCheckSP || recovery.recoverHP!=100 ||
                        recovery.targetPokeID!=owner.GetID() || !commands.messages.Contains(BTL_STRID_SET.AuraEffect_HPRecover)))
                    throw new Exception("Z-Curse must heal Ghost users and boost Attack for other users");
            }
            status=new Section_WazaExecStart();
            owner.move=(WazaNo)288;
            ExecuteStatus();
            if (!UltraZMove.Redirects(status.m_pMainModule,owner.GetID(),12) ||
                UltraZMove.Redirects(status.m_pMainModule,owner.GetID(),13) ||
                UltraZMove.Available(status.m_pMainModule,owner) ||
                string.Join(",",status.m_pServerCmdPutter.messages)!="1812,1688")
                throw new Exception("Z-Grudge must redirect only on its own turn and consume the use");
            var section=new Section_WazaExecStart();
            var action=new PokeAction();
            var user=action.bpp;
            var move=user.move;
            user.item=776;
            if ((int)UltraZMove.Resolve(action,section)!=622 || UltraZMove.Power((WazaNo)622,move,1)!=125 ||
                UltraZMove.Power((WazaNo)623,move,1)!=1 || UltraZMove.Power((WazaNo)622,(WazaNo)28,1)!=1)
                throw new Exception("Wrong source or category supplied Z-Power");
            user.item=777;
            if (UltraZMove.Resolve(action,section)!=move) throw new Exception("Wrong elemental crystal");
            user.item=794;
            bool CanUse()=>UltraZMove.Resolve(action,section)==(WazaNo)695;
            if (!CanUse() || UltraZMove.Available(section.m_pMainModule,user,(WazaNo)28))
                throw new Exception("Exact signature pairing required");
            action.clientID=1;
            if (CanUse()) throw new Exception("Wrong command owner");
            action.clientID=0;
            user.form=0;
            if (CanUse()) throw new Exception("Wrong form");
            user.form=1;
            user.pp=0;
            if (CanUse()) throw new Exception("Missing PP");
            user.pp=1;
            MegaBattle.Ring=false;
            if (CanUse()) throw new Exception("No Z-Move without the Z-Power Ring");
            MegaBattle.Ring=true;
            if (!CanUse()) throw new Exception("Selection spent Z-Power");
            user.tera=true;
            if (CanUse()) throw new Exception("A single-mechanic battler cannot use Z after Tera");
            MegaOptions.MultiGimmick=true;
            try
            {
                if (!CanUse()) throw new Exception("Tera incorrectly spent the trainer's Z charge");
                UltraZMove.Announce(section,user,move,(WazaNo)695);
                if (CanUse()) throw new Exception("Z-Power replenished");
            }
            finally { MegaOptions.MultiGimmick=false; user.tera=false; }
            if (CanUse()) throw new Exception("Changing the option replenished Z-Power");
            action.bpp=new BTL_POKEPARAM {species=800,form=3,item=923,move=UltraZMove.Base};
            if (UltraZMove.Available(section.m_pMainModule,action.bpp))
                throw new Exception("Ultra Burst must share trainer Z-Power");
            action.bpp.client=action.clientID=1;
            if (UltraZMove.Resolve(action,section)!=UltraZMove.Light)
                throw new Exception("Other trainer lost Ultra Z-Move");
            // A fixed-damage signature Z-Move (power 1) is offered with the handler Ultra Sun's move table gives it, a status one
            // with the stat change in its row (Extreme Evoboost).
            WazaNo Signature(int species,int item,int baseMove)
            {
                var request=new PokeAction();
                request.bpp=new BTL_POKEPARAM {species=species,form=0,item=item,move=(WazaNo)baseMove};
                return UltraZMove.Resolve(request,new Section_WazaExecStart());
            }
            if ((int)Signature(785,801,717)!=698 || (int)Signature(151,806,94)!=94 || (int)Signature(133,805,387)!=702)
                throw new Exception("A signature Z-Move needs damage and, at power 1, its handler; a status one its stat change");
        }
        finally { PcPlatform.PcMods.Path=null; File.Delete(path); }
    }

    // Lustre extension (option mega.znew): later damaging moves become their type's Z-Move with the imported steps and groups.
    internal static void NewMoves()
    {
        string path=Path.GetTempFileName();
        try
        {
            File.WriteAllText(path,"zpower\t0\t0\t0\t0\t27\t622\t125\n"+
                "zstep\t0\t0\t0\t0\t100\t180\nzstep\t0\t0\t0\t0\t10\t100\nzstep\t0\t0\t0\t0\t60\t120\nzstep\t0\t0\t0\t0\t140\t200\n"+
                "zhits\t0\t0\t0\t0\t25\t2\t5\t140\n"+
                "zvar\t0\t0\t0\t0\t912\t190\n");
            PcPlatform.PcMods.Path=path;
            if (MegaTable.ZStep(5)!=100 || MegaTable.ZStep(55)!=100 || MegaTable.ZStep(65)!=120 || MegaTable.ZStep(100)!=180 ||
                MegaTable.ZStep(130)!=180 || MegaTable.ZStep(250)!=200)
                throw new Exception("Z steps must floor to the highest step at or below the base power");
            var main=new MainModule();
            var user=new BTL_POKEPARAM{item=779,move=(WazaNo)879};
            bool Offered(int item,int move) { user.item=item; user.move=(WazaNo)move; return UltraZMove.Available(main,user); }
            MegaOptions.NewMoveZ=false;
            if (Offered(779,879) || UltraZMove.Power((WazaNo)647,(WazaNo)879,1)!=1)
                throw new Exception("Off: a move with no Ultra Sun row has no Z-Move");
            MegaOptions.NewMoveZ=true;
            if (!Offered(779,879) || UltraZMove.Power((WazaNo)647,(WazaNo)879,1)!=180 ||
                UltraZMove.Power((WazaNo)646,(WazaNo)879,1)!=1 || Offered(778,879))
                throw new Exception("On: a one-hit special Electric move becomes Gigavolt Havoc (special) at its step");
            if (!Offered(790,799) || UltraZMove.Power((WazaNo)652,(WazaNo)799,1)!=140)
                throw new Exception("On: a multi-hit move takes its group's value");
            if (!Offered(790,751) || UltraZMove.Power((WazaNo)652,(WazaNo)751,1)!=100)
                throw new Exception("On: a multi-hit move with no agreeing group takes the step for its power per hit");
            if (!Offered(792,912) || UltraZMove.Power((WazaNo)638,(WazaNo)912,1)!=190 ||
                Offered(776,900) || UltraZMove.Power((WazaNo)622,(WazaNo)900,1)!=1)
                throw new Exception("On: variable power only through its Gen 7 group");
            if (Offered(776,901) || Offered(776,760) || UltraZMove.Power((WazaNo)622,(WazaNo)760,1)!=1)
                throw new Exception("On: no Z-Move for a status move without a row or a Max Move");
            if (UltraZMove.Power((WazaNo)622,(WazaNo)27,1)!=125 || UltraZMove.Power((WazaNo)622,(WazaNo)28,1)!=1)
                throw new Exception("On: an Ultra Sun row keeps its value; a move up to 728 never takes the steps");
        }
        finally { MegaOptions.NewMoveZ=false; PcPlatform.PcMods.Path=null; File.Delete(path); }
    }
}
