using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerMCP.Localization;

namespace KillerMCP.Notify;

internal sealed class UpdateWindowOptions
{
    internal Func<string, Task<UpdateInstaller.VerifiedInstaller>> Download { get; set; } = UpdateInstaller.DownloadAndVerifyAsync;
    internal Func<UpdateInstaller.VerifiedInstaller, string, string, bool> StartInstaller { get; set; } = UpdateInstaller.TryStart;
    internal Action<UpdateWindow> Show { get; set; } = window => window.ShowFront();
    internal Action<UpdateWindow> Exit { get; set; } = window => window.Exit();
    internal string? PreferencesFile { get; set; }
}

public partial class UpdateWindow : Window
{
    private readonly UpdateWindowOptions _options;
    private string _installedVersion = "0.0.0";
    private string? _latestVersion;
    private string _releaseUrl = string.Empty;
    private string _behavior = "check";
    private bool _updated;
    private bool _loadingPreferences = true;
    private readonly UpdateRuns _runs = new();
    // Set when the automatic download failed: the button then opens the release page, as its label says.
    private bool _openReleaseOnClick;
    private UpdateInstaller.VerifiedInstaller? _downloadedInstaller;
    private string _statusPath = string.Empty;
    private bool _exiting;

    /// <summary>Raised when the offered version or the download state changes, for the tray.</summary>
    internal event Action? UpdateStateChanged;

    /// <summary>Set while the tray icon holds the update: closing the window then hides it.</summary>
    internal bool KeepInTray { get; set; }

    internal bool OffersUpdate => !_updated && _latestVersion is not null;

    internal string TrayTip => Loc.Format(_runs.Busy && Automatic ? "Str_Tray_Downloading" : "Str_Tray_Available", _latestVersion);

    public UpdateWindow(string[] args) : this(args, new UpdateWindowOptions()) { }

    internal UpdateWindow(string[] args, UpdateWindowOptions options)
    {
        _options = options;
        InitializeComponent();
        LocalizedWindow.Apply(this);
        LocalizedWindow.Heading(HeadingText);
        TaskbarIdentity.Track(this);
        GrainLayer.Background = CreateGrain();
        PaneGrain.Background = GrainLayer.Background;
        Apply(args);
    }

    private bool Automatic => !_updated && _latestVersion is not null && _behavior is "download" or "install";

    /// <summary>Opens the window, or starts the background download first for the automatic
    /// update choices, which show the window only when it needs the user.</summary>
    internal void Start()
    {
        if (Automatic) _ = RunAutomaticAsync();
        else ShowFront();
    }

    /// <summary>Takes over the arguments of a later launch, so the newest notification wins
    /// without opening a second window.</summary>
    internal void Reload(string[] args)
    {
        if (_runs.Busy && Same(args)) return;
        Apply(args);
        Start();
    }

    private bool Same(string[] args) =>
        string.Equals(Value(args, "--latest") ?? Value(args, "--version"), _latestVersion, StringComparison.OrdinalIgnoreCase)
        && Has(args, "--updated") == _updated
        && string.Equals(Value(args, "--behavior") ?? "check", _behavior, StringComparison.OrdinalIgnoreCase);

    private void Apply(string[] args)
    {
        _installedVersion = Value(args, "--installed") ?? InstalledVersion();
        _latestVersion = Value(args, "--latest") ?? Value(args, "--version");
        // --installer names the latest release's installer for older notifiers. The window downloads the
        // installer of the exact version it offers instead, so it is no longer read.
        _releaseUrl = SafeReleaseUrl(Value(args, "--release"));
        _behavior = Value(args, "--behavior") ?? "check";
        _updated = Has(args, "--updated");
        if (!_updated && !UpdateInstaller.IsNewerRelease(_latestVersion, _installedVersion)) _latestVersion = null;
        _statusPath = Value(args, "--status") ?? ReleaseNotes.DefaultStatusPath();
        // A download started for the notification this one replaces no longer owns the window.
        _runs.Supersede();
        _downloadedInstaller = null;
        _openReleaseOnClick = false;
        _loadingPreferences = true;
        SelectBehavior(ReadBehavior());
        _loadingPreferences = false;

        SetHeading(Loc.Get("Str_Update_NewHeading"));
        BodyText.Text = Loc.Get("Str_Update_NewBody");
        UpdateButton.Content = Loc.Get("Str_Update_Now");
        UpdateButton.Visibility = Visibility.Visible;
        UpdateButton.IsEnabled = true;
        LaterButton.Content = Loc.Get("Str_Update_Later");
        LaterButton.Margin = new Thickness(0, 0, 6, 0);
        SetSidebarVersion(_latestVersion ?? _installedVersion);
        VersionText.Text = Loc.Format("Str_Update_Installed", _installedVersion)
            + (_latestVersion is null ? string.Empty : "\n" + Loc.Format("Str_Update_Available", _latestVersion));
        SetStatus(Loc.Get("Str_Update_Source"));
        ShowNotes(_latestVersion is null ? null : ReleaseNotes.Read(_statusPath, _latestVersion));
        UpdateStateChanged?.Invoke();
        if (_updated) ShowSuccess();
        else if (_latestVersion is null)
        {
            SetHeading(Loc.Get("Str_Update_NoneHeading"));
            BodyText.Text = Loc.Get("Str_Update_NoneBody");
            StatusText.Text = Loc.Get("Str_Update_NoneStatus");
            UpdateButton.Visibility = Visibility.Collapsed;
            LaterButton.Content = Loc.Get("Str_Close");
            LaterButton.Margin = new Thickness(0);
        }
    }

    internal void ShowFront()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
    }

    private async Task RunAutomaticAsync()
    {
        string? version = _latestVersion;
        if (version is null) return;
        int run = _runs.Begin();
        UpdateButton.IsEnabled = false;
        UpdateStateChanged?.Invoke();
        try
        {
            var installer = await _options.Download(version);
            if (!_runs.IsCurrent(run)) return;
            _downloadedInstaller = installer;
            if (_behavior == "install" && ReadBehavior() == "install")
            {
                if (!_options.StartInstaller(_downloadedInstaller, version, "/silent /notify"))
                {
                    _downloadedInstaller = null;
                    throw new InvalidDataException("The downloaded update changed after it was verified.");
                }
                _options.Exit(this);
                return;
            }
            SetHeading(Loc.Get("Str_Update_ReadyHeading"));
            BodyText.Text = Loc.Get("Str_Update_ReadyBody");
            SetStatus(Loc.Get("Str_Update_ReadyStatus"));
            UpdateButton.Content = Loc.Get("Str_Update_InstallNow");
            _options.Show(this);
        }
        catch (Exception exception)
        {
            if (!_runs.IsCurrent(run)) return;
            SetHeading(Loc.Get("Str_Update_FailedHeading"));
            BodyText.Text = Loc.Get("Str_Update_FailedBody");
            SetStatus(Loc.Translate(exception.Message));
            UpdateButton.Content = Loc.Get("Str_Update_OpenRelease");
            _openReleaseOnClick = true;
            _options.Show(this);
        }
        finally
        {
            // A run a newer notification replaced leaves the button and tray to the newer one.
            if (_runs.End(run))
            {
                UpdateButton.IsEnabled = true;
                UpdateStateChanged?.Invoke();
            }
        }
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_updated || _latestVersion is null) { Close(); return; }
        // The background download is still running; a second one would start a second installer.
        if (_runs.Busy) return;
        if (_openReleaseOnClick) { OpenUrl(_releaseUrl); return; }
        UpdateButton.IsEnabled = false;
        int run = _runs.Begin();
        try
        {
            if (_downloadedInstaller is null)
            {
                SetStatus(Loc.Get("Str_Update_Downloading"));
                var installer = await _options.Download(_latestVersion);
                // A newer notification arrived during the download; the window now offers that one.
                if (!_runs.IsCurrent(run)) return;
                _downloadedInstaller = installer;
            }
            // The download may have waited in the temporary folder since it was checked, so it is checked again
            // through the same open file that starts.
            SetStatus(Loc.Get("Str_Update_Starting"));
            if (!_options.StartInstaller(_downloadedInstaller, _latestVersion, "/silent /notify"))
            {
                _downloadedInstaller = null;
                throw new InvalidDataException("The downloaded update changed after it was verified.");
            }
            Exit();
        }
        catch (Exception exception)
        {
            if (!_runs.IsCurrent(run)) return;
            SetStatus(Loc.Get("Str_Update_FailedOpening"));
            UpdateButton.IsEnabled = true;
            if (!OpenUrl(_releaseUrl)) SetStatus(Loc.Format("Str_Update_FailedManual", _releaseUrl));
            Debug.WriteLine(exception);
        }
        finally
        {
            _runs.End(run);
        }
    }

    private void ShowSuccess()
    {
        SetHeading(Loc.Get("Str_Update_DoneHeading"));
        SetSidebarVersion(_latestVersion ?? _installedVersion);
        VersionText.Text = Loc.Format("Str_Update_DoneVersion", _latestVersion);
        BodyText.Text = Loc.Get("Str_Update_DoneBody");
        StatusText.Text = Loc.Get("Str_Update_DoneStatus");
        UpdateButton.Visibility = Visibility.Collapsed;
        LaterButton.Content = Loc.Get("Str_Close");
        LaterButton.Margin = new Thickness(0);
    }

    private void SetStatus(string text) => StatusText.Text = text;

    private void SetHeading(string text)
    {
        KillerFamily.Theming.Marker.SetEnabled(HeadingText, false);
        HeadingText.Inlines.Clear();
        string[] parts = text.Split(new[] { "KillerMCP" }, StringSplitOptions.None);
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0)
            {
                // The heading reads in Killer Sans; the product name inside it is the wordmark,
                // Punktype and Lacquer scaled to the same capital heights as the title bar.
                HeadingText.Inlines.Add(new Run("Killer")
                {
                    FontFamily = (FontFamily)FindResource("Wordmark"),
                    FontSize = HeadingText.FontSize * 0.7112,
                });
                var name = new Run("MCP")
                {
                    Foreground = (Brush)FindResource("AccentLogo"),
                    FontFamily = (FontFamily)FindResource("WordmarkAccent"),
                    FontSize = HeadingText.FontSize * 1.068,
                };
                KillerFamily.Theming.Marker.SetWord(name, true);
                HeadingText.Inlines.Add(name);
            }
            if (parts[i].Length == 0) continue;
            // A little room, because the brush stroke behind the name ends past its last letter. The text beside
            // that letter comes after the name, or before it in a language read from the right.
            bool fromTheRight = HeadingText.FlowDirection == FlowDirection.RightToLeft;
            if (i > 0 && !fromTheRight) HeadingText.Inlines.Add(new Run("\u2005"));
            HeadingText.Inlines.Add(new Run(parts[i]));
            if (i < parts.Length - 1 && fromTheRight) HeadingText.Inlines.Add(new Run("\u2005"));
        }
        KillerFamily.Theming.Marker.SetEnabled(HeadingText, parts.Length > 1);
    }

    private void BehaviorBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingPreferences || BehaviorBox.SelectedItem is not ComboBoxItem item || item.Tag is not string behavior) return;
        _behavior = behavior;
        try { KillerMCP.Setup.UpdatePreferences.Write(PreferencesPath(), behavior); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SetStatus(Loc.Format("Str_Update_ChoiceNotSaved", exception.Message));
        }
    }

    private void SelectBehavior(string behavior)
    {
        foreach (object item in BehaviorBox.Items)
        {
            if (item is ComboBoxItem option && string.Equals(option.Tag as string, behavior, StringComparison.OrdinalIgnoreCase))
            {
                BehaviorBox.SelectedItem = option;
                return;
            }
        }
        BehaviorBox.SelectedIndex = 1;
    }

    private string ReadBehavior() => KillerMCP.Setup.UpdatePreferences.Read(PreferencesPath());

    private string PreferencesPath() => _options.PreferencesFile ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerMCP", "update-preferences.json");

    private void Later_Click(object sender, RoutedEventArgs e) => Close();

    private void SetSidebarVersion(string version) =>
        SidebarVersion.SetVersion(version, () => OpenUrl(ReleaseNotes.ReleaseUrl(version)), Loc.Format("Str_Update_OpenNotes", version));

    private void ReleaseNotes_Click(object sender, RoutedEventArgs e) => OpenReleaseNotes();

    internal void OpenReleaseNotes() => OpenUrl(ReleaseNotes.ReleaseUrl(_latestVersion ?? _installedVersion));

    /// <summary>Closes the window for good, past the tray, and ends the notifier.</summary>
    internal void Exit()
    {
        _exiting = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting && KeepInTray && OffersUpdate)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    private static string SafeReleaseUrl(string? value) => UpdateInstaller.SafeReleaseUrl(value);

    private static bool OpenUrl(string url)
    {
        url = SafeReleaseUrl(url);
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
            return false;
        }
    }

    /// <summary>Lists the release notes between the body text and the update choice, or hides the
    /// section when the host has not stored notes for this version.</summary>
    private void ShowNotes(ReleaseNotes? notes)
    {
        NotesList.Children.Clear();
        NotesScroller.ScrollToTop();
        bool show = notes is not null;
        NotesPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        NotesRow.Height = show ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        if (notes is null) return;
        NotesHeading.Text = Loc.Format("Str_Update_WhatsNew", _latestVersion);
        NotesLink.ToolTip = Loc.Format("Str_Update_OpenNotesGitHub", _latestVersion);
        System.Windows.Automation.AutomationProperties.SetName(NotesLink, Loc.Get("Str_Update_FullNotes"));
        var text = (Brush)FindResource("MutedTextBrush");
        var muted = (Brush)FindResource("DimTextBrush");
        var accent = (Brush)FindResource("PrimaryBrush");
        if (notes.Summary.Length > 0)
            NotesList.Children.Add(new TextBlock { Text = notes.Summary, Foreground = text, TextWrapping = TextWrapping.Wrap, LineHeight = 16, Margin = new Thickness(0, 0, 0, 4) });
        foreach (ReleaseNotes.Section section in notes.Sections)
        {
            if (!string.IsNullOrWhiteSpace(section.Heading))
                NotesList.Children.Add(new TextBlock { Text = section.Heading!.ToUpperInvariant(), FontSize = 9.5, Foreground = muted, Margin = new Thickness(0, 4, 0, 2) });
            foreach (string item in section.Items)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(new TextBlock { Text = "•", Foreground = accent });
                var line = new TextBlock { Text = item, Foreground = text, TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
                Grid.SetColumn(line, 1);
                row.Children.Add(line);
                NotesList.Children.Add(row);
            }
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private static bool Has(string[] args, string name) => args.Any(value => value.Equals(name, StringComparison.OrdinalIgnoreCase));

    internal static string InstalledVersion()
    {
        string hostPath = Path.Combine(AppContext.BaseDirectory, "KillerMCP.exe");
        string path = File.Exists(hostPath) ? hostPath : System.Reflection.Assembly.GetExecutingAssembly().Location;
        return FileVersionInfo.GetVersionInfo(path).ProductVersion?.Split('+')[0] ?? "0.0.0";
    }

    private static string? Value(string[] args, string name)
    {
        int index = Array.FindIndex(args, value => value.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    internal static ImageBrush CreateGrain()
    {
        // The family film grain from KillerUI GrainTexture: about a third of the pixels carry a speck,
        // half bright and half dark, so black surfaces stay black instead of lifting toward gray.
        const int size = 256;
        var pixels = new byte[size * size * 4];
        var random = new Random(1337);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (random.Next(3) != 0) continue;
            bool bright = random.Next(2) == 0;
            byte value = bright ? (byte)random.Next(190, 255) : (byte)random.Next(0, 50);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = value;
            pixels[i + 3] = (byte)random.Next(35, 95);
        }
        BitmapSource bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        bitmap.Freeze();
        return new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, size, size),
            Stretch = Stretch.None
        };
    }

}
