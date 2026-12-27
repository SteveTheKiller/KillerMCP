using System;
using System.Diagnostics;
using System.Linq;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerMCP.Controls;
using KillerMCP.Localization;

namespace KillerMCP.Setup
{
    public partial class InstallerWizard : Window
    {
        private readonly string _destination;
        private readonly bool _isolated;
        private readonly string _preferencesPath;
        private readonly string _initialBehavior;
        private bool _installed;
        private string? _installedVersion;

        private InstallerWizard(string destination, bool isolated)
        {
            _destination = destination;
            _isolated = isolated;
            InitializeComponent();
            LocalizedWindow.Apply(this);
            LocalizedWindow.Heading(Heading);
            LocalizedWindow.KeepLeftToRight(InstallLocation);
            _preferencesPath = UpdatePreferences.PathFor(destination, isolated);
            _initialBehavior = UpdatePreferences.Read(_preferencesPath);
            foreach (ComboBoxItem option in UpdateBehaviorBox.Items)
                if ((string)option.Tag == _initialBehavior) UpdateBehaviorBox.SelectedItem = option;
            TaskbarIdentity.Track(this);
            ScreenRoom.Attach(this, shadow: 8);
            ScreenRoom.ScrollByKeyboard(StatusScroller);
            VersionLabel.SetVersion(Program.CurrentVersion);
            InstallLocation.Text = destination;
            ImageBrush grain = CreateGrain();
            GrainLayer.Background = grain;
            SidebarGrain.Background = grain;
            FrameGrain.Background = grain;
            SetRuntimeStatus();
            SetInstallState();
        }

        internal static int Run(string destination, bool isolated)
        {
            SetupApplication.Current();
            var wizard = new InstallerWizard(destination, isolated);
            bool? result = wizard.ShowDialog();
            return result == true ? KillerFamily.Deployment.InstallerExitCodes.Success : KillerFamily.Deployment.InstallerExitCodes.Cancelled;
        }

        private void SetRuntimeStatus()
        {
            if (Program.IsStorePackage)
            {
                // The Store setup carries its own runtime, so there is nothing to check or download.
                RuntimeStatus.Visibility = Visibility.Collapsed;
                RuntimeLink.Visibility = Visibility.Collapsed;
                return;
            }
            bool ready = Program.HasRuntime10(_isolated);
            RuntimeStatus.Text = Loc.Get(ready ? "Str_Setup_RuntimeReady" : "Str_Setup_RuntimeMissing");
            RuntimeStatus.Foreground = ready ? (Brush)FindResource("PrimaryBrush") : new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 190, 80));
            RuntimeLink.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
            InstallButton.IsEnabled = ready;
        }

        private void SetInstallState()
        {
            _installedVersion = Program.InstalledVersion(_destination);
            bool present = _installedVersion != null;
            UninstallButton.Visibility = present ? Visibility.Visible : Visibility.Collapsed;
            if (!present) return;

            bool current = string.Equals(_installedVersion, Program.CurrentVersion, StringComparison.Ordinal);
            Heading.Text = Loc.Get(current ? "Str_Setup_AlreadyInstalled" : "Str_Setup_ReadyToUpgrade");
            Status.Text = Loc.Format("Str_Setup_InstalledVersion", _installedVersion);
            InstallButton.Content = Loc.Get(current ? "Str_Reinstall" : "Str_Upgrade");
        }

        private async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (_installed) { DialogResult = true; return; }
            if (!Program.RuntimeReady(_isolated)) { SetRuntimeStatus(); return; }
            try
            {
                string behavior = (string)((ComboBoxItem)UpdateBehaviorBox.SelectedItem).Tag;
                UpdateBehaviorBox.IsEnabled = false;
                InstallButton.IsEnabled = false;
                Heading.Text = Loc.Get("Str_Setup_Installing");
                Status.Text = Loc.Get("Str_Setup_InstallingStatus");
                await Task.WhenAll(Task.Run(() => Program.Install(_destination)), Task.Delay(700));
                UpdatePreferences.Save(_preferencesPath, behavior, _initialBehavior);
                _installed = true;
                Heading.Text = Loc.Get("Str_Setup_Installed");
                Status.Text = Loc.Get("Str_Setup_InstalledStatus")
                    + (Program.InstallWarnings.Count == 0 ? string.Empty : Environment.NewLine + string.Join(Environment.NewLine, Program.InstallWarnings.Select(warning => Loc.Translate(warning.Substring("Warning: ".Length)))));
                Status.Foreground = (Brush)FindResource("PrimaryBrush");
                InstallButton.Content = Loc.Get("Str_Done");
                InstallButton.IsEnabled = true;
                UninstallButton.Visibility = Visibility.Collapsed;
            }
            catch (Exception exception)
            {
                UpdateBehaviorBox.IsEnabled = true;
                Heading.Text = Loc.Get("Str_Dialog_FailureHeading");
                Status.Text = Loc.Translate(exception.Message);
                Status.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(227, 93, 106));
                InstallButton.IsEnabled = true;
            }
        }

        private async void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            if (!SetupDialog.ConfirmUninstall(this)) return;
            try
            {
                InstallButton.IsEnabled = false;
                UninstallButton.IsEnabled = false;
                Heading.Text = Loc.Get("Str_Setup_Uninstalling");
                Status.Text = Loc.Get("Str_Setup_UninstallingStatus");
                var uninstall = Task.Run(() => Program.UninstallRegistered(_destination));
                await Task.WhenAll(uninstall, Task.Delay(700));
                _installed = true;
                Heading.Text = Loc.Get("Str_Setup_Uninstalled");
                Status.Text = uninstall.Result.Count == 0 ? Loc.Get("Str_Setup_UninstalledStatus") : Loc.Translate(ClientWarnings.Text(uninstall.Result));
                Status.Foreground = (Brush)FindResource("PrimaryBrush");
                InstallButton.Content = Loc.Get("Str_Done");
                InstallButton.IsEnabled = true;
                UninstallButton.Visibility = Visibility.Collapsed;
            }
            catch (Exception exception)
            {
                Heading.Text = Loc.Get("Str_Dialog_FailureHeading");
                Status.Text = Loc.Translate(exception.Message);
                Status.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(227, 93, 106));
                InstallButton.IsEnabled = true;
                UninstallButton.IsEnabled = true;
            }
        }

        private void RuntimeLink_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo("https://dotnet.microsoft.com/en-us/download/dotnet/10.0") { UseShellExecute = true });
        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }

        private static ImageBrush CreateGrain()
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
            var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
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
}
