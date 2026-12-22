namespace KillerMCP.Services.Mcp;

/// <summary>
/// Ranks tools against a request worded the way a person words it. A word counts for more the fewer tools use it, and
/// for more in a tool's name or first sentence, which say what the tool does, than in the details after them.
/// </summary>
internal static class ToolSearch
{
    private const double NameWeight = 3, SummaryWeight = 2, DetailWeight = 0.5;
    private const double PrefixMatch = 0.6, SynonymMatch = 0.8;

    // Words that say nothing about which tool is wanted.
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "a", "about", "all", "an", "and", "any", "are", "as", "at", "be", "by", "can", "could", "do", "does", "for", "from", "get", "give",
        "have", "how", "i", "in", "into", "is", "it", "its", "killer", "ll", "make", "makes", "me", "mean", "means", "my", "of", "on", "or", "please", "s", "show",
        "some", "t", "that", "the", "them", "these", "this", "those", "to", "up", "us", "use", "using", "want", "was", "we", "what", "which",
        "who", "with", "would", "you", "your",
    };

    // Everyday words and the words tool names and descriptions use for the same thing.
    private static readonly Dictionary<string, string[]> Synonyms = new (string[] said, string[] used)[]
    {
        (["lan", "wifi", "wi"], ["network"]),
        (["internet", "bandwidth"], ["speed", "network"]),
        (["slow", "fast"], ["speed"]),
        (["meeting", "schedule", "calendar"], ["appointment", "agenda"]),
        (["small", "smaller", "shrink", "compress"], ["reduce", "optimize"]),
        (["disk", "space"], ["storage", "drive"]),
        (["combine", "join"], ["merge"]),
        (["lock", "encrypt"], ["protect", "encrypted"]),
        (["unlock"], ["decrypt"]),
        (["find", "look"], ["search", "lookup"]),
        (["turn", "change"], ["convert"]),
        (["word", "excel", "docx", "xlsx"], ["office"]),
        (["picture", "photo"], ["image"]),
        (["screengrab", "snapshot"], ["screenshot", "capture"]),
        (["video", "movie"], ["record", "recording"]),
        (["erase"], ["delete", "remove"]),
        (["black", "censor"], ["redact"]),
        (["program", "app"], ["process"]),
        (["checksum"], ["hash"]),
        (["manufacturer", "maker"], ["vendor"]),
    }.SelectMany(pair => pair.said.Select(word => (said: Stem(word), used: pair.used.Select(Stem).ToArray())))
        .ToDictionary(pair => pair.said, pair => pair.used, StringComparer.Ordinal);

    /// <summary>The tools that match any word of the query, best first. Ties keep name order.</summary>
    public static string[] Rank(string query, IReadOnlyList<(string Name, string Description)> tools)
    {
        var asked = Words(query).ToArray();
        // A query of nothing but filler still searches for what was typed.
        var telling = asked.Where(word => !Filler.Contains(word)).ToArray();
        var terms = (telling.Length > 0 ? telling : asked).Select(Stem).Distinct(StringComparer.Ordinal).ToArray();
        var indexed = tools.Select(tool => new Entry(tool.Name, tool.Description)).ToArray();
        var rarity = new Dictionary<string, double>(StringComparer.Ordinal);
        double Rarity(string term)
        {
            if (rarity.TryGetValue(term, out var known)) return known;
            return rarity[term] = Math.Log(1 + indexed.Length / (1.0 + indexed.Count(entry => entry.Match(term) > 0)));
        }
        double Score(Entry entry) => terms.Sum(term =>
        {
            var best = entry.Match(term) * Rarity(term);
            if (Synonyms.TryGetValue(term, out var used))
                foreach (var synonym in used) best = Math.Max(best, SynonymMatch * entry.Match(synonym) * Rarity(synonym));
            return best;
        });
        return [.. indexed.Select(entry => (entry.Name, score: Score(entry))).Where(item => item.score > 0)
            .OrderByDescending(item => item.score).ThenBy(item => item.Name, StringComparer.Ordinal).Select(item => item.Name)];
    }

    private sealed class Entry
    {
        private readonly HashSet<string> name, summary, detail;

        public Entry(string toolName, string description)
        {
            Name = toolName;
            name = Stems(toolName);
            var end = description.IndexOf(". ", StringComparison.Ordinal);
            summary = Stems(end < 0 ? description : description[..end]);
            detail = end < 0 ? [] : Stems(description[end..]);
        }

        public string Name { get; }

        public double Match(string term) => Math.Max(NameWeight * In(name, term), Math.Max(SummaryWeight * In(summary, term), DetailWeight * In(detail, term)));

        private static double In(HashSet<string> words, string term) =>
            words.Contains(term) ? 1 : term.Length >= 3 && words.Any(word => word.StartsWith(term, StringComparison.Ordinal)) ? PrefixMatch : 0;

        private static HashSet<string> Stems(string text) => Words(text).Select(Stem).ToHashSet(StringComparer.Ordinal);
    }

    // Lowercase runs of letters and digits. An app name also gives the word after "killer", so killerpdf answers to pdf.
    private static IEnumerable<string> Words(string text)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && char.IsLetterOrDigit(text[i])) { if (start < 0) start = i; continue; }
            if (start < 0) continue;
            var word = text[start..i].ToLowerInvariant();
            start = -1;
            yield return word;
            if (word.Length > 6 && word.StartsWith("killer", StringComparison.Ordinal)) yield return word[6..];
        }
    }

    // Enough to match merge with merging and note with notes; both sides go through it, so the result need not be a word.
    private static string Stem(string word)
    {
        if (word.Length > 4 && word.EndsWith("ies", StringComparison.Ordinal)) word = word[..^3] + "y";
        else if (word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal)) word = word[..^1];
        if (word.Length > 5 && word.EndsWith("ing", StringComparison.Ordinal)) word = Single(word[..^3]);
        else if (word.Length > 4 && word.EndsWith("ed", StringComparison.Ordinal)) word = Single(word[..^2]);
        // Without its e, note would read as the word not.
        return word.Length > 3 && word.EndsWith('e') && word != "note" ? word[..^1] : word;
    }

    // Splitting doubles the last letter of split. Words such as call, pass and buzz end that way themselves, and
    // settings are not about the word set.
    private static string Single(string word) =>
        word.Length > 3 && word[^1] == word[^2] && !"flsz".Contains(word[^1]) && word != "sett" ? word[..^1] : word;
}
