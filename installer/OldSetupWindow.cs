using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using KillerFamily.Deployment;

namespace KillerMCP.Setup
{
    /// <summary>A running program that may be KillerMCP setup.</summary>
    internal sealed class RunningSetup
    {
        private readonly Lazy<string?> _commandLine;

        internal RunningSetup(int id, string? product, Version version, Func<string?> commandLine)
        {
            Id = id;
            Product = product;
            Version = version;
            _commandLine = new Lazy<string?>(commandLine);
        }

        internal int Id { get; }
        internal string? Product { get; }
        internal Version Version { get; }
        /// <summary>Null when Windows does not let this account read it.</summary>
        internal string? CommandLine => _commandLine.Value;
    }

    /// <summary>
    /// Setup before 2.0.1 removes the installed setup file by its path once its own window closes. When a newer
    /// KillerMCP was installed in the meantime, that deletes the new setup file, and Windows can no longer uninstall
    /// KillerMCP. Setup therefore does not install while such a window is open. From 2.0.1 on, setup moves its own
    /// file away instead, so a window left open by a later version does no harm.
    /// </summary>
    internal static class OldSetupWindow
    {
        private const string SetupProduct = "KillerMCP-Setup";
        private const int ClosingTime = 5000;
        private const int QueryLimitedInformation = 0x1000;
        private const uint TokenQuery = 0x0008;
        private static readonly Version FirstHarmless = new Version(2, 0, 1);

        internal static void Refuse()
        {
            using (Process own = Process.GetCurrentProcess()) Refuse(() => Running("KillerMCP"), own.Id, ClosingTime);
        }

        /// <summary>Waits up to <paramref name="wait"/> milliseconds for a window that is just closing.</summary>
        internal static void Refuse(Func<IEnumerable<RunningSetup>> running, int ownId, int wait)
        {
            var waited = Stopwatch.StartNew();
            while (running().Any(item => item.Id != ownId && IsOldWindow(item)))
            {
                if (waited.ElapsedMilliseconds >= wait)
                    throw new Win32Exception(InstallerExitCodes.Busy, "An older KillerMCP Setup window is still open. Close that window and try again.");
                Thread.Sleep(250);
            }
        }

        // The update check at sign-in and unattended runs end by themselves and leave nothing to close. A command line
        // that cannot be read belongs to a setup started as administrator, which may well have a window.
        private static bool IsOldWindow(RunningSetup item) =>
            item.Product == SetupProduct && item.Version < FirstHarmless
            && !Regex.IsMatch(item.CommandLine ?? string.Empty, @"\s/(silent|check-update)(\s|$)", RegexOptions.IgnoreCase);

        /// <summary>This account's running programs whose name contains <paramref name="name"/>.</summary>
        internal static IEnumerable<RunningSetup> Running(string name)
        {
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    if (process.ProcessName.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int id = process.Id;
                    if (ProgramFile(id) is not { } path) continue;
                    FileVersionInfo information;
                    try { information = FileVersionInfo.GetVersionInfo(path); }
                    catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { continue; }
                    yield return new RunningSetup(id, information.ProductName,
                        new Version(information.FileMajorPart, information.FileMinorPart, information.FileBuildPart), () => CommandLine(id));
                }
            }
        }

        // Windows follows the file when it is renamed, so this is where the program is now, not where it started.
        private static string? ProgramFile(int id)
        {
            IntPtr process = OpenProcess(QueryLimitedInformation, false, id);
            if (process == IntPtr.Zero) return null;
            try
            {
                var path = new StringBuilder(32768);
                int length = path.Capacity;
                return QueryFullProcessImageName(process, 0, path, ref length) && !BelongsToAnotherAccount(process) ? path.ToString() : null;
            }
            finally { CloseHandle(process); }
        }

        // KillerMCP installs for one account, so another account's window cannot touch this installation.
        private static bool BelongsToAnotherAccount(IntPtr process)
        {
            if (!OpenProcessToken(process, TokenQuery, out IntPtr token)) return false;
            try
            {
                using (var owner = new WindowsIdentity(token))
                using (var current = WindowsIdentity.GetCurrent())
                    return owner.User != current.User;
            }
            finally { CloseHandle(token); }
        }

        private static string? CommandLine(int id)
        {
            try
            {
                var options = new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(5) };
                using (var search = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2"), new ObjectQuery("SELECT CommandLine FROM Win32_Process WHERE ProcessId = " + id), options))
                using (ManagementObjectCollection found = search.Get())
                    return found.Cast<ManagementBaseObject>().Select(item => item["CommandLine"] as string).FirstOrDefault();
            }
            catch (Exception exception) when (exception is ManagementException || exception is COMException || exception is UnauthorizedAccessException)
            {
                return null;
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(int access, bool inherit, int id);
        [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    }
}
