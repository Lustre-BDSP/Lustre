public partial class UnionContextMenu
{
    /// <summary>Handles the choice in the battle type menu; true closes the menu.</summary>
    private bool CreateContextBattleTypeMenu_b__0(global::Dpr.UI.ContextMenuItem item, global::OnlinePlayerCharacter onlinePlayerCharacter)
    {
        const int backEntry = 4;

        if (item.param.messageIndex == backEntry)
        {
            onlinePlayerCharacter.isMenuOpen = false;
            global::PlayerWork.isPlayerInputActive = true;
        }
        else
        {
            StartBattleRecruitment(onlinePlayerCharacter);
        }

        return true;
    }

    /// <summary>Starts looking for an opponent and lets the other players see it.</summary>
    private void StartBattleRecruitment(global::OnlinePlayerCharacter onlinePlayerCharacter)
    {
        const global::OpcState.OnlineState recruiting = global::OpcState.OnlineState.RECRUITMENT_BATTLE;

        // The change of state is tied to the open message and uses the character and the model callback.
        var controller = systemController;
        controller.onlinePlayer = onlinePlayerCharacter;
        controller.createModel = _CreateStateModel;
        controller.StartMsgBattle();
        controller.MessageFinishChangeOpcState(recruiting);

        onlinePlayerCharacter.SetOpcOnlineState(recruiting);
        SetUnderModeInputActive();

        // Also makes the model that shows the state.
        SendStateData(onlinePlayerCharacter, recruiting);
    }
}
