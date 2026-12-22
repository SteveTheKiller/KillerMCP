using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerMCP.Setup
{
    /// <summary>The agent clients an uninstall could not update, as the text the user reads.</summary>
    internal static class ClientWarnings
    {
        internal static string Text(IReadOnlyList<string> warnings) =>
            "KillerMCP was removed, but these agent clients could not be updated:" + Environment.NewLine + string.Join(Environment.NewLine, warnings.Select(warning => warning.Substring("Warning: ".Length)));

        /// <summary>
        /// Runs the last uninstall step. The program files are already gone, so a second uninstall no longer knows
        /// which clients were left. A failure here therefore names them too.
        /// </summary>
        internal static void KeepThrough(Action step, IReadOnlyList<string> warnings)
        {
            try { step(); }
            catch (Exception exception) when (warnings.Count > 0)
            {
                throw new InvalidOperationException(Text(warnings) + Environment.NewLine + exception.Message, exception);
            }
        }
    }
}
