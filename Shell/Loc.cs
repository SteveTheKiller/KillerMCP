using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace KillerMCP.Localization
{
    /// <summary>
    /// The text of the setup, update and approval windows in the family's 30 languages. The Strings files are
    /// embedded in each program, because setup is one file and refuses any file its manifest does not list.
    /// Errors and console output stay English in the code, since scripts and package managers read them.
    /// A window translates such a message only as it shows it, through <see cref="Translate"/>.
    /// </summary>
    internal static class Loc
    {
        internal const string EnglishTag = "en-US";

        internal static readonly string[] Tags =
        {
            EnglishTag, "ar", "bn", "cs-CZ", "de-DE", "es", "fa-IR", "fr-FR", "he-IL", "hi-IN", "hu-HU", "id-ID", "it-IT", "ja-JP",
            "kk-KZ", "ko-KR", "nb-NO", "nl-NL", "pl-PL", "pt-BR", "ru-RU", "sl-SI", "sv-SE", "th-TH", "tr-TR", "uk-UA", "ur-PK", "vi-VN", "zh-CN", "zh-TW",
        };

        // The keys of messages that other code words in English and a window shows.
        internal static readonly string[] MessagePrefixes = { "Str_Error_", "Str_Client_", "Str_Codex_" };

        // The one message that starts with another whole message. Every other leading value is a client's name.
        private const string LeadsWithMessage = "Str_Client_PartlyUpdated";

        // Invisible direction marks. Windows orders the dots, digits and slashes at the edge of an English name by the
        // Arabic or Hebrew around it, which turns ".NET 10" into "10 NET." unless the name is marked.
        // WPF ignores the embedding and override characters, and takes any digit in Arabic or Persian text for an Arabic
        // one, so every dot, slash and space needs its own marks, which also hold where a long path wraps.
        private const string LeftMark = "\u200E", RightMark = "\u200F", Runtime = ".NET 10";
        private static readonly Regex NameWithVersion = new Regex(@"(KillerMCP )(v?\{\d\})", RegexOptions.CultureInvariant);
        private static readonly Regex Undirected = new Regex(@"[^\p{L}\p{M}\p{N}\uD800-\uDFFF]", RegexOptions.CultureInvariant);
        private static readonly Regex RightToLeftLetter = new Regex("[\u0590-\u08FF\uFB1D-\uFDFF\uFE70-\uFEFC]", RegexOptions.CultureInvariant);

        private static readonly Dictionary<string, string> EnglishText = Read(EnglishTag);
        private static Dictionary<string, string> _text = EnglishText;
        private static KeyValuePair<string, Regex>[]? _messages;

        internal static string Language { get; private set; } = EnglishTag;

        internal static bool RightToLeft => Language is "ar" or "fa-IR" or "he-IL" or "ur-PK";

        internal static void UseWindowsLanguage() => Use(TagFor(CultureInfo.CurrentUICulture));

        /// <summary>Switches to one of <see cref="Tags"/>. Anything else leaves the text in English.</summary>
        internal static void Use(string? tag)
        {
            Language = Array.IndexOf(Tags, tag) >= 0 ? tag! : EnglishTag;
            _text = Language == EnglishTag ? EnglishText : Read(Language);
        }

        internal static string Get(string key)
        {
            string found = _text.TryGetValue(key, out string? text) ? text : English(key) ?? key;
            return RightToLeft ? NameWithVersion.Replace(found.Replace(Runtime, Mark(Runtime)), "$1" + LeftMark + "$2" + LeftMark) : found;
        }

        internal static string Format(string key, params object?[] values) =>
            string.Format(CultureInfo.CurrentCulture, Get(key), values.Select(value => value is string text ? KeepOrder(text) : value).ToArray());

        /// <summary>Keeps a name, path or English sentence in one piece inside a right to left sentence.</summary>
        internal static string KeepOrder(string text) =>
            RightToLeft && text.Any(letter => letter is >= 'A' and <= 'Z' or >= 'a' and <= 'z') && !RightToLeftLetter.IsMatch(text)
                ? RightMark + Mark(text) + RightMark : text;

        private static string Mark(string text) => LeftMark + Undirected.Replace(text, LeftMark + "$0" + LeftMark) + LeftMark;

        internal static string? English(string key) => EnglishText.TryGetValue(key, out string? text) ? text : null;

        /// <summary>The translation of text another program sent in English, or that text itself when it is not
        /// exactly the English this program knows, so a changed message is never shown as something else.</summary>
        internal static string Match(string key, string received) =>
            string.Equals(English(key), received, StringComparison.Ordinal) ? Get(key) : received;

        /// <summary>Translates an English setup, update or agent client message line by line, including a message
        /// quoted inside another. Text it does not know, such as an error Windows worded itself, is returned as it is.</summary>
        internal static string Translate(string message) => Language == EnglishTag
            ? message
            : string.Join(Environment.NewLine, message.Split(new[] { Environment.NewLine }, StringSplitOptions.None).Select(line => TranslateLine(line, 0)));

        private static string TranslateLine(string line, int depth)
        {
            if (line.Length == 0 || depth > 3) return line;
            foreach (KeyValuePair<string, Regex> known in Messages())
            {
                Match match = known.Value.Match(line);
                if (!match.Success) continue;
                var values = new object?[match.Groups.Count - 1];
                for (int index = 0; index < values.Length; index++) values[index] = TranslateLine(match.Groups["v" + index].Value, depth + 1);
                return Format(known.Key, values);
            }
            return line;
        }

        /// <summary>The values in an English message, when it is the one <paramref name="key"/> stands for, or null.</summary>
        internal static string[]? Values(string key, string message)
        {
            Match match = Messages().First(known => known.Key == key).Value.Match(message);
            return match.Success ? Enumerable.Range(0, match.Groups.Count - 1).Select(index => match.Groups["v" + index].Value).ToArray() : null;
        }

        // The message with the most fixed wording is tried first, so a general one never claims a specific one.
        private static KeyValuePair<string, Regex>[] Messages() => _messages ??= EnglishText
            .Where(item => MessagePrefixes.Any(prefix => item.Key.StartsWith(prefix, StringComparison.Ordinal)))
            .OrderByDescending(item => Regex.Replace(item.Value, @"\{\d\}", string.Empty).Length)
            .Select(item => new KeyValuePair<string, Regex>(item.Key, Pattern(item.Value, item.Key == LeadsWithMessage)))
            .ToArray();

        private static Regex Pattern(string english, bool leadsWithMessage)
        {
            // A name never runs past a sentence, so "Cursor was skipped. Cursor" is not taken for a client.
            const string leading = "(?<v0>.+?)", name = @"(?<v0>(?:(?!\. ).)+?)";
            var seen = new HashSet<string>();
            string pattern = Regex.Replace(Regex.Escape(english), @"\\\{(\d)}",
                value => seen.Add(value.Groups[1].Value) ? "(?<v" + value.Groups[1].Value + ">.+?)" : @"\k<v" + value.Groups[1].Value + ">");
            if (!leadsWithMessage && pattern.StartsWith(leading, StringComparison.Ordinal)) pattern = name + pattern.Substring(leading.Length);
            return new Regex(@"\A" + pattern + @"\z", RegexOptions.CultureInvariant);
        }

        /// <summary>Matches the family's locale choice, so every Killer app picks the same language for a culture.</summary>
        internal static string TagFor(CultureInfo culture)
        {
            string name = culture.Name;
            string language = culture.TwoLetterISOLanguageName;
            switch (language)
            {
                case "zh":
                    return name.IndexOf("Hant", StringComparison.OrdinalIgnoreCase) >= 0 || name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase) || name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase) ? "zh-TW" : "zh-CN";
                case "nb": case "no": case "nn": return "nb-NO";
                case "iw": return "he-IL";
                case "in": return "id-ID";
                default: return Tags.FirstOrDefault(tag => tag == language || tag.StartsWith(language + "-", StringComparison.Ordinal)) ?? EnglishTag;
            }
        }

        /// <summary>Reads one embedded Strings file. Every key is present in every language, which the tests check.</summary>
        internal static Dictionary<string, string> Read(string tag)
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("KillerMCP.Strings." + tag + ".xaml")
                ?? throw new InvalidOperationException("The " + tag + " text is missing from this program."))
                return XDocument.Load(stream).Root!.Elements()
                    .ToDictionary(element => element.Attribute(x + "Key")!.Value, element => element.Value, StringComparer.Ordinal);
        }
    }
}
