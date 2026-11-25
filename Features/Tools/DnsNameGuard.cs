namespace KillerMCP.Features.Tools;

/// <summary>
/// lookup_domain_dns sends the name to a public resolver, and whoever runs the name's DNS servers sees
/// it. A prompt-injected agent could spell a secret into the labels, so names longer than real host
/// names need are refused before any request, and lookups are rate limited. Label content is never
/// judged, because ACM and DKIM verification records are long random tokens by design.
/// </summary>
internal static class DnsNameGuard
{
    private const int MaxLabels = 8;
    private const int MaxLabelLength = 40;
    private const int PerMinute = 30;
    private static readonly Queue<long> Recent = new();
    private static readonly object Gate = new();

    public static string? Refusal(string name)
    {
        var labels = name.Trim().TrimEnd('.').Split('.');
        if (labels.Length > MaxLabels) return $"DNS names may have at most {MaxLabels} labels.";
        foreach (var label in labels)
        {
            if (label.Length > MaxLabelLength) return $"DNS name labels may be at most {MaxLabelLength} characters.";
        }
        return null;
    }

    /// <summary>Takes one lookup from the per-minute budget, or returns the reason it cannot.</summary>
    public static string? Take()
    {
        var now = Environment.TickCount64;
        lock (Gate)
        {
            while (Recent.Count > 0 && now - Recent.Peek() >= 60_000) Recent.Dequeue();
            if (Recent.Count >= PerMinute) return $"DNS lookups are limited to {PerMinute} a minute. Wait a moment and try again.";
            Recent.Enqueue(now);
            return null;
        }
    }
}
