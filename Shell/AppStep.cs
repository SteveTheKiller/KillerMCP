using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KillerMCP.Localization
{
    /// <summary>
    /// What one AI app needs from the user, or why it could not be changed. Setup's last page, the list of AI apps and the
    /// question about a new one all show it through <see cref="KillerMCP.Controls.StepBlock"/>. The two windows get it in parts
    /// from KillerMCP's configurator. Setup reads its English messages, and one it doesn't know is shown as it is, so none gets lost.
    /// </summary>
    public sealed class AppStep
    {
        internal const string Prefix = "Warning: ";
        private const string CodexRemove = "codex mcp remove killermcp";
        private const int LargestSettings = 16 * 1024 * 1024;   // the configurator's limit

        private AppStep(string? app, string text) { App = app; Text = text; }

        /// <summary>The app, or null when the message is about all of them.</summary>
        public string? App { get; }
        public string? Heading => App == null ? null : Loc.Format(Failed ? "Str_Step_Failed" : "Str_Step_Heading", App);
        public string Text { get; }
        /// <summary>What the user copies, on several lines: the entry, or a command for Codex.</summary>
        public string? Entry { get; private set; }
        /// <summary>The app's settings file, when the user has to change it.</summary>
        public string? Settings { get; private set; }
        /// <summary>Looking again shows whether the user has done it. After a command for Codex it doesn't, because the program that
        /// could tell wasn't found.</summary>
        public bool ShowsWhenDone { get; private set; } = true;
        /// <summary>The app could not be changed, and nothing the user does in this window helps.</summary>
        public bool Failed { get; private set; }
        /// <summary>The user can do something about it, here and now.</summary>
        public bool IsStep => App != null && !Failed;

        /// <summary>From the fields the configurator's JSON has for an app, or null when there is nothing for the user to do.</summary>
        public static AppStep? From(string app, IDictionary<string, object?> fields)
        {
            string? Field(string name) => fields.TryGetValue(name, out object? value) ? value as string : null;
            string name = Field("entryName") ?? string.Empty;
            string? text = Field("action") switch
            {
                "add" => Loc.Get("Str_Step_Paste"),
                "replace" => Loc.Format("Str_Step_Replace", name),
                "remove" => Loc.Format("Str_Step_Remove", name),
                "run" => Loc.Get("Str_Step_Codex"),
                "edit" => Loc.Translate(Field("note") ?? string.Empty),
                _ => null,
            };
            return text == null ? null : new AppStep(app, text) { Entry = Field("entry") ?? Field("command"), Settings = Field("settings"), ShowsWhenDone = Field("action") != "run" };
        }

        /// <param name="message">In English and as it was sent, because a translated one has invisible marks in its paths.</param>
        public static AppStep Read(string message)
        {
            if (message.StartsWith(Prefix, StringComparison.Ordinal)) message = message.Substring(Prefix.Length);
            if (Loc.Values("Str_Client_CommentsAdd", message) is { } add)
            {
                string entry = Lines(add[2]), name = entry.Split('"')[1];
                return new AppStep(add[0], Has(add[1], name) ? Loc.Format("Str_Step_Replace", name) : Loc.Get("Str_Step_Paste")) { Entry = entry, Settings = add[1] };
            }
            if (Loc.Values("Str_Client_Unchanged", message) is { } left)
                return new AppStep(left[0], Loc.Values("Str_Client_Comments", left[1]) != null ? Loc.Format("Str_Step_Remove", left[2])
                    : Loc.Translate(left[1]) + Environment.NewLine + Loc.Format("Str_Step_RemoveOther", left[2])) { Settings = left[3] };
            if (Loc.Values("Str_Codex_NotFound", message) is { } unusable)
                return new AppStep("Codex", Loc.Get("Str_Step_Codex")) { Entry = unusable[1] };
            if (Loc.Values("Str_Codex_Unchanged", message) is { } codex)
                return new AppStep("Codex", Loc.Translate(codex[0]) + Environment.NewLine + Loc.Get("Str_Step_Command")) { Entry = CodexRemove };
            if (Loc.Values("Str_Codex_Customized", message) != null) return new AppStep("Codex", Loc.Translate(message));
            if (Loc.Values("Str_Client_Skipped", message) is { } skipped) return new AppStep(skipped[0], Loc.Translate(skipped[1])) { Failed = true };
            return new AppStep(null, Loc.Translate(message));
        }

        public static IReadOnlyList<AppStep> ReadAll(IEnumerable<string> messages) => messages.Select(Read).ToArray();

        /// <summary>The sentence under a page's heading. A message about all apps, such as that setup may not change them, takes its place.</summary>
        internal static string Next(IReadOnlyList<AppStep> steps, string otherwise) =>
            steps.Any(step => step.App == null) ? string.Join(Environment.NewLine, steps.Where(step => step.App == null).Select(step => step.Text)) : otherwise;

        /// <summary>The entry on several lines, as people write it in a settings file. Only breaks and spaces outside its texts are
        /// added, so what is copied starts exactly the program it was sent with.</summary>
        internal static string Lines(string entry)
        {
            var lines = new StringBuilder();
            bool text = false;
            int list = 0;
            for (int i = 0; i < entry.Length; i++)
            {
                char letter = entry[i];
                if (text)
                {
                    lines.Append(letter);
                    if (letter == '\\' && i + 1 < entry.Length) lines.Append(entry[++i]);
                    else if (letter == '"') text = false;
                    continue;
                }
                switch (letter)
                {
                    case ' ': break;
                    case '"': text = true; lines.Append(letter); break;
                    case ':': lines.Append(": "); break;
                    case '{': lines.Append(letter).Append(Environment.NewLine).Append("  "); break;
                    case '}': lines.Append(Environment.NewLine).Append(letter); break;
                    case ',' when list == 0: lines.Append(letter).Append(Environment.NewLine).Append("  "); break;
                    case ',': lines.Append(", "); break;
                    default:
                        list += letter == '[' ? 1 : letter == ']' ? -1 : 0;
                        lines.Append(letter);
                        break;
                }
            }
            return lines.ToString();
        }

        // Whether the user has to replace an entry, because a second one of the same name would count for nothing or break the file.
        private static bool Has(string settings, string name)
        {
            try { return new FileInfo(settings) is { Exists: true, Length: <= LargestSettings } && File.ReadAllText(settings).Contains("\"" + name + "\""); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException || exception is NotSupportedException) { return false; }
        }
    }
}
