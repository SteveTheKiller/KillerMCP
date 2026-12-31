using System.IO;
using System.Web.Script.Serialization;
using System.Windows;

namespace KillerMCP.Notify;

public partial class App : Application
{
    // Session-local names carry the account SID, matching the host, so another program in the session
    // cannot take a name first and suppress or hijack the update window.
    private static readonly string Sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "";
    private static readonly string InstanceName = @"Local\KillerMCP-UpdateWindow-" + Sid;
    private static readonly string WakeName = @"Local\KillerMCP-UpdateWindow-Wake-" + Sid;
    private static readonly string HandoffLockName = @"Local\KillerMCP-UpdateWindow-Handoff-" + Sid;
    private static readonly string NoticeOpenedName = @"Local\KillerMCP-UpdateNotice-Opened-" + Sid;
    /// <summary>Opens the list of AI apps. The Start menu entry has it.</summary>
    internal const string AiAppsArgument = "--connect-ai-apps";
    /// <summary>With an app's name behind it, asks about that app. The host has it (Services/AiAppOffer.cs).</summary>
    internal const string OfferArgument = "--offer-ai-app";
    private Mutex? _instance;
    private EventWaitHandle? _wake;
    private RegisteredWaitHandle? _wakeWait;
    private UpdateWindow? _update;
    private TrayIcon? _tray;

    // Runs when the generated Main creates the app, before any window or native library loads.
    static App() => KillerMCP.Signing.NativeLoadSafety.Apply();

    protected override void OnStartup(StartupEventArgs e)
    {
        KillerFamily.Accessibility.AccessibleControls.Initialize();
        KillerMCP.Controls.SharpEdges.Install();
        KillerMCP.Localization.Loc.UseWindowsLanguage();
        int index = Array.FindIndex(e.Args, value => value.Equals("--confirm-repair", StringComparison.OrdinalIgnoreCase));
        base.OnStartup(e);
        if (index < 0)
        {
            // Before the instance names, so the second try finds them free. The host and setup start the update window with one of the last two.
            KillerFamily.Shell.DrawingGuard.Watch(e.Args, AiAppsArgument, OfferArgument, "--installed", "--updated");
            if (e.Args.Length > 0 && e.Args[0] == AiAppsArgument) StartAiApps(null);
            else if (e.Args.Length > 0 && e.Args[0] == OfferArgument) StartAiApps(e.Args.Length > 1 ? e.Args[1] : string.Empty);
            else StartUpdate(e.Args);
            return;
        }

        string? challenge = null;
        if (Array.IndexOf(e.Args, "--consent-stdio") >= 0)
        {
            try
            {
                var buffer = new char[65];
                int count = 0, read;
                while (count < buffer.Length && (read = Console.In.Read(buffer, count, buffer.Length - count)) > 0) count += read;
                if (count == 64 && buffer.Take(count).All(value => value >= '0' && value <= '9' || value >= 'A' && value <= 'F'))
                    challenge = new string(buffer, 0, count);
            }
            catch (IOException) { }
        }
        if (challenge is null) { Shutdown(1); return; }
        // The host waits for this answer and the challenge can be read only once, so a hung start ends as not approved and isn't tried again.
        KillerFamily.Shell.DrawingGuard.TryOut();
        TaskbarIdentity.UseRepair();
        RepairConfirmWindow? confirm = index + 1 < e.Args.Length ? RepairConfirmWindow.TryCreate(e.Args[index + 1]) : null;
        if (confirm is null)
        {
            Shutdown(1);
            return;
        }
        MainWindow = confirm;
        confirm.Closed += (_, _) =>
        {
            bool approved = confirm.Approved;
            if (approved)
            {
                try { Console.Out.WriteLine("APPROVED:" + challenge); Console.Out.Flush(); }
                catch (IOException) { approved = false; }
            }
            Shutdown(approved ? 0 : 1);
        };
        confirm.Show();
    }

    /// <summary>The list of AI apps, or the question about the one the host found. Each has one window per session: opening the
    /// list again brings it forward, and no second question opens beside the first.</summary>
    private void StartAiApps(string? offered)
    {
        string? app = AiApps.Known(offered);
        if (offered is not null && app is null) { Shutdown(1); return; }
        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\KillerMCP-" + (app is null ? "AiApps-" : "AiAppOffer-") + Sid, out bool first);
        if (!first)
        {
            if (app is null) _wake.Set();
            Shutdown();
            return;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        TaskbarIdentity.UseAiApps();
        DialogWindow window = app is null ? new AiAppsWindow() : new AiAppOfferWindow(app, new AiApps());
        MainWindow = window;
        // A change that is still running finishes first, so closing the window never leaves an app's settings half done.
        // Until then this window no longer counts as open, so choosing Connect AI apps again opens a new one.
        window.Closed += async (_, _) =>
        {
            _wakeWait?.Unregister(null);
            _wakeWait = null;
            _wake?.Dispose();
            _wake = null;
            try { await window.Pending; } catch { }
            Shutdown();
        };
        if (app is null) _wakeWait = ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) => Dispatcher.BeginInvoke(new Action(() => { if (window.IsLoaded) window.ShowFront(); })),
            null, Timeout.Infinite, false);
        window.ShowFront();
    }

    private void StartUpdate(string[] args)
    {
        // One update window per user session. A later launch hands its arguments to the open
        // window and brings it forward instead of opening a second copy.
        _instance = new Mutex(true, InstanceName, out bool first);
        if (!first)
        {
            WriteHandoff(args);
            WakeFirstInstance();
            _instance.Dispose();
            _instance = null;
            Shutdown();
            return;
        }
        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName);
        _wakeWait = ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) => Dispatcher.BeginInvoke(OnWake),
            null, Timeout.Infinite, false);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        TaskbarIdentity.UseUpdate();
        _update = new UpdateWindow(args);
        MainWindow = _update;
        _update.Closed += (_, _) => Shutdown();

        // While an update is offered it waits in the notification area, so Later and the close
        // button hide the window instead of dropping the update until the next notice.
        _tray = new TrayIcon();
        _tray.OpenRequested += () => _update?.ShowFront();
        _tray.ReleaseNotesRequested += () => _update?.OpenReleaseNotes();
        _tray.ExitRequested += () => _update?.Exit();
        _update.UpdateStateChanged += SyncTray;
        SyncTray();
        _update.Start();
        SignalNoticeOpened();
    }

    // Tells the host that opened this notice that it is up, so the host records it as shown.
    private static void SignalNoticeOpened()
    {
        try
        {
            using var opened = EventWaitHandle.OpenExisting(NoticeOpenedName);
            opened.Set();
        }
        catch { }
    }

    private void SyncTray()
    {
        if (_update is null || _tray is null) return;
        if (_update.OffersUpdate) _tray.Show(_update.TrayTip);
        else _tray.Hide();
        _update.KeepInTray = _tray.IsVisible;
    }

    private void OnWake()
    {
        string[]? args = ReadHandoff();
        if (_update is null || args is null) return;
        _update.Reload(args);
        SignalNoticeOpened();
    }

    private static void WakeFirstInstance()
    {
        // The first copy creates its wake event just after it claims the instance, so a launch in
        // that gap retries briefly rather than dropping its arguments.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                using var wake = EventWaitHandle.OpenExisting(WakeName);
                wake.Set();
                return;
            }
            catch (WaitHandleCannotBeOpenedException) { Thread.Sleep(100); }
            catch { return; }
        }
    }

    private static string HandoffPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerMCP", "update-window-handoff.json");

    private static void WriteHandoff(string[] args)
    {
        try
        {
            WithHandoffLock(() =>
            {
                string path = HandoffPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, new JavaScriptSerializer().Serialize(args) + Environment.NewLine);
                return args;
            });
        }
        catch { }
    }

    private static string[]? ReadHandoff()
    {
        try
        {
            return WithHandoffLock(() =>
            {
                string path = HandoffPath();
                if (!File.Exists(path)) return null;
                string[]? args = new JavaScriptSerializer().Deserialize<string[]>(File.ReadAllText(path));
                File.Delete(path);
                return args;
            });
        }
        catch { return null; }
    }

    private static string[]? WithHandoffLock(Func<string[]?> action)
    {
        using var gate = new Mutex(false, HandoffLockName);
        try { if (!gate.WaitOne(TimeSpan.FromSeconds(2))) return null; }
        catch (AbandonedMutexException) { }
        try { return action(); }
        finally { gate.ReleaseMutex(); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _wakeWait?.Unregister(null);
        _wake?.Dispose();
        _tray?.Dispose();
        if (_instance is not null)
        {
            try { _instance.ReleaseMutex(); } catch { }
            _instance.Dispose();
        }
        base.OnExit(e);
    }
}
