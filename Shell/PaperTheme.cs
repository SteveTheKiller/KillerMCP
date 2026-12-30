using System;
using System.Windows;
using System.Windows.Media;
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
            string themes = "/" + typeof(PaperTheme).Assembly.GetName().Name + ";component/Themes/";
            foreach (string part in new[] { "Black.xaml", "Accents/Black/Magenta.xaml" })
            {
                var theme = (ResourceDictionary)Application.LoadComponent(new Uri(themes + part, UriKind.Relative));
                foreach (object key in theme.Keys) this[key] = theme[key];
            }

            this["ChipEdgeBrush"] = this["PaneBorderBrush"];
            this["ChipHoverEdgeBrush"] = this["DimTextBrush"];
            this["ChipFaceBrush"] = ColorContrast.ButtonFace(this);
            this["ChipHoverFaceBrush"] = ColorContrast.ButtonHover(this, "SurfaceHoverBrush");
            this["ToolHoverFaceBrush"] = ColorContrast.ToolHover(this);
            this["OutlineTextBrush"] = this["OutlineBtnBrush"];
            this["OutlineFaceBrush"] = this["OutlineHoverBrush"] = this["OutlineRestBrush"] = Brushes.Transparent;
            this["PrimaryFillBrush"] = this["PrimaryButtonFaceBrush"] = Fill(((SolidColorBrush)this["PrimaryBrush"]).Color);
            this["PrimaryButtonTextBrush"] = this["OnPrimaryBrush"];
            InkTheme.Finish(this);

            // Windows' contrast themes get straight edges, as in every Killer app.
            if (SystemParameters.HighContrast) this["CutPaper"] = false;
            // What isn't cut has one corner. The windows draw their own frame, with Windows' small round corner.
            this["ControlCornerRadius"] = this["SmallCornerRadius"] = this["PanelCornerRadius"];
            this["WindowCornerRadius"] = new CornerRadius(4);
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
