#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerMCP.Services;

namespace KillerFamily.Theming;

/// <summary>The marker stroke's outline in layout units: the same numbers for WPF, Avalonia and the sites' script.
/// Every heading gets its own stroke, picked from its own words.</summary>
internal static class MarkerStroke
{
    /// <summary>0 is the lighter fraying, up to 13 px; 1 is the heavy one, from 20 px.</summary>
    internal static double Fray(double fontSize) => Within((fontSize - 13) / 7, 0, 1);

    // .NET Framework has no Math.Clamp.
    private static double Within(double value, double least, double most) => Math.Max(least, Math.Min(most, value));

    /// <summary>How far the stroke may reach past the words: left, above and below, right.</summary>
    internal static (double Left, double Edge, double Right) Reach(double lineHeight, double fray)
    {
        double h = lineHeight + 4;
        return (Math.Round(4 + h * (.3 + .13 * fray)), Math.Round(1 + h * .07), Math.Round((5 + h * (.5 + .3 * fray)) * 1.15));
    }

    /// <summary>The same for a heading, whose stroke is the open tab's: the room a tab gives it at 13 px, and more with the size.</summary>
    internal static (double Left, double Edge, double Right) HeadingReach(double fontSize) => (7 * fontSize / 13, 3, 8 * fontSize / 13);

    private static uint Hash(string s) { uint h = 2166136261; foreach (char c in s) h = unchecked((h ^ c) * 16777619); return h; }

    private static Func<double> Random(uint start)
    {
        uint q = start;
        return () => { unchecked { q += 0x6D2B79F5; uint t = (q ^ q >> 15) * (1 | q); t = t + (t ^ t >> 7) * (61 | t) ^ t; return (t ^ t >> 14) / 4294967296.0; } };
    }

    /// <summary>What the eye sees: 0, 1 length of the left and right end; 2, 3 how much of the strands;
    /// 4, 5 the shape of each end; 6 tilt; 7, 8 streaks above and below.</summary>
    internal static double[] Look(string key)
    {
        var r = Random(Hash(key));
        double rough = r(), left = rough < .35 ? 1 + .2 * r() : .6 + .4 * r(), right = rough < .35 ? .55 + .15 * r() : .8 + .35 * r();
        return [left, right, .7 + .3 * r(), .7 + .3 * r(), Math.Floor(r() * 6), Math.Floor(r() * 6), (r() < .5 ? -1 : 1) * (.25 + .75 * r()), Math.Floor(r() * 4), Math.Floor(r() * 4)];
    }

    internal static bool Alike(double[] a, double[] b)
    {
        double d = Math.Abs(a[0] - b[0]) * 1.6 + Math.Abs(a[1] - b[1]) * 1.6 + Math.Abs(a[2] - b[2]) + Math.Abs(a[3] - b[3]) + Math.Abs(a[6] - b[6]) * .5;
        d += (a[4] != b[4] ? .35 : 0) + (a[5] != b[5] ? .5 : 0) + (a[7] != b[7] ? .15 : 0) + (a[8] != b[8] ? .15 : 0);
        return d < 1;
    }

    /// <summary>A look too close to one of the headings beside it is passed over for the next.</summary>
    internal static string Pick(string key, IReadOnlyList<double[]> near)
    {
        string k = key;
        for (int n = 1; n < 40 && (near.Any(o => Alike(Look(k), o)) || near.Skip(near.Count - 3).Any(o => o[5] == Look(k)[5])); n++) k = key + "#" + n;
        return k;
    }

    /// <summary>Closed shapes as x, y, x, y. Width and height include the reach.</summary>
    internal static List<double[]> Shapes(double w, double h, string key, double fray) => Shapes(w, h, key, fray, 0);

    private const double TitleSize = 22.52, Inset = 8;

    /// <summary>How far a wordmark's stroke reaches back under the word before it, and past its own end.</summary>
    internal static double WordBack(double size) => size * .38;
    internal static double WordPast(double size) => size * .4;

    /// <summary>The stroke of a wordmark, from the left edge of its marked word: the same at every size. The solid ink begins
    /// at that edge. Only a few thin strands run back under the last letter of the word before it, so that letter stays easy
    /// to read. The right end stays clear of what follows.</summary>
    internal static List<double[]> Wordmark(double wide, double high, double size, string key)
    {
        double k = size / TitleSize, back = WordBack(TitleSize);
        var shapes = Shapes(wide / k + back + WordPast(TitleSize), high / k, key, .2, back);
        foreach (double[] p in shapes)
            for (int i = 0; i < p.Length; i += 2) { p[i] = (p[i] - back) * k; p[i + 1] *= k; }
        return shapes;
    }

    /// <summary>The stroke behind a tab's name. A tab has little room beside its words, so both ends stay within 7 px on the
    /// left and 8 on the right, and the body reaches the whole name.</summary>
    internal static List<double[]> Behind(double w, double h, string key) => Shapes(w, h, key, 0, 0, true);

    private static List<double[]> Shapes(double w, double h, string key, double fray, double back, bool close = false)
    {
        double[] v = Look(key);
        var r = Random(Hash("ends " + key));
        double U(double a, double b) => a + (b - a) * r();
        var shapes = new List<double[]>();
        bool stray = h >= 18;
        double top = stray ? Math.Max(1.6, h * (.095 + .035 * fray)) : .6;
        bool word = back > 0;
        double left = word ? back : 3 + h * (.3 + .15 * fray), right = word ? WordPast(TitleSize) - 1.5 : (4 + h * (.55 + .32 * fray)) * 1.15, tilt = v[6] * Math.Min(h * .1, w * .02);
        if (close) { left = 7; right = 8; }
        void Add(params double[] p)
        {
            for (int i = 0; i < p.Length; i += 2) p[i + 1] = Within(p[i + 1] + tilt * (.5 - p[i] / w), 0, h);
            shapes.Add(p);
        }

        // The body, solid behind the words.
        double x0 = left, x1 = w - right;
        int n = Math.Max(3, (int)((x1 - x0) / 18));
        var body = new List<double>();
        for (int i = 0; i <= n; i++) { body.Add(x0 + (x1 - x0) * i / n); body.Add(top + (i == 0 || i == n ? 0 : U(-.6, .4))); }
        for (int i = n; i >= 0; i--) { body.Add(x0 + (x1 - x0) * i / n); body.Add(h - top + (i == 0 || i == n ? 0 : U(-.4, .6))); }
        Add(body.ToArray());

        double Round(double x) => Math.Floor(x + .5);
        double most = Math.Min(9 + Round(2 * fray), Math.Max(5, Round((h - 2 * top) / 2.1)));
        for (int a = 0; a < 2; a++)
        {
            int m = (int)Math.Max(4, Round(most * v[2 + a])), shape = (int)v[4 + a];
            double step = (h - 2 * top) / m, root = a == 1 ? x1 : x0, sign = a == 1 ? 1 : -1;
            double longest = a == 1 ? (4 + h * (.55 + .32 * fray)) * v[1] : Math.Min(left, left * v[0]);
            if (word) longest = a == 1 ? right : left;
            else if (close) longest = (a == 1 ? right : left) / (shape == 5 ? 1.2 : 1.05);
            // A heading sits at least 8 px in from its card's edge, and the longest strand stays within that.
            else if (a == 0) longest = Math.Min(longest, Inset / (shape == 5 ? 1.2 : 1.05));
            int odd = r() < .5 ? 0 : 1, lone = (int)(r() * m);
            for (int i = 0; i < m; i++)
            {
                double t = (double)i / (m - 1), c = Math.Abs(2 * t - 1);
                double e = shape switch { 0 => U(.2, 1), 1 => 1.05 - .65 * t, 2 => .4 + .65 * t, 3 => 1.05 - .6 * c, 4 => .45 + .6 * c, _ => i == lone ? 1.2 : U(.25, .6) };
                if (shape is > 0 and < 5) e *= i % 2 == odd ? U(.4, .6) : U(.85, 1.05);
                if (i == 0 || i == m - 1) e = Math.Min(e, .85);
                if (word) e = shape == 5 && i != lone ? U(.35, .8) : Within(e, .3, 1);
                // The left end is drawn the other way round, so both ends turn like the body and overlaps never cut a hole.
                double y = top + step * (i + .5), tip = root + sign * longest * e, half = step * .53 * sign, end = step * (.3 - .05 * fray) * sign, neck = root + sign * longest * Math.Min(.12, e * .5);
                if (word && a == 0)
                {
                    // Every other strand is only a tooth of the ink's edge. The rest are thin from the start, with clear gaps.
                    if (shape == 5 ? i != lone && i % 2 == odd : i % 2 == odd) { Add(root + 1, y + step * .5, root - 1.2, y, root + 1, y - step * .5); continue; }
                    Add(root + 1, y + step * .5, root - 1.4, y + .55, tip, y + .3, tip, y - .3, root - 1.4, y - .55, root + 1, y - step * .5);
                    continue;
                }
                Add(root - sign, y - half, neck, y - half, tip - sign, y - end, tip, y, tip - sign, y + end, neck, y + half, root - sign, y + half);
            }
        }

        // Thin streaks beside the upper and lower edge.
        if (stray)
            for (int below = 0; below < 2; below++)
                for (int k = 0; k < (int)v[7 + below]; k++)
                {
                    double a = U(x0, x0 + (x1 - x0) * .7), b = Math.Min(x1, a + (x1 - x0) * U(.15, .5)), t = .9;
                    double y = k % 2 == 0 ? top - .5 : .1;
                    if (below == 1) y = h - y - t;
                    Add(a, y + t / 2, a + 3, y, b - 3, y, b, y + t / 2, b - 3, y + t, a + 3, y + t);
                }
        return shapes;
    }
}

/// <summary>A theme that names a MarkerBrush, which only Light does, writes its accents in highlighter ink: fills are the flat
/// ink with dark words and never get darker. Every other theme only gets the keys the styles ask for.</summary>
internal static class InkTheme
{
    /// <summary>Run on a theme once its accent and its button brushes are in place.</summary>
    internal static void Finish(ResourceDictionary theme)
    {
        void Give(string key, object? value) { if (!theme.Contains(key)) theme[key] = value; }
        Give("AccentFillBrush", theme["PrimaryBrush"]);        // a flat accent fill; the ink on Light
        Give("OutlineFillBrush", theme[theme["MarkerBrush"] is SolidColorBrush ? "MarkerBrush" : "OutlineBtnBrush"]);   // a fill in the outline's own color
        Give("AccentPressTintBrush", new SolidColorBrush(Color.FromArgb(0x38, 0, 0, 0)));
        bool ink = theme["MarkerBrush"] is SolidColorBrush;
        // The strokes behind headings. A theme can have those without writing its accents in ink, as Trash Polka does.
        if (ink) Give("HeadingMarkerBrush", theme["MarkerBrush"]);
        // What a link has under it: a thick line of ink on Light, elsewhere whatever the app gives it.
        var line = ink && theme["MarkerBrush"] is Brush marker ? Marker.Line(marker) : new TextDecorationCollection();
        theme["LinkLine"] = line;
        theme["LinkUnderline"] = ink ? line : TextDecorations.Underline;
        // Tabs and buttons are cut from paper everywhere but in 98SE. The open tab's name stands on a marker stroke there, so
        // the line at the tab's foot goes.
        bool classic = theme["UseDialogCaption"] is true;
        theme["CutPaper"] = !classic;
        theme["TabFootLineBrush"] = classic ? theme["TabActiveRingBrush"] : Brushes.Transparent;
        TabStroke(theme, classic);
        NameStroke(theme, classic);
        if (ink) Ink(theme);
        MainButton(theme);
        SecondaryButton.Finish(theme);
        DangerButton.Finish(theme);
        CutButtons.Finish(theme, classic);
        // A gray button that Enter presses has the focus frame, except where a Windows 98 default button has its black one.
        theme["DefaultFrameVisibility"] = theme["UseDialogCaption"] is true ? Visibility.Collapsed : Visibility.Visible;
    }

    // The ink of the open tab's stroke: Light's own, Trash Polka's heading ink, elsewhere the accent. Light writes on it in its
    // own dark color, the others in black or white, whichever reads better. 98SE has no stroke.
    private static void TabStroke(ResourceDictionary theme, bool classic)
    {
        theme["TabMarkerTextBrush"] = theme["TextBrush"];
        if (classic || (theme["MarkerBrush"] ?? theme["HeadingMarkerBrush"] ?? theme["PrimaryBrush"]) is not SolidColorBrush stroke) return;
        theme["TabMarkerBrush"] = stroke;
        if (theme["MarkerBrush"] is not SolidColorBrush)
            theme["TabMarkerTextBrush"] = ColorContrast.Contrast(Colors.Black, stroke.Color) >= ColorContrast.Contrast(Colors.White, stroke.Color) ? Brushes.Black : Brushes.White;
    }

    // The stroke behind an app's name, in the color its word has without one. The letters are the wordmark pictures' own: bone
    // where it has a contrast of 3 on the stroke, or charcoal. Light and Trash Polka name their stroke themselves.
    private static void NameStroke(ResourceDictionary theme, bool classic)
    {
        if (classic || theme.Contains("HeadingMarkerBrush") || (theme["AccentLogo"] ?? theme["PrimaryBrush"]) is not SolidColorBrush stroke) return;
        Color bone = Color.FromRgb(0xF0, 0xE8, 0xE2), charcoal = Color.FromRgb(0x34, 0x33, 0x2D);
        theme["HeadingMarkerBrush"] = stroke;
        theme["HeadingMarkerTextBrush"] = new SolidColorBrush(ColorContrast.Contrast(bone, stroke.Color) >= 3 ? bone : charcoal);
    }

    // The main button is its fill, with no edge. Trash Polka's buttons show their artwork, so there it is OutlineButton: see
    // through with an outline in the accent, filling under the pointer.
    private static void MainButton(ResourceDictionary theme)
    {
        bool artwork = theme["ThemeMotif"] is true;
        if (artwork)
        {
            theme["PrimaryButtonFaceBrush"] = Brushes.Transparent;
            theme["PrimaryButtonTextBrush"] = theme["OutlineTextBrush"];
            theme["PrimaryButtonHoverTintBrush"] = theme["OutlineHoverBrush"];
        }
        theme["PrimaryButtonEdgeBrush"] = artwork ? theme["OutlineRestBrush"] : Brushes.Transparent;
        theme["PrimaryButtonPressTintBrush"] = theme[artwork ? "OutlinePressedFillBrush" : "AccentPressTintBrush"];
        // The words of a toggle that is on, which has the same fill. OutlineHoverTextBrush isn't there yet.
        theme["PrimaryButtonHoverTextBrush"] = theme[artwork ? "ToggleOnTextBrush" : "PrimaryButtonTextBrush"];
    }

    private static void Ink(ResourceDictionary theme)
    {
        theme["PrimaryFillBrush"] = theme["PrimaryButtonFaceBrush"] = theme["PrimaryFillBaseBrush"];
        theme["OutlineHoverBrush"] = theme["OutlineHoverFillBaseBrush"];
        // Under the pointer a button is its fill and nothing else: no edge around it in the dark color of the thin accents
        // or of the words. Pressed, an outline button is as pale as a filled one is under the pointer.
        if (theme["OutlineHoverFillBaseBrush"] is SolidColorBrush full && theme["AccentHoverTintBrush"] is SolidColorBrush { Color: var over })
        {
            byte Pale(byte of, byte with) => (byte)(of + (with - of) * over.A / 255);
            theme["OutlinePressedFillBrush"] = new SolidColorBrush(Color.FromRgb(Pale(full.Color.R, over.R), Pale(full.Color.G, over.G), Pale(full.Color.B, over.B)));
        }
        theme["ChipHoverEdgeBrush"] = theme["ChipEdgeBrush"];
        if (theme["CaptionHoverBrush"] is GradientBrush) theme["CaptionHoverBrush"] = theme["OutlineHoverFillBaseBrush"];
        theme["ToggleOnTextBrush"] = theme["OnPrimaryBrush"];
        theme["PrimaryButtonHoverTintBrush"] = theme["ToggleOnHoverTintBrush"] = theme["AccentHoverTintBrush"];
    }
}

/// <summary>The gray button beside the accent one: the same shape and shading without the color, and no outline.
/// SecondaryGrayBrush is its gray and everything else follows from it. A theme that names one gets that gray. For the others
/// it is worked out here, so that it can be told from every surface it stands on.</summary>
internal static class SecondaryButton
{
    // Steps of lightness (CIE L*, 0 is black and 100 is white). Middle is the gray of a dark theme.
    // Hover is seen at a glance, as on every button (CutButtons). Pressed is the way back in a dark theme, and further on in a light one.
    private const double Middle = 62, Apart = 8.2, Hover = 14, Pressed = 7, Shade = 5.5;

    // The file picker's list pane is not here: its buttons stand on the window below it.
    private static readonly string[] Surfaces =
    {
        "BackgroundBrush", "TitleBarBrush", "FooterBackgroundBrush", "SurfaceBrush", "PaneBrush", "ContentPaneBrush",
        "MenuBackgroundBrush", "AboutPanelBrush",
    };

    /// <summary>Run on a theme once its accent button is in place.</summary>
    internal static void Finish(ResourceDictionary theme)
    {
        // A Windows 98 button is told by its bevel and Trash Polka's by its artwork and its outline.
        if (theme["UseDialogCaption"] is true || theme["ThemeMotif"] is true || theme["PrimaryButtonFaceBrush"] is not Brush primary)
        {
            theme["SecondaryGrayBrush"] = theme["SecondaryFaceBrush"] = theme["ChipFaceBrush"];
            theme["SecondaryHoverFaceBrush"] = theme["ChipHoverFaceBrush"];
            theme["SecondaryPressedFaceBrush"] = theme["SurfaceBrush"];
            theme["SecondaryTextBrush"] = theme["TextBrush"];
            theme["SecondaryEdgeBrush"] = theme["ChipEdgeBrush"];
            theme["SecondaryHoverEdgeBrush"] = theme["ChipHoverEdgeBrush"];
            return;
        }
        double[] under = Surfaces.SelectMany(key => ColorsOf(theme.Contains(key) ? theme[key] : null)).Select(ColorContrast.Lightness).ToArray();
        bool light = under.Min() > 50;
        // One gray for all accents of a theme, shaded from top to bottom where the accent button is.
        double shade = ColorsOf(primary).Length > 1 ? Shade : 0;
        if (!theme.Contains("SecondaryGrayBrush"))
            theme["SecondaryGrayBrush"] = Frozen(new SolidColorBrush(Gray(light ? under.Min() - Apart : Math.Max(Middle, under.Max() + Apart + shade))));
        double gray = theme["SecondaryGrayBrush"] is SolidColorBrush { Color: var named } ? ColorContrast.Lightness(named) : Middle;
        Brush Face(double by) => shade == 0 ? Frozen(new SolidColorBrush(Gray(gray + by)))
            : Frozen(GradientPoint.Down(Gray(gray + by + shade), Gray(gray + by - shade)));
        theme["SecondaryFaceBrush"] = Face(0);
        theme["SecondaryHoverFaceBrush"] = Face(light ? -Hover : Hover);
        double pressed = light ? Hover + Pressed : Pressed;
        theme["SecondaryPressedFaceBrush"] = Face(-pressed);
        var words = (theme["PrimaryButtonTextBrush"] as SolidColorBrush)?.Color ?? Colors.Black;
        theme["SecondaryTextBrush"] = Frozen(new SolidColorBrush(Darker(words, Gray(gray - pressed - shade))));
        theme["SecondaryEdgeBrush"] = theme["SecondaryHoverEdgeBrush"] = Brushes.Transparent;
    }

    private static Brush Frozen(Brush brush) { brush.Freeze(); return brush; }

    private static Color[] ColorsOf(object? brush) => brush switch
    {
        SolidColorBrush { Color.A: 255 } solid => new[] { solid.Color },
        GradientBrush gradient => gradient.GradientStops.Select(stop => stop.Color).ToArray(),
        _ => Array.Empty<Color>(),
    };

    // The accent button's own dark words, darker only as far as the pressed gray needs, so the two captions match.
    private static Color Darker(Color words, Color under)
    {
        if (ColorContrast.Luminance(words) > ColorContrast.Luminance(under)) return Colors.Black;
        for (double part = 1; part > 0; part -= 0.05)
        {
            var c = Color.FromRgb((byte)(words.R * part), (byte)(words.G * part), (byte)(words.B * part));
            if (ColorContrast.Contrast(c, under) >= 4.6) return c;
        }
        return Colors.Black;
    }

    private static Color Gray(double lightness) => Enumerable.Range(0, 256).Select(v => Color.FromRgb((byte)v, (byte)v, (byte)v))
        .OrderBy(c => Math.Abs(ColorContrast.Lightness(c) - lightness)).First();
}

/// <summary>The colors of the buttons that are cut from paper (CutFace.cs), by one rule in every theme. Rest and hover are Glance
/// steps of lightness apart, so the change is seen at once. Pressed is halfway back in a dark theme and further on in a light one,
/// and what is on has the selection's color. An icon has no face at rest, a word has a quiet one, and nothing has an outline.
/// 98SE keeps every color it had, under the same names.</summary>
internal static class CutButtons
{
    private const double Glance = 14, Told = 7, HardlyTold = 2.5;

    // What a button can stand on. The red and the accent ones bring their own fill.
    private static readonly string[] Surfaces =
        { "BackgroundBrush", "TitleBarBrush", "FooterBackgroundBrush", "SurfaceBrush", "PaneBrush", "ContentPaneBrush", "MenuBackgroundBrush" };

    /// <summary>Run on a theme once all of its buttons are in place.</summary>
    internal static void Finish(ResourceDictionary theme, bool classic)
    {
        void Same(string key, string source) => theme[key] = theme[source];
        // Under the pointer an icon keeps its color on the wider step, where the accent would be hard to see.
        Same("ToolHoverTextBrush", classic ? "PrimaryBrush" : "TextBrush");
        Same("OnTextBrush", classic ? "PrimaryBrush" : "SelectionFg");
        Same("SwitchOnTextBrush", classic ? "ToggleOnTextBrush" : "SelectionFg");
        Same("ChipPressedTextBrush", classic ? "SelectionFg" : "TextBrush");
        Same("QuietTextBrush", classic ? "MutedTextBrush" : "TextBrush");
        Same("ChipTextBrush", classic ? "MenuTextBrush" : "TextBrush");
        Same("QuietHoverTextBrush", "ToolHoverTextBrush");
        Same("ChipOverTextBrush", "ChipTextBrush");
        Same("BareTextBrush", "OutlineTextBrush");
        Same("BareFaceBrush", "OutlineFaceBrush");
        bool artwork = theme["ThemeMotif"] is true;
        Same("IconButtonEdgeBrush", "ChipEdgeBrush");
        Same("IconButtonHoverEdgeBrush", "ChipHoverEdgeBrush");
        if (classic || theme["TextBrush"] is not SolidColorBrush { Color: var text }) return;

        // The paper's edge under a button that is up: darker than the button on Light, lighter in the dark themes.
        theme["CutEdgeBrush"] = Frozen(theme["MarkerBrush"] is SolidColorBrush ? Color.FromArgb(0x78, 0, 0, 0) : Color.FromArgb(0x66, 255, 255, 255));

        Color[] under = Surfaces.SelectMany(key => Opaque(theme.Contains(key) ? theme[key] : null)).ToArray();
        if (under.Length == 0) return;
        Color on = ColorContrast.Middle(theme["SelectionBg"]);
        Color hover = ColorContrast.Stepped(Wash("ToolHoverFaceBrush"), under, Glance, text);
        // It stands behind an icon, which may be a little less clear than a word so that it isn't darker than everything around it.
        hover = ColorContrast.Clear(hover, ColorContrast.Lightness(hover), text, under.Select(c => (c, Glance - 2)).Append((on, Told)).ToArray(), 3.8);
        theme["ToolHoverFaceBrush"] = Frozen(hover);
        // A row of a list under the pointer: the same step, and there it stands behind words. It is lighter than what it lies on in a
        // dark theme and darker in a light one, so it never turns black.
        Color line = ColorContrast.Stepped(Wash("RowHoverBrush"), under, Glance, text);
        bool dark = ColorContrast.Lightness(text) > 50;
        double from = dark ? under.Max(ColorContrast.Lightness) : under.Min(ColorContrast.Lightness);
        Color Row(double ratio) => ColorContrast.Clear(line, dark ? Math.Max(ColorContrast.Lightness(line), from + Glance) : ColorContrast.Lightness(line), text,
            under.Select(c => (c, Glance - 2)).Append((on, Told)).ToArray(), ratio, dark ? from : 0, dark ? 100 : from);
        Color pointed = Row(4.5);
        // Decay's picked row is so close that the words get a little less contrast, as on its quiet buttons.
        if (Math.Abs(ColorContrast.Lightness(pointed) - ColorContrast.Lightness(on)) < Told - 1 && ColorContrast.Apart(pointed, on) < 22) pointed = Row(4.2);
        theme["RowHoverBrush"] = Frozen(pointed);
        // A bar or a title strip may be a little closer to the pressed fill than the window, a pane or a card.
        Color[] main = new[] { "BackgroundBrush", "PaneBrush", "MenuBackgroundBrush" }.SelectMany(key => Opaque(theme[key]).Append(ColorContrast.Middle(theme[key]))).ToArray();
        theme["ToolPressedFaceBrush"] = Frozen(Pressed(hover, under, main, on, text, 3));
        Color[] menu = Opaque(theme["MenuBackgroundBrush"]);
        if (menu.Length > 0 && theme["MenuHoverBrush"] is SolidColorBrush { Color: var row })
        {
            // The words on it take a color that reads there (MenuHoverTextBrush), so the fill is free to be as far off as it has to.
            Color words = ColorContrast.Luminance(row) < 0.18 ? Colors.White : Colors.Black, lit = ColorContrast.Stepped(row, menu, Glance, words);
            theme["MenuHoverBrush"] = Frozen(lit);
            theme["MenuPressedFaceBrush"] = Frozen(Pressed(lit, menu, menu, on, words));
            // One option under the pointer in a card's row of options, whose strip has the menu's hover color.
            double strip = ColorContrast.Lightness(lit);
            theme["TrackHoverFaceBrush"] = Frozen(ColorContrast.Clear(lit, words == Colors.White ? strip + Glance : strip - Glance, words, new[] { (on, Told) }));
        }

        // A small button with a word of its own, such as a chip in a card. Where the hover is too light for the theme's words, they
        // turn dark on it, as on a gray button. In a light theme it is darker than what it lies on too, or it would vanish.
        // At rest it is told from what is on, whose color is close to the gray in Decay. It is a little lighter there.
        Color[] quiet = Opaque(theme["ChipFaceBrush"]);
        Color gray = quiet.Length > 0 ? quiet[0] : under[0], face = gray;
        double light = ColorContrast.Lightness(gray);
        if (light <= 50) face = ColorContrast.Clear(gray, light, text, new[] { (on, Told - 1) }, 4.2, light);
        theme["QuietFaceBrush"] = Frozen(face);
        light = ColorContrast.Lightness(face);
        double up = light > 50 ? Math.Min(light - Glance, under.Min(ColorContrast.Lightness) - Told) : light + Glance;
        Color WordsOn(double lightness) => ColorContrast.Contrast(text, ColorContrast.At(face, lightness)) >= 4.5 ? text : Color.FromRgb(0x11, 0x11, 0x11);
        Color overWords = WordsOn(up), over = ColorContrast.Clear(face, up, overWords, new[] { (face, Glance - 2), (on, Told) });
        theme["QuietHoverFaceBrush"] = Frozen(over);
        theme["QuietHoverTextBrush"] = theme["ChipOverTextBrush"] = Frozen(overWords);
        double half = light > 50 ? ColorContrast.Lightness(over) - Told : (light + ColorContrast.Lightness(over)) / 2;
        Color downWords = WordsOn(half), down = Pressed(over, new[] { face }, new[] { face }, on, downWords);
        theme["QuietPressedFaceBrush"] = Frozen(down);
        theme["ChipPressedTextBrush"] = Frozen(downWords);
        // A button an app draws itself keeps the theme's words under the pointer, so its fill stops where they can still be read.
        Color plain = ColorContrast.Clear(gray, up, text, new[] { (gray, HardlyTold) });

        // The outline button's accent fill, pressed: the shade nearest to the theme's own that is told and whose words can be read.
        if ((theme["OutlineHoverTextBrush"] ?? theme["OnOutlineBtnBrush"]) is SolidColorBrush { Color: var ink } && theme["OutlinePressedFillBrush"] is SolidColorBrush { Color: var deep })
        {
            Color rest = ColorContrast.Middle(theme[artwork ? "BackgroundBrush" : "SecondaryFaceBrush"]);
            theme["OutlinePressedFillBrush"] = Frozen(ColorContrast.Clear(deep, ColorContrast.Lightness(deep), ink, new[] { (rest, Told), (ColorContrast.Middle(theme["OutlineHoverBrush"]), Told) }));
            if (artwork) Same("PrimaryButtonPressTintBrush", "OutlinePressedFillBrush");
        }

        // What is on: lighter under the pointer, darker pressed.
        theme["OnHoverTintBrush"] = ColorContrast.AccentHoverTint(theme, "SelectionBg", "SelectionFg", Told);
        theme["OnPressTintBrush"] = ColorContrast.PressTint(theme, "SelectionBg", "SelectionFg", theme["OnHoverTintBrush"], Told);
        // Trash Polka's buttons show their artwork inside their thin line, and fill under the pointer.
        if (artwork) { theme["SecondaryPressedFaceBrush"] = theme["IconButtonPressedFaceBrush"] = theme["QuietPressedFaceBrush"]; return; }
        theme["ChipHoverBrush"] = theme["ChipHoverFaceBrush"] = theme["ButtonHoverFaceBrush"] = Frozen(plain);
        theme["IconButtonFaceBrush"] = theme["IconButtonEdgeBrush"] = theme["IconButtonHoverEdgeBrush"] = Brushes.Transparent;
        Same("IconButtonHoverFaceBrush", "ToolHoverFaceBrush");
        Same("IconButtonPressedFaceBrush", "ToolPressedFaceBrush");
        // The outline button has lost its outline: at rest it is the gray button, and it still fills with the accent.
        Same("OutlineFaceBrush", "SecondaryFaceBrush");
        Same("OutlineTextBrush", "SecondaryTextBrush");
        theme["OutlineRestBrush"] = Brushes.Transparent;
        theme["PrimaryButtonHoverTintBrush"] = ColorContrast.AccentHoverTint(theme, "PrimaryButtonFaceBrush", "PrimaryButtonTextBrush", Glance);
        theme["PrimaryButtonPressTintBrush"] = ColorContrast.PressTint(theme, "PrimaryButtonFaceBrush", "PrimaryButtonTextBrush", theme["PrimaryButtonHoverTintBrush"], Told);

        Color Wash(string key) => theme[key] is SolidColorBrush { Color.A: 255 } wash ? wash.Color : theme["SurfaceHoverBrush"] is SolidColorBrush own ? own.Color : under[0];
    }

    // Halfway between what the button lies on and its hover, or half as far again where that is dark on light. It moves on from
    // there as far as it takes to be told from the hover, from what is on and from what it lies on, past the hover if need be, but
    // never to the other side of what it lies on: a button in a dark theme doesn't turn black.
    private static Color Pressed(Color hover, Color[] under, Color[] main, Color on, Color text, double ratio = 4.5)
    {
        double to = ColorContrast.Lightness(hover), least = under.Min(ColorContrast.Lightness), most = under.Max(ColorContrast.Lightness);
        var others = under.Select(c => (c, 3.0)).Concat(main.Select(c => (c, Told - 1))).Append((hover, Told - 1)).Append((on, Told - 1)).ToArray();
        return to > most ? ColorContrast.Clear(hover, (most + to) / 2, text, others, ratio, least: main.Max(ColorContrast.Lightness))
            : ColorContrast.Clear(hover, to - Math.Max(Told, (least - to) / 2), text, others, ratio, limit: main.Min(ColorContrast.Lightness));
    }

    private static Color[] Opaque(object? brush) => ColorContrast.ColorsOf(brush).Where(c => c.A == 255).ToArray();

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>The button that deletes, discards or replaces something: the main button in red. DangerFillBrush is its red and
/// everything else follows from it. A theme that names one gets that red. 98SE keeps its gray raised button, with its words in
/// DangerRed.</summary>
internal static class DangerButton
{
    // For a theme whose DangerRed is a pale one, made for words on a dark pane. White reads on this one at 4.5:1.
    private static readonly Color Red = Color.FromRgb(0xD9, 0x3A, 0x3A);

    private static readonly string[] Painted =
    {
        "PrimaryButtonFaceBrush", "PrimaryButtonTextBrush", "PrimaryButtonHoverTextBrush", "PrimaryButtonHoverTintBrush",
        "PrimaryButtonPressTintBrush", "PrimaryButtonEdgeBrush", "OutlineTextBrush", "OutlineHoverTextBrush",
    };

    /// <summary>Run on a theme once its accent button is in place.</summary>
    internal static void Finish(ResourceDictionary theme)
    {
        if (!theme.Contains("DangerFillBrush"))
            theme["DangerFillBrush"] = theme["DangerRed"] is SolidColorBrush own && ColorContrast.Contrast(Colors.White, own.Color) >= 4.5
                ? own : Frozen(new SolidColorBrush(Red));
        Color red = theme["DangerFillBrush"] is SolidColorBrush named ? named.Color : Red;
        // Shaded from top to bottom where the accent button is, and never lighter than the red itself, for the words' sake.
        theme["DangerFillFaceBrush"] = theme["PrimaryButtonFaceBrush"] is GradientBrush
            ? Frozen(GradientPoint.Down(red, Darker(red, 0.8))) : theme["DangerFillBrush"];
        theme["DangerFillTextBrush"] = On(red);
        theme["DangerHoverTintBrush"] = Frozen(new SolidColorBrush(Color.FromArgb(0x38, 0, 0, 0)));
        theme["DangerPressTintBrush"] = Frozen(new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)));
    }

    /// <summary>Makes a button the red one. The styles read their brushes by key, so the button's own resources answer those
    /// keys. They are copies: a window that stays open through a theme change paints its button again. A Windows contrast theme
    /// keeps its own colors, so there it is the plain outline button.</summary>
    internal static void Paint(Button button)
    {
        foreach (string key in Painted) button.Resources.Remove(key);
        bool classic = button.TryFindResource("UseDialogCaption") is true;
        bool contrast = KillerFamily.Accessibility.HighContrastResources.GetIsActive(button) || SystemParameters.HighContrast;
        button.Style = (Style)button.FindResource(classic || contrast ? "OutlineButton" : "PrimaryButton");
        if (contrast) return;
        void Take(string key, object? value) { if (value != null) button.Resources[key] = value; }
        if (!classic)
        {
            Take("PrimaryButtonFaceBrush", button.TryFindResource("DangerFillFaceBrush"));
            Take("PrimaryButtonTextBrush", button.TryFindResource("DangerFillTextBrush"));
            Take("PrimaryButtonHoverTextBrush", button.TryFindResource("DangerFillTextBrush"));
            Take("PrimaryButtonHoverTintBrush", button.TryFindResource("DangerHoverTintBrush"));
            Take("PrimaryButtonPressTintBrush", button.TryFindResource("DangerPressTintBrush"));
            Take("PrimaryButtonEdgeBrush", Brushes.Transparent);   // Trash Polka's main button is an outline in the accent
            return;
        }
        Take("OutlineTextBrush", button.TryFindResource("DangerRed"));
        Take("OutlineHoverTextBrush", button.TryFindResource("DangerRed"));
    }

    // White, or near-black where that reads better.
    private static Brush On(Color red)
    {
        var dark = Color.FromRgb(0x14, 0x14, 0x14);
        return ColorContrast.Contrast(Colors.White, red) >= ColorContrast.Contrast(dark, red) ? Brushes.White : Frozen(new SolidColorBrush(dark));
    }

    private static Brush Frozen(Brush brush) { brush.Freeze(); return brush; }

    private static Color Darker(Color c, double part) => Color.FromRgb((byte)(c.R * part), (byte)(c.G * part), (byte)(c.B * part));
}
