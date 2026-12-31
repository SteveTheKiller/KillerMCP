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
        internal TaskCompletionSource<bool>? Hold;
        public Task<IReadOnlyList<AiApp>> StatusAsync() => Refuses == null ? Task.FromResult(Apps) : Task.FromException<IReadOnlyList<AiApp>>(new InvalidOperationException(Refuses));
        public Task ConnectAsync(string app) => Ask("connect " + app);
        public Task DisconnectAsync(string app) => Ask("disconnect " + app);
        public Task DeclineAsync(string app) => Ask("decline " + app);
        private async Task Ask(string what)
        {
            Asked.Add(what);
            if (Hold != null) await Hold.Task;
            if (Refuses != null) throw new InvalidOperationException(Refuses);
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
        Equal("", string.Join(",", Application.Current.Windows.Cast<Window>().Where(window => window.IsVisible).Select(window => window.Title)));
        Console.WriteLine("PASS AI app windows (2 selected regressions)");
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
