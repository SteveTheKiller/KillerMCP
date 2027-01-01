using System.Windows;
using System.Windows.Controls;

namespace KillerMCP.Controls
{
    /// <summary>The left side of the setup wizard and of the AI app windows: the icon, the name, the version and the apps KillerMCP
    /// works with. The fonts come from the window around it.</summary>
    public partial class BrandPane : UserControl
    {
        public static readonly DependencyProperty IsSmallProperty = DependencyProperty.Register(nameof(IsSmall), typeof(bool), typeof(BrandPane),
            new PropertyMetadata(false, (pane, change) => ((BrandPane)pane).ShowSmall((bool)change.NewValue)));
        public static readonly DependencyProperty VersionProperty = DependencyProperty.Register(nameof(Version), typeof(string), typeof(BrandPane),
            new PropertyMetadata(null, (pane, change) => ((BrandPane)pane).VersionLabel.SetVersion((string?)change.NewValue ?? string.Empty)));

        public static readonly DependencyProperty ConnectedProperty = DependencyProperty.Register(nameof(Connected), typeof(bool), typeof(BrandPane),
            new PropertyMetadata(false, (pane, change) => ((BrandPane)pane).Mark.Connected = (bool)change.NewValue));

        /// <summary>The icon and the name as one piece (BrandMark).</summary>
        public bool Connected { get => (bool)GetValue(ConnectedProperty); set => SetValue(ConnectedProperty, value); }
        /// <summary>For a low window: without the apps KillerMCP works with.</summary>
        public bool IsSmall { get => (bool)GetValue(IsSmallProperty); set => SetValue(IsSmallProperty, value); }
        public string? Version { get => (string?)GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

        public BrandPane() => InitializeComponent();

        private void ShowSmall(bool small) => WorksWith.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
    }
}
