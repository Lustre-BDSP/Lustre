// Clean-room implementation of Dpr.UI.BoxItem.Setup(BoxItem.Param), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.UI
{
    public partial class BoxItem
    {
        /// <summary>Configures one Pokemon slot (icon, visibility, search dimming, selection, marker, item mode).</summary>
        public virtual void Setup(global::Dpr.UI.BoxItem.Param param)
        {
            // Unity null test; nothing changes.
            if (_root == null)
            {
                return;
            }

            _param = param;
            _root.transform.localPosition = _swapRootPos;

            // Plain reference test of the virtual getter.
            _root.gameObject.SetActive(pokemonParam is not null);

            if (pokemonParam is not null)
            {
                int tray = param.scrollParam.paramIndex;
                int pos = param.index;
                if (param.scrollParam is global::Dpr.UI.BoxParty.BoxPartyParam partyParam
                    && partyParam.partyType == global::Dpr.UI.BoxParty.BoxPartyParam.PartyType.BattleTeam)
                {
                    tray = global::Dpr.Box.BoxWork.GetTeamPokeBoxTray(partyParam.paramIndex, param.index);
                    pos = global::Dpr.Box.BoxWork.GetTeamPokeBoxPos(partyParam.paramIndex, param.index);
                }
                _root.Load(pokemonParam, tray, pos);
            }
            global::PcPlatform.PcSigns.Box(this);       // (ours: an Alpha's sign on its icon, an option)

            if (isForceHide)
            {
                if (_param.scrollParam.displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Item)
                {
                    _root.monsIcon.color = UnityEngine.Color.white;
                    global::ExtensionMethods.SetActive(_root.itemIcon, false);
                    _root.ballDecoIcon.color = _root.monsIcon.color;
                    return;
                }

                SetIconDefault(false);
                return;
            }

            // In this order.
            SetSearch(isSearchTarget);
            Select(isForceSelect, true);
            SetExternalSelectIcon(isExSelected);
            SetItemState(param.scrollParam.displayMode == global::Dpr.UI.BoxWindow.DisplayMode.Item);
        }
    }
}
