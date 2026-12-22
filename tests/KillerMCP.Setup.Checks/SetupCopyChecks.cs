using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using KillerMCP.Setup;

// Uninstall moves the setup copy into the Temp folder instead of starting another program to delete it. These
// checks use plain files, so nothing is started. A running setup moving itself is checked on the lab machine by
// scripts/Test-WindowsInstaller.ps1.
internal static class SetupCopyChecks
{
    private const int NoRetry = 0;

    public static bool Run(string root)
    {
        var checks = new (string Name, Action<string, string> Check)[]
        {
            ("a setup copy nothing is using is removed whole", Removed),
            ("a missing setup copy is already removed", Missing),
            ("a setup copy in use stays where it was and is reported as busy", Locked),
            ("a setup copy released in time is removed", Released),
            ("a setup copy that can be moved but not deleted is left in the Temp folder until the next run", MovedOnly),
            ("only leftovers with the exact name are deleted", Leftovers),
            ("a stranded setup copy is cleared only when it is a KillerMCP release", Stranded),
            ("installing from the stranded copy itself keeps it", StrandedRunning),
            ("setup never starts PowerShell or a command prompt", NoShell),
        };
        var failures = new List<string>();
        foreach (var (name, check) in checks)
        {
            string folder = Path.Combine(root, "setup-copy-" + Guid.NewGuid().ToString("N"));
            string setup = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Programs")).FullName, "KillerMCP-Setup.exe");
            File.WriteAllText(setup, "fixture");
            // The Temp folder is deliberately absent, because setup creates it when an account has none.
            try { check(setup, Path.Combine(folder, "Temp")); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures.Add("FAIL " + name + ": " + exception.Message); }
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        }
        foreach (string failure in failures) Console.Error.WriteLine(failure);
        return failures.Count == 0;
    }

    private static void Removed(string setup, string aside)
    {
        SetupCopy.Remove(setup, aside, NoRetry);
        Require(!File.Exists(setup), "the setup copy is still in place");
        Require(Files(aside).Length == 0, "a leftover stayed although nothing was using it");
    }

    private static void Missing(string setup, string aside)
    {
        File.Delete(setup);
        SetupCopy.Remove(setup, aside, NoRetry);
        Require(Files(aside).Length == 0, "a file appeared from nowhere");
    }

    private static void Locked(string setup, string aside)
    {
        using (new FileStream(setup, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { SetupCopy.Remove(setup, aside, NoRetry); }
            catch (InvalidOperationException exception)
            {
                Require(exception.InnerException is Win32Exception { NativeErrorCode: 32 }, "the Windows error was lost");
                Require(File.Exists(setup) && Files(aside).Length == 0, "the locked copy was moved or copied");
                return;
            }
        }
        throw new InvalidOperationException("a locked copy was reported as removed");
    }

    private static void Released(string setup, string aside)
    {
        var holder = new FileStream(setup, FileMode.Open, FileAccess.Read, FileShare.None);
        using (new System.Threading.Timer(_ => holder.Dispose(), null, 600, System.Threading.Timeout.Infinite))
            SetupCopy.Remove(setup, aside, 10000);
        Require(!File.Exists(setup), "the setup copy is still in place");
    }

    // A read-only file behaves as a running program should: Windows renames it and refuses to delete it.
    private static void MovedOnly(string setup, string aside)
    {
        File.SetAttributes(setup, FileAttributes.ReadOnly);
        SetupCopy.Remove(setup, aside, NoRetry);
        Require(!File.Exists(setup), "the setup copy is still in place");
        string[] left = Files(aside);
        Require(left.Length == 1 && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(left[0]), @"\AKillerMCP-Setup-removed-[0-9a-f]{32}\.exe\z"), "the moved copy has an unexpected name");
        SetupCopy.RemoveLeftovers(aside);
        Require(Files(aside).Length == 1, "a leftover that cannot be deleted yet did not stay");
        File.SetAttributes(left[0], FileAttributes.Normal);
        SetupCopy.RemoveLeftovers(aside);
        Require(Files(aside).Length == 0, "the next run did not delete the leftover");
    }

    private static void Leftovers(string setup, string aside)
    {
        SetupCopy.RemoveLeftovers(aside);
        Directory.CreateDirectory(aside);
        string id = Guid.NewGuid().ToString("N");
        string[] keep = { "KillerMCP-Setup.exe", "KillerMCP-Setup-removed-.exe", "KillerMCP-Setup-removed-notes.exe", "KillerMCP-Setup-removed-" + id + ".exe.txt", "KillerMCP-Setup-removed-" + id + "0.exe", "My KillerMCP-Setup-removed-" + id + ".exe" };
        foreach (string name in keep.Concat(new[] { "KillerMCP-Setup-removed-" + id + ".exe" })) File.WriteAllText(Path.Combine(aside, name), "fixture");
        SetupCopy.RemoveLeftovers(aside);
        Require(Files(aside).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(keep.OrderBy(name => name, StringComparer.Ordinal)), "left " + string.Join(", ", Files(aside).Select(Path.GetFileName)));
    }

    private static void Stranded(string setup, string aside)
    {
        string running = Path.Combine(Path.GetDirectoryName(aside)!, "Downloads", "KillerMCP-Setup.exe");
        Require(!SetupCopy.AcceptStranded(setup, running, aside, NoRetry, _ => false) && File.Exists(setup), "an unsigned copy was accepted or moved");
        Require(SetupCopy.AcceptStranded(setup, running, aside, NoRetry, path => path == setup), "a KillerMCP release was refused");
        Require(!File.Exists(setup), "the accepted copy was not cleared");
    }

    private static void StrandedRunning(string setup, string aside)
    {
        Require(SetupCopy.AcceptStranded(setup, setup.ToUpperInvariant(), aside, NoRetry, _ => true), "the copy was refused");
        Require(File.Exists(setup), "setup moved the program it is installing from");
        Require(!SetupCopy.AcceptStranded(setup, setup, aside, NoRetry, _ => false), "an unsigned copy was accepted because it was running");
    }

    private static void NoShell(string setup, string aside)
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerMCP.slnx"))) root = Path.GetDirectoryName(root.TrimEnd('\\')) ?? throw new InvalidOperationException("the repository was not found");
        string[] found = Directory.GetFiles(Path.Combine(root, "installer"), "*.cs")
            .Where(file => new[] { "powershell", "pwsh", "cmd.exe", "EncodedCommand" }.Any(shell => File.ReadAllText(file).IndexOf(shell, StringComparison.OrdinalIgnoreCase) >= 0))
            .Select(Path.GetFileName).ToArray();
        Require(found.Length == 0, "found in " + string.Join(", ", found));
    }

    private static string[] Files(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder) : Array.Empty<string>();

    private static void Require(bool condition, string problem)
    {
        if (!condition) throw new InvalidOperationException(problem);
    }
}
