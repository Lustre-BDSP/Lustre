// Clean-room implementation of LayoutLogObserver.OnClick() and LayoutLogObserver.OnUpdate(float), written only from
// the clean-room batch 8 spec, the clean-room batch 8 spec and
// its interface. The inherited `cell` property is used (not the own `_cell` field).

public partial class LayoutLogObserver
{
    /// <summary>Toggles the entry between collapsed and expanded and asks for a rebuild and a re-measure.</summary>
    public void OnClick()
    {
        global::SmartPoint.Components.DebugMonitor.LogElement element = cell.value as global::SmartPoint.Components.DebugMonitor.LogElement;
        element.expand = !element.expand;
        cell.rebuild = true;
        cell.calculate = true;
    }

    /// <summary>
    /// One frame of a line of the on-screen debug log: takes a line away when its time is over, and keeps a watched
    /// value up to date.
    /// </summary>
    public override void OnUpdate(float deltaTime)
    {
        base.OnUpdate(deltaTime);

        var line = (global::SmartPoint.Components.DebugMonitor.LogElement)cell.value;
        if (line.autoErase)
            line.life -= deltaTime;

        if (line.autoErase && line.life < 0f)
            cell.erase = true;
        else if (line.reference != null)
            cell.rebuild = true; // Also for a watched object that is gone: the line has to show that.
    }
}
