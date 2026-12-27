using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace KillerMCP.Setup
{
    /// <summary>Whether this process may change the agent clients' settings, and why not.</summary>
    internal enum ClientAccess { Allowed, RunAsAdministrator, AlwaysAdministrator, OtherAccount }

    /// <summary>
    /// The one rule setup and the configurator share. Client settings live in the signed-in user's profile, where
    /// anything a standard process planted would be followed or run with an administrator's rights, so an administrator
    /// is refused. The exception is a PC where Windows' permission prompt is off: every program of that account already
    /// runs as administrator there, so a refusal protects nothing and the clients could never be connected.
    /// </summary>
    internal static class ClientAccessRule
    {
        // TOKEN_ELEVATION_TYPE. Windows splits an administrator's token in two while the prompt is on. A token that was
        // never split is the default type.
        private const int NotSplit = 1, Elevated = 2;

        /// <param name="enableLua">Windows' own switch for the prompt. Null when it is missing or unreadable, which counts as on.</param>
        internal static ClientAccess Decide(bool system, bool administrator, int tokenType, bool signedInUser, int? enableLua)
        {
            if (system) return ClientAccess.OtherAccount;
            if (!administrator) return ClientAccess.Allowed;
            // The switch only takes effect at the next restart. Until then Windows still splits tokens, so a program
            // started with Run as administrator is recognized by its token and stays refused.
            if (tokenType == Elevated) return ClientAccess.RunAsAdministrator;
            if (!signedInUser) return ClientAccess.OtherAccount;
            return tokenType == NotSplit && enableLua == 0 ? ClientAccess.Allowed : ClientAccess.AlwaysAdministrator;
        }

#if NET
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        internal static ClientAccess Read()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                return Decide(identity.IsSystem, new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator),
                    TokenType(identity), IsSignedInUser(identity), EnableLua());
        }

#if NET
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        internal static int TokenType(WindowsIdentity identity) =>
            GetTokenInformation(identity.Token, TokenElevationType, out int type, sizeof(int), out _) ? type : 0;

        /// <summary>Compares accounts by their SID. An account Windows cannot name, or a session nobody signed in to, is not the user.</summary>
#if NET
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        internal static bool IsSignedInUser(WindowsIdentity identity)
        {
            string user = SessionText(WtsUserName), domain = SessionText(WtsDomainName);
            if (user.Length == 0 || domain.Length == 0 || identity.User == null) return false;
            try { return identity.User.Equals(new NTAccount(domain, user).Translate(typeof(SecurityIdentifier))); }
            catch (SystemException) { return false; }
        }

#if NET
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
        private static int? EnableLua()
        {
            try
            {
                using (RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey? policies = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"))
                    return policies?.GetValue("EnableLUA") is int value ? value : (int?)null;
            }
            catch (Exception exception) when (exception is System.IO.IOException || exception is UnauthorizedAccessException || exception is System.Security.SecurityException) { return null; }
        }

        private static string SessionText(int what)
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, CurrentSession, what, out IntPtr text, out _)) return string.Empty;
            try { return Marshal.PtrToStringUni(text) ?? string.Empty; }
            finally { WTSFreeMemory(text); }
        }

        private const int TokenElevationType = 18, CurrentSession = -1, WtsUserName = 5, WtsDomainName = 7;

        [DllImport("advapi32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int length, out int needed);

        [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", CharSet = CharSet.Unicode, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int kind, out IntPtr text, out int bytes);

        [DllImport("wtsapi32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern void WTSFreeMemory(IntPtr memory);
    }
}
