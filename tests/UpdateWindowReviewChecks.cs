using System;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerMCP.Notify;

internal static class UpdateWindowReviewChecks
{
    internal static void Run(string scratch)
    {
        AiAppWindowChecks.AppThatNeverStarts();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        foreach (string offered in new[] { "1.0.0", "2.0.0" })
        {
            var window = new UpdateWindow(new[] { "--installed", "2.0.0", "--latest", offered, "--behavior", "check" });
            try
            {
                if ((bool)typeof(UpdateWindow).GetProperty("OffersUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!)
                    throw new InvalidOperationException("The update window offered same or older version " + offered);
            }
            finally { window.Close(); }
        }
        var newer = new UpdateWindow(new[] { "--installed", "2.0.0", "--latest", "2.0.1", "--behavior", "check" });
        try
        {
            if (!(bool)typeof(UpdateWindow).GetProperty("OffersUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(newer)!)
                throw new InvalidOperationException("The update window refused a newer release.");
        }
        finally { newer.Close(); }
        Console.WriteLine("PASS update window refuses same/older versions and offers newer (3 selected regressions)");
        CheckPreferenceDuringDownload(scratch, false);
        CheckPreferenceDuringDownload(scratch, true);
        CheckBrandMark();
        CheckUpdateHeading();
        CheckTrayCard();
        CheckTrayMenu();
        CheckFloatingEdges();
        CheckFade(scratch);
    }

    // The icon and the name at a window's left side are two pieces, or one where the window says so and there is a drawing for it.
    // Either way they take the same height, so nothing below them moves.
    internal static void CheckBrandMark()
    {
        const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
        var art = typeof(KillerMCP.Controls.BrandMark).GetProperty("ConnectedArt", Hidden)!;
        object? was = art.GetValue(null);
        (string Parts, double Height) Shown(bool connected)
        {
            var mark = new KillerMCP.Controls.BrandMark { Gap = 3, Connected = connected };
            mark.Measure(new System.Windows.Size(116, 400));
            mark.Arrange(new System.Windows.Rect(mark.DesiredSize));
            mark.UpdateLayout();
            return (string.Join(" ", Inside<KillerMCP.Controls.AppMark>(mark).Where(part => Seen(part, mark)).Select(part => part.Shows)), mark.DesiredSize.Height);
        }
        void Expect(string parts, bool connected, string when)
        {
            string shown = Shown(connected).Parts;
            if (shown != parts) throw new InvalidOperationException(when + ": " + shown);
        }
        try
        {
            art.SetValue(null, null);
            Expect("Icon Words", false, "Two pieces");
            Expect("Icon Words", true, "One piece without a drawing for it");
            art.SetValue(null, typeof(KillerMCP.Controls.AppMark).GetProperty("Art", Hidden)!.GetValue(null));
            Expect("Icon Words", false, "Two pieces although there is a drawing for one");
            Expect("Whole", true, "One piece");
            double two = Shown(false).Height, one = Shown(true).Height;
            if (Math.Abs(one - two) > 0.5) throw new InvalidOperationException("One piece is " + one + " high, two are " + two);
        }
        finally { art.SetValue(null, was); }
        Console.WriteLine("PASS the icon and the name are one piece where the window says so (5 cases)");
    }

    private static bool Seen(System.Windows.DependencyObject part, System.Windows.DependencyObject top)
    {
        for (var at = part; at != null && at != top; at = VisualTreeHelper.GetParent(at))
            if (at is System.Windows.UIElement element && element.Visibility != System.Windows.Visibility.Visible) return false;
        return true;
    }

    // The update window's heading is one brushed line in the heading font, with the app's name as plain words in it.
    internal static void CheckUpdateHeading()
    {
        foreach (var (offered, heading) in new[] { ("2.0.1", "A new KillerMCP is ready"), ("2.0.0", "Update KillerMCP") })
        {
            var window = new UpdateWindow(new[] { "--installed", "2.0.0", "--latest", offered, "--behavior", "check" });
            try
            {
                var text = (TextBlock)window.FindName("HeadingText");
                if (text.Text != heading) throw new InvalidOperationException("The update window's heading is not one line of plain words: " + text.Text);
                if (!KillerFamily.Theming.Marker.GetEnabled(text)) throw new InvalidOperationException("No brush behind: " + heading);
            }
            finally { window.Close(); }
        }
        Console.WriteLine("PASS the update window's heading is one brushed line (2 cases)");
    }

    // A right click on the tray icon shows the same card of tiles as the other Killer apps: the app's name over one row of
    // tiles, Exit last, and each tile does what its words say.
    internal static void CheckTrayCard()
    {
        var type = typeof(UpdateWindow).Assembly.GetType("KillerMCP.Notify.TrayIcon", true)!;
        var tray = Activator.CreateInstance(type)!;
        try
        {
            string did = "";
            foreach (string name in new[] { "OpenRequested", "ReleaseNotesRequested", "ExitRequested" })
                type.GetEvent(name)!.AddEventHandler(tray, new Action(() => did += name + " "));
            var menu = (ContextMenu)type.GetMethod("BuildMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tray, null)!;
            menu.ApplyTemplate();
            menu.Measure(new System.Windows.Size(600, 400));
            menu.Arrange(new System.Windows.Rect(menu.DesiredSize));
            menu.UpdateLayout();
            var tiles = Inside<Button>(menu).ToArray();
            string shown = string.Join(", ", tiles.Select(tile => (string)tile.Tag));
            if (shown != "Open update, Release notes, Exit") throw new InvalidOperationException("The tray card's tiles: " + shown);
            if (tiles.Select(tile => tile.TranslatePoint(new System.Windows.Point(), menu).Y).Distinct().Count() != 1)
                throw new InvalidOperationException("The tray card's tiles are not in one row.");
            string words = string.Concat(Inside<TextBlock>(menu).Select(text => new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text));
            if (!words.Contains("KillerMCP")) throw new InvalidOperationException("The tray card has no app name over its tiles.");
            if (!Inside<KillerMCP.Controls.AppMark>(menu).Single().HasPiece) throw new InvalidOperationException("The tray card's icon and name are not one piece.");
            foreach (var tile in tiles) tile.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            if (did != "OpenRequested ReleaseNotesRequested ExitRequested ") throw new InvalidOperationException("The tray card's tiles did: " + did);
        }
        finally { ((IDisposable)tray).Dispose(); }
        Console.WriteLine("PASS the tray icon shows the card of tiles (5 cases)");
    }

    private static System.Collections.Generic.IEnumerable<T> Inside<T>(System.Windows.DependencyObject parent) where T : System.Windows.DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) yield return found;
            foreach (T deeper in Inside<T>(child)) yield return deeper;
        }
    }

    // The tray menu and a tooltip have a pane's raised edges, as in every Killer app: light at the top, dark at the foot.
    private static void CheckFloatingEdges()
    {
        var owner = new UpdateWindow(new[] { "--installed", "2.0.0", "--latest", "2.0.1", "--behavior", "check" });
        try
        {
            var tip = new ToolTip { Content = "Close" };
            if (owner.TryFindResource(typeof(ToolTip)) is System.Windows.Style style) tip.Style = style;
            foreach (Control floats in new Control[] { new ContextMenu { Items = { new MenuItem { Header = "Check for updates" } } }, tip })
            {
                floats.ApplyTemplate();
                floats.Measure(new System.Windows.Size(400, 300));
                floats.Arrange(new System.Windows.Rect(floats.DesiredSize));
                floats.UpdateLayout();
                var card = VisualTreeHelper.GetChild(floats, 0) as Border;
                if (card?.BorderBrush is not LinearGradientBrush edge || edge.GradientStops.First().Color == edge.GradientStops.Last().Color)
                    throw new InvalidOperationException("No raised edges on the " + floats.GetType().Name);
            }
        }
        finally { owner.Close(); }
        Console.WriteLine("PASS the tray menu and tooltips have raised edges (2 cases)");
    }

    // What scrolls fades out where more follows, and only there.
    private static void CheckFade(string scratch)
    {
        string status = Path.Combine(scratch, "status-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(status, "{\"LatestVersion\":\"2.0.1\",\"Notes\":\"One line.\"}");
        var window = new UpdateWindow(new[] { "--installed", "2.0.0", "--latest", "2.0.1", "--behavior", "check", "--status", status });
        try
        {
            var root = (System.Windows.FrameworkElement)window.Content;
            var notes = (ScrollViewer)window.FindName("NotesScroller");
            Brush? Mask()
            {
                root.Measure(new System.Windows.Size(650, 390));
                root.Arrange(new System.Windows.Rect(0, 0, 650, 390));
                root.UpdateLayout();
                return ((ScrollContentPresenter)notes.Template.FindName("PART_ScrollContentPresenter", notes)).OpacityMask;
            }
            if (Mask() != null) throw new InvalidOperationException("Notes that fit fade out.");
            ((StackPanel)window.FindName("NotesList")).Children.Add(new Border { Height = 600 });
            if (Mask() is not LinearGradientBrush first || first.GradientStops.First().Color.A != 255 || first.GradientStops.Last().Color.A != 0)
                throw new InvalidOperationException("Notes with more below do not fade out at the foot alone.");
            notes.ScrollToBottom();
            if (Mask() is not LinearGradientBrush last || last.GradientStops.First().Color.A != 0 || last.GradientStops.Last().Color.A != 255)
                throw new InvalidOperationException("Notes read to the end do not fade out at the top alone.");
        }
        finally { window.Close(); }
        Console.WriteLine("PASS what scrolls fades out where more follows (3 cases)");
    }

    // Under a Windows contrast theme the marked tile of the tray menu takes Windows' own pair of selection colors.
    internal static void CheckTrayMenu()
    {
        Brush window = new SolidColorBrush(Colors.White), windowText = new SolidColorBrush(Colors.Black),
            highlight = new SolidColorBrush(Colors.Navy), highlightText = new SolidColorBrush(Colors.Yellow);
        var refresh = typeof(UpdateWindow).Assembly.GetType("KillerFamily.Accessibility.HighContrastResources", true)!
            .GetMethod("Refresh", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(bool), typeof(Brush), typeof(Brush), typeof(Brush), typeof(Brush) }, null)!;
        void Expect(string when, params Color[] expected)
        {
            // The tray makes its card anew each time, so each look gets its own tile.
            var tile = new Button { Tag = "Release notes" };
            tile.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "CardQuickButton");
            tile.ApplyTemplate();
            tile.SetValue((System.Windows.DependencyPropertyKey)typeof(System.Windows.UIElement).GetField("IsMouseOverPropertyKey", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!, true);
            var shown = new[] { ((SolidColorBrush)((Border)tile.Template.FindName("Bd", tile)).Background).Color, ((SolidColorBrush)((TextBlock)tile.Template.FindName("Caption", tile)).Foreground).Color };
            if (!shown.SequenceEqual(expected)) throw new InvalidOperationException("The marked tile of the tray menu " + when + ": " + string.Join(", ", shown));
        }
        Color hover = Color.FromRgb(0x3F, 0x3F, 0x3F);
        Expect("in Black", hover, Colors.White);
        refresh.Invoke(null, new object[] { true, window, windowText, highlight, highlightText });
        try { Expect("under a contrast theme", Colors.Navy, Colors.Yellow); }
        finally { refresh.Invoke(null, new object[] { false, window, windowText, highlight, highlightText }); }
        Expect("after the contrast theme", hover, Colors.White);
        Console.WriteLine("PASS the tray menu's marked tile follows a contrast theme (1 selected regression)");
    }

    private static void CheckPreferenceDuringDownload(string scratch, bool externalChange)
    {
        string preferences = Path.Combine(scratch, "preferences-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(preferences, "{\"Behavior\":\"install\"}");
        var assembly = typeof(UpdateWindow).Assembly;
        var optionsType = assembly.GetType("KillerMCP.Notify.UpdateWindowOptions", true)!;
        var options = Activator.CreateInstance(optionsType, true)!;
        optionsType.GetProperty("PreferencesFile", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(options, preferences);
        var installerType = assembly.GetType("KillerMCP.Notify.UpdateInstaller+VerifiedInstaller", true)!;
        var completionType = typeof(System.Threading.Tasks.TaskCompletionSource<>).MakeGenericType(installerType);
        var completion = Activator.CreateInstance(completionType)!;
        var task = completionType.GetProperty("Task")!.GetValue(completion)!;
        int starts = 0;
        bool finished = false;
        SetBoundary(options, "Download", parameters => Expression.Convert(Expression.Constant(task), optionsType.GetProperty("Download", BindingFlags.Instance | BindingFlags.NonPublic)!.PropertyType.GetMethod("Invoke")!.ReturnType));
        Action markStart = () => starts++;
        Action markDone = () => finished = true;
        SetBoundary(options, "StartInstaller", parameters => Expression.Block(Expression.Invoke(Expression.Constant(markStart)), Expression.Constant(true)));
        SetBoundary(options, "Show", parameters => Expression.Invoke(Expression.Constant(markDone)));
        SetBoundary(options, "Exit", parameters => Expression.Invoke(Expression.Constant(markDone)));
        var constructor = typeof(UpdateWindow).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(string[]), optionsType }, null)!;
        var window = (UpdateWindow)constructor.Invoke(new object[] { new[] { "--installed", "2.0.0", "--latest", "2.0.1", "--behavior", "install" }, options });
        try
        {
            typeof(UpdateWindow).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            if (externalChange) File.WriteAllText(preferences, "{\"Behavior\":\"off\"}");
            else
            {
                var box = (ComboBox)window.FindName("BehaviorBox");
                box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => (string)item.Tag == "off");
            }
            var installer = Activator.CreateInstance(installerType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { Path.Combine(scratch, "never-start.exe"), "00" }, null)!;
            completionType.GetMethod("SetResult")!.Invoke(completion, new[] { installer });
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!finished && timer.Elapsed < TimeSpan.FromSeconds(2))
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Thread.Sleep(5);
            }
            if (!finished || starts != 0) throw new InvalidOperationException("Changed update preference still started setup: " + (externalChange ? "external file change" : "selection change"));
            Console.WriteLine("PASS pending automatic download honors " + (externalChange ? "external preference" : "selection change") + " (1 selected regression)");
        }
        finally { window.Close(); File.Delete(preferences); }
    }

    private static void SetBoundary(object options, string name, Func<ParameterExpression[], Expression> body)
    {
        var property = options.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        var parameters = property.PropertyType.GetMethod("Invoke")!.GetParameters().Select(value => Expression.Parameter(value.ParameterType)).ToArray();
        property.SetValue(options, Expression.Lambda(property.PropertyType, body(parameters), parameters).Compile());
    }
}
