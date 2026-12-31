using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace KillerMCP;

/// <summary>
/// Decides which paths a tool call may open and where it may write. Opening a file on a server sends
/// the user's Windows sign-in to it, so network paths are limited to servers on the local network and
/// servers the user lists in network-servers.json in the KillerMCP state folder. KillerMCP and
/// KillerBench keep the files that decide what agents may do (the repair setting, the repair lock,
/// repair approvals, the server list and the action log) in their state folders, so no tool may create
/// anything there, whichever route the path takes to reach them.
/// </summary>
public static class AgentPaths
{
    public const string ProtectedMessage = "Agents cannot write into the KillerMCP or KillerBench settings folders.";
    public const string NetworkMessage = "KillerMCP opens network paths only by local-network IP address or by server name listed in network-servers.json in the KillerMCP settings folder.";
    public const string DeviceMessage = "Device paths are not accepted.";
    private const int LinkHops = 8;

    public static string AllowlistPath => Path.Combine(KillerBenchSettings.Folder, "network-servers.json");

    /// <summary>
    /// Returns null when a tool may open the path, otherwise the reason it may not. Nothing here touches
    /// a remote server before the server has passed the rule, so a refused server is never contacted.
    /// </summary>
    public static string? AccessRefusal(string path) => AccessRefusal(path, 0);

    private static string? AccessRefusal(string path, int hops)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (!OperatingSystem.IsWindows()) return UnixPaths.AccessRefusal(path);
        if (hops > LinkHops) return NetworkMessage;
        var normalized = path.Replace('/', '\\');
        var ordinary = normalized.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + normalized[8..]
            : normalized.StartsWith(@"\\?\", StringComparison.Ordinal) && IsDrivePath(normalized[4..]) ? normalized[4..] : normalized;
        if (normalized.StartsWith(@"\\?\", StringComparison.Ordinal) && !normalized.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) && !IsDrivePath(normalized[4..])
            || normalized.StartsWith(@"\\.\", StringComparison.Ordinal) || normalized.StartsWith(@"\??\", StringComparison.Ordinal)) return DeviceMessage;
        var streamStart = IsDrivePath(ordinary) ? 2 : ordinary.StartsWith(@"\\", StringComparison.Ordinal) ? ordinary.IndexOf('\\', 2) : 0;
        if (streamStart >= 0 && ordinary.IndexOf(':', streamStart) >= 0) return "Alternate data streams are not accepted.";
        if (normalized.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return ServerRefusal(normalized[8..]);
        if (normalized.StartsWith(@"\\?\", StringComparison.Ordinal) && IsDrivePath(normalized[4..])) return LocalRefusal(normalized[4..], hops);
        if (normalized.StartsWith(@"\\?\", StringComparison.Ordinal) || normalized.StartsWith(@"\\.\", StringComparison.Ordinal) || normalized.StartsWith(@"\??\", StringComparison.Ordinal)) return DeviceMessage;
        if (normalized.StartsWith(@"\\", StringComparison.Ordinal)) return ServerRefusal(normalized[2..]);
        return IsDrivePath(normalized) ? LocalRefusal(normalized, hops) : "Use a fully qualified file or folder path.";
    }

    private static bool IsDrivePath(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';

    // A local path can still reach a server through a mapped drive or a symbolic link. Attributes and
    // link targets are read from the link itself, so checking never follows a link to its server.
    private static string? LocalRefusal(string path, int hops)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return "The path could not be checked.";
        }
        if (!IsDrivePath(full)) return AccessRefusal(full, hops + 1);
        if (OperatingSystem.IsWindows())
        {
            try
            {
                if (new DriveInfo(full[..1]).DriveType == DriveType.Network)
                {
                    var remote = MappedDrive(full[..2]);
                    return remote is null ? NetworkMessage : ServerRefusal(remote.TrimStart('\\'));
                }
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
            {
                return "The path could not be checked.";
            }
        }
        var current = full[..3];
        foreach (var part in full[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(current);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // Nothing below a missing part exists yet, so nothing below it can be a link.
                return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return "The path could not be checked.";
            }
            if (!attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            FileSystemInfo link = attributes.HasFlag(FileAttributes.Directory) ? new DirectoryInfo(current) : new FileInfo(current);
            if (link.LinkTarget is not { } target) continue;
            var resolved = Path.IsPathFullyQualified(target) ? target : Path.Combine(Path.GetDirectoryName(current)!, target);
            var rest = Path.GetRelativePath(current, full);
            var refusal = AccessRefusal(rest == "." ? resolved : Path.Combine(resolved, rest), hops + 1);
            if (refusal is not null) return refusal;
            return null;
        }
        return null;
    }

    internal static string? ServerRefusal(string uncWithoutPrefix)
    {
        var server = uncWithoutPrefix.Split('\\', 2)[0];
        // WebDAV paths name the server as host@SSL or host@port.
        var host = server.Split('@', 2)[0];
        if (host.Length == 0) return NetworkMessage;
        // A share on this PC reaches the local disk under another name and would skip every folder guard.
        if (IsThisMachine(host)) return SelfMessage;
        if (Allowlisted(server) || Allowlisted(host)) return null;
        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal)) return IsLocalNetwork(literal) ? null : NetworkMessage;
        // Names must be explicitly trusted because a second DNS answer could name a different server.
        return NetworkMessage;
    }

    public const string SelfMessage = "Network paths back to this PC are not accepted. Use the local drive path instead.";

    internal static bool IsThisMachine(string host)
    {
        var name = host.Trim('[', ']').TrimEnd('.');
        if (name.Length == 0) return true;
        if (name.Equals("localhost", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var own in new[] { Environment.MachineName, SafeHostName() })
            if (own.Length > 0 && (name.Equals(own, StringComparison.OrdinalIgnoreCase) || name.StartsWith(own + ".", StringComparison.OrdinalIgnoreCase)))
                return true;
        if (!IPAddress.TryParse(name, out var address)) return false;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return true;
        try
        {
            return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany(item => item.GetIPProperties().UnicastAddresses)
                .Any(item => item.Address.Equals(address) || item.Address.IsIPv6LinkLocal && address.IsIPv6LinkLocal
                    && item.Address.GetAddressBytes().AsSpan().SequenceEqual(address.GetAddressBytes()));
        }
        catch (System.Net.NetworkInformation.NetworkInformationException)
        {
            // Without the address list the PC cannot rule itself out, so the address is treated as this PC.
            return true;
        }

        static string SafeHostName()
        {
            try { return Dns.GetHostName(); }
            catch (SocketException) { return string.Empty; }
        }
    }

    private static bool Allowlisted(string server)
    {
        try
        {
            var file = new FileInfo(AllowlistPath);
            if (!file.Exists || file.Length > 65_536) return false;
            using var document = JsonDocument.Parse(File.ReadAllText(file.FullName));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("servers", out var servers) && servers.ValueKind == JsonValueKind.Array
                && servers.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && string.Equals(item.GetString()?.Trim(), server, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    /// <summary>Loopback, private (RFC 1918), link-local and IPv6 unique local or site-local addresses.</summary>
    /// <summary>True when every address the host names is on this PC or a private, link-local or CGNAT
    /// network. A host that does not resolve within five seconds counts as not local.</summary>
    public static async Task<bool> ResolvesOnlyLocalAsync(string host, CancellationToken token)
    {
        var addresses = await ResolveAsync(host, token).ConfigureAwait(false);
        return addresses is { Length: > 0 } && addresses.All(IsPrivateReach);
    }

    /// <summary>True when the host is a DNS name, not an address or this PC, and every address it resolves
    /// to is public. Used for servers KillerMCP sends a request to on the user's behalf.</summary>
    public static async Task<bool> IsPublicHostAsync(string host, CancellationToken token)
    {
        var name = host.Trim('[', ']').TrimEnd('.');
        if (name.Length == 0 || IPAddress.TryParse(name, out _) || !name.Contains('.') || IsThisMachine(name)) return false;
        foreach (var suffix in new[] { ".local", ".lan", ".home", ".internal", ".intranet", ".corp", ".home.arpa", ".localdomain" })
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return false;
        var addresses = await ResolveAsync(name, token).ConfigureAwait(false);
        return addresses is { Length: > 0 } && !addresses.Any(IsPrivateReach);
    }

    private static async Task<IPAddress[]?> ResolveAsync(string host, CancellationToken token)
    {
        var name = host.Trim('[', ']').TrimEnd('.');
        if (IPAddress.TryParse(name, out var literal)) return [literal];
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        try { return await Dns.GetHostAddressesAsync(name, limit.Token).ConfigureAwait(false); }
        catch (Exception exception) when (exception is System.Net.Sockets.SocketException or ArgumentException or OperationCanceledException && !token.IsCancellationRequested) { return null; }
    }

    // Loopback, private, link-local, CGNAT, unspecified, multicast and IPv6 unique-local addresses.
    private static bool IsPrivateReach(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IsLocalNetwork(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return true;
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
            return bytes[0] == 0 || bytes[0] == 100 && (bytes[1] & 0xC0) == 64 || bytes[0] >= 224;
        return address.IsIPv6Multicast || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || (bytes[0] & 0xFE) == 0xFC;
    }

    public static bool IsLocalNetwork(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || bytes[0] == 172 && bytes[1] is >= 16 and <= 31
                || bytes[0] == 192 && bytes[1] == 168
                || bytes[0] == 169 && bytes[1] == 254;
        }
        return address.AddressFamily == AddressFamily.InterNetworkV6
            && (address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal);
    }

    private static string? MappedDrive(string drive)
    {
        var length = 1024;
        var buffer = new StringBuilder(length);
        return WNetGetConnection(drive, buffer, ref length) == 0 ? buffer.ToString() : null;
    }

    [DllImport("mpr.dll", EntryPoint = "WNetGetConnectionW", CharSet = CharSet.Unicode)]
    private static extern int WNetGetConnection(string localName, StringBuilder remoteName, ref int length);

    private static readonly StringComparison Comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static IEnumerable<string> ProtectedFolders => [KillerBenchSettings.Folder, KillerBenchSettings.BenchFolder];

    public const string CredentialMessage = "Agents cannot read SSH keys, cloud and developer credentials, browser, mail and FTP profiles, shell history, Windows credential stores, agent sign-in files, repository configs, KillerNotes and Killendar data or .env files.";

    public const string SignInMessage = "Agents cannot read this file because it holds a token, password or other sign-in. Without one it can be read.";

    public const string PrivateKeyMessage = "Agents cannot read this file because it holds a private key.";

    // Credential stores no tool may read. There is deliberately no setting to allow them: an agent that
    // needs a secret should be given it, not sent to find it.
    private static IEnumerable<string> CredentialFolders()
    {
        var home = UserFolders.Get(Environment.SpecialFolder.UserProfile);
        var roaming = UserFolders.Get(Environment.SpecialFolder.ApplicationData);
        var local = UserFolders.Get(Environment.SpecialFolder.LocalApplicationData);
        foreach (var name in new[] { ".ssh", ".aws", ".azure", ".kube", ".docker", ".gnupg", Path.Combine(".config", "gcloud"), Path.Combine(".config", "gh"), Path.Combine(".claude", "backups") })
            yield return Path.Combine(home, name);
        // Claude Desktop and Antigravity keep browser profiles here, like the browser User Data folders below.
        yield return Path.Combine(roaming, "Claude");
        yield return Path.Combine(roaming, "Antigravity");
        yield return Path.Combine(home, ".gemini", "antigravity-unified-session");
        foreach (var root in new[] { roaming, local })
            foreach (var name in new[] { "Credentials", "Protect", "Vault" })
                yield return Path.Combine(root, "Microsoft", name);
        foreach (var name in new[] { Path.Combine("Google", "Chrome", "User Data"), Path.Combine("Microsoft", "Edge", "User Data"), Path.Combine("BraveSoftware", "Brave-Browser", "User Data"), Path.Combine("Vivaldi", "User Data"), Path.Combine("Chromium", "User Data") })
            yield return Path.Combine(local, name);
        yield return Path.Combine(roaming, "Mozilla", "Firefox", "Profiles");
        yield return Path.Combine(roaming, "Opera Software");
        // Shell history often holds pasted tokens; mail, FTP and sync clients keep saved sign-ins.
        yield return Path.Combine(roaming, "Microsoft", "Windows", "PowerShell", "PSReadLine");
        yield return Path.Combine(roaming, "Thunderbird");
        yield return Path.Combine(local, "Thunderbird");
        yield return Path.Combine(roaming, "FileZilla");
        yield return Path.Combine(roaming, "rclone");
        yield return Path.Combine(home, ".config", "rclone");
        // Google Cloud, GitHub CLI, PostgreSQL and .NET user secrets, where Windows keeps them.
        foreach (var name in new[] { "gcloud", "GitHub CLI", "postgresql", Path.Combine("Microsoft", "UserSecrets") })
            yield return Path.Combine(roaming, name);
        yield return Path.Combine(home, ".microsoft", "usersecrets");
        // The family's private stores: notes vaults and calendars are read through their apps.
        foreach (var root in new[] { roaming, local })
            foreach (var name in new[] { "KillerNotes", "Killendar" })
                yield return Path.Combine(root, name);
        if (OperatingSystem.IsWindows()) yield break;
        // Linux programs keep the same things here. Snap and Flatpak hold each app's whole profile.
        foreach (var name in new[] { ".password-store", ".mozilla", ".thunderbird", ".filezilla", ".remmina", "snap", Path.Combine(".var", "app") })
            yield return Path.Combine(home, name);
        foreach (var root in new[] { roaming, Path.Combine(home, ".config") }.Distinct())
            foreach (var name in new[] { "gcloud", "gh", "Antigravity", "google-chrome", "google-chrome-beta", "chromium", "microsoft-edge", "BraveSoftware", "vivaldi", "opera", "mozilla", "filezilla", "remmina", "rclone" })
                yield return Path.Combine(root, name);
        foreach (var root in new[] { local, Path.Combine(home, ".local", "share") }.Distinct())
            foreach (var name in new[] { "keyrings", "kwalletd", "remmina", Path.Combine("powershell", "PSReadLine"), Path.Combine("fish", "fish_history") })
                yield return Path.Combine(root, name);
    }

    private static IEnumerable<string> CredentialFiles()
    {
        var home = UserFolders.Get(Environment.SpecialFolder.UserProfile);
        var roaming = UserFolders.Get(Environment.SpecialFolder.ApplicationData);
        foreach (var name in new[] { ".git-credentials", ".netrc", "_netrc", ".npmrc", ".pypirc", Path.Combine(".claude", ".credentials.json"), Path.Combine(".codex", "auth.json"), Path.Combine(".gemini", "oauth_creds.json"),
            // Agent and MCP client settings keep server tokens in their env blocks.
            ".claude.json", Path.Combine(".cursor", "mcp.json"), Path.Combine(".copilot", "mcp-config.json"), Path.Combine(".codeium", "windsurf", "mcp_config.json"),
            Path.Combine(".codex", "config.toml"), Path.Combine(".gemini", "settings.json"),
            Path.Combine(".gemini", "config", "mcp_config.json"), Path.Combine(".gemini", "antigravity", "mcp_config.json"),
            Path.Combine(".gemini", "google_accounts.json"),
            ".vault-token", Path.Combine(".terraform.d", "credentials.tfrc.json"), ".terraformrc",
            // Shells and database tools use the same names on Windows and Linux.
            ".bash_history", ".zsh_history", ".ash_history", ".python_history", ".node_repl_history", ".psql_history", ".mysql_history", ".sqlite_history", ".rediscli_history",
            ".pgpass", ".my.cnf", Path.Combine(".config", "git", "credentials"),
            // Package registry sign-ins.
            Path.Combine(".gem", "credentials"), ".yarnrc.yml",
            Path.Combine(".cargo", "credentials.toml"), Path.Combine(".cargo", "credentials"), Path.Combine(".gradle", "gradle.properties"),
            Path.Combine(".m2", "settings.xml"), Path.Combine(".m2", "settings-security.xml") })
            yield return Path.Combine(home, name);
        yield return Path.Combine(roaming, "Claude", "claude_desktop_config.json");
        yield return Path.Combine(roaming, "Code", "User", "mcp.json");
        yield return Path.Combine(roaming, "Code - Insiders", "User", "mcp.json");
        yield return Path.Combine(roaming, "NuGet", "NuGet.Config");
        yield return Path.Combine(roaming, "WinSCP.ini");
        yield return Path.Combine(roaming, "terraform.rc");
        yield return Path.Combine(roaming, "terraform.d", "credentials.tfrc.json");
        if (OperatingSystem.IsWindows()) yield break;
        foreach (var name in new[] { ".Xauthority", ".ICEauthority", Path.Combine(".nuget", "NuGet", "NuGet.Config") })
            yield return Path.Combine(home, name);
        foreach (var root in new[] { roaming, Path.Combine(home, ".config") }.Distinct())
            foreach (var name in new[] { Path.Combine("git", "credentials"), Path.Combine("containers", "auth.json") })
                yield return Path.Combine(root, name);
    }

    // Claude Code writes copies of .claude.json next to it, such as .claude.json.backup.
    private static bool IsClaudeConfigCopy(string full) =>
        Path.GetFileName(full).StartsWith(".claude.json", StringComparison.OrdinalIgnoreCase)
        && string.Equals(Path.GetDirectoryName(full), UserFolders.Get(Environment.SpecialFolder.UserProfile).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    /// <summary>True for a path in a well-known credential store or a .env file. Search results inside
    /// these are dropped as well, so a content search cannot quote them.</summary>
    public static bool IsCredentialLocation(string path)
    {
        var full = Plain(path).TrimEnd(Path.DirectorySeparatorChar);
        var name = Path.GetFileName(full);
        if (name.Equals(".env", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(".env.", StringComparison.OrdinalIgnoreCase) && !(name.EndsWith(".example", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".sample", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".template", StringComparison.OrdinalIgnoreCase)))
            return true;
        if (SignInNames.Contains(name) || PrivateKeyNames.Contains(name)) return true;
        if (CredentialFiles().Any(file => full.Equals(file, StringComparison.OrdinalIgnoreCase)) || IsClaudeConfigCopy(full)) return true;
        // Registration leaves a recovery copy beside a client config it changed; the copy holds the same tokens.
        // Every Killer app that registers itself names its copy after itself.
        const string Recovery = "-recovery";
        if (name.EndsWith(Recovery, StringComparison.OrdinalIgnoreCase) && full.LastIndexOf(".kill", StringComparison.OrdinalIgnoreCase) is var copy
            && copy > full.Length - name.Length && IsCredentialLocation(full[..copy])) return true;
        var parentName = Path.GetFileName(Path.GetDirectoryName(full) ?? "");
        // Gemini and Antigravity write copies of their sign-in beside it, such as .oauth_creds.json.bak.
        if (parentName.Equals(".gemini", StringComparison.OrdinalIgnoreCase)
            && (name.StartsWith("oauth_creds.json", StringComparison.OrdinalIgnoreCase) || name.StartsWith(".oauth_creds.json", StringComparison.OrdinalIgnoreCase))) return true;
        // Antigravity reads a workspace's own MCP settings from these folders, with the same env tokens.
        if (name.Equals("mcp_config.json", StringComparison.OrdinalIgnoreCase)
            && parentName is { } folder && (folder.Equals(".agents", StringComparison.OrdinalIgnoreCase) || folder.Equals("_agents", StringComparison.OrdinalIgnoreCase) || folder.Equals("_agent", StringComparison.OrdinalIgnoreCase))) return true;
        // A repository's remote URL can carry a token, in any repository on the PC. Submodules and worktrees
        // keep their own copies further down in .git.
        if ((name.Equals("config", StringComparison.OrdinalIgnoreCase) || name.Equals("config.worktree", StringComparison.OrdinalIgnoreCase))
            && Path.GetDirectoryName(full) is { } parent && parent.Split(Path.DirectorySeparatorChar).Contains(".git", StringComparer.OrdinalIgnoreCase)) return true;
        return CredentialFolders().Any(folder => IsInside(full, folder)) || IsPackagedClaudeDesktop(full);
    }

    // The Claude Desktop that Windows installs as a package keeps its roaming folder inside its own package folder.
    private static bool IsPackagedClaudeDesktop(string full)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var packages = Path.Combine(UserFolders.Get(Environment.SpecialFolder.LocalApplicationData), "Packages");
        if (!IsInside(full, packages)) return false;
        return Path.GetRelativePath(packages, full).Split(Path.DirectorySeparatorChar) is [var package, var cache, var roaming, var claude, ..]
            && package.StartsWith("Claude_", StringComparison.OrdinalIgnoreCase) && cache.Equals("LocalCache", StringComparison.OrdinalIgnoreCase)
            && roaming.Equals("Roaming", StringComparison.OrdinalIgnoreCase) && claude.Equals("Claude", StringComparison.OrdinalIgnoreCase);
    }

    // Package managers and git read these from a project folder as well as from the home folder, and a sign-in is
    // what they are for, so the name is enough wherever the file is.
    private static readonly HashSet<string> SignInNames = new(StringComparer.OrdinalIgnoreCase) { ".npmrc", ".pypirc", ".netrc", "_netrc", ".git-credentials" };

    // The names SSH gives its private keys, which people copy into project folders. The public half ends in .pub.
    private static readonly HashSet<string> PrivateKeyNames = new(StringComparer.OrdinalIgnoreCase) { "id_rsa", "id_dsa", "id_ecdsa", "id_ed25519", "id_ecdsa_sk", "id_ed25519_sk" };

    // In a project these are mostly ordinary settings, so only one that holds a sign-in is refused.
    private static readonly HashSet<string> MixedNames = new(StringComparer.OrdinalIgnoreCase) { ".yarnrc.yml", "NuGet.Config" };

    // A token, password or key setting, or an address with a user name and password in it.
    private static readonly Regex SignInSetting = new(@"token|passw|secret|credential|api_?key|auth_?ident|://[^\s/""'<>]*@", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private const int MixedFileLimit = 1_048_576;

    // A file too large to look through counts as holding a sign-in. One that can't be opened throws, which the callers
    // take for a refusal.
    private static bool HoldsSignIn(string path, string target)
    {
        if (!MixedNames.Contains(Path.GetFileName(path)) && !MixedNames.Contains(Path.GetFileName(target))) return false;
        var file = new FileInfo(target);
        return file.Exists && (file.Length > MixedFileLimit || SignInSetting.IsMatch(File.ReadAllText(target)));
    }

    // A private key with its data after the header, also inside JSON or YAML, where the line breaks can be written as \n.
    // Text that only mentions the header has no data there. PuTTY has a format of its own.
    private static readonly Regex PrivateKeyData = new(@"-----BEGIN [A-Z0-9 ]{0,40}PRIVATE KEY(?: BLOCK)?-----(?:\\[rn]|\s)+(?:[A-Za-z-]{1,40}: |[A-Za-z0-9+/=]{8})|^PuTTY-User-Key-File-\d", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private const int PrivateKeyScan = 262_144;

    // Looks at the start of a file, whatever its name. A file that can't be opened can't be read by a tool either, so
    // the tool answers for it. A search row for a file that is only in the cloud must not download it.
    private static bool HoldsPrivateKey(string target, bool download)
    {
        const FileAttributes Remote = FileAttributes.Offline | (FileAttributes)0x440000;
        try
        {
            var file = new FileInfo(target);
            if (!file.Exists || file.Length < 32 || !download && (file.Attributes & Remote) != 0) return false;
            using var stream = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = new char[(int)Math.Min(file.Length, PrivateKeyScan)];
            return PrivateKeyData.IsMatch(text.AsSpan(0, reader.ReadBlock(text, 0, text.Length)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return false; }
    }

    // The full path without the \\?\ or \\?\UNC\ prefix, which names the same file but defeats prefix comparisons.
    private static string Plain(string path)
    {
        var full = Path.GetFullPath(path);
        if (!OperatingSystem.IsWindows()) return full;
        if (full.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + full[8..];
        return full.StartsWith(@"\\?\", StringComparison.Ordinal) || full.StartsWith(@"\\.\", StringComparison.Ordinal) && full.Length > 6 && full[5] == ':' ? full[4..] : full;
    }

    /// <summary>True for a path no result may name: a credential store, or the KillerMCP or KillerBench settings.
    /// A path that cannot be read as one counts as protected.</summary>
    internal static bool IsProtectedLocation(string path)
    {
        try
        {
            // A row can name a link, junction or short name that leads into a store, so its real target is checked too.
            var plain = Plain(path);
            var target = Resolve(plain);
            return IsCredentialLocation(plain) || IsCredentialLocation(target) || HoldsSignIn(plain, target) || HoldsPrivateKey(target, download: false)
                || ProtectedFolders.Any(folder => IsInside(plain, Path.GetFullPath(folder)) || IsInside(target, Path.GetFullPath(folder)));
        }
        // Resolving the real target can fail on a row Windows will not open; that row is dropped, not the whole result.
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException) { return true; }
    }

    public static string? ReadRefusal(string path)
    {
        if (AccessRefusal(path) is { } access) return access;
        try
        {
            var target = Resolve(path);
            foreach (var folder in ProtectedFolders)
                if (IsInside(target, Path.GetFullPath(folder)) || IsInside(target, Resolve(folder)))
                    return "Agents cannot read the KillerMCP or KillerBench settings folders.";
            if (IsCredentialLocation(Path.GetFullPath(path)) || IsCredentialLocation(target)) return CredentialMessage;
            if (HoldsSignIn(Path.GetFullPath(path), target)) return SignInMessage;
            return HoldsPrivateKey(target, download: true) ? PrivateKeyMessage : null;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "The input path could not be checked.";
        }
    }

    internal static string? RecursiveReadRefusal(string path)
    {
        if (ReadRefusal(path) is { } refusal) return refusal;
        try
        {
            var target = Resolve(path);
            foreach (var folder in ProtectedFolders)
                if (IsInside(Path.GetFullPath(folder), target) || IsInside(Resolve(folder), target))
                    return "Content search cannot include KillerMCP or KillerBench settings. Choose a folder outside those settings folders.";
            // A walk that would pass through a credential store would list or hash what is inside it.
            foreach (var store in CredentialFolders().Concat(CredentialFiles()))
                if (IsInside(Path.GetFullPath(store), target) || IsInside(Resolve(store), target))
                    return CredentialMessage + " Choose a folder that does not contain one.";
            return OperatingSystem.IsWindows() ? null : UnixPaths.WalkRefusal(target);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "The input path could not be checked.";
        }
    }

    /// <summary>Returns null when a tool may write to the path, otherwise the reason it may not.</summary>
    public static string? WriteRefusal(string path)
    {
        if (AccessRefusal(path) is { } access) return access;
        string target;
        try
        {
            target = Resolve(path);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "The output path could not be checked.";
        }
        foreach (var folder in ProtectedFolders)
        {
            if (IsInside(target, Path.GetFullPath(folder))) return ProtectedMessage;
            try
            {
                if (IsInside(target, Resolve(folder))) return ProtectedMessage;
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return "The output path could not be checked.";
            }
        }
        if ((InstructionRefusal(Path.GetFullPath(path)) ?? InstructionRefusal(target)) is { } instruction) return instruction;
        try
        {
            if (!OutputRoots().Any(root => IsInside(target, Resolve(root)))) return OutsideMessage;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "The output path could not be checked.";
        }
        foreach (var folder in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
            Path.Combine(UserFolders.Get(Environment.SpecialFolder.LocalApplicationData), "Programs"),
        })
        {
            if (string.IsNullOrEmpty(folder)) continue;
            try
            {
                if (IsInside(target, Path.GetFullPath(folder)) || IsInside(target, Resolve(folder)))
                    return "Agents cannot write into Startup or installed program folders.";
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return "The output path could not be checked.";
            }
        }
        return null;
    }

    public const string OutsideMessage = "Agents save only into your Downloads, Documents, Desktop, Pictures, Videos, Music or Temp folders, or a folder listed in output-folders.json in the KillerMCP settings folder.";

    /// <summary>The user's own list of extra folders agents may save into, as {"folders":["C:\\..."]}.</summary>
    public static string OutputFoldersPath => Path.Combine(KillerBenchSettings.Folder, "output-folders.json");

    // The running user's standard folders, looked up each time so a redirected folder is honored, and
    // the folders the user listed. Nothing here is fixed to one PC or one person.
    private static IEnumerable<string> OutputRoots()
    {
        string? downloads = null;
        try { downloads = Features.Tools.DownloadFiles.DownloadsFolder; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or COMException) { }
        var home = UserFolders.Get(Environment.SpecialFolder.UserProfile);
        foreach (var folder in new[]
        {
            downloads,
            UserFolders.Get(Environment.SpecialFolder.MyDocuments),
            UserFolders.Get(Environment.SpecialFolder.DesktopDirectory),
            UserFolders.Get(Environment.SpecialFolder.MyPictures),
            UserFolders.Get(Environment.SpecialFolder.MyVideos),
            UserFolders.Get(Environment.SpecialFolder.MyMusic),
            Path.GetTempPath(),
        })
        {
            if (string.IsNullOrEmpty(folder)) continue;
            // A Linux desktop points a standard folder the user deleted at the home folder itself.
            if (!OperatingSystem.IsWindows() && IsInside(home, Path.GetFullPath(folder))) continue;
            yield return folder;
        }
        foreach (var folder in ListedOutputFolders()) yield return folder;
    }

    private static List<string> ListedOutputFolders()
    {
        var folders = new List<string>();
        try
        {
            var file = new FileInfo(OutputFoldersPath);
            if (!file.Exists || file.Length > 65_536) return folders;
            using var document = JsonDocument.Parse(File.ReadAllText(file.FullName));
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("folders", out var list) || list.ValueKind != JsonValueKind.Array) return folders;
            foreach (var item in list.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String && item.GetString()?.Trim() is { Length: > 0 } folder && Path.IsPathFullyQualified(folder))
                    folders.Add(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // A list that cannot be read opens nothing.
            folders.Clear();
        }
        return folders;
    }

    public const string InstructionMessage = "Agents cannot write into dot-folders, agent instruction files, PowerShell profile folders or build configuration files.";

    // Files other programs read as instructions, settings or build input wherever they sit. A file
    // with one of these names written by an agent would steer the next agent, build or shell.
    private static readonly HashSet<string> InstructionNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CLAUDE.md", "CLAUDE.local.md", "AGENTS.md", "AGENT.md", "GEMINI.md", "copilot-instructions.md",
        "_agents", "_agent",
        "Directory.Build.props", "Directory.Build.targets", "Directory.Build.rsp", "Directory.Packages.props", "NuGet.Config",
        "Directory.Solution.props", "Directory.Solution.targets", "global.json",
        "desktop.ini", "autorun.inf",
    };

    /// <summary>Returns the reason a write destination is an instruction, settings or profile location,
    /// or null. Dot-named parts below the user profile are refused, since agents, editors, git and
    /// shells all keep their settings in them.</summary>
    internal static string? InstructionRefusal(string full)
    {
        var documents = UserFolders.Get(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrEmpty(documents)
            && (IsInside(full, Path.Combine(documents, "WindowsPowerShell")) || IsInside(full, Path.Combine(documents, "PowerShell"))))
            return InstructionMessage;
        var home = UserFolders.Get(Environment.SpecialFolder.UserProfile).TrimEnd(Path.DirectorySeparatorChar);
        // The profile's own path is the user's, not the agent's, so only the parts below it are checked.
        var below = !string.IsNullOrEmpty(home) && IsInside(full, home) ? full[home.Length..] : full[(Path.GetPathRoot(full)?.Length ?? 0)..];
        foreach (var part in below.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            if (part.StartsWith('.') || InstructionNames.Contains(part)) return InstructionMessage;
        return null;
    }

    // Extensions Windows runs, or opens with a network fetch, from a double-click or a folder view.
    private static readonly HashSet<string> RunnableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".pif", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".ps1xml", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh",
        ".hta", ".msi", ".msp", ".msix", ".appx", ".dll", ".cpl", ".reg", ".inf", ".jar", ".lnk", ".url", ".scf", ".library-ms",
        ".searchconnector-ms", ".appref-ms", ".settingcontent-ms", ".application", ".msc", ".chm", ".gadget",
        ".psc1", ".sct", ".wsc", ".ws", ".xll", ".diagcab", ".rdp", ".website", ".docm", ".dotm", ".xlsm", ".xltm", ".xlam", ".pptm", ".potm", ".ppam",
    };

    // Launchers, scripts and packages a Linux desktop opens from a double-click, besides any file marked
    // as a program.
    private static readonly HashSet<string> LinuxRunnableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".desktop", ".sh", ".run", ".appimage", ".deb", ".rpm", ".snap", ".flatpak", ".flatpakref", ".flatpakrepo",
    };

    private static bool RunsOnLinux(FileInfo file) => !OperatingSystem.IsWindows()
        && (LinuxRunnableExtensions.Contains(file.Extension) || (file.UnixFileMode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0);

    public const string StagedEntryMessage = "The result holds a file agents cannot save: ";

    /// <summary>Returns the reason a staged folder may not be published, or null. Every entry is
    /// checked: links, dot-names, instruction and build files, and files Windows would run.</summary>
    internal static string? StagedFolderRefusal(string staged)
    {
        foreach (var entry in new DirectoryInfo(staged).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }))
        {
            var name = entry.Name;
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || name.StartsWith('.') || InstructionNames.Contains(name)
                || entry is FileInfo file && (RunnableExtensions.Contains(Path.GetExtension(name)) || RunsOnLinux(file)))
                return StagedEntryMessage + Path.GetRelativePath(staged, entry.FullName) + ".";
        }
        return null;
    }

    /// <summary>
    /// The real location a path names: the nearest part that exists is resolved through junctions,
    /// symbolic links, short names and substituted drives, and the rest is appended to it.
    /// </summary>
    internal static string Resolve(string path)
    {
        var full = Path.GetFullPath(path);
        if (!OperatingSystem.IsWindows()) return UnixPaths.Resolve(full);
        var existing = full;
        var missing = new Stack<string>();
        while (!Directory.Exists(existing) && !File.Exists(existing))
        {
            var parent = Path.GetDirectoryName(existing);
            if (parent is null) return full;
            missing.Push(Path.GetFileName(existing));
            existing = parent;
        }
        var resolved = FinalPath(existing);
        while (missing.Count > 0) resolved = Path.Combine(resolved, missing.Pop());
        return resolved;
    }

    internal static bool IsInside(string target, string folder)
    {
        var root = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return target.Equals(root, Comparison) || target.StartsWith(root + Path.DirectorySeparatorChar, Comparison)
            || target.StartsWith(root + ":", Comparison);
    }

    private static string FinalPath(string path)
    {
        const uint FileReadAttributes = 0x80;
        const uint ShareAll = 0x7;
        const uint OpenExisting = 3;
        const uint BackupSemantics = 0x02000000;
        using var handle = CreateFile(path, FileReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) throw new IOException("Could not open " + path, Marshal.GetHRForLastWin32Error());
        var buffer = new StringBuilder(1024);
        var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
        if (length >= buffer.Capacity)
        {
            buffer = new StringBuilder((int)length + 1);
            length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
        }
        if (length == 0 || length >= buffer.Capacity) throw new IOException("Could not resolve " + path, Marshal.GetHRForLastWin32Error());
        var final = buffer.ToString();
        if (final.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) return @"\\" + final[8..];
        return final.StartsWith(@"\\?\", StringComparison.Ordinal) ? final[4..] : final;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder buffer, uint length, uint flags);
}
