// Clean-room implementation of Dpr.SecretBase.StateStatueWindow.Execute(StatuePlacementEditController), written only from
// the clean-room batch 7 spec and its interface.
// Host: public class StateStatueWindow : StateBase<StatuePlacementEditController.State, StatuePlacementEditController> (base list
// given by the host part).

namespace Dpr.SecretBase
{
    public partial class StateStatueWindow
    {
        /// <summary>Per-frame update of the statue list window state (first set input wins).</summary>
        public override void Execute(global::Dpr.SecretBase.StatuePlacementEditController owner)
        {
            if (global::Dpr.NetworkUtils.NetworkManager.IsShowApplicationErrorDialog())
            {
                return;
            }

            // (ours: the pointer, a tap or the mouse, selects the statue it is over)
            var list = owner.StatueSelectWindow;
            int over = global::PcPlatform.PcMouseHover.Choice(list.itemList);
            if (over >= 0 && over != list.GetIndex())
            {
                list.SetIndex(over);
                list.ScrollCalc();
                owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Select, 0f);
            }

            if (global::Dpr.SecretBase.StatuePlacementEditInput.Left)
            {
                if (owner.StatueSelectWindow.SelectPrev())
                {
                    owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Select, 0f);
                }
            }
            else if (global::Dpr.SecretBase.StatuePlacementEditInput.Right)
            {
                if (owner.StatueSelectWindow.SelectNext())
                {
                    owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Select, 0f);
                }
            }
            else if (global::Dpr.SecretBase.StatuePlacementEditInput.Up)
            {
                if (owner.StatueSelectWindow.SelectPrevRow())
                {
                    owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Select, 0f);
                }
            }
            else if (global::Dpr.SecretBase.StatuePlacementEditInput.Down)
            {
                if (owner.StatueSelectWindow.SelectNextRow())
                {
                    owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Select, 0f);
                }
            }
            else if (global::Dpr.SecretBase.StatuePlacementEditInput.ReleasePad)
            {
                owner.StatueSelectWindow.ReleaseInput();
            }
            else if (global::Dpr.SecretBase.StatuePlacementEditInput.Decide)
            {
                global::Dpr.SecretBase.StatueEffectData statue = owner.StatueSelectWindow.GetData();

                // Limit tested first; the stock is read (indexer, unguarded) only when not at the limit.
                if (!owner.IsStatueMax()
                    && global::Dpr.SecretBase.StatuePlacementEditController.statueItemNum[statue.statueId] > 0)
                {
                    owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Decide, 0f);

                    global::Dpr.SecretBase.StatueItemData item = new global::Dpr.SecretBase.StatueItemData(statue.statueId);
                    item.pos = owner.PlacementManager.GridPosition;
                    global::UnityEngine.RectInt rect = masterData.GetStatueRect(item);

                    global::Dpr.SecretBase.PlacementData placement = new global::Dpr.SecretBase.PlacementData(
                        owner.StatueModelLoader, item, statue, (global::XLSXContent.Pedestal.SheetInfo)null, rect,
                        owner.PlacementManager.FieldCursor, false, (global::UnityEngine.Transform)null);

                    owner.Enter_Placement(placement, false);
                }
                else
                {
                    owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.SelectNG, 0f);
                }
            }
            else if (global::Dpr.SecretBase.StatuePlacementEditInput.Cancel)
            {
                owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.MenuClose, 0f);
                owner.Enter_Field();
            }
            else if (global::Dpr.SecretBase.StatuePlacementEditInput.OpenFilter)
            {
                owner.AudioManager.PlaySe(global::Dpr.SecretBase.SecretBaseAudioManager.SeId.Decide, 0f);
                owner.Enter_FillterWindow();
            }
        }
    }
}
