namespace Dpr.UI
{
    public partial class UIBag
    {
        // Opens the bag: fills everything while the window is hidden, plays the opening animation,
        // then lets the player act.
        public global::System.Collections.IEnumerator OpOpen(global::UIWindowID prevWindowId)
        {
            // Switches the input off and remembers the window before, which the party's data depend on.
            base.OnOpen(prevWindowId);
            FillContent();
            PrepareSurroundings();

            yield return OpPlayOpenWindowAnimation(prevWindowId, null);

            // When the game operates the bag itself, the player's input stays off.
            if (!isAutoPilot)
            {
                _input.inputEnabled = true;
            }

            bagItemPanel.SetActive(true);
            bagItemPanel.SetRemoveNewEnable(true);
            global::SmartPoint.AssetAssistant.Sequencer.update += OnUpdate;
        }

        // Party column, item panel and button help.
        private void FillContent()
        {
            // Setup makes the column active, but the cursor belongs to the item list.
            CreatePokemonPartyParam();
            pokemonParty.Setup(pokemonPartyParam);
            pokemonParty.SetActive(false, true);

            // Filling the item panel selects the first item. The handler has to hear of it, and finds
            // the column filled to write on it who can use that item.
            bagItemPanel.OnChangeSelectItem += OnChangeBagPanelSelectItem;
            SetupBagItemPanel();

            // The help is about what the item panel holds.
            UpdateKeyGuide();
        }

        // Everything around the content: messages, move list, berry patch and music.
        private void PrepareSurroundings()
        {
            msgWindowController.SetAnchorPosition(new global::UnityEngine.Vector2(260f, 110f));
            wazaSelectPanel.Hide();

            // A berry patch only matters to the ordinary bag.
            isKinomiContact = bootType == global::Dpr.UI.UIBag.BootType.Default && global::KinomiWork.IsKinomiContact();

            global::Audio.AudioManager.Instance.SetBgmEvent(global::AK.EVENTS.DUCKON_BGM, false);
        }
    }
}
