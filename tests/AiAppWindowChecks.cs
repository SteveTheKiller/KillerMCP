using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerMCP.Controls;
using KillerMCP.Localization;
using KillerMCP.Notify;

/// <summary>The list of AI apps and the question about a new one, with made-up apps. No window is shown and no app's settings are touched.</summary>
internal static class AiAppWindowChecks
{
    /// <summary>Stands in for the configurator and writes down what it was asked.</summary>
    internal sealed class Fake : IAiApps
    {
        internal readonly List<string> Asked = new List<string>();
        internal IReadOnlyList<AiApp> Apps = Array.Empty<AiApp>();
        internal string? Refuses;
        internal AppStep? Instead;
        internal TaskCompletionSource<bool>? Hold;
        public Task<IReadOnlyList<AiApp>> StatusAsync() => Refuses == null ? Task.FromResult(Apps) : Task.FromException<IReadOnlyList<AiApp>>(new InvalidOperationException(Refuses));
        public Task ConnectAsync(string app) => Ask("connect " + app);
        public Task DisconnectAsync(string app) => Ask("disconnect " + app);
        public Task DeclineAsync(string app) => Ask("decline " + app);
        private async Task Ask(string what)
        {
            Asked.Add(what);
            if (Hold != null) await Hold.Task;
            if (Refuses != null) throw new AiAppRefusal(Refuses, Instead);
        }
    }

    internal static readonly AiApp[] Eight =
    {
        new AiApp("Claude Code", AiAppState.Connected, null), new AiApp("Claude Desktop", AiAppState.Connected, null), new AiApp("Codex", AiAppState.Connected, null),
        new AiApp("Antigravity", AiAppState.NotConnected, null), new AiApp("Cursor", AiAppState.NotConnected, null),
        new AiApp("Gemini CLI", AiAppState.NeedsAttention, "Gemini CLI still starts an older KillerMCP. Connect it again to update the entry."),
        new AiApp("GitHub Copilot", AiAppState.NotInstalled, null), new AiApp("Windsurf", AiAppState.NotInstalled, null),
    };

    /// <summary>The app with its resources, never started. WPF queues the start as soon as an App exists, and the first pumped
    /// message would then open the real update window on the desktop.</summary>
    internal static App AppThatNeverStarts()
    {
        var queued = new List<DispatcherOperation>();
        void Note(object sender, DispatcherHookEventArgs e) => queued.Add(e.Operation);
        Dispatcher.CurrentDispatcher.Hooks.OperationPosted += Note;
        App app;
        try { app = new App(); }
        finally { Dispatcher.CurrentDispatcher.Hooks.OperationPosted -= Note; }
        if (queued.Count == 0 || !queued.All(operation => operation.Abort())) throw new InvalidOperationException("The app's own start could not be stopped.");
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        return app;
    }

    internal static void Run()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        Offer();
        List();
        Steps();
        Equal("", string.Join(",", Application.Current.Windows.Cast<Window>().Where(window => window.IsVisible).Select(window => window.Title)));
        Console.WriteLine("PASS AI app windows (3 selected regressions)");
    }

    private static void Offer()
    {
        var fake = new Fake();
        var window = new AiAppOfferWindow("Antigravity", fake);
        Equal("Connect Antigravity?", Text(window, "HeadingText"));
        // The X, and Escape with it, answers nothing, so the question comes back another day.
        Lay(window);
        ApplicationCommands.Close.Execute(null, window);
        Equal("", string.Join(",", fake.Asked));

        window = new AiAppOfferWindow("Antigravity", fake);
        Click(window, "NoButton");
        Equal("decline Antigravity", string.Join(",", fake.Asked));

        // No closes the window once it is saved. One that can't be saved says so, because the question would come back.
        bool closed = false;
        fake = new Fake { Refuses = "KillerMCP could not save your choice, so setup can connect Antigravity again.", Hold = new TaskCompletionSource<bool>() };
        window = new AiAppOfferWindow("Antigravity", fake);
        window.Closed += (_, _) => closed = true;
        Click(window, "NoButton");
        Pump();
        Equal(false, closed);
        Equal("", Buttons(window));
        fake.Hold.SetResult(true);
        Pump();
        Equal(false, closed);
        Equal(fake.Refuses, Text(window, "BodyText"));
        Equal("ConnectButton,NoButton", Buttons(window));
        fake.Refuses = null;
        Click(window, "NoButton");
        Pump();
        Equal(true, closed);
        Equal("decline Antigravity,decline Antigravity", string.Join(",", fake.Asked));

        fake = new Fake { Refuses = "Antigravity MCP configuration is invalid." };
        window = new AiAppOfferWindow("Antigravity", fake);
        Click(window, "ConnectButton");
        Pump();
        Equal(fake.Refuses, Text(window, "BodyText"));
        Equal("ConnectButton,NoButton", Buttons(window));
        // It can be tried again in the same window.
        fake.Refuses = null;
        Click(window, "ConnectButton");
        Pump();
        Equal("connect Antigravity,connect Antigravity", string.Join(",", fake.Asked));
        Equal("Restart Antigravity to use it.", Text(window, "BodyText"));
        Equal("CloseButton", Buttons(window));
        window.Close();
    }

    private static void List()
    {
        var fake = new Fake { Apps = Eight };
        var window = Opened(fake);
        Equal("Disconnect,Disconnect,Disconnect,Connect,Connect,Details,,", Rows(window));

        // One change at a time. The other buttons are off until it is done.
        fake.Hold = new TaskCompletionSource<bool>();
        Press(window, 4);
        Pump();
        Equal(false, ((ItemsControl)window.FindName("AppList")).IsEnabled);
        Press(window, 0);
        fake.Hold.SetResult(true);
        Pump();
        fake.Hold = null;
        Equal("connect Cursor", string.Join(",", fake.Asked));
        // The row changes where it is.
        Equal("Disconnect,Disconnect,Disconnect,Connect,Disconnect,Details,,", Rows(window));
        Press(window, 0);
        Pump();
        Equal("Connect,Disconnect,Disconnect,Connect,Disconnect,Details,,", Rows(window));

        // Details says what is wrong and lets the user connect again.
        Press(window, 5);
        Pump();
        Equal("Connect,Disconnect,Disconnect,Connect,Disconnect,Details+Connect,,", Rows(window));
        Equal(true, Shown<TextBlock>(window).Any(text => text.Text == Eight[5].Note));

        // A change that didn't work says why in its row.
        fake.Refuses = "Codex could not remove its KillerMCP connection: busy";
        Press(window, 2);
        Pump();
        Equal(true, Shown<TextBlock>(window).Any(text => text.Text == fake.Refuses));
        window.Close();

        window = Opened(fake);
        Equal(fake.Refuses, Text(window, "StatusText"));
        window.Close();
    }

    // As the configurator sends it: the whole reason, and beside it the parts the window shows.
    private const string Commented = "Cursor settings at C:\\Users\\x\\.cursor\\mcp.json contain comments, so KillerMCP left them unchanged.";
    private static AppStep Do(string action, string? entry) => AppStep.From("Cursor", new Dictionary<string, object?>
        { ["reason"] = "comments", ["action"] = action, ["settings"] = "C:\\Users\\x\\.cursor\\mcp.json", ["entryName"] = "killermcp", ["entry"] = entry })!;
    private static readonly AppStep Pasted = Do("add", "\"killermcp\": {\r\n  \"command\": \"C:\\\\K\\\\KillerMCP.exe\",\r\n  \"args\": []\r\n}"), Removed = Do("remove", null);

    /// <summary>A row that needs something from the user shows what, and looks again without changing anything.</summary>
    private static void Steps()
    {
        AiApp Cursor(AiAppState state, AppStep? step) => new AiApp("Cursor", state, step == null ? null : Commented, step);
        var codex = new AiApp("Codex", AiAppState.Connected, null);
        var gone = new AiApp("Windsurf", AiAppState.NotInstalled, null);
        var fake = new Fake { Apps = new[] { codex, Cursor(AiAppState.NotConnected, Pasted), gone } };
        var window = Opened(fake);
        Equal("Check again+Copy+Open settings file", Row(window, 1));
        Equal("False,True,False", string.Join(",", RowButtons(window, 1).Select(button => Colored(window, button))));
        Equal(true, Shown<TextBlock>(window).Any(text => text.Text == "Needs one step from you"));

        // Copy copies the entry alone and says that it did, or that it couldn't.
        string? copied = null;
        object copy = Of("CopyText").GetValue(null)!;
        try
        {
            Of("CopyText").SetValue(null, new Action<string>(text => copied = text));
            Raise(RowButtons(window, 1)[1]);
            Equal(Shown<TextBox>(window).Single().Text, copied);
            Equal(true, copied!.StartsWith("\"killermcp\": {", StringComparison.Ordinal) && copied.Contains("C:\\\\K\\\\KillerMCP.exe"));
            Equal(true, Says(window, "Copied"));
            Of("CopyText").SetValue(null, new Action<string>(_ => throw new System.Runtime.InteropServices.COMException()));
            Raise(RowButtons(window, 1)[1]);
            Equal(true, Says(window, "The clipboard is busy. Try again."));
        }
        finally { Of("CopyText").SetValue(null, copy); }

        // Looking again only reads. Nothing changed, then the entry is there.
        Press(window, 1);
        Pump();
        Equal(true, Says(window, "Nothing has changed yet."));
        fake.Apps = new[] { codex, Cursor(AiAppState.Connected, null), gone };
        Press(window, 1);
        Pump();
        Equal("Disconnect", Row(window, 1));
        Equal("", string.Join(",", fake.Asked));

        // An entry KillerMCP can't take out stays the user's step until it is gone.
        (fake.Refuses, fake.Instead) = (Commented, Removed);
        Press(window, 1);
        Pump();
        fake.Refuses = null;
        Equal("Check again+Open settings file", Row(window, 1));
        // With nothing to copy, opening the file is what the user does next, so that button is the colored one.
        Equal(true, Colored(window, RowButtons(window, 1)[1]));
        Press(window, 1);
        Pump();
        Equal("Check again+Open settings file", Row(window, 1));
        fake.Apps = new[] { codex, Cursor(AiAppState.NotConnected, null), gone };
        Press(window, 1);
        Pump();
        Equal("Connect", Row(window, 1));

        // Without the Codex program nobody can see whether the command was run, so the window doesn't say that it wasn't.
        var command = AppStep.From("Codex", new Dictionary<string, object?> { ["reason"] = "codexNotFound", ["action"] = "run", ["command"] = "codex mcp add killermcp" });
        var script = new Fake { Apps = new[] { new AiApp("Codex", AiAppState.NeedsAttention, "Run it.", command) } };
        var other = Opened(script);
        Press(other, 0);
        Pump();
        Equal("Check again+Copy", Row(other, 0));
        Equal(false, Says(other, "Nothing has changed yet."));
        other.Close();

        // An app installed meanwhile moves up. The others keep their rows.
        var list = (ItemsControl)window.FindName("AppList");
        object first = list.Items[0];
        fake.Apps = new[] { codex, Cursor(AiAppState.NotConnected, null), new AiApp("Antigravity", AiAppState.NotInstalled, null), gone };
        LookAgain(window);
        fake.Apps = new[] { new AiApp("Antigravity", AiAppState.NotConnected, null), codex, Cursor(AiAppState.NotConnected, null), gone };
        LookAgain(window);
        Equal("Antigravity,Codex,Cursor,Windsurf", string.Join(",", list.Items.Cast<object>().Select(row => row.GetType().GetProperty("Name")!.GetValue(row))));
        Equal(true, ReferenceEquals(first, list.Items[1]));
        window.Close();

        // The question about a new app shows the same step, and only Close is left.
        var offer = new AiAppOfferWindow("Cursor", new Fake { Refuses = Commented, Instead = Pasted });
        Click(offer, "ConnectButton");
        Pump();
        Equal("Cursor needs one step from you", Text(offer, "HeadingText"));
        Equal("CloseButton,CopyButton,OpenButton", Buttons(offer));
        offer.Close();
        Settings();
    }

    /// <summary>The settings file opens in its own editor, or in Notepad when there is none. No editor starts here.</summary>
    private static void Settings()
    {
        object start = Of("Start").GetValue(null)!;
        void Starts(Func<System.Diagnostics.ProcessStartInfo, IDisposable?> way) => Of("Start").SetValue(null, way);
        bool Open(string path) => (bool)typeof(StepBlock).GetMethod("Open", Hidden)!.Invoke(null, new object[] { path })!;
        string file = System.IO.Path.ChangeExtension(System.IO.Path.GetTempFileName(), ".json");
        var started = new List<string>();
        try
        {
            Equal(false, Open(file));
            System.IO.File.WriteAllText(file, "{}");
            Starts(info => { started.Add(System.IO.Path.GetFileName(info.FileName)); return null; });
            Equal(true, Open(file));
            Equal(System.IO.Path.GetFileName(file), string.Join(",", started));
            // 1155: Windows knows no program for such files.
            started.Clear();
            Starts(info => { started.Add(System.IO.Path.GetFileName(info.FileName)); return info.UseShellExecute ? throw new System.ComponentModel.Win32Exception(1155) : null; });
            Equal(true, Open(file));
            Equal(System.IO.Path.GetFileName(file) + ",notepad.exe", string.Join(",", started));
        }
        finally
        {
            Of("Start").SetValue(null, start);
            System.IO.File.Delete(file);
            System.IO.File.Delete(System.IO.Path.ChangeExtension(file, ".tmp"));
        }
    }

    private const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    private static System.Reflection.FieldInfo Of(string name) => typeof(StepBlock).GetField(name, Hidden)!;
    private static void LookAgain(AiAppsWindow window)
    {
        typeof(AiAppsWindow).GetMethod("LookAgainAsync", Hidden)!.Invoke(window, null);
        Pump();
    }

    private static bool Colored(Window window, Button button) => ReferenceEquals(button.Style, window.FindResource("DialogPrimaryButton"));
    private static string Row(Window window, int row) => string.Join("+", RowButtons(window, row).Select(button => button.Content));
    private static bool Says(Window window, string text)
    {
        Lay(window);
        return Shown<TextBlock>(window).Any(block => block.Text == text);
    }

    internal static AiAppsWindow Opened(IAiApps apps)
    {
        var window = new AiAppsWindow(apps);
        Lay(window);
        window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Pump();
        return window;
    }

    /// <summary>Lays the window out without showing it, and gives back what it draws.</summary>
    internal static FrameworkElement Lay(Window window)
    {
        window.ApplyTemplate();
        var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        root.Measure(new Size(window.Width, double.PositiveInfinity));
        root.Arrange(new Rect(0, 0, window.Width, Math.Max(window.MinHeight, root.DesiredSize.Height)));
        root.UpdateLayout();
        return root;
    }

    /// <summary>Lets everything that is waiting happen.</summary>
    internal static void Pump()
    {
        for (int i = 0; i < 3; i++)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }
    }

    internal static void Press(Window window, int row) => Raise(RowButtons(window, row).First());

    private static List<Button> RowButtons(Window window, int row)
    {
        Lay(window);
        var list = (ItemsControl)window.FindName("AppList");
        return Shown<Button>(list.ItemContainerGenerator.ContainerFromIndex(row));
    }

    private static string Rows(Window window) => string.Join(",", Enumerable.Range(0, Eight.Length).Select(row => string.Join("+", RowButtons(window, row).Select(button => button.Content))));

    private static string Buttons(Window window)
    {
        Lay(window);
        return string.Join(",", Shown<Button>(window).Where(button => button.Name.Length > 0 && button.IsEnabled).Select(button => button.Name).OrderBy(name => name, StringComparer.Ordinal));
    }

    private static List<T> Shown<T>(DependencyObject under) where T : UIElement
    {
        var found = new List<T>();
        void Look(DependencyObject part)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
            {
                var child = VisualTreeHelper.GetChild(part, i);
                if (child is UIElement element && element.Visibility != Visibility.Visible) continue;
                if (child is T match) found.Add(match);
                Look(child);
            }
        }
        Look(under);
        return found;
    }

    private static string Text(Window window, string name) => ((TextBlock)window.FindName(name)).Text;
    private static void Click(Window window, string name) => Raise((Button)window.FindName(name));
    private static void Raise(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Equal<T>(T expected, T actual, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException("AiAppWindowChecks line " + line + ": expected " + expected + ", got " + actual);
    }
}
