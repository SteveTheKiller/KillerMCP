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

    public AiAppsWindow() : this(new AiApps()) { }

    public AiAppsWindow(IAiApps apps)
    {
        _apps = apps;
        InitializeComponent();
        LocalizedWindow.Heading(HeadingText);
        Loaded += (_, _) => { CloseButton.Focus(); Pending = LoadAsync(); };
    }

    private async Task LoadAsync()
    {
        try
        {
            AppList.ItemsSource = (await _apps.StatusAsync()).Select(app => new AiAppRow(app)).ToArray();
            StatusText.Visibility = Visibility.Collapsed;
        }
        catch (Exception exception) { StatusText.Text = exception.Message; }
    }

    private void Row_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var row = (AiAppRow)button.DataContext;
        if (row.State == AiAppState.NeedsAttention) row.IsOpen = !row.IsOpen;
        else Pending = ChangeAsync(row, connect: row.State == AiAppState.NotConnected);
    }

    private void Retry_Click(object sender, RoutedEventArgs e) => Pending = ChangeAsync((AiAppRow)((Button)sender).DataContext, connect: true);

    /// <summary>One change at a time, because the configurator writes the apps' settings.</summary>
    private async Task ChangeAsync(AiAppRow row, bool connect)
    {
        if (!AppList.IsEnabled) return;
        AppList.IsEnabled = false;
        try
        {
            await (connect ? _apps.ConnectAsync(row.Name) : _apps.DisconnectAsync(row.Name));
            row.Now(connect ? AiAppState.Connected : AiAppState.NotConnected);
        }
        catch (Exception exception) { row.Failed(exception.Message); }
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

    internal AiAppRow(AiApp app)
    {
        Name = app.Name;
        State = app.State;
        if (State == AiAppState.NeedsAttention) Message = Loc.Translate(app.Note ?? string.Empty);
    }

    internal AiAppState State { get; private set; }

    public string Name { get; }
    /// <summary>Why the app needs a look, or why the last change didn't work.</summary>
    public string Message { get; private set; } = string.Empty;
    public bool IsConnected => State == AiAppState.Connected;
    public bool IsHere => State != AiAppState.NotInstalled;
    public bool CanConnect => State == AiAppState.NotConnected;
    public bool HasPlainButton => State is AiAppState.Connected or AiAppState.NeedsAttention;
    public bool CanRetry => State == AiAppState.NeedsAttention;
    public string StateText => Loc.Get("Str_Ai_State_" + State);
    public string ButtonText => Loc.Get(State switch { AiAppState.Connected => "Str_Ai_Disconnect", AiAppState.NeedsAttention => "Str_Ai_Details", _ => "Str_Ai_Connect" });
    public string ButtonName => Name + ": " + ButtonText;
    public string ConnectName => Name + ": " + Loc.Get("Str_Ai_Connect");
    public bool IsOpen { get => _open; set { _open = value; Changed(); } }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal void Now(AiAppState state) { State = state; Message = string.Empty; IsOpen = false; }

    internal void Failed(string reason) { Message = reason; IsOpen = true; }

    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
