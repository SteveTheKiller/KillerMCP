using System;
using System.Linq;

namespace KillerMCP.Localization
{
    /// <summary>
    /// Translates what the host asks the approval window to show. Wording is translated only when it is exactly
    /// the English this program knows. Everything the agent chose, such as a target, a command or a reason, and
    /// any wording it does not know, is shown as it was sent.
    /// </summary>
    internal static class ApprovalTranslation
    {
        private static readonly string[] SettingKeys = { "Str_Repair_SettingAll", "Str_Repair_SettingSafe" };

        private static readonly string[] DetailKeys =
        {
            "Str_Sign_Source", "Str_Sign_Copy", "Str_Sign_CertificateFile", "Str_Sign_WindowsCertificate", "Str_Sign_NoCertificate",
            "Str_Sign_DefaultTimestamp", "Str_Sign_Timestamp", "Str_Sign_Reason", "Str_Sign_Location", "Str_Sign_Contact", "Str_Sign_Appearance", "Str_Sign_Page",
        };

        internal static string Title(string action, string received, bool signature) =>
            signature ? Line("Str_Sign_Title", received) ?? received : Loc.Match("Str_Repair_" + action + "_Title", received);

        internal static string Effects(string action, string received, bool signature)
        {
            string key = signature ? "Str_Sign_Effects" : "Str_Repair_" + action + "_Effects";
            foreach (string added in signature ? new[] { "Str_Sign_Timestamped" } : SettingKeys)
            {
                // Both sentences have to be known, so the window never mixes a translation with English.
                if (received == Loc.English(key) + " " + Loc.English(added)) return Loc.Get(key) + " " + Loc.Get(added);
            }
            return Loc.Match(key, received);
        }

        /// <summary>Two repairs describe their target in words instead of naming what the agent chose.</summary>
        internal static string Target(string action, string received)
        {
            if (action == "dhcp_renew") return Loc.Match("Str_Target_Dhcp", received);
            string count = new string(received.TakeWhile(char.IsDigit).ToArray());
            return action == "update_install" && count.Length > 0 && received == Loc.English("Str_Target_Updates")!.Replace("{0}", count)
                ? Loc.Get("Str_Target_Updates").Replace("{0}", count) : received;
        }

        /// <summary>The labels in front of a signature's details, one per line. The values after them stay as sent.</summary>
        internal static string SignatureDetails(string received) =>
            string.Join("\n", received.Split('\n').Select(line => DetailKeys.Select(key => Line(key, line)).FirstOrDefault(text => text is not null) ?? line));

        // Each of these texts ends with its value or has none.
        private static string? Line(string key, string received)
        {
            string english = Loc.English(key)!;
            int value = english.IndexOf("{0}", StringComparison.Ordinal);
            if (value < 0) return received == english ? Loc.Get(key) : null;
            string label = english.Substring(0, value);
            return received.StartsWith(label, StringComparison.Ordinal) ? Loc.Get(key).Replace("{0}", Loc.KeepOrder(received.Substring(label.Length))) : null;
        }
    }
}
