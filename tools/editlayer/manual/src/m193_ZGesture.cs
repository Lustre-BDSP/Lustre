// PC platform layer: hold the move command for the local Z-Power gesture.
using Dpr.Battle.View.Systems;
using Mega;
using PcPlatform;
using System.Runtime.CompilerServices;
using State = BattlePokemonEntity.AnimationState;

namespace Dpr.Battle.Logic
{
    internal static class patch_ZGesture_m193
    {
        // The view's sub-sequence is shared with messages and camera commands.
        // Keep this wait on the client command which owns the move instead.
        const int Gesture = 19301;
        sealed class StatusCut
        {
            public MainModule Battle;
            public int Slot,Move;
            public PcMegaSequence Player;

            // The presentation can be interrupted while the host still has
            // the status commands queued. Never strand them on a dead view.
            public bool Running(BTL_CLIENT client) => Battle==client.m_mainModule && !client.IsChapterSkipMode() &&
                Player && Player.isActiveAndEnabled && Player.Playing;
        }
        // This patch is merged into BTL_CLIENT. Its static initializer is
        // not copied, so allocate on the first full status cut only.
        static ConditionalWeakTable<BTL_CLIENT,StatusCut> statusCuts;

        // Sync alone means a damage chapter was reserved. It can also contain
        // substitute damage without a hit to this model. Inspect the same
        // chapter the client will consume after the cut, leaving HP and the
        // read cursor to the original command processor.
        static bool Hit__m193(BTL_CLIENT self, int[] args, BtlPokePos slot)
        {
            if (args[6]==0 || slot==BtlPokePos.POS_NULL || args[0]==(int)slot) return false;
            var target=self.getPokeCon().GetFrontPokeDataConst(slot);
            if (target==null) return false;
            var queue=self.m_serverCmdQueue;
            var saved=queue.PushReadState();
            var next=new int[args.Length];
            try
            {
                while (!queue.IsReadFinished())
                {
                    var command=queue.Read(next,(uint)next.Length);
                    if (command is ServerCommand.ACT_WAZA_EFFECT or ServerCommand._EX_WAZAEFF_SYNC_CHAPTER or ServerCommand.NUM) break;
                    if (command==ServerCommand.OP_HP_MINUS_SYNC_WAZAEFF && next[0]==target.GetID() && next[2]>0)
                        return true;
                }
                return false;
            }
            finally { queue.PopReadState(saved); }
        }

        // Terastallization's activation command (an EffectByPos with an id outside BtlEff): the opening cut and the crown.
        public static bool Opening__m193(BTL_CLIENT self, ref int sequence, int[] args, out bool __result)
        {
            __result = false;
            if (args!=null && args.Length>=2 && (uint)(args[1]-UltraZMove.StatusReturn)<=36)
            {
                __result=true;
                if (statusCuts==null || !statusCuts.TryGetValue(self,out var cut) || cut.Battle!=self.m_mainModule || cut.Slot!=args[0])
                    return true; // Short, Off, skipped chapter or no compatible actor.
                if (args[1]==UltraZMove.StatusReturn)
                {
                    if (cut.Running(self)) __result=false;
                    else { cut.Player=null; PcTest.Probe("status_z_complete"); }
                }
                else
                {
                    cut.Move=622+args[1]-UltraZMove.CalledAttack;
                    PcMegaSequence.PrewarmCalledZ(cut.Move,PlayerWork.playerSex ? 0 : 1);
                    PcTest.Probe("called_z_marker");
                }
                return true;
            }
            if (args!=null && args.Length>=2 && (uint)(args[1]-UltraZMove.StatusGesture)<18)
            {
                // Consume only the private presentation command. The original
                // status move still owns its own effects and status messages.
                __result=true;
                if (sequence==Gesture)
                {
                    if (statusCuts!=null && statusCuts.TryGetValue(self,out var current) && current.Running(self) && current.Player.WaitingForZText)
                        __result=false;
                    else { sequence=0; PcTest.Probe("status_z_text_ready"); }
                    return true;
                }
                statusCuts?.Remove(self);
                if (self.m_viewCore is not BattleViewSystem view) return true;
                var slot=(BtlPokePos)args[0];
                var position=view.BtlPosToViewPos(slot);
                var model=view.GetPokeModel(position);
                if (!MegaOptions.On || self.IsChapterSkipMode() || !self.m_mainModule.IsWazaEffectEnable() ||
                    MegaOptions.Presentation(self.m_mainModule)!=MegaOptions.Anim.Full || model==null || !model.IsDisp)
                    return true;
                // The gesture keeps the opposing model off camera. Use a
                // visible stand-in for the cut, never as a hit recipient.
                var other=view.GetPokeModel(view.BtlPosToViewPos((BtlPokePos)(args[0]^1)));
                if ((other==null || !other.IsDisp) && self.m_mainModule.GetRule()==BtlRule.BTL_RULE_DOUBLE)
                    other=view.GetPokeModel(view.BtlPosToViewPos((BtlPokePos)(args[0]^3)));
                if (other==null || !other.IsDisp) return true;
                if (!PcMegaSequence.BeginStatusZ(model.gameObject,view.GetTrainerModel(position)?.gameObject,
                    PlayerWork.playerSex ? 0 : 1,other.gameObject,args[1]-UltraZMove.StatusGesture,(side,joint)=>{
                        var point=UnityEngine.Vector3.zero;
                        (side==0 ? model : other).GetNodePositionSequence((global::Dpr.SequenceEditor.SEQ_DEF_NODE)joint,ref point);
                        return point;
                    })) return true;
                statusCuts ??= new ConditionalWeakTable<BTL_CLIENT,StatusCut>();
                statusCuts.Add(self,new StatusCut { Battle=self.m_mainModule,Slot=args[0],
                    Player=model.gameObject.GetComponent<PcMegaSequence>() });
                PcTest.Probe("status_z_pose");
                sequence=Gesture;
                __result=false;
                return true;
            }
            if (args != null && args.Length > 1 && global::NatDex.RaidView.NoEffect(self.m_mainModule, args[1]))
            {
                __result = true;
                return true;
            }
            if (args != null && args.Length > 1 && args[1] == global::NatDex.TeraWildLook.BreakEffect)
            {
                __result = !global::NatDex.TeraWildLook.Break(self, ref sequence, args);
                return true;
            }
            if (args == null || args.Length < 2 || args[1] != global::NatDex.TeraCommands.OpeningEffect) return false;
            __result = !global::NatDex.TeraCommands.PlayOpening(self, ref sequence, args);
            return true;
        }

        public static bool Wait__m193(BTL_CLIENT self, ref int sequence, int[] args, out bool __result)
        {
            __result = false;
            // A call is valid for the next attack only. An interruption, a
            // different owner or another move must not skip a later gesture.
            bool called=false;
            // Copycat can play its own view command between the status
            // return and the called-attack marker. Only consume an armed
            // marker. An ordinary status cut has no pending attack.
            if (sequence==0 && statusCuts!=null && statusCuts.TryGetValue(self,out var status) && status.Move!=0)
            {
                statusCuts.Remove(self);
                called=status.Battle==self.m_mainModule && status.Slot==args[0] && status.Move==args[2];
            }
            if ((sequence != 0 && sequence != Gesture) || (args[2] != (int)UltraZMove.Light && !PcMegaSequence.HasZCut(args[2])) ||
                self.m_viewCore is not BattleViewSystem view) return false;
            var position = view.BtlPosToViewPos((BtlPokePos)args[0]);
            var model = view.GetPokeModel(position);
            if (sequence == Gesture)
            {
                if (model != null && model.gameObject.GetComponent<PcMegaSequence>()?.Playing == true) return true;
                sequence = 0;
                // The elemental cut already includes the impact. Continuing
                // into the host command would launch its default move again.
                if (args[2]==(int)UltraZMove.Light) return false;
                PcTest.Probe(args[2]>657 ? "signature_z_complete" : args[2] is 646 or 647 ? "electric_z_complete" : "elemental_z_complete");
                __result=true;
                return true;
            }
            if (!MegaOptions.On || self.IsChapterSkipMode() || !self.m_mainModule.IsWazaEffectEnable() ||
                MegaOptions.Presentation(self.m_mainModule) != MegaOptions.Anim.Full || model == null || !model.IsDisp) return false;
            // The spread command for Clangorous Soulblaze can have POS_NULL
            // as its nominal target. Pick the actual damaged foe for the
            // close-up and keep the second hit in the same animation cue.
            // Extreme Evoboost's cut hides the stand-in foe throughout.
            bool spread=args[2]==728;
            var slot=spread || args[2]==702 ? (BtlPokePos)(args[0]^1) : (BtlPokePos)args[1];
            bool hit=args[2]!=702 && Hit__m193(self,args,slot);
            if (args[2]==(int)UltraZMove.Light && !hit) return false;
            var other=BtlPokePos.POS_NULL;
            if (spread && self.m_mainModule.GetRule()==BtlRule.BTL_RULE_DOUBLE)
            {
                var partner=(BtlPokePos)((int)slot^2);
                if (Hit__m193(self,args,partner))
                {
                    if (hit) other=partner;
                    else { slot=partner; hit=true; }
                }
            }
            if (slot==BtlPokePos.POS_NULL) return false;
            var target=view.GetPokeModel(view.BtlPosToViewPos(slot));
            var second=other==BtlPokePos.POS_NULL ? null : view.GetPokeModel(view.BtlPosToViewPos(other));
            if (!PcMegaSequence.BeginZ(model.gameObject,
                    view.GetTrainerModel(position)?.gameObject, PlayerWork.playerSex ? 0 : 1,
                    target?.gameObject, BattleStr.GetWazaName((Pml.WazaNo)args[2]),args[2],(command,value)=>{
                        if (command=="attack") model.ChangeAnimStatePoke(value==1 ? State.Buturi01 : State.Tokusyu01,0);
                        if (command=="damage_trigger")
                        {
                            (value==1 ? second : target).ChangeAnimStatePoke(State.Damage,0);
                            PcTest.Probe("move_defender_reaction");
                        }
                    },(side,slot)=>{
                        var point=UnityEngine.Vector3.zero;
                        (side==0 ? model : target).GetNodePositionSequence((global::Dpr.SequenceEditor.SEQ_DEF_NODE)slot,ref point);
                        return point;
                    },hit,second?.gameObject,called)) return false;
            if (called) PcTest.Probe("called_z_attack");
            if (!hit && args[2]!=702) PcTest.Probe("z_cut_no_body_hit");
            PcTest.Probe(args[2]==(int)UltraZMove.Light ? "ultra_z_pose" : args[2]>657 ? "signature_z_pose" : args[2] is 646 or 647 ? "electric_z_pose" : "elemental_z_pose");
            sequence = Gesture;
            return true;
        }
    }
}
