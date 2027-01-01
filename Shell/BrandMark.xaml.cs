using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;

namespace KillerMCP.Controls
{
    /// <summary>The icon above the name at the top of a window's left side. Each window says with one value, <see cref="Connected"/>,
    /// whether the two are one piece there.</summary>
    public partial class BrandMark : UserControl
    {
        public static readonly DependencyProperty ConnectedProperty = DependencyProperty.Register(nameof(Connected), typeof(bool), typeof(BrandMark),
            new PropertyMetadata(false, (mark, _) => ((BrandMark)mark).Place()));
        public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(BrandMark),
            new PropertyMetadata(0.0, (mark, _) => ((BrandMark)mark).Place()));

        /// <summary>The drawing with the icon above the name on one border. Without it they are two pieces everywhere.</summary>
        internal static KillerWordmark? ConnectedArt { get; set; }

        /// <summary>The icon and the name on one shared border, in the place the two have otherwise.</summary>
        public bool Connected { get => (bool)GetValue(ConnectedProperty); set => SetValue(ConnectedProperty, value); }
        /// <summary>Between the icon and the name when they are two pieces.</summary>
        public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

        public BrandMark() => InitializeComponent();

        // The left side's room beside what stands in it, and its width between the two.
        private const double Before = 22, After = 14, Between = 116;

        private void Place()
        {
            Words.Margin = new Thickness(0, Gap, 0, 0);
            if (Content is AppMark before) before.Children.Remove(Parts);
            Content = null;
            AppMark.SetPlain(Parts, false);
            Parts.Margin = new Thickness();
            Parts.MinWidth = 0;
            if (Connected && ConnectedArt is { } art && AppMark.Art is { } own)
            {
                // From the top of the icon's border to the foot of the name's, which hangs a little below the name's own place.
                double hangs = (own.Words.Height - 2 * (own.Middle - own.Words.Y)) * Words.Scale;
                double high = 2 * (own.Middle - own.Icon.Y) * Icon.Scale + Gap + own.Words.Height * Words.Scale;
                // It is in the middle of the whole left side. A Windows contrast theme has no piece and shows the two parts in their places.
                var whole = new AppMark { Mark = art, Scale = high / art.Whole.Height, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(-Before, 0, -After, -hangs) };
                AppMark.SetPlain(Parts, true);
                Parts.Margin = new Thickness(Before, 0, After, hangs);
                Parts.MinWidth = Between;
                whole.Children.Add(Parts);
                Content = whole;
            }
            else Content = Parts;
        }
    }
}
