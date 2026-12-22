using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerMCP.Setup
{
    /// <summary>
    /// Removes the copy of setup that Windows Settings runs to uninstall. Windows does not delete a program
    /// while it runs, so the copy is renamed into the account's Temp folder and deleted there. When the copy is
    /// the running program that delete fails, and the next install or uninstall finishes it. No other program
    /// is started and nothing needs an administrator.
    /// </summary>
    internal static class SetupCopy
    {
        private const string Prefix = "KillerMCP-Setup-removed-", Extension = ".exe";
        private const int AccessDenied = 5, SharingViolation = 32, LockViolation = 33;

        /// <summary>Moves the copy out of the way, retrying while another program holds it. On failure the copy
        /// stays where it was, so the caller keeps the uninstall entry and the user can try again.</summary>
        internal static void Remove(string setup, string aside, int retryMilliseconds)
        {
            if (!File.Exists(setup)) return;
            Directory.CreateDirectory(aside);
            string moved = Path.Combine(aside, Prefix + Guid.NewGuid().ToString("N") + Extension);
            var elapsed = Stopwatch.StartNew();
            // No flags: Windows refuses a move to another drive instead of copying the file there. File.Move
            // allows that copy and can leave the original in place.
            while (!MoveFileEx(setup, moved, 0))
            {
                int error = Marshal.GetLastWin32Error();
                bool inUse = error == AccessDenied || error == SharingViolation || error == LockViolation;
                if (!inUse || elapsed.ElapsedMilliseconds >= retryMilliseconds)
                    throw new InvalidOperationException("KillerMCP could not remove its setup file. Close other KillerMCP windows and try again.", new Win32Exception(error));
                Thread.Sleep(250);
            }
            TryDelete(moved);
        }

        /// <summary>Deletes copies that earlier runs moved aside. One that is still running is left for next time.</summary>
        internal static void RemoveLeftovers(string aside)
        {
            string[] files;
            try { files = Directory.GetFiles(aside, Prefix + "*" + Extension); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { return; }
            foreach (string file in files)
            {
                // Windows matches more names than the pattern says, so the whole name is checked.
                string name = Path.GetFileName(file);
                if (name.Length != Prefix.Length + 32 + Extension.Length
                    || !name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || !name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
                    || !Guid.TryParseExact(name.Substring(Prefix.Length, 32), "N", out _)) continue;
                TryDelete(file);
            }
        }

        /// <summary>Clears a setup copy that an earlier uninstall left without its entry or program files. Returns
        /// false, leaving the file alone, unless it is a KillerMCP release. A copy that is itself the running
        /// setup stays, because the install registers it.</summary>
        internal static bool AcceptStranded(string setup, string running, string aside, int retryMilliseconds, Func<string, bool> trusted)
        {
            if (!trusted(setup)) return false;
            if (!Path.GetFullPath(running).Equals(Path.GetFullPath(setup), StringComparison.OrdinalIgnoreCase)) Remove(setup, aside, retryMilliseconds);
            return true;
        }

        private static void TryDelete(string file)
        {
            try { File.Delete(file); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { }
        }

        [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string existing, string moved, uint flags);
    }
}
