using System.Threading.Tasks;
using System.Windows;
using KillerMCP.Localization;

namespace KillerMCP.Notify;

/// <summary>Asks once whether KillerMCP may connect an AI app it found. No is remembered. The X answers nothing, and the host asks
/// again another day.</summary>
public partial class AiAppOfferWindow : DialogWindow
{
    /// <summary>The Start menu entry setup makes. It has one name in every language, so the text about it names what is there.</summary>
    internal const string StartMenuEntry = "Connect AI apps";

    private readonly string _app;
    private readonly IAiApps _apps;

    public AiAppOfferWindow(string app, IAiApps apps)
    {
        _app = app;
        _apps = apps;
        InitializeComponent();
        LocalizedWindow.Heading(HeadingText);
        HeadingText.Text = Loc.Format("Str_Ai_OfferHeading", app);
        BodyText.Text = Loc.Format("Str_Ai_OfferBody", app);
        LaterText.Text = Loc.Format("Str_Ai_OfferLater", StartMenuEntry);
    }

    private void No_Click(object sender, RoutedEventArgs e) => Pending = DeclineAsync();

    // The window closes once the no is saved. Without that the question would come back, so the user is told.
    private async Task DeclineAsync()
    {
        NoButton.IsEnabled = ConnectButton.IsEnabled = false;
        try
        {
            await _apps.DeclineAsync(_app);
            Close();
        }
        catch (Exception exception)
        {
            BodyText.Text = exception.Message;
            NoButton.IsEnabled = ConnectButton.IsEnabled = true;
            NoButton.Focus();
        }
    }

    private void OnlyClose()
    {
        NoButton.Visibility = ConnectButton.Visibility = Visibility.Collapsed;
        CloseButton.Visibility = Visibility.Visible;
        CloseButton.Focus();
    }

    private void Connect_Click(object sender, RoutedEventArgs e) => Pending = ConnectAsync();

    private async Task ConnectAsync()
    {
        NoButton.IsEnabled = ConnectButton.IsEnabled = false;
        try
        {
            await _apps.ConnectAsync(_app);
            HeadingText.Text = Loc.Format("Str_Ai_DoneHeading", _app);
            BodyText.Text = Loc.Format("Str_Ai_Restart", _app);
            OnlyClose();
        }
        catch (Exception exception)
        {
            if ((exception as AiAppRefusal)?.Step is { } step)
            {
                HeadingText.Text = step.Heading;
                StepBlock.IsMain = true;
                StepBlock.Step = step;
                StepScroller.Visibility = Visibility.Visible;
                BodyText.Visibility = LaterText.Visibility = Visibility.Collapsed;
                OnlyClose();
                return;
            }
            BodyText.Text = exception.Message;
            NoButton.IsEnabled = ConnectButton.IsEnabled = true;
        }
    }
}
