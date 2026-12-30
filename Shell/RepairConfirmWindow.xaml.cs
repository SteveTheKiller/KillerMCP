using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KillerMCP.Localization;

namespace KillerMCP.Notify;

public partial class RepairConfirmWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _remaining = 270;
    private int _armDelay = 2;
    private bool _closed;

    public bool Approved { get; private set; }

    private RepairConfirmWindow(RepairApprovalText request)
    {
        InitializeComponent();
        LocalizedWindow.Apply(this);
        if (request.TargetShown == request.Target) LocalizedWindow.KeepLeftToRight(TargetText);
        // Signature details are lines of translated labels, so only a command keeps its own direction.
        if (!request.IsSignature) LocalizedWindow.KeepLeftToRight(CommandText);
        TaskbarIdentity.Track(this);
        GrainLayer.Background = KillerMCP.Controls.PaperTheme.CreateGrain();
        PaneGrain.Background = GrainLayer.Background;
        Title = request.WindowTitle;
        LocalizedWindow.Heading(HeadingText);
        HeadingText.Text = request.Heading;
        SidebarLabel.Text = request.SidebarLabel;
        TargetLabel.Text = request.TargetLabel;
        DetailsExpander.Header = request.DetailsHeader;
        FooterText.Text = request.Footer;
        TitleText.Text = request.TitleShown;
        TargetText.Text = request.TargetShown;
        TierText.Text = request.KindText;
        EffectsText.Text = request.EffectsShown;
        CommandText.Text = request.CommandShown;
        _timer.Tick += Timer_Tick;
        Closed += (_, _) => { _closed = true; _timer.Stop(); };
        Loaded += (_, _) =>
        {
            Activate();
            DenyButton.Focus();
            _timer.Start();
            UpdateTimer();
        };
    }

    public static RepairConfirmWindow? TryCreate(string encoded)
    {
        var request = RepairApprovalText.Parse(encoded);
        return request is null ? null : new RepairConfirmWindow(request);
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_armDelay > 0 && --_armDelay == 0) ApproveButton.IsEnabled = true;
        if (--_remaining <= 0)
        {
            _timer.Stop();
            Close();
            return;
        }
        UpdateTimer();
    }

    private void UpdateTimer() => TimerText.Text = Loc.Format("Str_Approve_ClosesIn", $"{_remaining / 60}:{_remaining % 60:00}");

    private void Approve_Click(object sender, RoutedEventArgs e)
    {
        if (_closed || _armDelay > 0) return;
        Approved = true;
        _timer.Stop();
        Close();
    }

    private void Deny_Click(object sender, RoutedEventArgs e)
    {
        _timer.Stop();
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
