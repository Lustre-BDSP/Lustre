public partial class LayoutWatchObserver
{
    /// <summary>Keeps one line of the debug monitor's watch list up to date, or lets it go when its time is up.</summary>
    public override void OnUpdate(float deltaTime)
    {
        if (cell.value is global::SmartPoint.Components.DebugMonitor.LogElement line)
        {
            if (line.autoErase)
            {
                line.life -= deltaTime;
                if (line.life < 0f)
                {
                    cell.erase = true;
                    return;
                }
            }

            // A watched value can change at any time, so its text is made anew every frame.
            if (line.reference != null)
            {
                cell.rebuild = true;
            }
        }

        base.OnUpdate(deltaTime);
    }
}
