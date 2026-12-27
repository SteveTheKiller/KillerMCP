using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerMCP.Setup
{
    /// <summary>The agent clients an uninstall could not update, as the text the user reads.</summary>
    internal static class ClientWarnings
    {
        // The configurator's exit code when it refuses to change the clients of this account.
        internal const int ConfiguratorRefused = 11;

        /// <summary>
        /// Why setup left the agent clients alone, or null when it may change them. Starting setup again without
        /// "Run as administrator" is suggested only where Windows tells the two apart.
        /// </summary>
        internal static string? Skipped(ClientAccess access, string action, string executable)
        {
            if (access == ClientAccess.Allowed) return null;
            if (action == "unregister")
                return access == ClientAccess.RunAsAdministrator
                    ? "Warning: Setup ran as administrator, so agent clients were not updated and still list KillerMCP. Remove the killermcp entry from their MCP settings, or install and uninstall again without Run as administrator."
                    : "Warning: Setup ran as administrator, so agent clients were not updated and still list KillerMCP. Remove the killermcp entry from their MCP settings.";
            if (access == ClientAccess.RunAsAdministrator)
                return "Warning: Setup ran as administrator, so agent clients were not connected. Run KillerMCP-Setup.exe again without Run as administrator to connect them.";
            return access == ClientAccess.OtherAccount
                ? "Warning: Setup ran as administrator, so agent clients were not connected. Sign in to the Windows account that uses them and run KillerMCP-Setup.exe there to connect them."
                : "Warning: This Windows account runs every program as administrator, so agent clients were not connected. To connect them yourself, add " + executable + " to their MCP settings.";
        }

        /// <summary>
        /// An uninstall runs the configurator that is already installed, and one from before 2.0.2 refuses every
        /// administrator. That is a skipped step with a warning, never a failed uninstall. Null means it was no such refusal.
        /// </summary>
        internal static string? Refused(int exitCode, bool administrator, string action, string executable) =>
            administrator && exitCode == ConfiguratorRefused ? Skipped(ClientAccess.AlwaysAdministrator, action, executable) : null;

        internal const string ConfiguratorMissing = "Warning: KillerMCP.Configure.exe is missing, so agent clients still list KillerMCP. Remove the killermcp entry from their MCP settings.";

        internal static string Text(IReadOnlyList<string> warnings)
        {
            string text = string.Join(Environment.NewLine, warnings.Select(warning => warning.Substring("Warning: ".Length)));
            // The first line announces a list, so it is left out when the only warning is about all clients and names none.
            return warnings.All(NamesNoClient) ? text
                : "KillerMCP was removed, but these agent clients could not be updated:" + Environment.NewLine + text;
        }

        private static bool NamesNoClient(string warning) => warning == ConfiguratorMissing
            || warning == Skipped(ClientAccess.RunAsAdministrator, "unregister", string.Empty)
            || warning == Skipped(ClientAccess.OtherAccount, "unregister", string.Empty);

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
