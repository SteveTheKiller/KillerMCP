using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using KillerMCP.Setup;

// "Connect AI apps" in the Start menu, for accounts whose name has letters that this computer's own code page lacks.
// Everything happens in a test folder, never in the real Start menu.
internal static class StartMenuChecks
{
    private const string FileName = "Connect AI apps.lnk";

    // Western, Polish, Greek and Japanese. No code page of Windows has all four.
    public static void EveryLetter() => InFolder(root =>
    {
        foreach (string account in new[] { "J\u00FCrgen", "\u0141ukasz", "\u03A9\u03BC\u03AD\u03B3\u03B1", "\u5C71\u7530" })
        {
            string menu = Path.Combine(root, account, "Start Menu"), destination = Installed(root, account), entry = Path.Combine(menu, FileName);
            // Setup's window installs on a worker thread, an unattended install on the main one.
            Task.Run(() => StartMenuEntry.Create(menu, destination)).GetAwaiter().GetResult();
            StartMenuEntry.Create(menu, destination);
            Same(true, File.Exists(entry), account);
            Same(Path.Combine(destination, "KillerMCP.Notify.exe"), StartMenuEntry.Target(entry), account);
            Same("--connect-ai-apps", StartMenuEntry.Arguments(entry), account);
            // The folder, the icon and the description are read from the file itself.
            string saved = Encoding.Unicode.GetString(File.ReadAllBytes(entry)), shifted = Encoding.Unicode.GetString(File.ReadAllBytes(entry).Skip(1).ToArray());
            foreach (string text in new[] { destination, Path.Combine(destination, "KillerMCP.Notify.exe"), "KillerMCP" })
                Same(true, saved.Contains(text) || shifted.Contains(text), text);
            StartMenuEntry.Remove(menu, destination);
            Same(false, File.Exists(entry), account);
        }
    });

    // 2.1.0's first builds made it with WScript.Shell.
    public static void MadeBefore() => InFolder(root =>
    {
        string menu = Directory.CreateDirectory(Path.Combine(root, "Start Menu")).FullName, destination = Installed(root, "Steve"), entry = Path.Combine(menu, FileName);
        string program = Path.Combine(destination, "KillerMCP.Notify.exe"), other = Path.Combine(Installed(root, "Other"), "KillerMCP.Notify.exe");
        OldEntry(entry, program);
        Same(program, StartMenuEntry.Target(entry), "an old entry");
        StartMenuEntry.Create(menu, destination);
        Same("--connect-ai-apps", StartMenuEntry.Arguments(entry), "an old entry after an update");
        File.Delete(entry);
        OldEntry(entry, program);
        Directory.Delete(destination, true);
        StartMenuEntry.Remove(menu, destination);
        Same(false, File.Exists(entry), "an old entry after an uninstall");
        OldEntry(entry, other);
        StartMenuEntry.Create(menu, destination);
        StartMenuEntry.Remove(menu, destination);
        Same(other, StartMenuEntry.Target(entry), "somebody else's entry");
    });

    // Setup's last page says it when there is no entry, and no longer after one that worked.
    public static void NotMade() => InFolder(root =>
    {
        string destination = Installed(root, "Steve"), menu = Path.Combine(root, "Start Menu");
        File.WriteAllText(menu, "no folder");
        try { StartMenuEntry.Create(menu, destination); }
        catch (IOException) { }
        Same(true, StartMenuEntry.Failed, "a menu that can't be written");
        File.Delete(menu);
        StartMenuEntry.Create(menu, destination);
        Same(false, StartMenuEntry.Failed, "a menu that can");
    });

    private static string Installed(string root, string account)
    {
        string destination = Directory.CreateDirectory(Path.Combine(root, account, "Programs", "KillerMCP")).FullName;
        File.WriteAllText(Path.Combine(destination, "KillerMCP.Notify.exe"), "fixture");
        return destination;
    }

    private static void OldEntry(string path, string program)
    {
        Type type = Type.GetTypeFromProgID("WScript.Shell", true)!;
        object shell = Activator.CreateInstance(type)!, shortcut = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path })!;
        shortcut.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { program });
        shortcut.GetType().InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { "--old" });
        shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        Marshal.FinalReleaseComObject(shortcut);
        Marshal.FinalReleaseComObject(shell);
    }

    private static void InFolder(Action<string> check)
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kmcp-start-" + Guid.NewGuid().ToString("N"))).FullName;
        try { check(root); }
        finally { Directory.Delete(root, true); }
    }

    private static void Same<T>(T expected, T actual, string about)
    {
        if (!Equals(expected, actual)) throw new InvalidOperationException($"{about}: expected {expected}, got {actual}");
    }
}
