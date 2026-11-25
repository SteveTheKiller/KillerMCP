namespace KillerMCP.Features.Tools;

/// <summary>
/// lookup_domain_dns sends the name to a public resolver, and whoever runs the name's DNS servers sees
/// it. A prompt-injected agent could spell a secret into the labels, so names that look encoded or are
/// longer than real host names need are refused before any request, and lookups are rate limited.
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
            if (LooksEncoded(label)) return "This DNS name looks like encoded data, so it is not sent to a resolver. Look up the host or domain name itself.";
        }
        return null;
    }

    // Generated host names such as CDN and load balancer names stay short or use hyphens; hex, base32
    // and base64 runs are long, unbroken mixes of letters and digits.
    private static bool LooksEncoded(string label)
    {
        if (label.Length >= 16 && label.All(Uri.IsHexDigit) && label.Any(char.IsAsciiLetter) && label.Any(char.IsAsciiDigit)) return true;
        return label.Length >= 20 && !label.Contains('-') && label.Count(char.IsAsciiDigit) >= 3 && label.Count(char.IsAsciiLetter) >= 3;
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
