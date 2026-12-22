namespace KillerMCP;

public static class AppDiscovery
{
    private sealed record Definition(string Variable, string Directory, string Executable);

    private static readonly IReadOnlyDictionary<string, Definition> Apps = new Dictionary<string, Definition>(StringComparer.OrdinalIgnoreCase)
    {
        ["killendar"] = new("KILLENDAR_CLI", "Killendar", "Killendar.exe"),
        ["killerbench"] = new("KILLERBENCH_CLI", "KillerBench", "killerbench-cli.exe"),
        ["killernotes"] = new("KILLERNOTES_CLI", "KillerNotes", "KillerNotes.exe"),
        ["killerpdf"] = new("KILLERPDF_CLI", "KillerPDF", "KillerPDF.App.exe"),
        ["killerscan"] = new("KILLERSCAN_CLI", "KillerScan", "KillerScan.exe"),
        ["killershell"] = new("KILLERSHELL_CLI", "KillerShell", "KillerShell.exe"),
        ["killershot"] = new("KILLERSHOT_CLI", "KillerShot", "KillerShot.exe"),
    };

    public static string? Discover(string app, IReadOnlyDictionary<string, string?>? environment = null, string packages = "/opt")
    {
        if (!Apps.TryGetValue(app, out var definition))
        {
            throw new ArgumentException($"Unknown app: {app}", nameof(app));
        }

        // These tools read and repair Windows, so a Linux program under either name is never started.
        if (OperatingSystem.IsLinux() && definition.Directory is "KillerShell" or "KillerBench") return null;

        environment ??= ReadEnvironment();
        if (environment.TryGetValue(definition.Variable, out var configured))
        {
            return IsFile(configured) ? Path.GetFullPath(configured!) : null;
        }

        foreach (var candidate in Candidates(definition, environment, packages))
        {
            if (IsFile(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    public static IReadOnlyDictionary<string, string> DiscoverAll(IReadOnlyDictionary<string, string?>? environment = null) => Apps.Keys
        .Select(app => (App: app, Path: Discover(app, environment)))
        .Where(result => result.Path is not null)
        .ToDictionary(result => result.App, result => result.Path!, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> Candidates(Definition definition, IReadOnlyDictionary<string, string?> environment, string packages)
    {
        if (OperatingSystem.IsLinux())
        {
            // Every Linux package installs its app as /opt/<App>/<App>. KillerShot 2.0.0 has no commands
            // and opens its window when asked for help, so only the link that 2.0.1 added is looked for.
            yield return Path.Combine(packages, definition.Directory, definition.Directory + (definition.Directory is "KillerShot" ? ".Cli" : ""));
            yield break;
        }

        if (environment.TryGetValue("LOCALAPPDATA", out var local) && !string.IsNullOrWhiteSpace(local))
        {
            yield return Path.Combine(local, "Programs", definition.Directory, definition.Executable);
        }

        if (environment.TryGetValue("ProgramFiles", out var machine) && !string.IsNullOrWhiteSpace(machine))
        {
            yield return Path.Combine(machine, definition.Directory, definition.Executable);
        }
    }

    private static bool IsFile(string? path)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && File.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    // Variable names ignore case on Windows only. On Linux http_proxy and HTTP_PROXY can both be set.
    private static IReadOnlyDictionary<string, string?> ReadEnvironment() => Environment.GetEnvironmentVariables()
        .Cast<System.Collections.DictionaryEntry>()
        .ToDictionary(entry => (string)entry.Key, entry => entry.Value?.ToString(), OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
}
