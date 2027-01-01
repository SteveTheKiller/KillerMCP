using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;

namespace KillerMCP.Controls
{
    /// <summary>The icon above the name in one piece, at the top of a window's left side.</summary>
    public partial class BrandMark : UserControl
    {
        public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(BrandMark),
            new PropertyMetadata(0.0, (mark, _) => ((BrandMark)mark).Place()));

        /// <summary>Between the icon and the letters that a Windows contrast theme shows. The piece is as high as the two with this between them.</summary>
        public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

        public BrandMark()
        {
            InitializeComponent();
            Whole.Mark = WordmarkArtStacked.Own;
            Place();
        }

        private void Place()
        {
            Letters.Margin = new Thickness(0, Gap, 0, 0);
            Whole.Scale = (121.9 + Gap) / WordmarkArtStacked.Own.Whole.Height;
        }
    }
}
