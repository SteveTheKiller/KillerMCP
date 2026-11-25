using System.Net;
using System.Text.Json;
using KillerMCP.Features.Tools;
using KillerMCP.Models;

// A DNS name is sent to a public resolver, so a name built from a secret carries the secret out.
// Encoded-looking and oversized names are refused before any request, and lookups are rate limited.
internal static class DnsCapReviewChecks
{
    private sealed class Counting : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"Status\":0,\"Answer\":[]}") });
        }
    }

    public static async Task RunAsync()
    {
        var failures = new List<string>();
        var handler = new Counting();
        using var client = new HttpClient(handler);
        foreach (var name in new[]
        {
            "6b3a1f09c2d4e5f60718293a4b5c6d7e.example.com",
            "mzxw6ytboi2dqmrsgy3tmnzs.attacker.example",
            "c2VjcmV0LXRva2VuLXZhbHVlLTEyMzQ1.example.com",
            "a.b.c.d.e.f.g.h.i.example.com",
            new string('a', 45) + ".example.com",
        })
        {
            var before = handler.Requests;
            if (await Refused(name, client) is null) failures.Add("DNS lookup accepted an encoded or oversized name: " + name);
            if (handler.Requests != before) failures.Add("A refused DNS name reached the resolver: " + name);
        }
        foreach (var name in new[] { "example.com", "_dmarc.example.com", "selector1._domainkey.example.com", "_sip._tls.example.com", "d111111abcdef8.cloudfront.net", "my-elb-1234567890.us-east-1.elb.amazonaws.com", "www.bbc.co.uk" })
            if (await Refused(name, client) is { } refusal) failures.Add("DNS lookup refused an ordinary name " + name + ": " + refusal);
        var limited = false;
        for (var index = 0; index < 40 && !limited; index++)
            limited = await Refused("example.com", client) is { } text && text.Contains("limit", StringComparison.OrdinalIgnoreCase);
        if (!limited) failures.Add("DNS lookups were not rate limited within 40 quick calls.");
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: DNS lookups refuse encoded and oversized names before any request and are rate limited.");
    }

    private static async Task<string?> Refused(string name, HttpClient client)
    {
        try
        {
            await BuiltInTools.CallAsync("lookup_domain_dns", JsonSerializer.SerializeToElement(new { name, type = "TXT" }), CancellationToken.None, client);
            return null;
        }
        catch (ToolCallException exception) when (exception.Message != "DNS lookup is unavailable") { return exception.Message; }
        catch (ToolCallException) { return null; }
    }
}
