// MANUAL (edit layer, 2026-12-23, OURS): raids, what the battle's view lacks for five battlers (NatDex.RaidView). Every hook asks for the raid rule first.
using Dpr.Battle.Logic;

namespace Dpr.Battle.View.Systems
{
    internal static class patch_RaidView_m275
    {
        public static bool Load__m275(BattleViewSystem self) => global::NatDex.RaidView.Load(self);
        // (RaidView.Begin: m260, which has a hook at the same place)
        public static bool Idle__m275(BattleCameraSystem self) => global::NatDex.RaidView.NoIdleCamera(self);
        public static void Started__m275(BattleViewUISystem self) => global::NatDex.RaidView.Windows(self);
        public static void FillStart__m275(BattleViewUISystem self, bool isEnableTokusei) => global::NatDex.RaidView.Windows(self);
        public static void Fill__m275(BattleViewUISystem self, bool isEnableTokusei) => global::NatDex.RaidView.FillWindows(self, isEnableTokusei);
        public static void Remove__m275(BattleViewUISystem self) => global::NatDex.RaidView.PutBack(self);
        public static bool Target__m275(BattleViewSystem self, byte poke_index, BTL_POKEPARAM bpp, BTL_ACTION_PARAM_OBJ dest) =>
            global::NatDex.RaidView.Target(self, bpp, dest);
        public static bool Window__m275(BattleViewUISystem self, BtlvPos vPos, bool isVisible, bool isWithBallPlate) => global::NatDex.RaidView.NoWindow(self, vPos);
        public static void Line__m275(BattleViewSystem self, ushort strID, int[] args) => global::NatDex.RaidLook.Line(self, strID, args);
        public static bool LineWait__m275(BattleViewSystem self, out bool __result)
        {
            __result = false;
            return global::NatDex.RaidLook.Waits(self);
        }
        public static bool TargetWait__m275(BattleViewSystem self, out BattleViewBase.BtlvResult __result)
        {
            __result = BattleViewBase.BtlvResult.DONE;
            return global::NatDex.RaidView.TargetDone(self);
        }
    }
}
