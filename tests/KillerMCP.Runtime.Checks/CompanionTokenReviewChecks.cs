using System.Net.Sockets;
using System.Text;
using KillerMCP;

// The companion token never travels in a URL the browser sends or keeps as a query string. The link carries it
// in the fragment, the page sends it in a header, and a token in the query string proves nothing.
static class CompanionTokenReviewChecks
{
    public static async Task RunAsync()
    {
        var failures = new List<string>();
        var companion = new BrowserCompanion();
        var url = new Uri(companion.Url);
        if (url.Query.Length > 0) failures.Add("The companion link carries a query string: " + url.Query);
        if (!url.Fragment.StartsWith("#token=", StringComparison.Ordinal)) failures.Add("The companion link has no token fragment.");
        var token = url.Fragment.StartsWith("#token=", StringComparison.Ordinal) ? url.Fragment["#token=".Length..] : "";
        var origin = $"http://127.0.0.1:{url.Port}";
        var body = "{\"type\":\"key\",\"value\":\"{}\"}";

        if (await SendAsync(url, "GET / HTTP/1.1", []) != 200) failures.Add("The companion page does not load from the token-free address.");
        if (await SendAsync(url, "POST /state HTTP/1.1", [("Origin", origin), ("X-KillerMCP-Token", token)], body) != 204) failures.Add("A POST with the token header was refused.");
        if (await SendAsync(url, $"POST /state?token={token} HTTP/1.1", [("Origin", origin)], body) != 403) failures.Add("A token in the query string was accepted.");
        if (await SendAsync(url, "POST /state HTTP/1.1", [("Origin", origin), ("X-KillerMCP-Token", new string('0', 48))], body) != 403) failures.Add("A wrong token header was accepted.");
        if (await SendAsync(url, "GET /state HTTP/1.1", []) != 403) failures.Add("The state endpoint answered without a token.");
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: the companion token stays out of query strings and travels in a header.");
    }

    private static async Task<int> SendAsync(Uri url, string requestLine, (string Name, string Value)[] headers, string? body = null)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(url.Host, url.Port);
        using var stream = client.GetStream();
        var text = new StringBuilder(requestLine + "\r\nHost: " + url.Host + ":" + url.Port + "\r\nConnection: close\r\n");
        foreach (var (name, value) in headers) text.Append(name).Append(": ").Append(value).Append("\r\n");
        if (body is not null) text.Append("Content-Type: application/json\r\nContent-Length: ").Append(Encoding.UTF8.GetByteCount(body)).Append("\r\n");
        text.Append("\r\n").Append(body);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(text.ToString()));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var buffer = new byte[64];
        var read = 0;
        try { read = await stream.ReadAtLeastAsync(buffer, 12, false, timeout.Token); }
        catch (OperationCanceledException) { return 0; }
        catch (IOException) { return 0; }
        var line = Encoding.ASCII.GetString(buffer, 0, read);
        return line.StartsWith("HTTP/1.1 ", StringComparison.Ordinal) && int.TryParse(line.AsSpan(9, 3), out var code) ? code : 0;
    }
}
