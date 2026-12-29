using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Nothing that is published may name the person or the computer it was made on. This looks for a personal folder and
/// for the name of the computer the checks run on, in every file Git tracks, and in a finished package when its folder is
/// given. The rules are the ones in PersonalPathTests.cs of the other Killer apps.
/// </summary>
internal static class PersonalPathChecks
{
    // Names that stand for nobody, for examples in tests and texts, and the ones that Windows and build servers use.
    private static readonly HashSet<string> Examples = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "a b", "b", "me", "someone", "name", "user", "username", "you", "example",
        "admini~1", "administrator", "public", "default", "all users", "runner", "runneradmin",
        "x", "test user", "some_one",
    };

    // C:\Users\name, /mnt/c/Users/name and /home/name, with single, double or forward slashes. A web address such as
    // example.com/home/page has a letter before its slash. Only plain letters count there, because inside a program
    // anything can stand before the text.
    private static readonly Regex Folder = new(
        @"(?:(?<![a-z])[a-z]:[\\/]+Users|(?<![a-z0-9_.-])/home)[\\/]+(?:(?<n>[\w~.-]+(?: [\w~.-]+)*)(?=[\\/])|(?<n>[\w~.-]+))|/mnt/[a-z]/+Users/+(?<n>[\w~.-]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static void Run(string? package = null)
    {
        Rules();
        var root = Root();
        if (root is null) Console.WriteLine("SKIP tracked files: this is not a Git checkout");
        else
        {
            var tracked = Git(root, "ls-files -z").Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (tracked.Length < 10) throw new InvalidOperationException("Git listed no files.");
            Nothing(tracked.Select(file => Path.Combine(root, file)).Where(File.Exists));
        }
        if (package is not null)
        {
            var files = Directory.EnumerateFiles(package, "*", SearchOption.AllDirectories).ToArray();
            if (files.Length == 0) throw new InvalidOperationException("The package folder is empty.");
            Nothing(files);
        }
        Console.WriteLine("PASS no file names a person or this computer");
    }

    private static void Rules()
    {
        // Put together here, so that this file holds no such folder itself.
        const string users = "Users", home = "home";
        foreach (var text in new[] { $@"C:\{users}\pat\code", $@"""D:\\{users}\\pat\\x""", $"file:///c:/{users}/pat", $"/mnt/c/{users}/pat/x", $"cd /{home}/pat/x", $@"C:\{users}\Pat Doe\x", "seen on OFFICE-PC, twice", "office-pc.local" })
            foreach (var bytes in new[] { Encoding.UTF8.GetBytes(text), Encoding.Unicode.GetBytes(text.Replace("office-pc", "OFFICE-PC", StringComparison.Ordinal)) })
                if (!Found(bytes, "OFFICE-PC").Any()) throw new InvalidOperationException("Not found: " + text);
        foreach (var text in new[] { $@"C:\{users}\someone\x", $@"C:\{users}\a b\x", $@"C:\{users}\%USERNAME%\x", $"/{home}/me/x", $"https://example.com/{home}/pat", $@"C:\{users}\<name>", "OFFICE-PCS" })
            if (Found(Encoding.UTF8.GetBytes(text), "OFFICE-PC").Any()) throw new InvalidOperationException("Found by mistake: " + text);
    }

    private static void Nothing(IEnumerable<string> files)
    {
        var found = files.AsParallel().SelectMany(file => Found(File.ReadAllBytes(file), Environment.MachineName).Select(hit => $"{file}: {hit}")).Distinct().ToList();
        if (found.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, found.Take(40)));
    }

    // One character for each byte, and the two ways UTF-16 text can lie in a file.
    private static IEnumerable<string> Found(byte[] bytes, string computer)
    {
        // Short names turn up by chance, so in what isn't text the letters' case has to match too.
        var binary = Array.IndexOf(bytes, (byte)0) >= 0;
        var name = computer.Length < 4 ? null : new Regex($"(?<![A-Za-z0-9_]){Regex.Escape(computer)}(?![A-Za-z0-9_])", (binary ? RegexOptions.None : RegexOptions.IgnoreCase) | RegexOptions.CultureInvariant);
        List<string> texts = [Encoding.Latin1.GetString(bytes)];
        if (binary) texts.AddRange([Encoding.Unicode.GetString(bytes), Encoding.Unicode.GetString(bytes, 1, bytes.Length - 1)]);
        foreach (var text in texts)
        {
            foreach (Match match in Folder.Matches(text)) if (!Examples.Contains(match.Groups["n"].Value)) yield return match.Value;
            if (name is null) continue;
            foreach (Match match in name.Matches(text)) yield return "this computer's name, " + match.Value;
        }
    }

    private static string? Root()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, ".git")) || File.Exists(Path.Combine(folder.FullName, ".git"))) return folder.FullName;
        return null;
    }

    private static string Git(string root, string arguments)
    {
        using var git = Process.Start(new ProcessStartInfo("git", arguments)
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
        })!;
        var answer = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return git.ExitCode == 0 ? answer : throw new InvalidOperationException("Git could not list the tracked files.");
    }
}
