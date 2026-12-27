using KillerMCP.Configuration;
using KillerMCP.Setup;

// Registration names only the KillerMCP program installed beside this configurator, so a caller cannot point every
// agent client at some other program. On Linux a user types this command, so the path can be left out.
string program = OperatingSystem.IsWindows() ? "KillerMCP.exe" : "KillerMCP";
string beside = Path.Combine(AppContext.BaseDirectory, program);
if (args.Length == 1 && OperatingSystem.IsLinux()) args = [args[0], beside];
if (args.Length != 2 || args[0] is not ("register" or "unregister") || !Path.IsPathFullyQualified(args[1]))
{
    Console.Error.WriteLine(OperatingSystem.IsLinux() ? "Usage: killermcp-configure register|unregister"
        : "Usage: KillerMCP.Configure register|unregister <absolute KillerMCP executable path>");
    return 2;
}

// Client configs live in the signed-in user's profile. An administrator or SYSTEM run would write them with a
// token that can follow links a standard user planted, so the configurator refuses and explains instead.
// ClientAccessRule, which setup shares, names the one exception: a PC with Windows' permission prompt switched off.
// A test run that redirects the client config files writes only into its own scratch files, as isolated setup does.
// Every client file must be redirected, and each redirect must come from the test process itself. A value
// persisted in the user's registry environment reaches an elevated run too, so it marks the run as planted.
// Codex changes its own settings, so its program is the part that has to be redirected.
string[] clientSeams = ["CODEX_CLI_PATH", "KILLERMCP_TEST_CLAUDE_CONFIG", "KILLERMCP_TEST_CURSOR_CONFIG", "KILLERMCP_TEST_COPILOT_CONFIG",
    "KILLERMCP_TEST_GEMINI_CONFIG", "KILLERMCP_TEST_ANTIGRAVITY_CONFIG", "KILLERMCP_TEST_WINDSURF_CONFIG", "KILLERMCP_TEST_CLAUDE_DESKTOP_CONFIG"];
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

if (args[0] == "register" && !string.Equals(Path.GetFullPath(args[1]), Path.GetFullPath(beside),
    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
{
    Console.Error.WriteLine($"KillerMCP.Configure registers only the {program} installed beside it.");
    return 2;
}

try
{
    ConfiguratorLifetime.Establish();
    var messages = args[0] == "register" ? ClientConfiguration.RegisterAll(args[1]) : ClientConfiguration.RemoveAll(args[1]);
    foreach (var message in messages) Console.WriteLine(message);
    return 0;
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException or TimeoutException or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}
