using KillerMCP;
using System.Globalization;
using System.Text.Json;

/// <summary>A KillerPDF tool that makes files answers with where they are and how large they are.</summary>
internal static class PdfAnswerChecks
{
    private const string FilesVariable = "KILLERMCP_PDF_ANSWER_FILES";

    /// <summary>Stands in for KillerPDF. A folder tool writes as many pages as the variable says, and one file in a subfolder.</summary>
    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable(FilesVariable) is not { Length: > 0 } files || args.Length == 0 || args[0].StartsWith("--review", StringComparison.Ordinal)) return false;
        switch (args[0])
        {
            case "--version": Console.Write("2.1.0"); break;
            case "--help": Console.Write("  --merge <out.pdf>\n  --to-image <in.pdf>\n  --split <in.pdf>\n  --decrypt <in.pdf>\n  --secrets-stdin\n"); break;
            case "--merge": File.WriteAllText(args[1], "merged"); break;
            case "--to-image" or "--split":
                Directory.CreateDirectory(Path.Combine(args[2], "sub"));
                for (var page = 1; page <= int.Parse(files, CultureInfo.InvariantCulture); page++) File.WriteAllText(Path.Combine(args[2], $"page-{page}.png"), "12345");
                File.WriteAllText(Path.Combine(args[2], "sub", "list.txt"), "123");
                break;
            default: File.WriteAllText(args[2], "decrypted"); break;
        }
        return true;
    }

    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "killermcp-pdf-answers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        try
        {
            Environment.SetEnvironmentVariable(FilesVariable, "12");
            string first = Path.Combine(root, "first.pdf"), second = Path.Combine(root, "second.pdf");
            File.WriteAllText(first, "fixture");
            File.WriteAllText(second, "fixture");
            var tools = (await KillerPdfAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
            async Task<JsonElement> Call(string name, object input)
            {
                var result = await tools[name].CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
                Require(!result.IsError, name + ": " + result.Text);
                return JsonDocument.Parse(result.Text).RootElement.Clone();
            }
            static string[] Files(JsonElement answer) => answer.TryGetProperty("files", out var files) ? [.. files.EnumerateArray().Select(file => file.GetString()!)] : [];

            foreach (var name in new[] { "killerpdf_render_pages", "killerpdf_split" })
            {
                var folder = Path.Combine(root, name);
                var answer = await Call(name, new { path = first, outputFolder = folder });
                var wanted = Enumerable.Range(1, 12).Select(page => Path.Combine(folder, $"page-{page}.png")).Append(Path.Combine(folder, "sub", "list.txt"));
                Require(Files(answer).SequenceEqual(wanted), name + " must name its files, page 2 before page 10: " + answer);
                Require(Files(answer).All(File.Exists), name + " names a file that isn't there: " + answer);
                Require(answer.TryGetProperty("bytes", out var size) && size.GetInt64() == 12 * 5 + 3 && !answer.TryGetProperty("filesLeftOut", out _), name + " must say how large its files are together: " + answer);
            }

            Environment.SetEnvironmentVariable(FilesVariable, "60");
            var many = await Call("killerpdf_render_pages", new { path = first, outputFolder = Path.Combine(root, "many") });
            Require(Files(many).Length == 50 && many.TryGetProperty("filesLeftOut", out var left) && left.GetInt32() == 11, "Only the first 50 files are named, and the answer says how many more there are: " + many);
            Require(many.GetProperty("bytes").GetInt64() == 60 * 5 + 3, "The size covers the files that aren't named too: " + many);
            Console.WriteLine("PASS a folder tool names its files");

            var merged = await Call("killerpdf_merge", new { inputs = new[] { first, second }, output = Path.Combine(root, "merged.pdf") });
            Require(merged.TryGetProperty("bytes", out var bytes) && bytes.GetInt64() == 6, "A merged PDF's answer must have its size: " + merged);
            var decrypted = await Call("killerpdf_decrypt", new { path = first, output = Path.Combine(root, "decrypted.pdf") });
            Require(decrypted.TryGetProperty("bytes", out bytes) && bytes.GetInt64() == 9 && Files(decrypted).Length == 0, "A new PDF's answer must have its size: " + decrypted);
            Console.WriteLine("PASS a new PDF's answer has its size");
        }
        finally
        {
            Environment.SetEnvironmentVariable(FilesVariable, null);
            Directory.Delete(root, true);
        }
    }
}
