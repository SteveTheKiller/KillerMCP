using System.Runtime.Versioning;

namespace KillerMCP;

/// <summary>Opens the window that asks whether KillerMCP may connect an AI app it found. The configurator decides which app and
/// when, so it doesn't matter how many hosts look. A question without an answer comes again after a day at the earliest, and after
/// an answer the next app can be asked about. The update choices have no say in it.</summary>
internal static class AiAppOffer
{
    // A host that lives for a moment, such as a client looking for tools, asks nothing.
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Between = TimeSpan.FromHours(4);
    private static readonly TimeSpan ConfiguratorTimeout = TimeSpan.FromMinutes(2);

    public static void StartMonitoring()
    {
        if (OperatingSystem.IsWindows() && CanAsk(AppContext.BaseDirectory, Environment.GetEnvironmentVariable)) _ = WatchAsync(AppContext.BaseDirectory);
    }

    [SupportedOSPlatform("windows")]
    private static async Task WatchAsync(string folder)
    {
        for (var wait = Settle; ; wait = Between)
        {
            await Task.Delay(wait).ConfigureAwait(false);
            // No answer now only means that the next look asks again.
            try
            {
                // The window has to outlive this host, which an agent client can close at any time.
                if (await NextAsync(folder).ConfigureAwait(false) is { } app)
                    DetachedProcess.Start(Path.Combine(folder, "KillerMCP.Notify.exe"), "--offer-ai-app " + ProcessText.Quote(app));
            }
            catch (Exception exception) { Console.Error.WriteLine("KillerMCP could not look for new AI apps: " + exception.GetType().Name); }
        }
    }

    /// <summary>Whether this is an installed KillerMCP that can show the window. A test host redirects the update check, and it only
    /// looks for AI apps when their choices are redirected as well.</summary>
    internal static bool CanAsk(string folder, Func<string, string?> variable) =>
        File.Exists(Path.Combine(folder, "KillerMCP.Notify.exe")) && File.Exists(Path.Combine(folder, "KillerMCP.Configure.exe"))
        && (string.IsNullOrWhiteSpace(variable("KILLERMCP_UPDATE_CACHE")) || !string.IsNullOrWhiteSpace(variable("KILLERMCP_TEST_AI_APPS")));

    /// <summary>The app to ask about now. The configurator refuses an administrator that isn't the user, and then nobody is asked.</summary>
    internal static async Task<string?> NextAsync(string folder)
    {
        var result = await ProcessRunner.RunAsync(Path.Combine(folder, "KillerMCP.Configure.exe"), ["offer"], ConfiguratorTimeout, 4096).ConfigureAwait(false);
        var app = result.StandardOutput.Trim();
        return result.ExitCode == 0 && app.Length > 0 ? app : null;
    }
}
