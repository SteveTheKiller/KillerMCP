using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerFamily.Controls;
using KillerFamily.Theming;
using KillerMCP.Services;

namespace KillerMCP.Controls
{
    /// <summary>Black with the Magenta accent, and the colors that the kit works out from it for buttons, rows and fields cut from
    /// paper (MarkerStroke.cs, InkTheme). In the bigger Killer apps ThemeManager does this for every theme. KillerMCP has only this one.</summary>
    public sealed class PaperTheme : ResourceDictionary
    {
        public PaperTheme()
        {
            AppMark.Art = WordmarkArt.Own;   // setup and the notifier both start with this look
            string themes = "/" + typeof(PaperTheme).Assembly.GetName().Name + ";component/Themes/";
            foreach (string part in new[] { "Black.xaml", "Accents/Black/Magenta.xaml" })
            {
                var theme = (ResourceDictionary)Application.LoadComponent(new Uri(themes + part, UriKind.Relative));
                foreach (object key in theme.Keys) this[key] = theme[key];
            }

            this["TextFieldBrush"] = this["BackgroundBrush"];   // fields, boxes and rows on a page, as in the kit's ThemeManager
            this["ChipEdgeBrush"] = this["PaneBorderBrush"];
            this["ChipHoverEdgeBrush"] = this["DimTextBrush"];
            this["ChipFaceBrush"] = ColorContrast.ButtonFace(this);
            this["ChipHoverFaceBrush"] = ColorContrast.ButtonHover(this, "SurfaceHoverBrush");
            this["ToolHoverFaceBrush"] = ColorContrast.ToolHover(this);
            this["OutlineTextBrush"] = this["OutlineBtnBrush"];
            this["OutlineFaceBrush"] = this["OutlineHoverBrush"] = this["OutlineRestBrush"] = Brushes.Transparent;
            this["PrimaryFillBrush"] = Fill(((SolidColorBrush)this["PrimaryBrush"]).Color);
            this["DangerRed"] = new SolidColorBrush(Color.FromRgb(0xE0, 0x44, 0x44));   // the X that closes, as in the kit's ThemeManager
            InkTheme.Finish(this);   // the main button gets the selection's gradient here

            // Windows' contrast themes get straight edges, as in every Killer app, icons of one color and an X that is a letter.
            if (SystemParameters.HighContrast)
            {
                this["CutPaper"] = false;
                this["OneColorIcons"] = true;
                this["UncutVisibility"] = Visibility.Visible;
            }
            // What isn't cut has square corners, windows too.
            this["WindowCornerRadius"] = this["PanelCornerRadius"] = this["ControlCornerRadius"] = this["SmallCornerRadius"] = new CornerRadius(0);
            this["GrainTileBrush"] = CreateGrain();
            this["GrainOpacity"] = 0.24;   // CutFace draws the grain itself on what can't be clicked
        }

        /// <summary>The film grain on every window, menu and open list.</summary>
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

        // The accent, a little darker toward the bottom.
        private static Brush Fill(Color accent)
        {
            var fill = GradientPoint.Down(accent, Color.FromRgb((byte)(accent.R * 0.84), (byte)(accent.G * 0.84), (byte)(accent.B * 0.84)));
            fill.Freeze();
            return fill;
        }
    }
}
