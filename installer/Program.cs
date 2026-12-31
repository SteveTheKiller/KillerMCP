using KillerMCP.Controls;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace KillerMCP.Setup
{
    internal static class Program
    {
        private const string PayloadName = "KillerMCP.payload.zip";
        private const string TestRootVariable = "KILLERMCP_TEST_INSTALL_ROOT";
        private const string UninstallRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KillerMCP";
        internal const int MissingRuntimeExitCode = 10;

        /// <summary>True for KillerMCP-Store.exe, whose payload carries its own .NET runtime because the
        /// Microsoft Store installs silently on computers that may not have .NET 10.</summary>
        internal static bool IsStorePackage =>
#if STORE_PACKAGE
            true;
#else
            false;
#endif

        internal static string CurrentVersion
        {
            get
            {
                Version version = Assembly.GetExecutingAssembly().GetName().Version;
                return version.Major + "." + version.Minor + "." + version.Build;
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            KillerMCP.Signing.NativeLoadSafety.Apply();
            KillerFamily.Accessibility.AccessibleControls.Initialize();
            KillerMCP.Controls.SharpEdges.Install();
            string? testRoot = TestRoot();
            bool isolated = testRoot is not null;
            string destination = isolated ? ValidateTestRoot(testRoot!) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "KillerMCP");
            bool silent = args.Any(value => value.Equals("/silent", StringComparison.OrdinalIgnoreCase));
            bool notify = args.Any(value => value.Equals("/notify", StringComparison.OrdinalIgnoreCase));
            bool uninstall = args.Any(value => value.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));
            bool checkUpdate = args.Any(value => value.Equals("/check-update", StringComparison.OrdinalIgnoreCase));
            KillerMCP.Localization.Loc.UseWindowsLanguage();
            if (ElevationRefusal(IsSystem(), isolated) is { } elevated)
            {
                Console.Error.WriteLine(elevated);
                if (!silent) SetupDialog.ShowFailure(elevated);
                return ElevatedExitCode;
            }
            try
            {
                // An update can inherit the installed host's working directory. Windows keeps
                // that directory open even after every host exits, preventing its replacement.
                Environment.CurrentDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
                int waitIndex = Array.FindIndex(args, value => value.Equals("/wait-for", StringComparison.OrdinalIgnoreCase));
                if (waitIndex >= 0 && waitIndex + 1 < args.Length && int.TryParse(args[waitIndex + 1], out int parentId))
                {
                    try { using (Process parent = Process.GetProcessById(parentId)) parent.WaitForExit(30000); }
                    catch (ArgumentException) { }
                }
                if (checkUpdate) return UpdateBootstrap.Check(destination);
                if (uninstall)
                {
                    TaskbarIdentity.UseUninstall();
                    // Nothing is removed yet, so a start that can't draw the question may begin again.
                    if (!silent) KillerFamily.Shell.DrawingGuard.Watch(args, "/uninstall");
                    if (!silent && !SetupDialog.ConfirmUninstall()) return 0;
                    IReadOnlyList<string> warnings = UninstallRegistered(destination);
                    foreach (string warning in warnings) Console.Error.WriteLine(warning);
                    if (!silent && warnings.Count > 0) SetupDialog.ShowUninstalled(ClientWarnings.Text(warnings));
                    return 0;
                }
                if (silent)
                {
                    // An unsigned or tampered setup must not install itself unattended.
                    if (!isolated && !IsTrustedSetup(Assembly.GetExecutingAssembly().Location))
                    {
                        Console.Error.WriteLine("Silent install refused: setup has no valid Authenticode signature.");
                        return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                    }
                    if (!RuntimeReady(isolated)) return MissingRuntimeExitCode;
                    // Install checks this again. A setup that has to leave a client's job loses its error output,
                    // so the reason is given here, where the caller still reads it.
                    OldSetupWindow.Refuse();
                    int? detached = ClientJobEscape.RunOutsideClientJob(args);
                    if (detached.HasValue) return detached.Value;
                    Install(destination, args.Any(value => value.Equals("/allow-downgrade", StringComparison.OrdinalIgnoreCase)), enforceVersion: true);
                    if (notify) NotifySuccess(destination);
                    return 0;
                }
                int? detachedWizard = ClientJobEscape.RunOutsideClientJob(args);
                if (detachedWizard.HasValue) return detachedWizard.Value;
                TaskbarIdentity.UseInstaller();
                KillerFamily.Shell.DrawingGuard.Watch(args, ClientJobEscape.DetachedArgument);
                return InstallerWizard.Run(destination, isolated);
            }
            catch (Exception exception)
            {
                if (silent) Console.Error.WriteLine("KillerMCP setup failed: " + exception.Message);
                // An update started from the update window or update check has no one reading its console.
                if (!silent || notify) SetupDialog.ShowFailure(exception.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(exception);
            }
        }

        internal const int ElevatedExitCode = 11;

        // KillerMCP installs for one account. Run as SYSTEM, setup would install into the system profile for
        // no person at all, so it stops and says how to run it instead. An elevated administrator run is
        // allowed, because WinGet validation and admin shells start setup that way. It installs into the
        // profile of the account that owns the elevated token, which is a different administrator when a
        // standard user typed that administrator's credentials at the UAC prompt. An isolated test install
        // writes only under its temporary test folder and is allowed.
        internal static string? ElevationRefusal(bool system, bool isolated) => system && !isolated
            ? "KillerMCP installs for your Windows account only, so setup does not run as the SYSTEM account. Start KillerMCP-Setup.exe from your own Windows account. The Chocolatey package handles this for you by running setup as your standard account."
            : null;

        internal static bool IsSystem()
        {
            using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                return identity.IsSystem;
        }

        internal static bool IsAdministrator()
        {
            using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }

        // Client configuration writes the account's agent settings, following links to their targets, and
        // starts agent CLIs found on the account's PATH. Anything a standard process in that profile can plant
        // would then run or be written with an administrator token. An elevated run therefore installs the
        // program files only and leaves client configuration for a normal run. ClientAccessRule names the one
        // exception, a PC with Windows' permission prompt switched off. The warning reaches the console, the
        // wizard and the uninstall report like any other client warning.
        internal static string? ElevatedConfigurationWarning(ClientAccess access, bool isolated, string action, string executable) =>
            isolated ? null : ClientWarnings.Skipped(access, action, executable);

        internal static bool RuntimeReady(bool isolated) => IsStorePackage || HasRuntime10(isolated);

        internal static bool HasRuntime10(bool isolated)
        {
            if (isolated)
            {
                string? test = Environment.GetEnvironmentVariable("KILLERMCP_TEST_RUNTIME");
                if (test == "0") return false;
                if (test == "1") return true;
            }
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "shared", "Microsoft.NETCore.App");
            try { return Directory.Exists(root) && Directory.GetDirectories(root, "10.*").Length > 0; }
            catch { return false; }
        }

        internal static void Install(string destination, bool allowDowngrade = false, bool enforceVersion = false)
        {
            ManifestPaths.EnsureSafeRoot(destination);
            using var installLease = AcquireInstallLease();
            OldSetupWindow.Refuse();
            if (enforceVersion) EnsureVersionAllowed(InstalledVersion(destination), CurrentVersion, allowDowngrade);
            using var repairLease = AcquireRepairLease();
            SetupCopy.RemoveLeftovers(SetupAside(destination));
            ValidateSetupRegistration(destination);
            string parent = Path.GetDirectoryName(destination) ?? throw new InvalidOperationException("The installation directory is unavailable.");
            Directory.CreateDirectory(parent);
            string staging = destination + ".staging-" + Guid.NewGuid().ToString("N");
            string backup = destination + ".previous-" + Guid.NewGuid().ToString("N");
            bool movedPrevious = false;
            try
            {
                RemoveInterruptedRemovals(destination);
                if (Directory.Exists(destination) && !ContainsFiles(destination)) Directory.Delete(destination, true);
                if (Directory.Exists(destination))
                {
                    // A folder that an interrupted uninstall left partly removed is still replaced,
                    // as long as every file in it is one KillerMCP installed.
                    ValidateInstalled(destination, allowLegacy: true, allowMissing: true);
                }
                ExtractAndVerify(staging);
                if (Directory.Exists(destination))
                {
                    // Agent clients start a closed host again on their own, so hosts are closed right before the
                    // folder moves, and once more if one started again in between.
                    CloseRunningProcesses(destination);
                    try { Directory.Move(destination, backup); }
                    catch (IOException) { CloseRunningProcesses(destination); Directory.Move(destination, backup); }
                    movedPrevious = true;
                }
                try { Directory.Move(staging, destination); }
                catch { if (movedPrevious) Directory.Move(backup, destination); throw; }
                try
                {
                    // Clients with commented settings are left for the user, with the exact entry to add.
                    // An update nobody is watching connects no app that doesn't have KillerMCP yet.
                    InstallWarnings = Configure(destination, enforceVersion && movedPrevious ? "update" : "register").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Where(line => line.StartsWith("Warning: ", StringComparison.Ordinal)).ToArray();
                    foreach (string warning in InstallWarnings) Console.Error.WriteLine(warning);
                }
                catch
                {
                    DeleteVerifiedInstallation(destination);
                    if (movedPrevious) Directory.Move(backup, destination);
                    throw;
                }
                RegisterInstalledApp(destination);
                UpdateBootstrap.Register(destination);
                // KillerMCP works without it, so an account that may not write there still gets the install.
                try { StartMenuEntry.Create(StartMenu(destination), destination); }
                catch (Exception exception) { Console.Error.WriteLine("The Start menu entry was not made: " + (exception.InnerException ?? exception).Message); }
                // The new version is in place and registered. A backup that cannot be removed now is left for
                // the next install to clear instead of failing an install that succeeded.
                if (movedPrevious)
                {
                    try { DeleteVerifiedInstallation(backup, allowLegacy: true, allowMissing: true); }
                    catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidDataException || exception is InvalidOperationException) { }
                }
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        // Returns the agent clients that still list KillerMCP because they could not be changed.
        internal static IReadOnlyList<string> Uninstall(string destination, bool removeRegistration)
        {
            ManifestPaths.EnsureSafeRoot(destination);
            using var installLease = AcquireInstallLease();
            return UninstallLeased(destination, removeRegistration);
        }

        private static IReadOnlyList<string> UninstallLeased(string destination, bool removeRegistration)
        {
            ManifestPaths.EnsureSafeRoot(destination);
            using var repairLease = AcquireRepairLease();
            var warnings = new List<string>();
            RemoveInterruptedRemovals(destination);
            if (!Directory.Exists(destination)) return warnings;
            if (!ContainsFiles(destination)) { Directory.Delete(destination, true); return warnings; }
            ValidateInstalled(destination, allowMissing: true);
            if (removeRegistration)
            {
                if (File.Exists(Path.Combine(destination, "KillerMCP.Configure.exe")))
                    warnings.AddRange(Configure(destination, "unregister").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Where(line => line.StartsWith("Warning: ", StringComparison.Ordinal)));
                else warnings.Add(ClientWarnings.ConfiguratorMissing);
            }
            // Agent clients keep the host running; deleting around it would strand a partial folder.
            CloseRunningProcesses(destination);
            DeleteVerifiedInstallation(destination, allowMissing: true);
            return warnings;
        }

        internal static IReadOnlyList<string> InstallWarnings { get; private set; } = Array.Empty<string>();

        internal static IReadOnlyList<string> UninstallRegistered(string destination)
        {
            using var installLease = AcquireInstallLease();
            IReadOnlyList<string> warnings = UninstallLeased(destination, removeRegistration: true);
            ClientWarnings.KeepThrough(() => RemoveInstalledApp(destination), warnings);
            return warnings;
        }

        // KillerMCP installs for one account, so its install lease is a lock file in that account's own
        // KillerMCP folder. The family's machine-wide mutex name could be created or held by another local
        // account to block every install, update and uninstall here.
        internal static IDisposable AcquireInstallLease(string? holdPath = null)
        {
            string path = holdPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerMCP", "install.lock");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (IOException exception) when ((exception.HResult & 0xffff) == 32 || (exception.HResult & 0xffff) == 33)
            {
                // Windows supplies this message in the user's language.
                throw new System.ComponentModel.Win32Exception(KillerFamily.Deployment.InstallerExitCodes.Busy);
            }
        }

        internal static IDisposable AcquireRepairLease(string? holdPath = null)
        {
            string path = holdPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerMCP", "killerbench-repair.hold");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (IOException exception) when ((exception.HResult & 0xffff) == 32 || (exception.HResult & 0xffff) == 33)
            {
                throw new System.ComponentModel.Win32Exception(KillerFamily.Deployment.InstallerExitCodes.Busy, "A KillerBench repair is running. Wait for it to finish before changing KillerMCP.");
            }
        }

        internal static void EnsureVersionAllowed(string? installed, string offered, bool allowDowngrade)
        {
            if (installed == null) return;
            if (!Version.TryParse(installed, out Version? current) || !Version.TryParse(offered, out Version? next))
                throw new InvalidDataException("The installed or offered version could not be verified.");
            if (!allowDowngrade && new Version(next.Major, next.Minor, Math.Max(0, next.Build)) < new Version(current.Major, current.Minor, Math.Max(0, current.Build)))
                throw new System.Security.SecurityException("Silent downgrade refused. Use /allow-downgrade only when an older release is intended.");
        }

        internal static string? InstalledVersion(string destination)
        {
            if (!Directory.Exists(destination) || !ContainsFiles(destination)) return null;
            ValidateInstalled(destination, allowLegacy: true, allowMissing: true);
            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(RegistryPath(destination)))
            {
                string? version = key?.GetValue("DisplayVersion") as string;
                if (!string.IsNullOrWhiteSpace(version)) return version;
            }
            string executable = Path.Combine(destination, "KillerMCP.exe");
            return File.Exists(executable) ? FileVersionInfo.GetVersionInfo(executable).FileVersion : "installed";
        }

        private static string Configure(string destination, string action)
        {
            string executable = Path.Combine(destination, "KillerMCP.exe");
            if (ElevatedConfigurationWarning(ClientAccessRule.Read(), TestRoot() is not null, action, executable) is { } skipped) return skipped;
            string configurator = Path.Combine(destination, "KillerMCP.Configure.exe");
            var start = new ProcessStartInfo(configurator)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = destination,
                Arguments = action + " " + Quote(executable),
            };
            using (Process? process = Process.Start(start))
            {
                if (process == null) throw new InvalidOperationException("KillerMCP client configuration did not start.");
                // Both streams are read at once, so a configurator that fills one cannot stall on the other
                // and the time limit holds while it is still writing.
                Task<string> outputRead = process.StandardOutput.ReadToEndAsync();
                Task<string> errorRead = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(ConfigureTimeout()))
                {
                    KillTree(process);
                    throw new TimeoutException("KillerMCP client configuration did not finish in time. Close agent clients such as Codex and run setup again.");
                }
                process.WaitForExit();
                // A program the configurator started can keep its output open after it exits.
                Task.WaitAll(new Task[] { outputRead, errorRead }, 5000);
                string output = outputRead.Status == TaskStatus.RanToCompletion ? outputRead.Result : string.Empty;
                string error = errorRead.Status == TaskStatus.RanToCompletion ? errorRead.Result : string.Empty;
                if (ClientWarnings.Refused(process.ExitCode, IsAdministrator(), action, executable) is { } refused) return refused;
                if (process.ExitCode != 0) throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? output.Trim() : error.Trim());
                return output;
            }
        }

        // Above the configurator's own limits for each Codex call, so only a configurator that has stopped
        // responding reaches it. An isolated test install can shorten it.
        private static int ConfigureTimeout()
        {
            if (TestRoot() is not null
                && int.TryParse(Environment.GetEnvironmentVariable("KILLERMCP_TEST_CONFIGURE_TIMEOUT_MS"), out int test) && test > 0) return test;
            return 150000;
        }

        // The configurator runs Codex, which has to stop with it.
        private static void KillTree(Process process)
        {
            using var descendants = ConfiguratorProcessTree.Capture(process);
            bool stoppedTree = false;
            try
            {
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/PID " + process.Id + " /T /F") { UseShellExecute = false, CreateNoWindow = true };
                using (Process? killer = Process.Start(start)) stoppedTree = killer != null && killer.WaitForExit(10000) && killer.ExitCode == 0;
            }
            catch (System.ComponentModel.Win32Exception) { }
            if (!stoppedTree) descendants.TerminateRemaining();
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception exception) when (exception is InvalidOperationException || exception is System.ComponentModel.Win32Exception) { }
        }

        private static void NotifySuccess(string destination)
        {
            string notifier = Path.Combine(destination, "KillerMCP.Notify.exe");
            if (!File.Exists(notifier)) return;
            Process.Start(new ProcessStartInfo(notifier, "--updated --version " + Quote(CurrentVersion)) { UseShellExecute = true });
        }

        private static void CloseRunningProcesses(string destination)
        {
            string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            int currentProcessId = Process.GetCurrentProcess().Id;
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    if (process.Id == currentProcessId) continue;
                    string? executable;
                    try { executable = process.MainModule?.FileName; }
                    catch { continue; }
                    if (string.IsNullOrWhiteSpace(executable) || !Path.GetFullPath(executable).StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        process.Kill();
                        if (!process.WaitForExit(10000)) throw new TimeoutException();
                    }
                    catch (Exception exception)
                    {
                        throw new InvalidOperationException("KillerMCP could not close its running host. Close connected agent clients and try again.", exception);
                    }
                }
            }
        }

        private static void ExtractAndVerify(string staging)
        {
            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadName) ?? throw new InvalidOperationException("The installer payload is missing."))
            using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
            {
                Directory.CreateDirectory(staging);
                string root = Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string target = Path.GetFullPath(Path.Combine(staging, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The package contains an unsafe path.");
                    Directory.CreateDirectory(Path.GetDirectoryName(target) ?? staging);
                    using (Stream input = entry.Open())
                    using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None)) input.CopyTo(output);
                }
            }
            ValidateInstalled(staging);
        }

        // allowMissing accepts a folder that lost some listed files to an interrupted removal.
        // Every file still present has to be listed and match its hash either way.
        private static Manifest ValidateInstalled(string destination, bool allowLegacy = false, bool allowMissing = false)
        {
            ManifestPaths.EnsureSafeRoot(destination);
            string manifestPath = Path.Combine(destination, "manifest.json");
            var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            Manifest manifest = serializer.Deserialize<Manifest>(File.ReadAllText(manifestPath)) ?? throw new InvalidDataException("The installation manifest is invalid.");
            Dictionary<string, ManifestFile> files = manifest.files ?? throw new InvalidDataException("The installation manifest does not list any files.");
            bool native = files.ContainsKey("KillerMCP.exe") && files.ContainsKey("KillerMCP.Configure.exe");
            bool legacy = files.ContainsKey("node.exe") && files.ContainsKey("killermcp.mjs") && files.ContainsKey("killertools.mjs");
            if (!native && !(allowLegacy && legacy)) throw new InvalidDataException("The package does not contain a supported KillerMCP runtime.");
            // A listed name that would reach outside the folder is refused before any file is read or deleted.
            foreach (string name in files.Keys)
                if (ManifestPaths.Resolve(destination, name) == null) throw new InvalidDataException("The installation manifest lists a file outside the KillerMCP folder: " + name);
            // KillerMCP installs no links, and following one could reach folders outside, so a folder holding one is
            // left for the user instead of being checked or removed.
            if (ManifestPaths.Links(destination).Any()) throw new InvalidOperationException("The installation folder contains a link or junction KillerMCP did not install.");
            string[] actual = ManifestPaths.Files(destination).Select(path => path.Substring(destination.Length).TrimStart(Path.DirectorySeparatorChar).Replace('\\', '/')).Where(name => name != "manifest.json").ToArray();
            if (actual.Any(name => !files.ContainsKey(name))) throw new InvalidOperationException("The installation folder contains files outside the KillerMCP manifest.");
            foreach (KeyValuePair<string, ManifestFile> item in files)
            {
                string path = ManifestPaths.Resolve(destination, item.Key)!;
                if (allowMissing && !File.Exists(path)) continue;
                if (!File.Exists(path) || new FileInfo(path).Length != item.Value.bytes || !Sha256(path).Equals(item.Value.sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Package verification failed for " + item.Key);
            }
            return manifest;
        }

        // The folder is renamed before anything is deleted. A file that is still in use makes the rename
        // fail with every file in place, and a removal that stops partway leaves only the renamed folder,
        // which the next install or uninstall finishes removing.
        private static void DeleteVerifiedInstallation(string destination, bool allowLegacy = false, bool allowMissing = false)
        {
            ValidateInstalled(destination, allowLegacy, allowMissing);
            string removing = destination + ".removing-" + Guid.NewGuid().ToString("N");
            Directory.Move(destination, removing);
            Manifest manifest;
            try { manifest = ValidateInstalled(removing, allowLegacy, allowMissing); }
            catch { Directory.Move(removing, destination); throw; }
            DeleteListedFiles(removing, manifest);
        }

        private static void DeleteListedFiles(string folder, Manifest manifest)
        {
            ManifestPaths.EnsureSafeRoot(folder);
            foreach (string name in manifest.files!.Keys)
            {
                string path = ManifestPaths.Resolve(folder, name) ?? throw new InvalidDataException("The installation manifest lists a file outside the KillerMCP folder: " + name);
                if (File.Exists(path)) File.Delete(path);
            }
            File.Delete(Path.Combine(folder, "manifest.json"));
            foreach (string directory in ManifestPaths.Folders(folder).OrderByDescending(value => value.Length)) Directory.Delete(directory);
            Directory.Delete(folder);
        }

        // Finishes removals that an earlier setup started but could not complete, and removes backups an
        // earlier upgrade could not delete. A folder that holds anything KillerMCP did not install is left alone.
        private static void RemoveInterruptedRemovals(string destination)
        {
            string? parent = Path.GetDirectoryName(destination);
            if (parent == null || !Directory.Exists(parent)) return;
            string name = Path.GetFileName(destination);
            foreach (string folder in Directory.GetDirectories(parent, name + ".removing-*").Concat(Directory.GetDirectories(parent, name + ".previous-*")))
            {
                try
                {
                    if (!ContainsFiles(folder)) { Directory.Delete(folder, true); continue; }
                    DeleteListedFiles(folder, ValidateInstalled(folder, allowLegacy: true, allowMissing: true));
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidDataException || exception is InvalidOperationException) { }
            }
        }

        // A link counts as content, so a leftover folder holding one is never removed as empty.
        private static bool ContainsFiles(string folder) => ManifestPaths.Files(folder).Any() || ManifestPaths.Links(folder).Any();

        private static string SetupCopyPath(string destination) => destination + "-Setup.exe";
        // A test root persisted in the user's registry environment also reaches an elevated run, so only one
        // set for this process counts as isolation. A planted value is ignored everywhere, so the install,
        // its uninstall entry and its update check all land in the same real or test place.
        internal static string? TestRoot()
        {
            string? root = Environment.GetEnvironmentVariable(TestRootVariable);
            if (string.IsNullOrWhiteSpace(root)
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(TestRootVariable, EnvironmentVariableTarget.User))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(TestRootVariable, EnvironmentVariableTarget.Machine)))
                return null;
            return root;
        }

        private static string RegistryPath(string destination) => TestRoot() is null ? UninstallRegistryPath : @"Software\KillerMCP\InstallerTests\" + Path.GetFileName(Path.GetDirectoryName(destination));

        // A test install keeps its Start menu entry inside its own folder.
        private static string StartMenu(string destination) => TestRoot() is null
            ? Environment.GetFolderPath(Environment.SpecialFolder.Programs)
            : Path.Combine(Path.GetDirectoryName(destination)!, "Start Menu");

        private static void RegisterInstalledApp(string destination)
        {
            string setup = SetupCopyPath(destination);
            string source = Assembly.GetExecutingAssembly().Location;
            if (!Path.GetFullPath(source).Equals(Path.GetFullPath(setup), StringComparison.OrdinalIgnoreCase)) File.Copy(source, setup, true);
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath(destination)) ?? throw new InvalidOperationException("Could not create the KillerMCP uninstall entry."))
            {
                key.SetValue("DisplayName", "KillerMCP");
                key.SetValue("DisplayVersion", CurrentVersion);
                key.SetValue("Publisher", "Steve the Killer");
                key.SetValue("InstallLocation", destination);
                key.SetValue("DisplayIcon", setup + ",0");
                key.SetValue("UninstallString", QuoteProgram(setup) + " /uninstall");
                key.SetValue("QuietUninstallString", QuoteProgram(setup) + " /silent /uninstall");
                key.SetValue("SetupSha256", Sha256(setup));
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath(destination)) ?? throw new InvalidOperationException("KillerMCP could not verify its uninstall entry."))
            {
                if (!string.Equals(key.GetValue("DisplayVersion") as string, CurrentVersion, StringComparison.Ordinal)
                    || !string.Equals(key.GetValue("SetupSha256") as string, Sha256(setup), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("KillerMCP could not verify its updated uninstall entry.");
                }
            }
        }

        private static void ValidateSetupRegistration(string destination)
        {
            string setup = SetupCopyPath(destination);
            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(RegistryPath(destination)))
            {
                if (!File.Exists(setup))
                {
                    if (key == null || IsOrphanedEntry(destination, setup, key)) return;
                    throw new InvalidOperationException("The installed KillerMCP setup file is missing, and its uninstall entry names a different folder. Remove the entry under HKCU\\" + RegistryPath(destination) + " and run setup again.");
                }
                if (key != null && string.Equals(key.GetValue("SetupSha256") as string, Sha256(setup), StringComparison.OrdinalIgnoreCase)) return;
                if (key == null && (!Directory.Exists(destination) || !ContainsFiles(destination))
                    && SetupCopy.AcceptStranded(setup, Assembly.GetExecutingAssembly().Location, SetupAside(destination), SetupMoveRetry, IsTrustedSetup)) return;
                if (!IsRecoverableSetup(destination, setup, key)) throw new InvalidOperationException(key == null ? "An unregistered KillerMCP setup file already exists." : "The installed KillerMCP setup file or uninstall entry has changed.");
            }
        }

        // The setup copy beside the folder can be deleted or quarantined while its uninstall entry stays. When
        // the entry is for this folder and the folder holds only KillerMCP files, setup installs again and
        // writes a new copy and entry instead of refusing.
        private static bool IsOrphanedEntry(string destination, string setup, RegistryKey key)
        {
            try
            {
                string? location = key.GetValue("InstallLocation") as string;
                if (string.IsNullOrWhiteSpace(location) || !Path.GetFullPath(location).Equals(Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(key.GetValue("UninstallString") as string, QuoteProgram(setup) + " /uninstall", StringComparison.OrdinalIgnoreCase)) return false;
                if (Directory.Exists(destination) && ContainsFiles(destination)) ValidateInstalled(destination, allowLegacy: true, allowMissing: true);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException || exception is NotSupportedException || exception is InvalidDataException || exception is InvalidOperationException)
            {
                return false;
            }
        }

        private static bool IsRecoverableSetup(string destination, string setup, RegistryKey? key)
        {
            try
            {
                Manifest manifest = ValidateInstalled(destination, allowLegacy: true);
                Dictionary<string, ManifestFile> files = manifest.files!;
                bool legacy = files.ContainsKey("node.exe") && files.ContainsKey("killermcp.mjs") && files.ContainsKey("killertools.mjs");
                FileVersionInfo information = FileVersionInfo.GetVersionInfo(setup);
                if (!string.Equals(information.ProductName, "KillerMCP-Setup", StringComparison.Ordinal)) return false;
                if (key == null) return legacy;
                bool sameEntry = Path.GetFullPath(key.GetValue("InstallLocation") as string ?? string.Empty).Equals(Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)
                    && string.Equals(key.GetValue("UninstallString") as string, QuoteProgram(setup) + " /uninstall", StringComparison.OrdinalIgnoreCase);
                if (!sameEntry
                    || !Version.TryParse(CurrentVersion, out Version? currentVersion)
                    || !Version.TryParse(information.FileVersion, out Version? setupVersion)
                    || setupVersion.Revision != 0) return false;
                if (Version.TryParse(key.GetValue("DisplayVersion") as string, out Version? registeredVersion)
                    && registeredVersion < currentVersion
                    && setupVersion.Major == currentVersion.Major
                    && setupVersion.Minor == currentVersion.Minor
                    && setupVersion.Build >= registeredVersion.Build
                    && setupVersion.Build <= currentVersion.Build
                    && (setupVersion.Build == currentVersion.Build || IsTrustedSetup(setup))) return true;
                return IsStaleRegistration(destination, setup, setupVersion, currentVersion);
            }
            catch { return false; }
        }

        // Two installs that overlapped before setup took its single-install lease could leave the
        // entry naming an older release than the verified files and setup copy beside it. When the
        // setup copy is the signed release of the installed host, only the entry is stale, so the
        // upgrade rewrites it instead of refusing.
        private static bool IsStaleRegistration(string destination, string setup, Version setupVersion, Version currentVersion)
        {
            string host = Path.Combine(destination, "KillerMCP.exe");
            var setupRelease = new Version(setupVersion.Major, setupVersion.Minor, setupVersion.Build);
            return File.Exists(host)
                && Version.TryParse(FileVersionInfo.GetVersionInfo(host).FileVersion, out Version? hostVersion)
                && hostVersion == setupVersion
                && setupRelease <= currentVersion
                && IsTrustedSetup(setup);
        }

        private static bool IsTrustedSetup(string setup) => KillerMCP.Signing.ReleaseSignature.IsKillerMcpRelease(setup);

        // The entry goes last. If the setup copy cannot be moved, the entry still names it, so the user can
        // uninstall again to finish.
        private static void RemoveInstalledApp(string destination)
        {
            string aside = SetupAside(destination);
            SetupCopy.RemoveLeftovers(aside);
            UpdateBootstrap.Unregister(destination);
            try { StartMenuEntry.Remove(StartMenu(destination), destination); }
            catch (Exception exception) { Console.Error.WriteLine("The Start menu entry was not removed: " + (exception.InnerException ?? exception).Message); }
            SetupCopy.Remove(SetupCopyPath(destination), aside, SetupMoveRetry);
            Registry.CurrentUser.DeleteSubKeyTree(RegistryPath(destination), false);
        }

        // How long setup waits for another program, such as a virus scanner, to let go of the setup copy.
        private const int SetupMoveRetry = 5000;

        // The setup copy is renamed, never copied, so this has to be on its drive. The Temp folder beside
        // Programs is; the one in the TEMP variable can be on another. A test install stays inside its own folder.
        private static string SetupAside(string destination) => TestRoot() is null
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")
            : Path.GetDirectoryName(destination)!;

        private static string ValidateTestRoot(string value)
        {
            string root = Path.GetFullPath(value);
            string temporary = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!root.StartsWith(temporary, StringComparison.OrdinalIgnoreCase) || root.TrimEnd(Path.DirectorySeparatorChar).Equals(temporary.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("The test install directory must be inside the temporary directory.");
            return root;
        }

        private static string Sha256(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var algorithm = SHA256.Create()) return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", string.Empty);
        }
        // Reuses the parser-exact quoting, so a value ending in a backslash cannot swallow the closing quote.
        internal static string Quote(string value) => ClientJobEscape.Argument(value);

        // The program at the start of a stored command is always quoted, so Windows never searches shorter
        // paths for it, and the value matches what earlier versions wrote. Windows paths cannot contain quotes.
        internal static string QuoteProgram(string path) => "\"" + path + "\"";

        private sealed class Manifest { public Dictionary<string, ManifestFile>? files { get; set; } }
        private sealed class ManifestFile { public long bytes { get; set; } public string? sha256 { get; set; } }

    }
}
