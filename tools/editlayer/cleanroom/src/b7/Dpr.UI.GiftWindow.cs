namespace Dpr.UI
{
    public partial class GiftWindow
    {
        /// <summary>Goes on with what was chosen in the Mystery Gift main menu, or closes the window.</summary>
        private void OnCloseMainMenuWindow(global::Dpr.UI.UIWindow subWindow)
        {
            // The next step sets its own current window, so the old one is put away first.
            if (currentSubWindow != null)
            {
                currentSubWindow.Hide();
            }

            currentSubWindow = null;

            var choice = subWindow is global::Dpr.UI.GiftMainMenuWindow mainMenu
                ? mainMenu.SelectedMenuType
                : global::Dpr.UI.GiftMainMenuWindow.MenuType.None;

            switch (choice)
            {
                case global::Dpr.UI.GiftMainMenuWindow.MenuType.ReceiveInternet:
                    global::SmartPoint.AssetAssistant.Sequencer.Start(StartReceiveInternet());
                    break;

                case global::Dpr.UI.GiftMainMenuWindow.MenuType.ReceiveSerialCode:
                    global::SmartPoint.AssetAssistant.Sequencer.Start(StartReceiveSerialCode());
                    break;

                case global::Dpr.UI.GiftMainMenuWindow.MenuType.ShowHistory:
                    ShowHistoryWindow();
                    break;

                default:
                    Close(onClosed, _prevWindowId);
                    break;
            }
        }
    }
}
