using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using KillerMCP.Setup;

// What setup has to tell the user reaches them, whichever window came first and whatever failed. No window opens
// here; the windows themselves are checked on the lab machine.
internal static class SetupMessageChecks
{
    public static bool Run()
    {
        var failures = new List<string>();
        foreach (var (name, check) in new (string, Action)[]
        {
            ("setup can show a second window after the first one closed", SecondWindow),
            ("every setup window shares one application", OneApplication),
            ("a failed last step still names the clients that were left", KeepsClients),
            ("a failed last step without client warnings is reported unchanged", NoClients),
            ("setup says why it skipped the clients, and only what can work on that PC", SkippedClients),
            ("an installed configurator that still refuses administrators does not stop setup", OlderConfigurator),
        })
        {
            try { check(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures.Add("FAIL " + name + ": " + exception.Message); }
        }
        foreach (string failure in failures) Console.Error.WriteLine(failure);
        return failures.Count == 0;
    }

    // WPF allows one Application per process, even after it was shut down.
    private static void SecondWindow()
    {
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application first = SetupApplication.Current();
                Require(ReferenceEquals(first, SetupApplication.Current()), "the second window got another application");
                Require(first.ShutdownMode == ShutdownMode.OnExplicitShutdown, "closing the first window would end the application");
            }
            catch (Exception exception) { problem = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (problem != null) throw problem;
    }

    private static void OneApplication()
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerMCP.slnx"))) root = Path.GetDirectoryName(root.TrimEnd('\\')) ?? throw new InvalidOperationException("the repository was not found");
        string[] found = Directory.GetFiles(Path.Combine(root, "installer"), "*.cs")
            .Where(file => Path.GetFileName(file) != "SetupApplication.cs" && Regex.IsMatch(File.ReadAllText(file), @"new (System\.Windows\.)?Application\b|\.Shutdown\("))
            .Select(Path.GetFileName).ToArray();
        Require(found.Length == 0, "started or shut down by " + string.Join(", ", found));
    }

    private static void KeepsClients()
    {
        foreach (Exception cause in new Exception[] { new InvalidOperationException("busy"), new UnauthorizedAccessException("denied"), new IOException("unreadable") })
        {
            try { ClientWarnings.KeepThrough(() => throw cause, new[] { "Warning: Cursor still lists KillerMCP." }); }
            catch (Exception exception)
            {
                Require(exception.Message.Contains("Cursor still lists KillerMCP.") && exception.Message.Contains(cause.Message), cause.GetType().Name + " lost the client or the cause: " + exception.Message);
                Require(ReferenceEquals(exception.InnerException, cause), "the cause was lost, so setup would return the wrong exit code");
                continue;
            }
            throw new InvalidOperationException("the failure was hidden");
        }
    }

    private static void NoClients()
    {
        var cause = new UnauthorizedAccessException("denied");
        try { ClientWarnings.KeepThrough(() => throw cause, Array.Empty<string>()); }
        catch (UnauthorizedAccessException exception) when (ReferenceEquals(exception, cause)) { return; }
        throw new InvalidOperationException("the failure was changed");
    }

    private const string Host = @"C:\Users\Test User\AppData\Local\Programs\KillerMCP\KillerMCP.exe";

    // Starting setup without "Run as administrator" only helps where Windows tells the two apart.
    private static void SkippedClients()
    {
        Same(null, ClientWarnings.Skipped(ClientAccess.Allowed, "register", Host));
        Same(null, ClientWarnings.Skipped(ClientAccess.Allowed, "unregister", Host));
        Same("Warning: Setup ran as administrator, so agent clients were not connected. Run KillerMCP-Setup.exe again without Run as administrator to connect them.",
            ClientWarnings.Skipped(ClientAccess.RunAsAdministrator, "register", Host));
        Same("Warning: Setup ran as administrator, so agent clients were not updated and still list KillerMCP. Remove the killermcp entry from their MCP settings, or install and uninstall again without Run as administrator.",
            ClientWarnings.Skipped(ClientAccess.RunAsAdministrator, "unregister", Host));
        Same("Warning: This Windows account runs every program as administrator, so agent clients were not connected. To connect them yourself, add " + Host + " to their MCP settings.",
            ClientWarnings.Skipped(ClientAccess.AlwaysAdministrator, "register", Host));
        Same("Warning: Setup ran as administrator, so agent clients were not connected. Sign in to the Windows account that uses them and run KillerMCP-Setup.exe there to connect them.",
            ClientWarnings.Skipped(ClientAccess.OtherAccount, "register", Host));
        foreach (ClientAccess access in new[] { ClientAccess.AlwaysAdministrator, ClientAccess.OtherAccount })
            Same("Warning: Setup ran as administrator, so agent clients were not updated and still list KillerMCP. Remove the killermcp entry from their MCP settings.",
                ClientWarnings.Skipped(access, "unregister", Host));

        KillerMCP.Localization.Loc.Use("de-DE");
        try
        {
            foreach (ClientAccess access in new[] { ClientAccess.RunAsAdministrator, ClientAccess.AlwaysAdministrator, ClientAccess.OtherAccount })
                foreach (string action in new[] { "register", "unregister" })
                {
                    string shown = ClientWarnings.Skipped(access, action, Host)!.Substring("Warning: ".Length);
                    Require(KillerMCP.Localization.Loc.Translate(shown) != shown, "the window shows this in English: " + shown);
                }
        }
        finally { KillerMCP.Localization.Loc.Use(KillerMCP.Localization.Loc.EnglishTag); }
    }

    // An uninstall runs the configurator that is already installed, and one from before 2.0.2 refuses every administrator.
    private static void OlderConfigurator()
    {
        Same(ClientWarnings.Skipped(ClientAccess.AlwaysAdministrator, "unregister", Host), ClientWarnings.Refused(11, true, "unregister", Host));
        Same(ClientWarnings.Skipped(ClientAccess.AlwaysAdministrator, "register", Host), ClientWarnings.Refused(11, true, "register", Host));
        Same(null, ClientWarnings.Refused(11, false, "unregister", Host));
        Same(null, ClientWarnings.Refused(1, true, "unregister", Host));
        Same(null, ClientWarnings.Refused(0, true, "unregister", Host));
    }

    private static void Same(string? expected, string? actual) => Require(expected == actual, "expected " + (expected ?? "no warning") + ", received " + (actual ?? "no warning"));

    private static void Require(bool condition, string problem)
    {
        if (!condition) throw new InvalidOperationException(problem);
    }
}
