using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KillerMCP.Localization;

namespace KillerMCP.Notify;

/// <summary>The frame of the AI app windows: the brand on the left, the pane with its close button on the right. It is drawn by the
/// DialogWindow style in DialogStyles.xaml.</summary>
public class DialogWindow : Window
{
    public static readonly DependencyProperty IsSmallProperty = DependencyProperty.Register(nameof(IsSmall), typeof(bool), typeof(DialogWindow));
    public static readonly DependencyProperty GrainProperty = DependencyProperty.Register(nameof(Grain), typeof(Brush), typeof(DialogWindow));
    public static readonly DependencyProperty VersionProperty = DependencyProperty.Register(nameof(Version), typeof(string), typeof(DialogWindow));

    /// <summary>A question instead of a page, which has no room for the apps KillerMCP works with.</summary>
    public bool IsSmall { get => (bool)GetValue(IsSmallProperty); set => SetValue(IsSmallProperty, value); }
    public Brush? Grain { get => (Brush?)GetValue(GrainProperty); set => SetValue(GrainProperty, value); }
    public string? Version { get => (string?)GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

    /// <summary>Work that has to finish after the window is gone, before the program ends.</summary>
    internal Task Pending { get; private protected set; } = Task.CompletedTask;

    public DialogWindow()
    {
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        LocalizedWindow.Apply(this);
        TaskbarIdentity.Track(this);
        KillerMCP.Setup.ScreenRoom.Attach(this, shadow: 8);
        Grain = KillerMCP.Controls.PaperTheme.CreateGrain();
        Version = UpdateWindow.InstalledVersion();
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Close, (_, _) => Close()));
    }

    /// <summary>Opens the window, or brings it to the front, as the update window does.</summary>
    internal void ShowFront()
    {
        if (!IsVisible) Show();
        Activate();
        Topmost = true;
        Topmost = false;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!e.Handled && e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
