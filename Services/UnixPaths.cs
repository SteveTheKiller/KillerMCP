using System.Text;

namespace KillerMCP;

/// <summary>
/// The Linux half of AgentPaths: which places a path may lead to, and where it really ends. Linux has no
/// drive letters or share paths. A server's files appear under a mount point instead, and the running
/// system shows up as files under /proc, /sys, /dev and /run, where one read can return the host's own
/// environment.
/// </summary>
internal static class UnixPaths
{
    internal sealed record Mount(string Folder, string Type, string Source);

    // The limit Linux itself puts on the links in one path.
    private const int MaximumLinks = 40;

    // Not files on a disk, wherever they are mounted. autofs connects to whatever server a path names.
    private static readonly HashSet<string> SystemTypes = new(StringComparer.Ordinal)
    {
        "proc", "sysfs", "devtmpfs", "devpts", "mqueue", "cgroup", "cgroup2", "securityfs", "debugfs", "tracefs", "configfs", "bpf", "pstore",
        "binfmt_misc", "fusectl", "autofs", "fuse.portal", "fuse.gvfsd-fuse",
    };

    private static readonly HashSet<string> NetworkTypes = new(StringComparer.Ordinal)
    {
        "nfs", "nfs4", "cifs", "smb3", "smbfs", "afs", "ceph", "lustre", "davfs", "fuse.sshfs", "fuse.davfs", "fuse.davfs2", "fuse.rclone",
        "fuse.glusterfs", "fuse.s3fs", "fuse.curlftpfs", "fuse.smbnetfs",
        "fuse.gcsfuse", "fuse.goofys", "fuse.ceph", "fuse.ceph-fuse", "fuse.google-drive-ocamlfuse",
    };

    /// <summary>Returns null when a tool may open the path, otherwise the reason it may not. Each part is
    /// checked before it is looked at, so a refused server is never contacted.</summary>
    internal static string? AccessRefusal(string path)
    {
        if (path[0] != '/' || path.Contains('\0')) return "Use a fully qualified file or folder path.";
        // The system applies ".." after following links and .NET applies it before, so the two can end in
        // different places.
        if (path.Split('/').Contains("..")) return "Use a path without \"..\".";
        try
        {
            var mounts = ParseMounts(File.ReadLines("/proc/self/mountinfo"));
            var end = Walk(path, part => PlaceRefusal(part, mounts), out var refusal);
            return refusal ?? (end == "/run" ? AgentPaths.DeviceMessage : null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "The path could not be checked.";
        }
    }

    /// <summary>The place a path ends after every link in it is followed. Parts that do not exist are kept,
    /// and so is the target of a link that points at nothing, since writing there would create it.</summary>
    internal static string Resolve(string path) => Walk(path, null, out _);

    private static string Walk(string path, Func<string, string?>? check, out string? refusal)
    {
        refusal = null;
        var current = "/";
        var links = 0;
        var pending = new Stack<string>();
        Push(path);
        while (pending.TryPop(out var part))
        {
            if (part == ".") continue;
            if (part == "..") { current = Path.GetDirectoryName(current) ?? "/"; continue; }
            var next = Path.Combine(current, part);
            if (check?.Invoke(next) is { } found) { refusal = found; return next; }
            if (new FileInfo(next).LinkTarget is not { } target) { current = next; continue; }
            if (++links > MaximumLinks) throw new IOException("The path has too many links.");
            if (target.StartsWith('/')) current = "/";
            Push(target);
        }
        return current;

        void Push(string text)
        {
            foreach (var part in text.Split('/', StringSplitOptions.RemoveEmptyEntries).Reverse()) pending.Push(part);
        }
    }

    /// <summary>Checks one place whose links are already followed.</summary>
    internal static string? PlaceRefusal(string path, IReadOnlyList<Mount> mounts)
    {
        if (IsInside(path, "/proc") || IsInside(path, "/sys") || IsInside(path, "/dev")) return AgentPaths.DeviceMessage;
        // /run holds sockets and session secrets, except for the drives a desktop mounts in /run/media.
        if (path != "/run" && IsInside(path, "/run") && !IsInside(path, "/run/media")) return AgentPaths.DeviceMessage;
        Mount? holder = null;
        // A later mount on the same folder hides the earlier one.
        foreach (var mount in mounts)
            if (IsInside(path, mount.Folder) && mount.Folder.Length >= (holder?.Folder.Length ?? 0)) holder = mount;
        if (holder is null) return null;
        if (SystemTypes.Contains(holder.Type)) return AgentPaths.DeviceMessage;
        if (!NetworkTypes.Contains(holder.Type)) return null;
        return Server(holder.Source) is { } server ? AgentPaths.ServerRefusal(server) : AgentPaths.NetworkMessage;
    }

    /// <summary>Checks a folder search, which goes into everything mounted below its root.</summary>
    internal static string? WalkRefusal(string path) => WalkRefusal(path, ParseMounts(File.ReadLines("/proc/self/mountinfo")));

    internal static string? WalkRefusal(string path, IReadOnlyList<Mount> mounts) => PlaceRefusal(path, mounts)
        ?? mounts.Where(mount => IsInside(mount.Folder, path)).Select(mount => PlaceRefusal(mount.Folder, mounts)).FirstOrDefault(refusal => refusal is not null);

    // The server in a mount source: server:/export, //server/share, user@server:/folder or a web address.
    private static string? Server(string source)
    {
        if (source.Contains("://", StringComparison.Ordinal)) return Uri.TryCreate(source, UriKind.Absolute, out var address) && address.Host.Length > 0 ? address.Host : null;
        if (source.StartsWith("//", StringComparison.Ordinal)) return source[2..].Split('/')[0] is { Length: > 0 } share ? share : null;
        var colon = source.StartsWith('[') || source.Contains("@[", StringComparison.Ordinal) ? source.IndexOf("]:", StringComparison.Ordinal) + 1 : source.IndexOf(':');
        if (colon <= 0 || colon == source.Length - 1 && !source.Contains('@')) return null;
        var host = source[..colon];
        return host[(host.LastIndexOf('@') + 1)..] is { Length: > 0 } name ? name : null;
    }

    /// <summary>Reads /proc/self/mountinfo: the mount folder is the fifth field, and the type and source
    /// follow a lone hyphen.</summary>
    internal static IReadOnlyList<Mount> ParseMounts(IEnumerable<string> lines)
    {
        var mounts = new List<Mount>();
        foreach (var line in lines)
        {
            var fields = line.Split(' ');
            var separator = Array.IndexOf(fields, "-", Math.Min(6, fields.Length));
            if (separator < 0 || separator + 2 >= fields.Length) throw new IOException("The mounted folders could not be read.");
            mounts.Add(new Mount(Unescape(fields[4]), fields[separator + 1], Unescape(fields[separator + 2])));
        }
        return mounts;
    }

    // Spaces, tabs, line breaks and backslashes are written as a backslash and three octal digits.
    private static string Unescape(string value)
    {
        if (!value.Contains('\\')) return value;
        var text = new StringBuilder();
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '\\' && index + 3 < value.Length && value.AsSpan(index + 1, 3).IndexOfAnyExceptInRange('0', '7') < 0)
            {
                text.Append((char)Convert.ToInt32(value.Substring(index + 1, 3), 8));
                index += 3;
            }
            else text.Append(value[index]);
        }
        return text.ToString();
    }

    private static bool IsInside(string path, string folder) =>
        folder == "/" || path == folder || path.StartsWith(folder + "/", StringComparison.Ordinal);
}
