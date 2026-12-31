using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using KillerMCP.Localization;

namespace KillerMCP.Controls
{
    /// <summary>What one AI app needs from the user: a sentence, the entry to paste, and buttons that copy it and open the settings
    /// file. Setup's last page and the AI app windows share it, so they can't drift apart. It changes no file itself.</summary>
    public partial class StepBlock : UserControl
    {
        public static readonly DependencyProperty StepProperty = DependencyProperty.Register(nameof(Step), typeof(AppStep), typeof(StepBlock), new PropertyMetadata(null, Redraw));
        public static readonly DependencyProperty InRowProperty = DependencyProperty.Register(nameof(InRow), typeof(bool), typeof(StepBlock), new PropertyMetadata(false, Redraw));
        public static readonly DependencyProperty SaidProperty = DependencyProperty.Register(nameof(Said), typeof(string), typeof(StepBlock),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (block, _) => ((StepBlock)block).Say()));

        // Tests put something else here, so none of them uses the real clipboard or opens an editor.
        internal static Action<string> CopyText = text => Clipboard.SetDataObject(text, true);
        internal static Func<ProcessStartInfo, IDisposable?> Start = Process.Start;

        public AppStep? Step { get => (AppStep?)GetValue(StepProperty); set => SetValue(StepProperty, value); }
        /// <summary>The window is about this step alone: its own heading names the app, and the colored button is here.</summary>
        internal bool IsMain { get; set; }
        /// <summary>In a dark row of a list, which names the app already: no heading, smaller buttons, the page's gray under the entry,
        /// and the colored button is here. On a page it is Done.</summary>
        public bool InRow { get => (bool)GetValue(InRowProperty); set => SetValue(InRowProperty, value); }
        /// <summary>What the last button did.</summary>
        public string? Said { get => (string?)GetValue(SaidProperty); set => SetValue(SaidProperty, value); }

        public StepBlock()
        {
            InitializeComponent();
            Draw();
        }

        /// <summary>Puts a block for each message about an app on a page. What is about all of them is in none.</summary>
        internal static void Fill(Panel page, IEnumerable<AppStep> steps)
        {
            page.Children.Clear();
            foreach (AppStep step in steps)
                if (step.App != null) page.Children.Add(new StepBlock { Step = step, Margin = new Thickness(0, page.Children.Count == 0 ? 0 : 18, 0, 0) });
        }

        private static void Redraw(DependencyObject block, DependencyPropertyChangedEventArgs change) => ((StepBlock)block).Draw();

        private void Draw()
        {
            AppStep? step = Step;
            static Visibility If(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
            HeadingText.Visibility = If(!IsMain && !InRow && step?.Heading != null);
            HeadingText.Text = step?.Heading ?? string.Empty;
            LocalizedWindow.Heading(HeadingText);
            // In a text that reads from the right, a line would otherwise end between the quotation mark and the word.
            BodyText.Text = Loc.RightToLeft ? step?.Text.Replace("\"mcpServers\"", "\u200E\"\u2060mcpServers\u2060\"\u200E") : step?.Text;
            BodyText.LineHeight = InRow ? 15 : 19;
            // Only what really failed is red.
            if (step?.Failed == true) BodyText.Foreground = new SolidColorBrush(Color.FromRgb(227, 93, 106));
            else BodyText.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            EntryBox.Visibility = CopyButton.Visibility = If(step?.Entry != null);
            EntryBox.SetResourceReference(Border.BackgroundProperty, InRow ? "PaneBrush" : "TextFieldBrush");
            EntryText.Text = step?.Entry ?? string.Empty;
            OpenButton.Visibility = If(step?.Settings != null);
            OpenButton.ToolTip = step?.Settings;
            ButtonRow.Visibility = If(step?.Entry != null || step?.Settings != null);
            // One button is colored: Copy, or Open settings file when there is nothing to copy. On a page it is Done or OK.
            Button? main = !InRow && !IsMain ? null : step?.Entry != null ? CopyButton : OpenButton;
            foreach (Button button in new[] { CopyButton, OpenButton }) button.SetResourceReference(StyleProperty, button == main ? "DialogPrimaryButton" : "DialogButton");
            foreach (Button button in new[] { CopyButton, OpenButton })
            {
                if (InRow) { button.Height = 21; button.MinWidth = 60; button.Padding = new Thickness(8, 0, 8, 0); }
                else { button.ClearValue(HeightProperty); button.ClearValue(MinWidthProperty); button.ClearValue(PaddingProperty); }
                AutomationProperties.SetName(button, step?.App + ": " + button.Content);
            }
            AutomationProperties.SetName(EntryText, step?.App + ": " + step?.Text);
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            if (Step?.Entry is not { } entry) return;
            try
            {
                CopyText(entry);
                Said = Loc.Get("Str_Step_Copied");
            }
            // Another program can hold the clipboard longer than Windows waits.
            catch (ExternalException) { Said = Loc.Get("Str_Step_NotCopied"); }
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            if (Step?.Settings is { } settings) Said = Open(settings) ? null : Loc.Get("Str_Step_NotOpened");
        }

        /// <summary>In the user's editor for such files, or in Notepad when there is none.</summary>
        internal static bool Open(string settings)
        {
            if (!File.Exists(settings)) return false;
            // Only a settings file is left to Windows. Another ending could be a program.
            if (string.Equals(Path.GetExtension(settings), ".json", StringComparison.OrdinalIgnoreCase))
                try { Start(new ProcessStartInfo(settings) { UseShellExecute = true })?.Dispose(); return true; }
                catch (Win32Exception exception) when (exception.NativeErrorCode != 1223) { }   // 1223: the user closed Windows' own question
                catch (Win32Exception) { return true; }
            try { Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + settings + "\"") { UseShellExecute = false })?.Dispose(); return true; }
            catch (Win32Exception) { return false; }
        }

        private void Say()
        {
            SaidText.Text = Said ?? string.Empty;
            if (SaidText.Text.Length > 0 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                UIElementAutomationPeer.CreatePeerForElement(SaidText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
