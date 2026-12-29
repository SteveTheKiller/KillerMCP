using System.Text.Json.Nodes;
using KillerMCP.Configuration;
using Shared = KillerFamily.AiApps;

/// <summary>AiApps with KillerMCP's entry, for the checks of what KillerMCP itself writes.</summary>
internal static class ClientConfiguration
{
    private static readonly Shared.ClientConfiguration Apps = new(KillerMcpEntry.Entry);
    internal static IReadOnlyList<string> SupportedApps => Shared.ClientConfiguration.SupportedApps;
    internal static IReadOnlyList<Shared.ClientStatus> Status(string executable, IReadOnlyDictionary<string, string?>? environment = null) => Apps.Status(executable, environment);
    internal static string? NextOffer(string executable, IReadOnlyDictionary<string, string?>? environment = null, DateTimeOffset? now = null) => Apps.NextOffer(executable, environment, now);
    internal static IReadOnlyList<string> NotFound(IReadOnlyDictionary<string, string?>? environment = null) => Apps.NotFound(environment);
    internal static string Connect(string executable, string app, IReadOnlyDictionary<string, string?>? environment = null) => Apps.Connect(executable, app, environment);
    internal static string Disconnect(string executable, string app, IReadOnlyDictionary<string, string?>? environment = null) => Apps.Disconnect(executable, app, environment);
    internal static string Decline(string app, IReadOnlyDictionary<string, string?>? environment = null) => Apps.Decline(app, environment);
    internal static IReadOnlyList<string> RegisterAll(string executable, IReadOnlyDictionary<string, string?>? environment = null) => Apps.RegisterAll(executable, environment);
    internal static IReadOnlyList<string> UpdateAll(string executable, IReadOnlyDictionary<string, string?>? environment = null) => Apps.UpdateAll(executable, environment);
    internal static IReadOnlyList<string> RemoveAll(string executable, IReadOnlyDictionary<string, string?>? environment = null) => Apps.RemoveAll(executable, environment);
    internal static IReadOnlyList<Shared.JsonClient> JsonClients(IReadOnlyDictionary<string, string?>? environment = null) => Apps.JsonClients(environment);
    internal static string? FindCodex(IReadOnlyDictionary<string, string?> environment) => Shared.ClientConfiguration.FindCodex(environment);
}

/// <inheritdoc cref="ClientConfiguration"/>
internal static class ClientRegistration
{
    private static readonly Shared.ClientRegistration Settings = new(KillerMcpEntry.Entry);
    internal static Action<string>? BeforeReplace { set => Shared.ClientRegistration.BeforeReplace = value; }
    internal static Action<string>? BeforePublish { set => Shared.ClientRegistration.BeforePublish = value; }
    internal static string RegisterJsonClient(string path, string client, string executable, bool includeStdioType = false, string serverName = "killermcp") =>
        Settings.Register(path, client, executable, includeStdioType, serverName).Message;
    internal static bool RemoveJsonClient(string path, string client, string executable, bool includeStdioType = false, string serverName = "killermcp") =>
        Settings.Remove(path, client, executable, includeStdioType, serverName);
    internal static bool Matches(JsonNode? value, string executable, bool includeStdioType = false) => Settings.Matches(value, executable, includeStdioType);
    internal static bool MatchesLegacy(JsonNode? value, string executable, bool includeStdioType = false) => Settings.MatchesOlder(value, executable, includeStdioType);
}
