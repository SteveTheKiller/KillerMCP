using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using KillerMCP.Localization;

namespace KillerMCP.Notify
{
    public enum AiAppState { Connected, NotConnected, NeedsAttention, NotInstalled }

    /// <summary>One AI app and where it stands with KillerMCP.</summary>
    public sealed class AiApp
    {
        public AiApp(string name, AiAppState state, string? note, AppStep? step = null) { Name = name; State = state; Note = note; Step = step; }
        public string Name { get; }
        public AiAppState State { get; }
        public string? Note { get; }
        /// <summary>What the user has to do in the app's settings, where KillerMCP can't.</summary>
        public AppStep? Step { get; }
    }

    /// <summary>The configurator changed nothing. The message is its reason in the user's language.</summary>
    public sealed class AiAppRefusal : InvalidOperationException
    {
        public AiAppRefusal(string said, AppStep? step) : base(Loc.Translate(said)) => Step = step;

        /// <summary>What the user can do instead, or null.</summary>
        public AppStep? Step { get; }
    }

    /// <summary>What the two AI app windows ask of KillerMCP's configurator, which alone changes the apps' settings.
    /// Every call throws with a reason a person can read.</summary>
    public interface IAiApps
    {
        Task<IReadOnlyList<AiApp>> StatusAsync();
        Task ConnectAsync(string app);
        Task DisconnectAsync(string app);
        Task DeclineAsync(string app);
    }

    /// <summary>The configurator beside this program.</summary>
    internal sealed class AiApps : IAiApps
    {
        // The configurator starts Codex and other programs of its own, each with a time limit.
        private const int Patience = 180000;

        private static readonly string[] Names = { "Claude Code", "Claude Desktop", "Codex", "Cursor", "GitHub Copilot", "Gemini CLI", "Antigravity", "Windsurf" };

        /// <summary>The app as KillerMCP spells it, or null for anything else, so no other text ever gets into a window or a command.</summary>
        internal static string? Known(string? name) => Names.FirstOrDefault(known => string.Equals(known, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Reads the answer of status --json: first the apps on this computer, whatever their state, then the ones that
        /// aren't here, each group by name. An app that is connected or disconnected therefore keeps its place.</summary>
        internal static IReadOnlyList<AiApp> Parse(string json)
        {
            try
            {
                var answer = new JavaScriptSerializer().Deserialize<Dictionary<string, object?>>(json);
                if (answer == null || !Equals(answer["formatVersion"], 1)) throw Unreadable();
                return ((System.Collections.IEnumerable)answer["apps"]!).Cast<Dictionary<string, object?>>()
                    .Select(app =>
                    {
                        string name = Known((string?)app["name"]) ?? throw Unreadable();
                        return new AiApp(name, State((string?)app["state"]), app["note"] as string, AppStep.From(name, app));
                    })
                    .OrderBy(app => app.State == AiAppState.NotInstalled).ThenBy(app => app.Name, StringComparer.Ordinal).ToArray();
            }
            catch (Exception exception) when (exception is ArgumentException || exception is KeyNotFoundException || exception is InvalidCastException || exception is NullReferenceException)
            {
                throw Unreadable();
            }
        }

        private static AiAppState State(string? state) => state switch
        {
            "connected" => AiAppState.Connected,
            "notConnected" => AiAppState.NotConnected,
            "needsAttention" => AiAppState.NeedsAttention,
            "notInstalled" => AiAppState.NotInstalled,
            _ => throw Unreadable(),
        };

        private static InvalidOperationException Unreadable() => new InvalidOperationException(Loc.Get("Str_Ai_Unreadable"));

        // The reason of a refusal is in the error output. The answer beside it has what the user can do, if there is anything.
        private static AppStep? StepIn(string? app, string answer)
        {
            try { return app != null && new JavaScriptSerializer().Deserialize<Dictionary<string, object?>>(answer) is { } fields ? AppStep.From(app, fields) : null; }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException) { return null; }
        }

        public async Task<IReadOnlyList<AiApp>> StatusAsync() => Parse(await RunAsync("status", null));
        public Task ConnectAsync(string app) => RunAsync("connect ", app);
        public Task DisconnectAsync(string app) => RunAsync("disconnect ", app);
        public Task DeclineAsync(string app) => RunAsync("decline ", app);

        private static Task<string> RunAsync(string command, string? app) => Task.Run(() =>
        {
            string configurator = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "KillerMCP.Configure.exe");
            var start = new ProcessStartInfo(configurator, command + app + " --json")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            using (Process process = Start(start))
            {
                Task<string> output = process.StandardOutput.ReadToEndAsync(), error = process.StandardError.ReadToEndAsync();
                // It is never stopped halfway, because it may be writing an app's settings.
                if (!process.WaitForExit(Patience)) throw new TimeoutException(Loc.Get("Str_Client_CommandTimeout"));
                if (process.ExitCode == 0) return output.Result;
                string reason = error.Result.Trim();
                throw reason.Length == 0 ? new InvalidOperationException(Loc.Get("Str_Error_ConfigureNotStarted")) : new AiAppRefusal(reason, StepIn(app, output.Result));
            }
        });

        private static Process Start(ProcessStartInfo start)
        {
            try { return Process.Start(start) ?? throw new InvalidOperationException(Loc.Get("Str_Error_ConfigureNotStarted")); }
            catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException(Loc.Get("Str_Error_ConfigureNotStarted")); }
        }
    }
}
