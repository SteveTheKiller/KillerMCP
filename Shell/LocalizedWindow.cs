using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace KillerMCP.Localization
{
    /// <summary>A translated string in XAML: Text="{loc:Text Str_Close}".</summary>
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class TextExtension : MarkupExtension
    {
        public TextExtension(string key) => Key = key;

        [ConstructorArgument("key")]
        public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider) => Loc.Get(Key);
    }

    internal static class LocalizedWindow
    {
        /// <summary>Gives a window or menu the reading direction of its language, and the language itself, which
        /// Windows uses to pick Chinese, Japanese and Korean letter shapes.</summary>
        internal static void Apply(FrameworkElement element)
        {
            element.Language = XmlLanguage.GetLanguage(Loc.Language);
            element.FlowDirection = Loc.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            // Versions, paths and commands keep the digits they are written with.
            element.SetValue(NumberSubstitution.SubstitutionProperty, NumberSubstitutionMethod.European);
        }

        /// <summary>Gives a translated heading room for a second line and for letters taller than the brand font's.</summary>
        internal static void Heading(TextBlock text)
        {
            if (Loc.Language != Loc.EnglishTag) text.LineHeight = text.FontSize * 1.25;
        }

        /// <summary>Keeps a path or a command reading left to right, while it stays on the side of the window
        /// its label is on.</summary>
        internal static void KeepLeftToRight(TextBlock text)
        {
            text.FlowDirection = FlowDirection.LeftToRight;
            if (Loc.RightToLeft) text.TextAlignment = TextAlignment.Right;
        }
    }
}
