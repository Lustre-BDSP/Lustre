// Clean-room implementation of the lambda b__2 of the existing host Dpr.UI.UISeal.OpenCapsuleContextMenu(CapsuleItemButton)
// (shipped <>c__DisplayClass69_0.<OpenCapsuleContextMenu>b__2), written only from
// the clean-room batch 8 spec and its interface.
// NAMED method (the host stays generated); the captured capsuleInfo is passed explicitly, after the box window's own two
// arguments.

namespace Dpr.UI
{
    public partial class UISeal
    {
        /// <summary>BoxWindow "Pokemon selected": attach the first selected Pokemon, TV record, reload the capsule list.</summary>
        private void OpenCapsuleContextMenu_b__2(global::Dpr.UI.BoxWindow window, global::Dpr.UI.BoxWindow.SelectedPokemon[] selected,
            global::Dpr.UI.CapsuleInfo capsuleInfo)
        {
            // `window` is not used.
            global::Dpr.UI.BoxWindow.SelectedPokemon first = selected[0];
            if (first.Param == null)
            {
                return;
            }

            capsuleInfo.AttachPokemon(first.Param, first.TrayIndex, first.IndexInTray);
            // First affix slot, whatever sits there (shipped).
            global::TvWork.CustumBallSakusei((int)capsuleInfo.Data.AffixSealDatas[0].SealId, capsuleInfo.AttachPokemonParam.GetMonsNo());

            // Capsule list reload (same as ReloadScrollView).
            foreach (global::Dpr.UI.CapsuleInfo info in capsuleInfos)
            {
                info.RefreshData();
            }
            capsuleScrollView.Setup(capsuleInfos.Length, currentSelectIndex, currentScrollPosition, false);
        }
    }
}
