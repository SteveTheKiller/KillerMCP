using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KillerMCP;

/// <summary>
/// An output folder held open while a finished output is moved into it. The handle refuses to let
/// the folder be moved or deleted, Windows refuses to rename any folder above it while it is open,
/// and the move names the folder by the handle instead of by path. A junction swapped in after the
/// destination check therefore cannot redirect the output.
/// </summary>
internal sealed class PinnedFolder : IDisposable
{
    private readonly SafeFileHandle? handle;

    private PinnedFolder(SafeFileHandle? handle, string finalPath)
    {
        this.handle = handle;
        FinalPath = finalPath;
    }

    /// <summary>The real location of the held folder, after junctions, links and short names.</summary>
    public string FinalPath { get; }

    public static PinnedFolder Open(string folder)
    {
        if (!OperatingSystem.IsWindows()) return new PinnedFolder(null, AgentPaths.Resolve(folder));
        // Sharing read and write but not delete keeps the folder itself from being moved or removed.
        var handle = CreateFile(folder, ListDirectory | AddFile | AddSubdirectory | Traverse | ReadAttributes | Synchronize,
            ShareRead | ShareWrite, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw Failure(error, "Could not open the output folder.");
        }
        try
        {
            return new PinnedFolder(handle, AgentPaths.FinalPath(handle, folder));
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>Moves a file or folder into the held folder under a new name. An existing entry
    /// with that name is kept and an IOException is thrown.</summary>
    public void MoveInto(string source, string name)
    {
        if (name.Length == 0 || name.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0 || name is "." or "..")
            throw new ArgumentException("The output name must be a single file or folder name.", nameof(name));
        if (handle is null)
        {
            var target = Path.Combine(FinalPath, name);
            if (Directory.Exists(source)) Directory.Move(source, target); else File.Move(source, target, false);
            return;
        }
        // The source is opened as itself, never through a link it might be.
        using var item = CreateFile(source, Delete | ReadAttributes | Synchronize, ShareRead | ShareWrite, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (item.IsInvalid) throw Failure(Marshal.GetLastWin32Error(), "Could not open the finished output.");
        // FILE_RENAME_INFORMATION: ReplaceIfExists, then RootDirectory and FileNameLength, then the name.
        // The Win32 SetFileInformationByHandle refuses a root handle, so the native call is used.
        var bytes = Encoding.Unicode.GetBytes(name);
        var nameOffset = IntPtr.Size * 2 + 4;
        var size = nameOffset + bytes.Length + 2;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            for (var i = 0; i < size; i++) Marshal.WriteByte(buffer, i, 0);
            Marshal.WriteIntPtr(buffer, IntPtr.Size, handle.DangerousGetHandle());
            Marshal.WriteInt32(buffer, IntPtr.Size * 2, bytes.Length);
            Marshal.Copy(bytes, 0, buffer + nameOffset, bytes.Length);
            var status = NtSetInformationFile(item, out _, buffer, (uint)size, FileRenameInformation);
            if (status != 0) throw Failure(RtlNtStatusToDosError(status), "Could not move the finished output into place.");
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose() => handle?.Dispose();

    // Callers turn an IOException into "Output already exists" when the destination is there, and
    // access problems stay access problems.
    private static Exception Failure(int error, string message) => error switch
    {
        5 => new UnauthorizedAccessException(message),
        2 or 3 => new DirectoryNotFoundException(message),
        80 or 183 => new IOException(message + " The destination already exists.", unchecked((int)0x80070000 | error)),
        _ => new IOException(message, unchecked((int)0x80070000 | error)),
    };

    private const uint ListDirectory = 0x1, AddFile = 0x2, AddSubdirectory = 0x4, Traverse = 0x20, ReadAttributes = 0x80, Delete = 0x10000, Synchronize = 0x100000;
    private const uint ShareRead = 1, ShareWrite = 2, OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const int FileRenameInformation = 10;

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock { public IntPtr Status; public IntPtr Information; }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("ntdll.dll")]
    private static extern int NtSetInformationFile(SafeFileHandle handle, out IoStatusBlock status, IntPtr information, uint length, int informationClass);

    [DllImport("ntdll.dll")]
    private static extern int RtlNtStatusToDosError(int status);
}
