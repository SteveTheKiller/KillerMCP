namespace KillerMCP;

/// <summary>The running user's folders on Windows and Linux.</summary>
internal static class UserFolders
{
    /// <summary>On Linux .NET returns an empty path for a folder that does not exist yet, which would turn
    /// a settings path into one inside the agent client's working folder. The path is asked for either way.</summary>
    internal static string Get(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder,
        OperatingSystem.IsWindows() ? Environment.SpecialFolderOption.None : Environment.SpecialFolderOption.DoNotVerify);

    /// <summary>The Linux Downloads folder, which the desktop names in user-dirs.dirs in the user's language.</summary>
    internal static string LinuxDownloads
    {
        get
        {
            var home = Get(Environment.SpecialFolder.UserProfile);
            if (Environment.GetEnvironmentVariable("XDG_DOWNLOAD_DIR") is { } set && set.StartsWith('/')) return set;
            try
            {
                const string Name = "XDG_DOWNLOAD_DIR=\"";
                foreach (var line in File.ReadLines(Path.Combine(Get(Environment.SpecialFolder.ApplicationData), "user-dirs.dirs")))
                {
                    var text = line.Trim();
                    if (!text.StartsWith(Name, StringComparison.Ordinal) || !text.EndsWith('"') || text.Length <= Name.Length) continue;
                    var value = text[Name.Length..^1];
                    if (value.StartsWith("$HOME/", StringComparison.Ordinal)) return Path.Combine(home, value["$HOME/".Length..]);
                    if (value.StartsWith('/')) return value;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            return Path.Combine(home, "Downloads");
        }
    }

    /// <summary>Creates a temporary folder only this user can open. Windows gives each user a temp folder,
    /// and Linux shares one between every account.</summary>
    internal static void CreatePrivate(string path)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
