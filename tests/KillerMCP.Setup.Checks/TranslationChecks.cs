using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KillerMCP.Localization;

// The setup, update and approval windows speak 30 languages. A missing key, a lost placeholder or a command that
// was translated would only show up on that language's PC, so every file is checked here. The same goes for a message
// reworded in the code but not in Strings, which the window would silently show in English.
internal static class TranslationChecks
{
    // Text a translation has to carry over as it is, because the user types it, looks for it or knows it by name.
    private static readonly string[] Fixed =
    {
        "KillerMCP", "KillerBench", "KillerPDF", "Codex", "Chocolatey", "GitHub", "Windows Update", "Microsoft Defender", ".NET 10", "SHA256", "DISM", "SFC", "BITS",
        "DNS", "DHCP", "IPv4", "HostNotFound", "NoData", "WMI", "SYSTEM", "HKCU\\", "/allow-downgrade", "KillerMCP-Setup.exe", "KillerMCP.Configure.exe", "\"mcpServers\"",
        "codex mcp remove killermcp", "codex mcp get killermcp",
    };

    // Messages no window shows: a programming error, the test-only install folder and an app name typed wrong in a terminal.
    private static readonly string[] NeverShown = { "KillerMCP can connect", "Unknown update behavior.", "A product name is required.","The test install directory must be inside the tempo", "KillerMCP executable path must be absolute.", "Client configuration and executable paths must be absolute.",
        "its killermcp entry was not found." };

    public static void Run()
    {
        var problems = new List<string>();
        Files(problems);
        Sources(problems);
        Messages(problems);
        Approvals(problems);
        Cultures(problems);
        Loc.Use(Loc.EnglishTag);
        if (problems.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, problems));
        Console.WriteLine("PASS window translations in " + Loc.Tags.Length + " languages");
    }

    private static void Files(List<string> problems)
    {
        var english = Loc.Read(Loc.EnglishTag);
        foreach (var tag in Loc.Tags)
        {
            Dictionary<string, string> text;
            try { text = Loc.Read(tag); }
            catch (Exception exception) { problems.Add(tag + " could not be read: " + exception.Message); continue; }
            foreach (var key in english.Keys.Except(text.Keys)) problems.Add(tag + " has no " + key);
            foreach (var key in text.Keys.Except(english.Keys)) problems.Add(tag + " has an unknown key " + key);
            foreach (var key in english.Keys.Intersect(text.Keys))
            {
                string source = english[key], translated = text[key];
                void Report(string problem) => problems.Add(tag + " " + key + " " + problem + ": " + translated);
                if (translated.Trim().Length == 0 || translated != translated.Trim()) Report("is empty or has outer spaces");
                if (translated.IndexOfAny(new[] { '\u2013', '\u2014', '\r', '\n' }) >= 0) Report("has an en dash, an em dash or a line break");
                if (Placeholders(source) != Placeholders(translated)) Report("has different placeholders");
                foreach (var token in Fixed)
                    if (Count(source, token) > 0 && Count(translated, token) < 1) Report("lost " + token);
                // A heading splits at the product name to draw the wordmark, so the name stays whole and appears as often.
                if (key.EndsWith("Heading", StringComparison.Ordinal) && Count(source, "KillerMCP") != Count(translated, "KillerMCP")) Report("changed the product name");
                if (tag != Loc.EnglishTag && source.Length > 24 && source == translated) Report("is still English");
                // Windows cuts a notification area tip at 127 characters.
                if (key.StartsWith("Str_Tray_", StringComparison.Ordinal) && string.Format(CultureInfo.InvariantCulture, translated, "100.100.100").Length > 127) Report("is too long for the notification area");
            }
        }
    }

    // Both directions: each message in Strings is still worded that way in the code, and each error in the code has its message.
    private static void Sources(List<string> problems)
    {
        var root = AppDomain.CurrentDomain.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerMCP.slnx"))) root = Path.GetDirectoryName(root.TrimEnd('\\')) ?? throw new InvalidOperationException("The repository was not found.");
        var files = new[] { "installer", "Configuration", "AiApps" }.SelectMany(folder => Directory.GetFiles(Path.Combine(root, folder), "*.cs")).Concat(new[] { Path.Combine(root, "Shell", "UpdateInstaller.cs") }).ToArray();
        string Unescape(string text) => Regex.Replace(text, "\\\\([\\\\\"])", "$1");
        // The code for AI apps works for any Killer app, so it takes the names from KillerMCP's entry. Here they are filled in.
        // KillerMCP has no arguments, which picks the end of one message.
        string ReadCode(string file) => Regex.Replace(File.ReadAllText(file), "\"\\s*\\+ \\(entry\\.Arguments\\.Count == 0 \\? \"", string.Empty).Replace("{entry.DisplayName}", "KillerMCP").Replace("{entry.Name}", "killermcp").Replace("{serverName}", "killermcp").Replace("{CodexRemoveCommand}", "codex mcp remove killermcp");
        var code = Unescape(string.Join("\n", files.Select(ReadCode)));
        var messages = Loc.Read(Loc.EnglishTag).Where(item => Loc.MessagePrefixes.Any(prefix => item.Key.StartsWith(prefix, StringComparison.Ordinal))).ToArray();
        foreach (var message in messages)
            foreach (var part in Regex.Split(message.Value, @"\{\d\}|(?<=\.) "))
                if (!code.Contains(part.Trim())) problems.Add(message.Key + " is not worded this way in the code: " + part);
        foreach (var file in files)
            foreach (Match thrown in Regex.Matches(ReadCode(file), "new [A-Za-z0-9.]*Exception\\((?:[A-Za-z.]+, )?\\$?\"((?:[^\"\\\\]|\\\\.)*)\""))
            {
                // A message the code joins from pieces starts the one in Strings; a whole one matches it with its values filled in.
                var part = Regex.Replace(Unescape(thrown.Groups[1].Value), @"\{[^}]*\}", "value").Trim();
                if (!messages.Any(message => message.Value.Contains(part) || Regex.IsMatch(part, @"\A" + Regex.Replace(Regex.Escape(message.Value), @"\\\{\d}", ".+") + @"\z"))
                    && !NeverShown.Any(text => part.StartsWith(text, StringComparison.Ordinal))) problems.Add(Path.GetFileName(file) + " has a message Strings does not: " + part);
            }
        var host = File.ReadAllText(Path.Combine(root, "Features", "KillerBench", "KillerBenchAdapter.cs"));
        foreach (var key in new[] { "Str_Repair_SettingSafe", "Str_Repair_SettingAll" })
            foreach (var part in Regex.Split(Loc.English(key)!, " (?:safe and disruptive|safe) "))
                if (!host.Contains(part)) problems.Add(key + " is not worded this way in the host: " + part);
    }

    private static void Messages(List<string> problems)
    {
        void Same(string expected, string actual) { if (expected != actual) problems.Add("Expected " + expected + ", received " + actual); }
        const string refused = "Cursor already has a different killermcp connection. Its settings were left unchanged.";
        const string skipped = "Cursor was skipped. " + refused;
        Loc.Use(Loc.EnglishTag);
        Same(skipped, Loc.Translate(skipped));
        foreach (var tag in Loc.Tags.Skip(1))
        {
            try { Loc.Use(tag); }
            catch (InvalidOperationException) { continue; }
            // Every message comes back as its own translation, with the values it carried, whatever else it resembles.
            foreach (var item in Loc.Read(Loc.EnglishTag).Where(item => Loc.MessagePrefixes.Any(prefix => item.Key.StartsWith(prefix, StringComparison.Ordinal))))
            {
                var values = new object[] { "Zed-1", "Zed-2", "Zed-3", "Zed-4" };
                Same(Loc.Format(item.Key, values), Loc.Translate(string.Format(CultureInfo.InvariantCulture, item.Value, values)));
            }
            Same(Loc.Format("Str_Client_Skipped", "Cursor", Loc.Format("Str_Client_AlreadyDifferent", "Cursor", "killermcp")), Loc.Translate(skipped));
            Same(Loc.Get("Str_Error_ClientsNotUpdated") + Environment.NewLine + Loc.Format("Str_Client_Skipped", "Cursor", "Access is denied."),
                Loc.Translate(Loc.English("Str_Error_ClientsNotUpdated") + Environment.NewLine + "Cursor was skipped. Access is denied."));
            Same("Access to the path is denied.", Loc.Translate("Access to the path is denied."));
            // Only a right to left language marks the names and numbers inside its text, and the marks never change the letters.
            bool marked = Loc.Format("Str_Client_Skipped", "Cursor 2", "x").IndexOf('\u200E') >= 0;
            if (marked != Loc.RightToLeft) problems.Add(tag + (marked ? " marks" : " does not mark") + " the direction of an inserted name");
            Same(@"C:\Docs 2\a.pdf", Loc.KeepOrder(@"C:\Docs 2\a.pdf").Replace("\u200E", string.Empty).Replace("\u200F", string.Empty));
        }
    }

    // The approval window shows wording it does not know exactly as it arrived, so a translation can never hide a change.
    private static void Approvals(List<string> problems)
    {
        void Same(string expected, string actual) { if (expected != actual) problems.Add("Expected " + expected + ", received " + actual); }
        try { Loc.Use("de-DE"); }
        catch (InvalidOperationException) { return; }
        string title = Loc.English("Str_Repair_cleanup_Title")!, effects = Loc.English("Str_Repair_cleanup_Effects")!, setting = Loc.English("Str_Repair_SettingAll")!;
        Same(Loc.Get("Str_Repair_cleanup_Title"), ApprovalTranslation.Title("cleanup", title, false));
        Same(Loc.Get("Str_Repair_cleanup_Effects") + " " + Loc.Get("Str_Repair_SettingAll"), ApprovalTranslation.Effects("cleanup", effects + " " + setting, false));
        Same(title + " and more", ApprovalTranslation.Title("cleanup", title + " and more", false));
        Same(effects + " Also formats the disk.", ApprovalTranslation.Effects("cleanup", effects + " Also formats the disk.", false));
        Same(title, ApprovalTranslation.Title("dhcp_renew", title, false));
        Same(title, ApprovalTranslation.Title("no_such_action", title, false));
        // The agent's words after a label are never translated, even when they look like wording this program knows.
        Same(Loc.Get("Str_Sign_Reason").Replace("{0}", "Source: {0} trusted"), ApprovalTranslation.SignatureDetails("Reason: Source: {0} trusted"));
        Same("Something new: x", ApprovalTranslation.SignatureDetails("Something new: x"));
    }

    private static void Cultures(List<string> problems)
    {
        foreach (var (culture, tag) in new[] { ("en-GB", "en-US"), ("de-AT", "de-DE"), ("es-MX", "es"), ("pt-PT", "pt-BR"), ("zh-HK", "zh-TW"), ("zh-SG", "zh-CN"), ("nn-NO", "nb-NO"), ("nl-BE", "nl-NL"), ("th-TH", "th-TH"),("ar-EG", "ar"), ("sw-KE", "en-US"), ("fil-PH", "en-US") })
            if (Loc.TagFor(CultureInfo.GetCultureInfo(culture)) is var picked && picked != tag) problems.Add(culture + " picked " + picked + " instead of " + tag);
    }

    private static string Placeholders(string text) => string.Concat(Regex.Matches(text, @"\{[^}]*\}").Cast<Match>().Select(match => match.Value).Distinct().OrderBy(value => value, StringComparer.Ordinal));

    private static int Count(string text, string token)
    {
        int count = 0;
        for (int at = text.IndexOf(token, StringComparison.Ordinal); at >= 0; at = text.IndexOf(token, at + token.Length, StringComparison.Ordinal)) count++;
        return count;
    }
}
