using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using KillerMCP.Setup;

// AiAppsChecks starts a copy of this program as the configurator, which refuses in UTF-8 as the real one does.
if (args.Length == 3 && args[0] == "disconnect" && args[2] == "--json")
{
    byte[] reason = System.Text.Encoding.UTF8.GetBytes("Refused for J\u00FCrgen."), answer = System.Text.Encoding.UTF8.GetBytes(
        "{\"formatVersion\":1,\"name\":\"Cursor\",\"done\":false,\"note\":\"Refused for J\u00FCrgen.\",\"reason\":\"comments\",\"action\":\"remove\",\"settings\":\"C:\\\\J\u00FCrgen\\\\mcp.json\",\"entryName\":\"killermcp\"}");
    using (var output = Console.OpenStandardOutput()) output.Write(answer, 0, answer.Length);
    using (var error = Console.OpenStandardError()) error.Write(reason, 0, reason.Length);
    Environment.Exit(1);
}
if (SetupTextChecks.Serve(args)) return 0;

// Setup reads, hashes and deletes only what is inside the installation folder, whatever the manifest lists
// and whatever links sit in the folder. These checks run on .NET Framework 4.8, as setup does.
var root = Path.Combine(Path.GetTempPath(), "killermcp-setup-checks-" + Guid.NewGuid().ToString("N"));
var installed = Path.Combine(root, "installed");
var outside = Path.Combine(root, "outside");
Directory.CreateDirectory(Path.Combine(installed, "sub"));
Directory.CreateDirectory(Path.Combine(outside, "empty"));
File.WriteAllText(Path.Combine(installed, "KillerMCP.exe"), "fixture");
File.WriteAllText(Path.Combine(installed, "sub", "a.dll"), "fixture");
File.WriteAllText(Path.Combine(outside, "secret.txt"), "outside");
try
{
    ClientAccessChecks.Run();
    AiAppsChecks.Run(Path.Combine(root, "ai-apps"));
    TranslationChecks.Run();
    SetupTextChecks.Run(Path.Combine(root, "text"));

    // The repair approval shows what the agent chose: the target, the tier and the exact command.
    var approval = KillerMCP.Notify.RepairApprovalText.Parse(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new Dictionary<string, object>
    {
        ["Action"] = "cleanup", ["Title"] = "Permanently remove selected temporary files and caches", ["Tier"] = "Disruptive",
        ["Effects"] = "Permanently deletes files.", ["Target"] = "recycle_bin, user_temp", ["Command"] = "killerbench-cli cleanup --recycle-bin --execute",
    }))));
    Equal("recycle_bin, user_temp", approval?.Target);
    Equal("Disruptive", approval?.Tier);
    Equal("killerbench-cli cleanup --recycle-bin --execute", approval?.Command);
    Equal<object?>(null, KillerMCP.Notify.RepairApprovalText.Parse(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("{\"Title\":\"x\",\"Command\":\"y\"}"))));
    // A KillerPDF signature asks through the same window as its own kind, with signing wording.
    var signature = KillerMCP.Notify.RepairApprovalText.Parse(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new Dictionary<string, object>
    {
        ["Action"] = "killerpdf_sign", ["Title"] = "Sign contract.pdf", ["Tier"] = "Signature",
        ["Effects"] = "Signs a copy.", ["Target"] = "C:\\Docs\\contract-signed.pdf", ["Command"] = "Source: C:\\Docs\\contract.pdf",
    }))));
    Equal("Signature", signature?.Tier);
    Equal(true, signature?.IsSignature);
    Equal("Allow this signature?", signature?.Heading);
    Equal("Allow this repair?", approval?.Heading);
    Equal<object?>(null, KillerMCP.Notify.RepairApprovalText.Parse(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new Dictionary<string, object>
    {
        ["Action"] = "x", ["Title"] = "x", ["Tier"] = "Anything", ["Effects"] = "x", ["Target"] = "x", ["Command"] = "x",
    })))));

    Equal(Path.Combine(installed, "KillerMCP.exe"), ManifestPaths.Resolve(installed, "KillerMCP.exe"));
    Equal(Path.Combine(installed, "sub", "a.dll"), ManifestPaths.Resolve(installed, "sub/a.dll"));
    // Windows drops trailing dots and spaces from a name, so "a." would reach "a"; such names are refused.
    foreach (var unsafeName in new[] { "", "../outside.exe", "sub/../../outside.exe", "/rooted.exe", "C:/Windows/notepad.exe", "C:relative.exe",
        "sub\\a.dll", "a.exe:stream", "manifest.json", "sub//a.dll", "./a.exe", "sub/.", "sub/a.", "sub/a ", "...", "sub /a.dll", "con", "sub/nul.txt" })
        Equal<string?>(null, ManifestPaths.Resolve(installed, unsafeName));

    // A junction to a folder outside, and a file link to a file outside, are never followed.
    Junction(Path.Combine(installed, "joined"), outside);
    Equal<string?>(null, ManifestPaths.Resolve(installed, "joined/secret.txt"));
    var linkedFile = Path.Combine(installed, "linked.txt");
    if (FileLink(linkedFile, Path.Combine(outside, "secret.txt")))
    {
        Equal<string?>(null, ManifestPaths.Resolve(installed, "linked.txt"));
        File.Delete(linkedFile);
    }
    else
    {
        Console.WriteLine("SKIP file link check: this account cannot create symbolic links.");
    }

    // Walking the folder lists links as links and never descends into them.
    var files = ManifestPaths.Files(installed).Select(path => path.Substring(installed.Length + 1)).OrderBy(name => name, StringComparer.Ordinal).ToArray();
    Equal("KillerMCP.exe|sub\\a.dll", string.Join("|", files));
    var links = ManifestPaths.Links(installed).ToArray();
    Equal(1, links.Length);
    Equal(Path.Combine(installed, "joined"), links[0]);
    var folders = ManifestPaths.Folders(installed).ToArray();
    Equal(false, folders.Any(folder => folder.StartsWith(outside, StringComparison.OrdinalIgnoreCase) || folder.IndexOf("empty", StringComparison.OrdinalIgnoreCase) >= 0));
    Equal(true, folders.Contains(Path.Combine(installed, "sub")));
    Equal(false, folders.Contains(Path.Combine(installed, "joined")));

    // A leftover installation name can itself be a junction to another folder.
    Equal<string?>(null, ManifestPaths.Resolve(Path.Combine(installed, "joined"), "secret.txt"));
    Throws<IOException>(() => ManifestPaths.Files(Path.Combine(installed, "joined")).ToArray());

    // A junction that points back at its own folder does not make the walk loop.
    Junction(Path.Combine(installed, "sub", "loop"), installed);
    Equal(2, ManifestPaths.Links(installed).Count());
    Equal(true, Directory.Exists(Path.Combine(outside, "empty")));
    Console.WriteLine("PASS setup stays inside the installation folder on .NET Framework");

    // Setup and the update window share this preferences file. A change keeps the other keys in it and
    // replaces the file whole; a file that cannot be read is treated as the default choice.
    var preferences = Path.Combine(root, "preferences", "update-preferences.json");
    Directory.CreateDirectory(Path.GetDirectoryName(preferences)!);
    File.WriteAllText(preferences, "{ \"Behavior\": \"check\", \"Other\": \"keep\" }");
    UpdatePreferences.Write(preferences, "download");
    Equal("keep", new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(preferences))["Other"] as string);
    Equal("download", UpdatePreferences.Read(preferences));
    Equal(1, Directory.GetFiles(Path.GetDirectoryName(preferences)!).Length);
    File.WriteAllText(preferences, "[]");
    Equal("check", UpdatePreferences.Read(preferences));
    UpdatePreferences.Write(preferences, "off");
    Equal("off", UpdatePreferences.Read(preferences));
    Console.WriteLine("PASS update preference file");

    return SetupCopyChecks.Run(root) & SetupMessageChecks.Run() & OldSetupWindowChecks.Run() ? 0 : 1;
}
finally
{
    // Links are removed first so the cleanup never reaches through them.
    foreach (var link in new[] { Path.Combine(installed, "sub", "loop"), Path.Combine(installed, "joined") })
        if (Directory.Exists(link)) Directory.Delete(link);
    Directory.Delete(root, true);
}

static void Junction(string link, string target)
{
    using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
    process.WaitForExit();
    if (process.ExitCode != 0) throw new InvalidOperationException("Could not create the junction fixture.");
}

static bool FileLink(string link, string target)
{
    using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
    process.WaitForExit();
    return process.ExitCode == 0;
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}, received {actual}.");
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name);
}
