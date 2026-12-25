// Test the real view adapter against a recording client without battle assets.
using System;
using Dpr.Battle.Logic;
using Pml;
using Pml.WazaData;

public static class NatDexFossils { public static bool On; }
namespace Pml.WazaData { public enum WazaTarget { TARGET_OTHER_SELECT = 1, TARGET_ENEMY_ALL = 5 } }
namespace NatDex { public static class Gen8Moves { public const int EXPANDING_FORCE = 797; } }
namespace Dpr.Battle.Logic
{
    public enum BtlRule { BTL_RULE_SINGLE, BTL_RULE_DOUBLE }
    public enum BtlvWazaEffect_TurnType { }
    public class BTL_CLIENT { }
    public static class calc { public static WazaTarget GetWazaTarget(WazaNo waza, BTL_POKEPARAM attacker) => WazaTarget.TARGET_OTHER_SELECT; }
    public class BattleViewBase
    {
        public BtlRule Rule;
        public BtlRule GetBattleRule() => Rule;
        public int Calls, Move;
        public bool Sync, Giant;
        public void CMD_ACT_WazaEffect_Start(BtlPokePos attack, BtlPokePos defender, WazaNo move,
            byte type, WazaTarget range, BtlvWazaEffect_TurnType turn, byte count, bool sync, bool giant)
        {
            if ((int)attack!=2 || defender!=BtlPokePos.POS_NULL || type!=9 || (int)range!=3 || (int)turn!=5 || count!=1)
                throw new Exception("Move adapter changed an unrelated parameter");
            Calls++;
            Move=(int)move;
            Sync=sync;
            Giant=giant;
        }
    }
}

internal static class NatDexPairChecks
{
    public static void Run()
    {
        var view = new BattleViewBase { Rule=BtlRule.BTL_RULE_DOUBLE };
        var client = new BTL_CLIENT();
        void Check(int move, int[] command, bool expectedSync, bool expectedGiant, bool sync=false, bool giant=false)
        {
            int calls=view.Calls;
            patch_BTL_CLIENT_m199.Start__m199(view,(BtlPokePos)2,BtlPokePos.POS_NULL,(WazaNo)move,
                9,(WazaTarget)3,(BtlvWazaEffect_TurnType)5,1,sync,giant,client,command);
            if (view.Calls!=calls+1 || view.Move!=move || view.Sync!=expectedSync || view.Giant!=expectedGiant)
                throw new Exception($"Wrong battle command flags for {move}, {view.Rule}, NatDex={NatDexFossils.On}");
        }
        NatDexFossils.On=true;
        var args=new int[8];
        args[6]=1;
        Check(902,args,true,false);
        Check(856,args,true,false);
        args[6]=0;
        args[7]=1;
        Check(902,args,false,true);
        Check(856,new int[7],true,false,true);
        Check(902,null,false,true,false,true);
        Check(57,args,true,false,true);
        view.Rule=BtlRule.BTL_RULE_SINGLE;
        Check(902,args,true,false,true);
        NatDexFossils.On=false;
        view.Rule=BtlRule.BTL_RULE_DOUBLE;
        Check(856,args,true,false,true);

        WazaTarget Range(int move, BtlPokePos target) => patch_BTL_CLIENT_m199.Range__m199((WazaNo)move,null,client,new[]{2,(int)target});
        if (Range(797,BtlPokePos.POS_NULL)!=WazaTarget.TARGET_ENEMY_ALL || Range(797,(BtlPokePos)1)!=WazaTarget.TARGET_OTHER_SELECT ||
            Range(57,BtlPokePos.POS_NULL)!=WazaTarget.TARGET_OTHER_SELECT)
            throw new Exception("Wrong range for the move's view");
    }
}
