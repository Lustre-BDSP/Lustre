// PC platform layer: retain the move type sent to the battle view.
using Dpr.Battle.Logic;
using System.Runtime.CompilerServices;

namespace Dpr.Battle.View.Systems
{
    // The view drops the resolved type between the server command and StartWazaEffectCore. Violet uses that value for Stellar
    // Weather Ball and Terrain Pulse, even when terrain changed it, and picks Raging Bull's scene by it.
    internal static class patch_BattleViewSystem_m198
    {
        sealed class Pending
        {
            internal MainModule Battle;
            internal BTLV_WAZA_EFF_PARAM Param;
            internal int Type;
        }

        static readonly ConditionalWeakTable<BattleViewSystem,Pending> pending=new();

        public static void Remember__m198(BattleViewSystem self,BtlPokePos attacker,BtlPokePos defender,
            global::Pml.WazaNo move,byte type,global::Pml.WazaData.WazaTarget range,
            BtlvWazaEffect_TurnType turn,byte count,bool sync,bool giant)
        {
            // Every new command, including native ones, supersedes an interrupted effect.
            pending.Remove(self);
            if ((int)move is not (311 or 805 or 873) || type>=18) return;
            pending.Add(self,new Pending{Battle=self.GetMainModule(),Param=self.GetWazaParam(),Type=type});
        }

        internal static int Take(BattleViewSystem self,BTLV_WAZA_EFF_PARAM current)
        {
            if (!pending.TryGetValue(self,out var effect)) return -1;
            pending.Remove(self);
            var saved=effect.Param;
            return effect.Battle==self.GetMainModule() && saved.m_id==current.m_id &&
                saved.m_atkPos==current.m_atkPos && saved.m_defPos==current.m_defPos &&
                saved.m_turnType==current.m_turnType && saved.m_continueCount==current.m_continueCount
                ? effect.Type : -1;
        }
    }
}
