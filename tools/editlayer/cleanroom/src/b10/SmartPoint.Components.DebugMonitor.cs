// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of SmartPoint.Components.DebugMonitor.LogCallback, written only from
// the clean-room batch 10 spec and
// its interface.

namespace SmartPoint.Components
{
    public partial class DebugMonitor
    {
        /// <summary>Turns a captured Unity log message into a LogElement cell of the main log view (repeats are skipped).</summary>
        private void LogCallback(string condition, string stackTrace, global::UnityEngine.LogType type)
        {
            // Repeat filter: string equality, two nulls count as equal.
            if (condition == _lastCondition)
            {
                return;
            }

            _lastCondition = condition;

            global::SmartPoint.Components.DebugMonitor.LogElement element = new global::SmartPoint.Components.DebugMonitor.LogElement();
            element.condition = condition;
            element.type = type;
            element.expand = false;

            if ((type == global::UnityEngine.LogType.Error
                 || type == global::UnityEngine.LogType.Assert
                 || type == global::UnityEngine.LogType.Exception)
                && _displayOnError && _isVisible)
            {
                _forceDisplay = true; // never cleared here
            }

            // (Shipped also builds an unused condition + stack string; not reproduced, no observable effect.)
            if (string.IsNullOrEmpty(stackTrace))
            {
                element.stackTrace = global::PcPlatform.PcGameText.Lit(6259);
            }
            else
            {
                int lineBreak = stackTrace.IndexOf('\n');
                if (lineBreak < 0)
                {
                    element.stackTrace = global::PcPlatform.PcGameText.Lit(6261) + stackTrace;
                }
                else
                {
                    string text = stackTrace;
                    if (stackTrace.Substring(0, lineBreak).IndexOf(global::PcPlatform.PcGameText.Lit(6260), global::System.StringComparison.Ordinal) >= 0)
                    {
                        text = stackTrace.Substring(lineBreak + 1);
                    }

                    element.stackTrace = global::PcPlatform.PcGameText.Lit(6261) + OmittedStackTrace(text);
                }
            }

            if (_mainMonitor.cellCount >= MaxLogCount)
            {
                _mainMonitor.RemoveFirstCell();
            }

            element.expand = _expandLog;
            _mainMonitor.AddCell(element);
        }
    }
}
