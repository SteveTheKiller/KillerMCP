using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerMCP.Localization;

namespace KillerMCP.Notify;

/// <summary>The AI apps on this computer, which of them have KillerMCP, and a button to change that.</summary>
public partial class AiAppsWindow : DialogWindow
{
    private readonly IAiApps _apps;
    private readonly ObservableCollection<AiAppRow> _rows = new();
    private int _changes;
    private bool _away, _looking;

    public AiAppsWindow() : this(new AiApps()) { }

    public AiAppsWindow(IAiApps apps)
    {
        _apps = apps;
        InitializeComponent();
        LocalizedWindow.Heading(HeadingText);
        AppList.ItemsSource = _rows;
        Loaded += (_, _) => { CloseButton.Focus(); Pending = LoadAsync(); };
        // An app can be installed, or its settings changed, while the user is in another window.
        Deactivated += (_, _) => _away = true;
        Activated += (_, _) => { if (_away && _rows.Count > 0 && Pending.IsCompleted) Pending = LookAgainAsync(); _away = false; };
    }

    private async Task LoadAsync()
    {
        try
        {
            Place(await _apps.StatusAsync());
            StatusText.Visibility = Visibility.Collapsed;
        }
        catch (Exception exception) { StatusText.Text = exception.Message; }
    }

    /// <summary>Asks again where the apps stand and changes only the rows that are different, so the user keeps the place.</summary>
    internal async Task LookAgainAsync()
    {
        if (_looking) return;
        _looking = true;
        int changes = _changes;
        try
        {
            var apps = await _apps.StatusAsync();
            // An answer from before a change the user made meanwhile is out of date.
            if (changes == _changes) Place(apps);
        }
        catch (Exception) { }   // Nobody asked, and the rows still say what was true.
        finally { _looking = false; }
    }

    // The order the apps come in: a row moves only when its app was installed or removed.
    private void Place(IReadOnlyList<AiApp> apps)
    {
        for (int i = 0; i < apps.Count; i++)
        {
            var row = _rows.FirstOrDefault(known => known.Name == apps[i].Name);
            if (row == null) { _rows.Insert(i, new AiAppRow(apps[i])); continue; }
            if (_rows.IndexOf(row) != i) _rows.Move(_rows.IndexOf(row), i);
            row.Is(apps[i]);
        }
    }

    private void Row_Click(object sender, RoutedEventArgs e)
    {
        var row = (AiAppRow)((Button)sender).DataContext;
        if (row.HasStep) Pending = CheckAsync(row);
        else if (row.State == AiAppState.NeedsAttention) row.IsOpen = !row.IsOpen;
        else Pending = ChangeAsync(row, connect: row.State == AiAppState.NotConnected);
    }

    private void Retry_Click(object sender, RoutedEventArgs e) => Pending = ChangeAsync((AiAppRow)((Button)sender).DataContext, connect: true);

    /// <summary>Looks whether the user has done what the row asks for. It only reads.</summary>
    private Task CheckAsync(AiAppRow row) => OneAtATimeAsync(row, async () =>
    {
        row.Said = null;
        try
        {
            var step = row.Step;
            Place(await _apps.StatusAsync());
            if (row.Step == step && step?.ShowsWhenDone == true) row.Said = Loc.Get("Str_Ai_NotYet");
        }
        catch (Exception exception) { row.Said = exception.Message; }   // The step stays.
    });

    private Task ChangeAsync(AiAppRow row, bool connect) => OneAtATimeAsync(row, async () =>
    {
        await (connect ? _apps.ConnectAsync(row.Name) : _apps.DisconnectAsync(row.Name));
        row.Is(new AiApp(row.Name, connect ? AiAppState.Connected : AiAppState.NotConnected, null), anew: true);
    });

    /// <summary>One change at a time, because the configurator writes the apps' settings.</summary>
    private async Task OneAtATimeAsync(AiAppRow row, Func<Task> work)
    {
        if (!AppList.IsEnabled) return;
        AppList.IsEnabled = false;
        _changes++;
        try { await work(); }
        catch (Exception exception) { row.Failed(exception); }
        finally
        {
            AppList.IsEnabled = true;
            // The button that was pressed lost the keyboard while it was off, or is gone.
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                (AppList.ItemContainerGenerator.ContainerFromItem(row) as UIElement)?.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First))));
        }
    }
}

internal sealed class AiAppRow : INotifyPropertyChanged
{
    private bool _open;
    private string? _note, _said;

    internal AiAppRow(AiApp app)
    {
        Name = app.Name;
        Take(app);
    }

    internal AiAppState State { get; private set; }

    public string Name { get; }
    /// <summary>Why the app needs a look, or why the last change didn't work.</summary>
    public string Message { get; private set; } = string.Empty;
    /// <summary>What the user has to do in the app's settings, where KillerMCP can't.</summary>
    public AppStep? Step { get; private set; }
    public bool HasStep => Step != null;
    public bool IsConnected => State == AiAppState.Connected && !HasStep;
    public bool IsHere => State != AiAppState.NotInstalled;
    public bool CanConnect => State == AiAppState.NotConnected && !HasStep;
    public bool HasPlainButton => HasStep || State is AiAppState.Connected or AiAppState.NeedsAttention;
    public bool CanRetry => State == AiAppState.NeedsAttention;
    public string StateText => Loc.Get(HasStep ? "Str_Ai_NeedsStep" : "Str_Ai_State_" + State);
    public string ButtonText => Loc.Get(HasStep ? "Str_Ai_CheckAgain" : State switch { AiAppState.Connected => "Str_Ai_Disconnect", AiAppState.NeedsAttention => "Str_Ai_Details", _ => "Str_Ai_Connect" });
    public string ButtonName => Name + ": " + ButtonText;
    public string ConnectName => Name + ": " + Loc.Get("Str_Ai_Connect");
    public bool IsOpen { get => _open && !HasStep; set { _open = value; Changed(); } }
    /// <summary>What the last look found, beside the step's buttons.</summary>
    public string? Said { get => _said; set { _said = value; Changed(); } }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Where the app stands now. A row that is there already stays as the user left it, unless it is taken
    /// <paramref name="anew"/>, without what an earlier change asked for.</summary>
    internal void Is(AiApp app, bool anew = false)
    {
        if (!anew && app.State == State && app.Note == _note) return;
        Take(app);
        Changed();
    }

    private void Take(AiApp app)
    {
        (State, _note, _said, _open) = (app.State, app.Note, null, false);
        Step = app.Step;
        Message = State == AiAppState.NeedsAttention ? Loc.Translate(app.Note ?? string.Empty) : string.Empty;
    }

    internal void Failed(Exception exception)
    {
        Step = (exception as AiAppRefusal)?.Step;
        Message = exception.Message;
        IsOpen = true;
    }

    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
