// Clean-room implementation of SmartPoint.Components.DebugMenu.MenuInstance.AddMenu(MenuInstance) and its click callback,
// written only from the clean-room batch 3 spec and
// its interface.

namespace SmartPoint.Components
{
    public partial class DebugMenu
    {
        public partial class MenuInstance
        {
            /// <summary>Adds a child cell that opens subMenu when clicked.</summary>
            public LayoutScrollView.Cell AddMenu(global::SmartPoint.Components.DebugMenu.MenuInstance subMenu)
            {
                // The callback captures nothing (the compiler caches it, like the original <>c.<AddMenu>b__11_0):
                // a MenuInstance (or subclass) reference becomes the next menu; null or any other type stores null.
                global::SmartPoint.Components.DebugMenuCell.Item item = new global::SmartPoint.Components.DebugMenuCell.Item(
                    subMenu.caption,
                    reference => { global::SmartPoint.Components.DebugMenu._nextMenu = reference as global::SmartPoint.Components.DebugMenu.MenuInstance; },
                    subMenu,
                    null,
                    true);
                return AddChild(item);
            }
        }
    }
}
