using System.Net;
using System.Text.Json;
using KillerMCP.Features.Tools;
using KillerMCP.Models;

// A DNS name is sent to a public resolver, so a name built from a secret carries the secret out.
// Names longer than host names need are refused before any request, and lookups are rate limited.
// Verification tokens look like encoded data, so content is never judged.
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
            "a.b.c.d.e.f.g.h.i.example.com",
            new string('a', 45) + ".example.com",
        })
        {
            var before = handler.Requests;
            if (await Refused(name, client) is null) failures.Add("DNS lookup accepted an oversized name: " + name);
            if (handler.Requests != before) failures.Add("A refused DNS name reached the resolver: " + name);
        }
        foreach (var name in new[] { "example.com", "_dmarc.example.com", "selector1._domainkey.example.com", "_sip._tls.example.com", "d111111abcdef8.cloudfront.net", "my-elb-1234567890.us-east-1.elb.amazonaws.com", "www.bbc.co.uk",
            // Verification records are long tokens by design and are routine lookups.
            "_3639ac514e785e898d2646601fa951d5.example.com", "a3b5c7d9e2f4g6h8j2k4m6n8p2q4r6s8._domainkey.example.com", "selector1-contoso-com._domainkey.contoso.onmicrosoft.com" })
            if (await Refused(name, client) is { } refusal) failures.Add("DNS lookup refused an ordinary name " + name + ": " + refusal);
        var limited = false;
        for (var index = 0; index < 40 && !limited; index++)
            limited = await Refused("example.com", client) is { } text && text.Contains("limit", StringComparison.OrdinalIgnoreCase);
        if (!limited) failures.Add("DNS lookups were not rate limited within 40 quick calls.");
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: DNS lookups refuse oversized names before any request, allow verification records and are rate limited.");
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
