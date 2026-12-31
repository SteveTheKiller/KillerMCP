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
            ("the uninstall message promises a list of clients only when it has one", UninstallList),
            ("a setup window that grows stays above the taskbar", AboveTaskbar),
            ("a message too long for the screen can be read with the keyboard", KeyboardScroll),
            ("the Start menu entry works for an account name in any letters", StartMenuChecks.EveryLetter),
            ("a Start menu entry made the old way is replaced and removed", StartMenuChecks.MadeBefore),
            ("setup knows when the Start menu entry could not be made", StartMenuChecks.NotMade),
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

    private static void UninstallList()
    {
        const string list = "KillerMCP was removed, but these agent clients could not be updated:";
        foreach (ClientAccess access in new[] { ClientAccess.RunAsAdministrator, ClientAccess.AlwaysAdministrator, ClientAccess.OtherAccount })
        {
            string all = ClientWarnings.Skipped(access, "unregister", Host)!;
            Same(all.Substring("Warning: ".Length), ClientWarnings.Text(new[] { all }));
        }
        Same("KillerMCP.Configure.exe is missing, so agent clients still list KillerMCP. Remove the killermcp entry from their MCP settings.",
            ClientWarnings.Text(new[] { ClientWarnings.ConfiguratorMissing }));
        Same(list + Environment.NewLine + "Cursor was left unchanged." + Environment.NewLine + "Windsurf was left unchanged.",
            ClientWarnings.Text(new[] { "Warning: Cursor was left unchanged.", "Warning: Windsurf was left unchanged." }));
        Same(list + Environment.NewLine + "Codex was left unchanged.", ClientWarnings.Text(new[] { "Warning: Codex was left unchanged." }));
    }

    // A 1366 by 768 screen at 150 percent leaves 464 units above the taskbar. The window's shadow may leave the screen.
    private static void AboveTaskbar()
    {
        Require(ScreenRoom.Top(37, 390, 8, 0, 464) == 37, "a window that fits was moved");
        Require(ScreenRoom.Top(27, 483, 8, 0, 464) == -8, "a window that grew past the taskbar was not moved up as far as it can go");
        Require(ScreenRoom.Top(60, 431, 8, 0, 464) == 41, "a window that grew past the taskbar was not moved up just enough");
        Require(ScreenRoom.Top(-300, 400, 8, 0, 464) == -8, "a window above the screen was not brought back");
        Require(ScreenRoom.Top(-800, 600, 8, -1080, -48) == -800 && ScreenRoom.Top(-500, 600, 8, -1080, -48) == -640, "a screen above the main one was measured from the wrong edge");
    }

    private static void KeyboardScroll()
    {
        Exception? failure = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { ScrollMessage(); }
            catch (Exception exception) { failure = exception; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw failure;
    }

    private static void ScrollMessage()
    {
        var text = new System.Windows.Controls.TextBlock { Text = "One line" };
        var message = new System.Windows.Controls.ScrollViewer { Content = text, Height = 60, Width = 200, Focusable = false };
        ScreenRoom.ScrollByKeyboard(message);
        // A style of zero keeps the window hidden. Key presses need one to belong to.
        using var window = new System.Windows.Interop.HwndSource(0, 0, 0, 0, 0, "message", IntPtr.Zero) { RootVisual = message };
        message.UpdateLayout();
        Require(!message.Focusable, "a message that fits became a tab stop");

        text.Text = string.Join(Environment.NewLine, Enumerable.Range(1, 40));
        message.UpdateLayout();
        Require(message.Focusable && message.IsTabStop, "a message that scrolls is not a tab stop");
        double Press(System.Windows.Input.Key key)
        {
            message.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, window, 0, key)
                { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            message.UpdateLayout();
            return message.VerticalOffset;
        }
        double line = Press(System.Windows.Input.Key.Down), page = Press(System.Windows.Input.Key.PageDown);
        Require(line > 0 && page > line, "Down and Page Down did not scroll the message");
        Require(Press(System.Windows.Input.Key.PageUp) < page && Press(System.Windows.Input.Key.Up) == 0, "Page Up and Up did not scroll the message back");
        for (int press = 0; press < 40; press++) Press(System.Windows.Input.Key.PageDown);
        Require(message.VerticalOffset == message.ScrollableHeight, "Page Down did not reach the last line");

        text.Text = "One line";
        message.UpdateLayout();
        Require(!message.Focusable, "a message that fits again stayed a tab stop");
    }

    private static void Same(string? expected, string? actual) => Require(expected == actual, "expected " + (expected ?? "no warning") + ", received " + (actual ?? "no warning"));

    private static void Require(bool condition, string problem)
    {
        if (!condition) throw new InvalidOperationException(problem);
    }
}
