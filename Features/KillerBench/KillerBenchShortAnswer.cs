using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KillerMCP;

/// <summary>
/// Keeps a KillerBench answer small enough for an agent. KillerBench 2.1.0 shortens its answers itself, and 2.0.0 prints
/// megabytes of raw evidence. What is missing is always said under leftOut, with the parameter that asks for everything.
/// </summary>
internal static class KillerBenchShortAnswer
{
    /// <summary>No short answer is longer than this many characters, the same limit KillerBench 2.1.0 has.</summary>
    internal const int Ceiling = 128 * 1024;
    internal const string Parameter = "fullEvidence";
    internal const string Description = " Answers are short, and leftOut says what is missing. fullEvidence returns everything.";
    // The answer often comes from killerbench_job, which can't ask KillerBench again.
    private const string Repeat = $"Repeat the call that started this job with {Parameter}: true";
    // Room for the job around the result and for the note about what is missing.
    private const int Target = Ceiling - 4096;
    private const int WholeOutput = 200;

    /// <summary>How much of a long answer to keep: entries of a list, entries of a list inside it, and characters of a text.</summary>
    private static readonly (int Entries, int Inner, int Text)[] Steps =
    [
        (int.MaxValue, 20, 1000), (int.MaxValue, 3, 300), (int.MaxValue, 0, 200), (1000, 0, 200), (500, 0, 200), (250, 0, 200), (100, 0, 200), (30, 0, 200), (10, 0, 100), (1, 0, 100),
    ];

    private sealed class Missing
    {
        public int Evidence, Entries, Texts;
        public bool Everything;
    }

    /// <summary>Shortens the result of one job where it stands.</summary>
    internal static void Shorten(JsonObject result)
    {
        var missing = new Missing();
        foreach (var item in result.ToArray()) CutEvidence(item.Value, missing);
        if (Length(result) > Target)
        {
            var cut = Steps.Select(step =>
            {
                var trial = result.DeepClone().AsObject();
                var lost = new Missing { Evidence = missing.Evidence };
                Trim(trial, step, inList: false, lost);
                return (Result: trial, Missing: lost);
            }).FirstOrDefault(trial => Length(trial.Result) <= Target);
            if (cut.Result is null)
            {
                // Nothing but names and numbers, in no list that could be cut. What the command ended with still stays.
                cut = (new JsonObject(result.Where(item => item.Value is JsonValue && Length(item.Value) <= 8192).Select(item => KeyValuePair.Create(item.Key, item.Value?.DeepClone()))), missing);
                cut.Missing.Everything = true;
            }
            missing = cut.Missing;
            result.Clear();
            foreach (var item in cut.Result.ToArray()) { cut.Result.Remove(item.Key); result[item.Key] = item.Value; }
        }
        NameParameter(result);
        var parts = new List<string>();
        var left = new JsonObject { ["note"] = "" };
        if (missing.Evidence > 0) { parts.Add($"raw evidence ({Number(missing.Evidence)} characters)"); left["evidenceCharacters"] = missing.Evidence; }
        if (missing.Entries > 0) { parts.Add($"{Number(missing.Entries)} list entries"); left["entries"] = missing.Entries; }
        if (missing.Texts > 0) { parts.Add($"the end of {Number(missing.Texts)} long texts"); left["texts"] = missing.Texts; }
        if (missing.Everything) parts.Add("the data, which is too large for a short answer");
        // KillerMCP stopped reading here, so asking for everything wouldn't bring it back.
        bool unread = result["truncated"] is JsonValue cutOff && cutOff.TryGetValue(out bool stopped) && stopped;
        if (unread) parts.Add("everything after the beginning, because KillerBench printed more than the 16 MB KillerMCP reads");
        if (parts.Count == 0) return;
        left["note"] = $"This is a short answer. Left out: {string.Join("; ", parts)}." + (unread ? "" : $" {Repeat} to get everything.");
        result["leftOut"] = left;
    }

    /// <summary>What a tool printed, as KillerBench found its answer in it. The answer itself stands next to it.</summary>
    private static void CutEvidence(JsonNode? node, Missing missing)
    {
        if (node is JsonArray list) foreach (var item in list) CutEvidence(item, missing);
        if (node is not JsonObject value) return;
        if (Key(value, "exitCode") is not null && Key(value, "error") is not null && Key(value, "output") is { } output && Text(value[output]) is { Length: > WholeOutput } text)
        {
            value.Remove(output);
            value["outputCharactersLeftOut"] = text.Length;
            missing.Evidence += text.Length;
        }
        foreach (var item in value.ToArray()) CutEvidence(item.Value, missing);
    }

    private static void Trim(JsonObject value, (int Entries, int Inner, int Text) step, bool inList, Missing missing)
    {
        foreach (var (name, node) in value.ToArray())
        {
            if (node is JsonObject inside) Trim(inside, step, inList, missing);
            else if (node is JsonArray list)
            {
                int gone = Trim(list, step, inList, missing);
                if (gone == 0) continue;
                value[name + "LeftOut"] = gone;
                if (list.Count == 0) value.Remove(name);
            }
            else if (Text(node) is { } text && text.Length > step.Text) value[name] = Cut(text, step.Text, missing);
        }
    }

    /// <summary>Returns how many entries the list lost. Entries that need a look are the last to go.</summary>
    private static int Trim(JsonArray list, (int Entries, int Inner, int Text) step, bool inList, Missing missing)
    {
        int keep = inList ? step.Inner : step.Entries, gone = Math.Max(0, list.Count - keep);
        if (gone > 0)
        {
            var kept = list.Select((item, index) => (Item: item, Index: index)).OrderByDescending(entry => NeedsLook(entry.Item)).ThenBy(entry => entry.Index).Take(keep).OrderBy(entry => entry.Index).Select(entry => entry.Item).ToArray();
            list.Clear();
            foreach (var item in kept) list.Add(item);
            missing.Entries += gone;
        }
        for (int index = 0; index < list.Count; index++)
        {
            if (list[index] is JsonObject value) Trim(value, step, inList: true, missing);
            else if (list[index] is JsonArray inside) Trim(inside, step, inList: true, missing);
            else if (Text(list[index]) is { } text && text.Length > step.Text) list[index] = Cut(text, step.Text, missing);
        }
        return gone;
    }

    /// <summary>KillerBench names its own switch, and an agent has the parameter instead.</summary>
    private static void NameParameter(JsonObject result)
    {
        foreach (var part in (result["records"] as JsonArray ?? []).Append(result["data"]).Append((result["preview"] as JsonObject)?["data"]))
        {
            var holder = part as JsonObject ?? (part as JsonArray)?.LastOrDefault() as JsonObject;
            if (holder?["leftOut"] is not JsonObject left) continue;
            if (Text(left["note"]) is { } note) left["note"] = Reworded(note);
            if (part is JsonArray && Text(holder["detail"]) is { } detail) holder["detail"] = Reworded(detail);
        }

        static string Reworded(string note) => note
            .Replace("Add --full to the same command", Repeat, StringComparison.Ordinal)
            .Replace("workflow-journal FILE --full", $"killerbench_evidence, operation workflow_journal and {Parameter}: true", StringComparison.Ordinal)
            .Replace("--full", $"{Parameter}: true", StringComparison.Ordinal);
    }

    private static bool NeedsLook(JsonNode? item) => item is JsonObject value
        && Text(value[Key(value, "effectiveState") ?? Key(value, "state") ?? "state"]) is { } state && state is not ("Clear" or "Information" or "Healthy" or "NotNeeded");

    private static string Cut(string text, int length, Missing missing)
    {
        missing.Texts++;
        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)] + " [cut]";
    }

    private static int Length(JsonNode node) => node.ToJsonString().Length;
    private static string? Key(JsonObject item, string name) => item.ContainsKey(name) ? name : item.Select(field => field.Key).FirstOrDefault(key => key.Equals(name, StringComparison.OrdinalIgnoreCase));
    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
    private static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
