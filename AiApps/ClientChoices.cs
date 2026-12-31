using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace KillerFamily.AiApps;

/// <summary>
/// What the user decided about each AI app, so a no is asked for once and an update never connects an app again that
/// the user disconnected. The file is in the user's own folder instead of AppData, because Claude's Windows package
/// gives everything it starts a private copy of AppData, where a no would be lost to the other apps.
/// </summary>
internal sealed class ClientChoices
{
    /// <summary>Seen, and the user has not decided. The time of the last question can stand behind it.</summary>
    internal const string New = "new";
    /// <summary>The Killer app was in this app's settings the last time anybody looked. The settings file stands behind it.</summary>
    internal const string Connected = "connected";
    /// <summary>The user said no, disconnected the app, or took the entry out of its settings.</summary>
    internal const string Declined = "declined";

    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(3);
    private readonly string? path;

    /// <param name="path">The file, or null to remember nothing and offer nothing.</param>
    internal ClientChoices(string? path) => this.path = path;

    internal bool Active => path is not null;

    internal static bool IsNew(string? choice) => choice is not null && (choice == New || choice.StartsWith(New + " ", StringComparison.Ordinal));

    internal static bool IsConnected(string? choice) => choice is not null && (choice == Connected || choice.StartsWith(Connected + " ", StringComparison.Ordinal));

    /// <param name="settings">The settings file with the entry, or null for Codex, which keeps its own.</param>
    internal static string ConnectedIn(string? settings) => settings is null ? Connected : Connected + " " + settings;

    /// <summary>The entry was in another settings file than the one the app has now, so its absence here is nobody's no.</summary>
    internal static bool ConnectedElsewhere(string? choice, string? settings) => settings is not null && IsConnected(choice)
        && choice!.Length > Connected.Length && !ClientRegistration.PathEquals(choice[(Connected.Length + 1)..], settings);

    internal static string AskedAt(DateTimeOffset moment) => New + " " + moment.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    /// <summary>The question about this app came up within a day. A time ahead of the clock doesn't count.</summary>
    internal static bool AskedRecently(string? choice, DateTimeOffset now) => IsNew(choice)
        && DateTimeOffset.TryParse(choice![New.Length..], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var asked)
        && now - asked < TimeSpan.FromDays(1) && asked - now < TimeSpan.FromMinutes(5);

    /// <summary>Changes the choices and returns them as saved. Null when they cannot be read or saved.</summary>
    internal IReadOnlyDictionary<string, string>? Update(Action<Dictionary<string, string>> change, bool replaceUnreadable = false)
    {
        if (path is null) return null;
        try
        {
            ClientRegistration.CreatePrivateFolder(Path.GetDirectoryName(path)!);
            using var held = Lock();
            if (held is null) return null;
            if (Read() is not { } choices)
            {
                if (!replaceUnreadable) return null;
                choices = [];
            }
            var before = JsonSerializer.Serialize(choices);
            change(choices);
            var after = JsonSerializer.Serialize(choices);
            if (before != after || replaceUnreadable) Save(after);
            return choices;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Uninstalling the Killer app takes its notes along.</summary>
    internal void Clear()
    {
        if (path is null || !File.Exists(path)) return;
        try
        {
            File.Delete(path);
            var folder = Path.GetDirectoryName(path)!;
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    private Dictionary<string, string>? Read()
    {
        if (!File.Exists(path)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path!)); }
        catch (JsonException) { return null; }
    }

    // Replaced whole, so a stop in between never leaves half a file.
    private void Save(string text)
    {
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var staged = ClientRegistration.CreatePrivate(temporary)) staged.Write(System.Text.Encoding.UTF8.GetBytes(text + Environment.NewLine));
            File.Move(temporary, path!, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    // Several hosts can look at the same moment, and none of them may write over another one's no.
    private FileStream? Lock()
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (waited.Elapsed > LockWait) return null;
                Thread.Sleep(25);
            }
        }
    }
}
