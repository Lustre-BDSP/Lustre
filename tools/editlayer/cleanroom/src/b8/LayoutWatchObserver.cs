// Clean-room implementation of LayoutWatchObserver.OnClick() and LayoutWatchObserver.OnRebuildLayout(), written only from
// the clean-room batch 8 spec, the clean-room batch 8 spec and
// its interface. The inherited `cell` property is used (not the own `_cell` field).

public partial class LayoutWatchObserver
{
    /// <summary>Toggles the entry's expanded flag and asks for a rebuild and a re-measure (same as LayoutLogObserver.OnClick).</summary>
    public void OnClick()
    {
        global::SmartPoint.Components.DebugMonitor.LogElement element = cell.value as global::SmartPoint.Components.DebugMonitor.LogElement;
        element.expand = !element.expand;
        cell.rebuild = true;
        cell.calculate = true;
    }

    /// <summary>Label, then ": " and the watched value when there is one; only the reference part is protected (a throw there
    /// erases and unsubscribes). Always false.</summary>
    public override bool OnRebuildLayout()
    {
        global::SmartPoint.Components.DebugMonitor.LogElement element = cell.value as global::SmartPoint.Components.DebugMonitor.LogElement;
        global::System.Text.StringBuilder builder = global::SmartPoint.AssetAssistant.Sequencer.stringBuilder;
        builder.Length = 0;
        builder.Append(element.condition);
        if (element.reference != null)
        {
            try
            {
                object target = element.reference.Target;
                if (target != null)
                {
                    // Exact runtime type Func<object> only (a Func<string> etc. is not invoked; its type name is appended).
                    if (target.GetType() == typeof(global::System.Func<object>))
                    {
                        target = ((global::System.Func<object>)target)();
                    }
                    builder.Append(": ");
                    builder.Append(target);
                }
            }
            catch
            {
                // Catch-all (any thrown object), as shipped; _contentText is not updated, the builder keeps its text.
                cell.erase = true;
                global::SmartPoint.Components.DebugMonitor.Unsubscribe(element.condition);
                return false;
            }
        }
        _contentText.text = builder.ToString();
        builder.Length = 0;
        return false;
    }
}
