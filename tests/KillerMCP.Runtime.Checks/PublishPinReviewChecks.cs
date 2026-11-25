using KillerMCP;

// A finished output is moved into its folder only after that folder is held open and its real
// location checked, so the folder cannot be swapped for a junction between the check and the move.
internal static class PublishPinReviewChecks
{
    public static async Task RunAsync()
    {
        var failures = new List<string>();
        var temp = Path.Combine(Path.GetTempPath(), "killermcp-pin-" + Guid.NewGuid().ToString("N"));
        try
        {
            Pinned(temp, failures);
            Share(temp, failures);
            await CollisionAsync(temp, failures);
            Folder(temp, failures);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: published outputs hold their folder open, check its real location and move relative to it.");
    }

    // While the folder is held, neither it nor its parent can be moved, its real location is
    // reported through a junction, and a file and a folder both land inside it.
    private static void Pinned(string temp, List<string> failures)
    {
        var real = Path.Combine(temp, "pinned", "real");
        Directory.CreateDirectory(real);
        var link = Path.Combine(temp, "pinned", "link");
        Junction(link, real);
        using (var folder = PinnedFolder.Open(link))
        {
            if (!string.Equals(folder.FinalPath, real, StringComparison.OrdinalIgnoreCase)) failures.Add("A pinned folder reported " + folder.FinalPath + " instead of its real location " + real + ".");
            foreach (var target in new[] { real, Path.GetDirectoryName(real)! })
            {
                try { Directory.Move(target, target + "-swapped"); failures.Add("A pinned folder could be moved away: " + target); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
            var file = Path.Combine(temp, "pinned", "real", "stage.tmp");
            File.WriteAllText(file, "x");
            folder.MoveInto(file, "report.pdf");
            var staged = Path.Combine(temp, "pinned-staged");
            Directory.CreateDirectory(staged);
            File.WriteAllText(Path.Combine(staged, "page1.png"), "x");
            folder.MoveInto(staged, "pages");
        }
        if (!File.Exists(Path.Combine(real, "report.pdf"))) failures.Add("A file moved into a pinned folder did not land.");
        if (!File.Exists(Path.Combine(real, "pages", "page1.png"))) failures.Add("A folder moved into a pinned folder did not land.");
        Directory.Delete(link);
    }

    // Folders listed in output-folders.json can be network shares, so the move must work over SMB.
    private static void Share(string temp, List<string> failures)
    {
        var local = Path.Combine(temp, "share");
        Directory.CreateDirectory(local);
        var share = @"\\localhost\" + local[0] + "$" + local[2..];
        if (!Directory.Exists(share))
        {
            Console.WriteLine("SKIP: the loopback admin share is not reachable here, so the network folder case did not run.");
            return;
        }
        var file = Path.Combine(share, "stage.tmp");
        File.WriteAllText(file, "x");
        try
        {
            using var folder = PinnedFolder.Open(share);
            folder.MoveInto(file, "report.pdf");
        }
        catch (Exception exception) { failures.Add("A move into a network folder failed: " + exception.Message); }
        if (!File.Exists(Path.Combine(local, "report.pdf"))) failures.Add("The network folder output did not land.");
    }

    // A destination that appears during rendering is kept, and the caller still sees an IOException,
    // which the adapters turn into "Output already exists".
    private static async Task CollisionAsync(string temp, List<string> failures)
    {
        var parent = Path.Combine(temp, "collision");
        Directory.CreateDirectory(parent);
        var output = Path.Combine(parent, "report.pdf");
        try
        {
            await IntegrationAdapter.PublishPdf(Source(temp, "collision.pdf"), output, CancellationToken.None, async (input, destination, token) =>
            {
                await input.CopyToAsync(destination, token);
                await File.WriteAllTextAsync(output, "kept", token);
            });
            failures.Add("A destination created during rendering was overwritten.");
        }
        catch (IOException) { }
        catch (Exception exception) { failures.Add("A collision raised " + exception.GetType().Name + " instead of an IOException."); }
        if (File.Exists(output) && File.ReadAllText(output) != "kept") failures.Add("A destination created during rendering lost its contents.");
        if (Directory.GetFiles(parent, ".killermcp-pdf-*").Length > 0) failures.Add("A refused publish left its staged file behind.");
        var fresh = Path.Combine(parent, "fresh.pdf");
        await IntegrationAdapter.PublishPdf(Source(temp, "fresh.pdf"), fresh, CancellationToken.None);
        if (!File.Exists(fresh) || Directory.GetFiles(parent, ".killermcp-pdf-*").Length > 0) failures.Add("An ordinary publish did not land cleanly.");
    }

    private static void Folder(string temp, List<string> failures)
    {
        var staged = Path.Combine(temp, "staged-folder");
        Directory.CreateDirectory(staged);
        File.WriteAllText(Path.Combine(staged, "page1.png"), "x");
        var output = Path.Combine(temp, "folder-out", "pages");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        try { IntegrationAdapter.PublishFolder(staged, output); }
        catch (Exception exception) { failures.Add("Publishing a folder failed: " + exception.Message); }
        if (!File.Exists(Path.Combine(output, "page1.png"))) failures.Add("The published folder did not land.");
        Directory.CreateDirectory(staged);
        try { IntegrationAdapter.PublishFolder(staged, output); failures.Add("A folder was published over an existing one."); }
        catch (IOException) { }
        catch (Exception exception) { failures.Add("A folder collision raised " + exception.GetType().Name + " instead of an IOException."); }
    }

    private static string Source(string temp, string name)
    {
        var source = Path.Combine(temp, "src", name);
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "%PDF-1.7 fixture");
        return source;
    }

    private static void Junction(string link, string target)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("Could not create the junction fixture.");
    }
}
