namespace KillerMCP.Configuration;

/// <param name="State">connected, notConnected, notInstalled or needsAttention.</param>
/// <param name="Offer">True for an installed app without KillerMCP that the user has not decided about.</param>
/// <param name="Note">Why the app needs attention, or what stands in the way of connecting it.</param>
public sealed record ClientStatus(string Name, string State, bool Offer, string? Note);

public static partial class ClientConfiguration
{
    internal const string Connected = "connected", NotConnected = "notConnected", NotInstalled = "notInstalled", NeedsAttention = "needsAttention";

    /// <summary>Every AI app KillerMCP can connect, in the order they are shown.</summary>
    public static readonly IReadOnlyList<string> SupportedApps =
        ["Claude Code", "Claude Desktop", "Codex", "Cursor", "GitHub Copilot", "Gemini CLI", "Antigravity", "Windsurf"];

    /// <summary>Where every supported app stands. Changes no app's settings.</summary>
    public static IReadOnlyList<ClientStatus> Status(string executablePath, IReadOnlyDictionary<string, string?>? environment = null)
    {
        var values = environment ?? ReadEnvironment();
        var candidates = Candidates(values);
        var found = SupportedApps.Select(name =>
        {
            if (name == "Codex")
            {
                var codex = FindCodex(values);
                var (codexState, codexNote) = codex is not null ? CodexState(codex, executablePath)
                    : CodexScript(values) is { } script ? (NeedsAttention, UnusableCodex(script, "codex mcp add killermcp -- " + Quote(executablePath))) : (NotInstalled, null);
                return (Name: name, State: codexState, Note: codexNote, Certain: true);
            }
            var candidate = candidates.Single(item => item.Client.Name == name);
            var (state, note) = candidate.Installed ? JsonState(candidate.Client, executablePath) : (NotInstalled, null);
            return (Name: name, State: state, Note: note, Certain: candidate.Certain);
        }).ToArray();
        var choices = Choices(values).Update(saved =>
        {
            foreach (var app in found)
            {
                // An app that is gone is new again when it comes back.
                if (app.State == NotInstalled) saved.Remove(app.Name);
                else if (app.State == Connected) saved[app.Name] = ClientChoices.Connected;
                else if (app.State != NotConnected) continue;
                else if (saved.GetValueOrDefault(app.Name) is ClientChoices.Connected) saved[app.Name] = ClientChoices.Declined;
                else if (app.Certain) saved.TryAdd(app.Name, ClientChoices.New);
            }
        });
        // Only a choice that was saved is offered, so a no can be remembered as well.
        return [.. found.Select(app => new ClientStatus(app.Name, app.State,
            app.State == NotConnected && app.Certain && ClientChoices.IsNew(choices?.GetValueOrDefault(app.Name)), app.Note))];
    }

    /// <summary>The app whose offer window should open now, or null. Naming it counts as asking, so of several hosts that
    /// look at the same moment only one shows it, and an app nobody answered for comes up again after a day.</summary>
    public static string? NextOffer(string executablePath, IReadOnlyDictionary<string, string?>? environment = null, DateTimeOffset? now = null)
    {
        var values = environment ?? ReadEnvironment();
        var moment = now ?? DateTimeOffset.UtcNow;
        var missing = NotFound(values);
        var choices = Choices(values);
        var saved = choices.Update(all => { foreach (var name in missing) all.Remove(name); });
        // Every host asks this when it starts. The full look starts Codex, so it waits for an app nobody decided about.
        if (saved is null || saved.Values.Any(choice => ClientChoices.AskedRecently(choice, moment))
            || SupportedApps.Except(missing).All(name => saved.TryGetValue(name, out var choice) && !ClientChoices.IsNew(choice))) return null;
        if (Status(executablePath, values).FirstOrDefault(app => app.Offer) is not { } next) return null;
        bool mine = false;
        var asked = choices.Update(all =>
        {
            if (!ClientChoices.IsNew(all.GetValueOrDefault(next.Name)) || all.Values.Any(choice => ClientChoices.AskedRecently(choice, moment))) return;
            all[next.Name] = ClientChoices.AskedAt(moment);
            mine = true;
        });
        return mine && asked is not null ? next.Name : null;
    }

    /// <summary>The supported apps that are not on this computer. Starts nothing, so setup can say it at no cost.</summary>
    public static IReadOnlyList<string> NotFound(IReadOnlyDictionary<string, string?>? environment = null)
    {
        var values = environment ?? ReadEnvironment();
        var installed = JsonClients(values).Select(client => client.Name).ToHashSet(StringComparer.Ordinal);
        if (FindCodex(values) is not null || CodexScript(values) is not null) installed.Add("Codex");
        return [.. SupportedApps.Where(name => !installed.Contains(name))];
    }

    /// <summary>Connects one app because the user asked for it, and says what to do next.</summary>
    public static string Connect(string executablePath, string app, IReadOnlyDictionary<string, string?>? environment = null)
    {
        var values = environment ?? ReadEnvironment();
        var name = SupportedApp(app);
        string message;
        bool changed;
        if (name == "Codex")
        {
            var codex = InstalledCodex(values, "codex mcp add killermcp -- " + Quote(executablePath));
            message = RegisterCodex(codex, executablePath);
            if (message.StartsWith(WarningPrefix, StringComparison.Ordinal)) throw new InvalidOperationException(message[WarningPrefix.Length..]);
            changed = message.StartsWith("KillerMCP was ", StringComparison.Ordinal);
        }
        else
        {
            var client = InstalledClient(values, name);
            (message, var change) = ClientRegistration.RegisterTracked(client.Path, client.Name, executablePath, client.IncludeStdioType, ServerName(client));
            changed = change is not null;
        }
        Choices(values).Update(saved => saved[name] = ClientChoices.Connected, replaceUnreadable: true);
        return changed ? $"{message} Restart {name} to use it." : message;
    }

    /// <summary>Takes KillerMCP out of one app, which no update connects again.</summary>
    public static string Disconnect(string executablePath, string app, IReadOnlyDictionary<string, string?>? environment = null)
    {
        var values = environment ?? ReadEnvironment();
        var name = SupportedApp(app);
        bool changed;
        if (name == "Codex") changed = RemoveCodex(InstalledCodex(values, "codex mcp remove killermcp"), executablePath).StartsWith("KillerMCP was ", StringComparison.Ordinal);
        else
        {
            changed = false;
            foreach (var client in WithOldAntigravityFile([InstalledClient(values, name)], values).Where(client => client.Name == name))
                changed |= ClientRegistration.RemoveJsonClient(client.Path, client.Name, executablePath, client.IncludeStdioType, ServerName(client));
        }
        var remembered = Remember(values, name);
        return (changed ? $"KillerMCP was removed from {name}. Restart {name} to finish." : $"{name} has no KillerMCP connection.") + remembered;
    }

    /// <summary>Remembers that the user does not want this app connected.</summary>
    public static string Decline(string app, IReadOnlyDictionary<string, string?>? environment = null)
    {
        var name = SupportedApp(app);
        var problem = Remember(environment ?? ReadEnvironment(), name);
        return problem.Length > 0 ? problem.Trim() : $"KillerMCP won't offer to connect {name} again.";
    }

    private static string Remember(IReadOnlyDictionary<string, string?> values, string name)
    {
        var choices = Choices(values);
        return !choices.Active || choices.Update(saved => saved[name] = ClientChoices.Declined, replaceUnreadable: true) is not null ? string.Empty
            : $" KillerMCP could not save your choice, so setup can connect {name} again.";
    }

    /// <summary>The app's own spelling of a name, so claude-code and Claude Code mean the same one.</summary>
    private static string SupportedApp(string app)
    {
        static string Plain(string text) => new([.. text.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant)]);
        return SupportedApps.FirstOrDefault(name => Plain(name) == Plain(app))
            ?? throw new ArgumentException("KillerMCP can connect " + string.Join(", ", SupportedApps.SkipLast(1)) + " and " + SupportedApps[^1] + ".");
    }

    private static InvalidOperationException Missing(string name) => new($"{name} was not found on this computer.");

    private static JsonClient InstalledClient(IReadOnlyDictionary<string, string?> values, string name) =>
        Candidates(values).Single(item => item.Client.Name == name) is { Installed: true, Client: var client } ? client : throw Missing(name);

    private static string InstalledCodex(IReadOnlyDictionary<string, string?> values, string command) => FindCodex(values)
        ?? throw (CodexScript(values) is { } script ? new InvalidOperationException(UnusableCodex(script, command)) : Missing("Codex"));

    private static (string State, string? Note) JsonState(JsonClient client, string executablePath) =>
        ClientRegistration.Inspect(client.Path, client.Name, executablePath, client.IncludeStdioType, ServerName(client));

    private static (string State, string? Note) CodexState(string codex, string executablePath)
    {
        try
        {
            var existing = Run(codex, ["mcp", "get", "killermcp", "--json"]);
            if (existing.ExitCode != 0)
                return existing.StandardError.Contains("No MCP server named", StringComparison.OrdinalIgnoreCase) ? (NotConnected, null)
                    : (NeedsAttention, "Codex could not read its MCP configuration: " + existing.StandardError.Trim());
            if (MatchesCodex(existing.StandardOutput, executablePath)) return (Connected, null);
            return (NeedsAttention, TryReadLegacyCodex(existing.StandardOutput, executablePath, out _, out _)
                ? ClientRegistration.OlderConnection("Codex") : "Codex already has a different killermcp connection. Its settings were left unchanged.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or IOException or System.ComponentModel.Win32Exception)
        {
            return (NeedsAttention, exception.Message);
        }
    }

    // Apps the user disconnected, or never wanted, which setup and updates leave alone. Only an app with a saved choice
    // is looked at, because asking Codex means starting it.
    private static HashSet<string> LeftAlone(ClientChoices choices, string? codex, IReadOnlyList<JsonClient> clients, string executablePath)
    {
        var alone = new HashSet<string>(StringComparer.Ordinal);
        choices.Update(saved =>
        {
            foreach (var name in saved.Where(item => !ClientChoices.IsNew(item.Value)).Select(item => item.Key).ToArray())
            {
                var state = name == "Codex" ? codex is null ? null : CodexState(codex, executablePath).State
                    : clients.FirstOrDefault(client => client.Name == name) is { } client ? JsonState(client, executablePath).State : null;
                if (state != NotConnected) continue;
                saved[name] = ClientChoices.Declined;
                alone.Add(name);
            }
        });
        return alone;
    }

    private static ClientChoices Choices(IReadOnlyDictionary<string, string?> values)
    {
        if (Value(values, "KILLERMCP_TEST_AI_APPS") is { } redirected) return new(Path.GetFullPath(redirected));
        // A run with redirected settings files is a test, which must not touch the user's own choices.
        if (SettingsOverrides.Any(name => Value(values, name) is not null)) return new(null);
        return new(Path.GetFullPath(Path.Combine(Folders(values).Profile, ".killermcp", "ai-apps.json")));
    }
}
