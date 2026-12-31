using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KillerMCP.Controls;
using KillerMCP.Localization;

namespace KillerMCP.Setup
{
    public partial class SetupDialog : Window
    {
        private bool _confirmed;

        private SetupDialog(string heading, string detail, bool confirmation, string? confirmLabel = null, bool cancelIsDefault = false, bool warning = false)
        {
            // A message can come after an install that nobody watches. If it can't be drawn, setup ends instead of staying invisible.
            KillerFamily.Shell.DrawingGuard.TryOut();
            InitializeComponent();
            LocalizedWindow.Apply(this);
            TaskbarIdentity.Track(this);
            ScreenRoom.Attach(this, shadow: 10);
            ScreenRoom.ScrollByKeyboard(DetailScroller);
            LocalizedWindow.Heading(HeadingText);
            HeadingText.Text = heading;
            DetailText.Text = detail;
            CancelButton.Visibility = confirmation ? Visibility.Visible : Visibility.Collapsed;
            OkButton.Content = confirmLabel ?? Loc.Get(confirmation ? "Str_Uninstall" : "Str_OK");
            // For a step that cannot be undone, a stray Enter cancels instead of confirming.
            OkButton.IsDefault = !cancelIsDefault;
            CancelButton.IsDefault = cancelIsDefault;
            if (cancelIsDefault) Loaded += (_, _) => CancelButton.Focus();
            NoticeIcon.Icon = confirmation || warning ? "warning" : "error";
            // In a contrast theme the icon has this one color.
            System.Windows.Documents.TextElement.SetForeground(NoticeIcon, new SolidColorBrush(confirmation || warning
                ? Color.FromRgb(255, 190, 80)
                : Color.FromRgb(227, 93, 106)));
            GrainLayer.Background = PaperTheme.CreateGrain();
        }

        internal static bool ConfirmUninstall(Window? owner = null)
        {
            SetupApplication.Current();
            var dialog = new SetupDialog(
                Loc.Get("Str_Dialog_UninstallHeading"),
                Loc.Get("Str_Dialog_UninstallDetail"),
                confirmation: true,
                cancelIsDefault: true);
            if (owner != null) { dialog.Owner = owner; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            dialog.ShowDialog();
            return dialog._confirmed;
        }

        internal static bool ConfirmUpdate(string version)
        {
            SetupApplication.Current();
            var dialog = new SetupDialog(
                Loc.Format("Str_Dialog_UpdateHeading", version),
                Loc.Get("Str_Dialog_UpdateDetail"),
                confirmation: true,
                confirmLabel: Loc.Get("Str_Update"));
            dialog.ShowDialog();
            return dialog._confirmed;
        }

        internal static void ShowFailure(string message)
        {
            SetupApplication.Current();
            var dialog = new SetupDialog(Loc.Get("Str_Dialog_FailureHeading"), Loc.Translate(message), confirmation: false);
            dialog.ShowDialog();
        }

        /// <summary>The uninstall finished, and the user still has something to do.</summary>
        internal static void ShowUninstalled(string message)
        {
            SetupApplication.Current();
            var dialog = new SetupDialog(Loc.Get("Str_Setup_Uninstalled"), Loc.Translate(message), confirmation: false, warning: true);
            dialog.ShowDialog();
        }

        private void Ok_Click(object sender, RoutedEventArgs e) { _confirmed = true; Close(); }
        private void Cancel_Click(object sender, RoutedEventArgs e) { _confirmed = false; Close(); }
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    }
}
