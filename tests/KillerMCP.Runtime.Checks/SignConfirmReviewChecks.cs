using System.Text.Json;
using KillerMCP;

// Signing puts the user's identity on a document, so an agent never signs without the user approving that
// exact signature. The approval names the source, the new file, the certificate and the timestamp server,
// and never carries the certificate password. Timestamp requests go only to a fixed list of public servers.
internal static class SignConfirmReviewChecks
{
    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "killermcp-sign-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var log = Path.Combine(root, "pdf-arguments.json");
        var failures = new List<string>();
        try
        {
            Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", "1");
            Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", "1.9.5");
            Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_ARGS_LOG", log);
            var source = Path.Combine(root, "contract.pdf");
            var pfx = Path.Combine(root, "signer.pfx");
            File.WriteAllText(source, "fixture");
            File.WriteAllText(pfx, "fixture");
            var asked = new List<KillerBenchConfirmation>();
            var approve = false;
            var sign = (await KillerPdfAdapter.CreateAsync(Environment.ProcessPath, CancellationToken.None, (request, _) => { asked.Add(request); return Task.FromResult(approve); }))
                .Single(item => item.Tool.Name == "killerpdf_sign");
            async Task<AppCallResult> Sign(string name, string? server = null)
            {
                if (File.Exists(log)) File.Delete(log);
                object request = server is null
                    ? new { path = source, output = Path.Combine(root, name + ".pdf"), pfx, pfxPassword = "pfx-sentinel" }
                    : new { path = source, output = Path.Combine(root, name + ".pdf"), pfx, pfxPassword = "pfx-sentinel", timestamp = true, timestampServer = server };
                return await sign.CallAsync(JsonSerializer.SerializeToElement(request), CancellationToken.None);
            }

            var denied = await Sign("denied");
            if (!denied.IsError) failures.Add("A signature the user declined was made.");
            if (File.Exists(log)) failures.Add("KillerPDF started before the user approved the signature.");
            if (asked.Count != 1) failures.Add("Signing did not ask the user exactly once.");
            else
            {
                var record = JsonSerializer.Serialize(asked[0]);
                if (record.Contains("pfx-sentinel", StringComparison.Ordinal)) failures.Add("The approval record carries the certificate password.");
                foreach (var shown in new[] { source, Path.Combine(root, "denied.pdf"), pfx })
                    if (!record.Contains(JsonSerializer.Serialize(shown)[1..^1], StringComparison.Ordinal)) failures.Add("The approval does not name " + shown);
                if (asked[0].Tier != "Signature") failures.Add("The approval is not marked as a signature: " + asked[0].Tier);
            }

            approve = true;
            if ((await Sign("approved")) is { IsError: true } approved) failures.Add("An approved signature failed: " + approved.Text);
            if (!File.Exists(Path.Combine(root, "approved.pdf"))) failures.Add("An approved signature wrote no file.");

            asked.Clear();
            foreach (var server in new[] { "https://attacker.example/tsa", "https://timestamp.digicert.com.attacker.example/", "http://127.0.0.1/tsa" })
                if (!(await Sign("unlisted", server)).IsError) failures.Add("An unlisted timestamp server was accepted: " + server);
            if (asked.Count != 0) failures.Add("A refused timestamp server still asked the user.");

            var listed = await Sign("listed", "http://timestamp.digicert.com");
            if (listed.IsError) failures.Add("KillerPDF's own default timestamp server was refused: " + listed.Text);
            else if (asked.Count != 1 || !asked[0].Command.Contains("http://timestamp.digicert.com", StringComparison.Ordinal))
                failures.Add("The approval does not name the timestamp server.");

            using var hints = JsonDocument.Parse(JsonSerializer.Serialize(ToolSafety.For("killerpdf_sign")));
            if (!hints.RootElement.GetProperty("destructiveHint").GetBoolean()) failures.Add("killerpdf_sign is not annotated as destructive.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", null);
            Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", null);
            Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_ARGS_LOG", null);
            Directory.Delete(root, true);
        }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: signing asks the user first, never shows the password and uses only listed timestamp servers.");
    }
}
