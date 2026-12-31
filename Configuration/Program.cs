using System.Text.Json.Nodes;
using KillerFamily.AiApps;
using KillerMCP.Configuration;
using KillerMCP.Setup;

// Registration names only the KillerMCP program installed beside this configurator, so a caller cannot point every
// agent client at some other program. On Linux a user types this command, so the path can be left out.
string program = OperatingSystem.IsWindows() ? "KillerMCP.exe" : "KillerMCP";
string beside = Path.Combine(AppContext.BaseDirectory, program);
string version = "KillerMCP " + typeof(KillerMcpEntry).Assembly.GetName().Version!.ToString(3);
var clients = new ClientConfiguration(KillerMcpEntry.Entry);
if (args is ["version"]) { Console.WriteLine(version); return 0; }
if (args.Length == 1 && OperatingSystem.IsLinux() && args[0] is "register" or "unregister") args = [args[0], beside];
// Setup says update instead of register when it replaces a version without anybody at the window.
bool allApps = args is ["register" or "update" or "unregister", _] && Path.IsPathFullyQualified(args[1]);
// For another program, which gets what the user has to do in parts instead of one sentence.
bool json = args is ["status" or "connect" or "disconnect" or "decline", .., "--json"];
// These work with one app or only look, and always for the KillerMCP beside this configurator.
bool oneApp = args is ["connect" or "disconnect" or "decline", _, ..] and not [_, "--json"];
// Nobody quotes a name such as Claude Code in a terminal.
string app = oneApp ? string.Join(' ', args[1..(json ? ^1 : ^0)]) : string.Empty;
if (!allApps && !oneApp && args is not (["status"] or ["status", "--json"] or ["offer"]))
{
    Console.Error.WriteLine(OperatingSystem.IsLinux() ? "Usage: killermcp-configure register|unregister"
        : "Usage: KillerMCP.Configure register|update|unregister <absolute KillerMCP executable path>");
    Console.Error.WriteLine("       status [--json] | connect <app> [--json] | disconnect <app> [--json] | decline <app> [--json] | version");
    Console.Error.WriteLine("Apps:  " + string.Join(", ", ClientConfiguration.SupportedApps));
    return 2;
}
// Setup and every other program that starts this one read it in UTF-8. A terminal keeps its own code page.
if (json || Console.IsOutputRedirected && Console.IsErrorRedirected)
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);

// Client configs live in the signed-in user's profile. An administrator or SYSTEM run would write them with a
// token that can follow links a standard user planted, so the configurator refuses and explains instead.
// ClientAccessRule, which setup shares, names the one exception: a PC with Windows' permission prompt switched off.
// A test run that redirects the client config files writes only into its own scratch files, as isolated setup does.
// Every client file must be redirected, and each redirect must come from the test process itself. A value
// persisted in the user's registry environment reaches an elevated run too, so it marks the run as planted.
// Codex changes its own settings, so its program is the part that has to be redirected.
string[] clientSeams = ["CODEX_CLI_PATH", .. clients.SettingsOverrides];
bool isolated = clientSeams.All(name => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name))
    && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User))
    && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine)));
if (OperatingSystem.IsWindows())
{
    if (!isolated && ClientAccessRule.Read() != ClientAccess.Allowed)
    {
        Console.Error.WriteLine("KillerMCP installs for your own Windows account. Run setup again without administrator rights, from your normal account.");
        return 11;
    }
}
else if (!isolated && Environment.IsPrivilegedProcess)
{
    Console.Error.WriteLine("KillerMCP connects the clients in your own account. Run this again without sudo.");
    return 11;
}

if (args[0] is "register" or "update" && !string.Equals(Path.GetFullPath(args[1]), Path.GetFullPath(beside),
    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
{
    Console.Error.WriteLine($"KillerMCP.Configure registers only the {program} installed beside it.");
    return 2;
}

try
{
    ConfiguratorLifetime.Establish();
    if (oneApp)
    {
        var said = args[0] switch
        {
            "connect" => clients.Connect(beside, app),
            "disconnect" => clients.Disconnect(beside, app),
            _ => clients.Decline(app),
        };
        Console.WriteLine(json ? Answer(done: true, said, null) : said);
        return 0;
    }
    // The host's own question, so it is not in the usage text.
    if (args[0] == "offer")
    {
        if (clients.NextOffer(beside) is { } offered) Console.WriteLine(offered);
        return 0;
    }
    if (args[0] == "status")
    {
        var apps = clients.Status(beside);
        if (json)
        {
            Console.WriteLine(new JsonObject
            {
                ["formatVersion"] = 1,
                ["version"] = version["KillerMCP ".Length..],
                ["apps"] = new JsonArray([.. apps.Select(one => WithStep(new() { ["name"] = one.Name, ["state"] = one.State, ["offer"] = one.Offer, ["note"] = one.Note }, one.Step))]),
            }.ToJsonString());
            return 0;
        }
        Console.WriteLine(version);
        foreach (var one in apps)
            Console.WriteLine(one.Name + ": " + one.State switch
            {
                "connected" => "connected",
                "notConnected" => "not connected",
                "notInstalled" => "not installed",
                _ => "needs attention",
            } + (one.Note is null ? string.Empty : ". " + one.Note));
        return 0;
    }
    Console.WriteLine(version);
    var messages = args[0] switch
    {
        "register" => clients.RegisterAll(args[1]),
        "update" => clients.UpdateAll(args[1]),
        _ => clients.RemoveAll(args[1]),
    };
    foreach (var message in messages) Console.WriteLine(message);
    if (args[0] != "unregister" && clients.NotFound() is { Count: > 0 } missing) Console.WriteLine("Not found on this computer: " + string.Join(", ", missing) + ".");
    return 0;
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException or TimeoutException or System.ComponentModel.Win32Exception)
{
    if (oneApp && json) Console.WriteLine(Answer(done: false, exception.Message, ClientStep.Of(exception)));
    Console.Error.WriteLine(exception.Message);
    return 1;
}

string Answer(bool done, string note, ClientStep? step) =>
    WithStep(new() { ["formatVersion"] = 1, ["name"] = app, ["done"] = done, ["note"] = note }, step).ToJsonString();

// Only when there is something to do, and only the parts it has.
static JsonObject WithStep(JsonObject answer, ClientStep? step)
{
    if (step is null) return answer;
    foreach (var (name, value) in new[] { ("reason", step.Reason), ("action", step.Action), ("settings", step.Settings), ("entryName", step.EntryName), ("entry", step.Entry), ("command", step.Command) })
        if (value is not null) answer[name] = value;
    return answer;
}
