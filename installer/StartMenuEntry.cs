using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace KillerMCP.Setup
{
    /// <summary>The Start menu entry that opens the list of AI apps. It has one name in every language, because the notifier's text
    /// names it and setup has to find it again.</summary>
    internal static class StartMenuEntry
    {
        private const string FileName = Name + ".lnk";
        private const int LongestPath = 260, LongestArguments = 1024;   // what Windows itself reads from a shortcut

        internal const string Name = "Connect AI apps";

        /// <summary>The last try to make it failed, which setup's last page says.</summary>
        internal static bool Failed { get; private set; }

        /// <summary>Makes the entry, or makes it anew. One that starts something else is left alone.</summary>
        internal static void Create(string menu, string destination)
        {
            Failed = true;
            Make(menu, destination);
            Failed = false;
        }

        private static void Make(string menu, string destination)
        {
            string path = Path.Combine(menu, FileName), program = Path.Combine(destination, "KillerMCP.Notify.exe");
            if (File.Exists(path) && !StartsFrom(path, destination)) return;
            Directory.CreateDirectory(menu);
            WithShortcut(shortcut =>
            {
                shortcut.SetPath(program);
                shortcut.SetArguments("--connect-ai-apps");
                shortcut.SetWorkingDirectory(destination);
                shortcut.SetIconLocation(program, 0);
                shortcut.SetDescription("KillerMCP");
                ((IPersistFile)shortcut).Save(path, true);
                return true;
            });
        }

        internal static void Remove(string menu, string destination)
        {
            string path = Path.Combine(menu, FileName);
            if (File.Exists(path) && StartsFrom(path, destination)) File.Delete(path);
        }

        internal static string Target(string path) => Read(path, LongestPath, (shortcut, text) => shortcut.GetPath(text, text.Capacity, IntPtr.Zero, 0));
        internal static string Arguments(string path) => Read(path, LongestArguments, (shortcut, text) => shortcut.GetArguments(text, text.Capacity));

        private static bool StartsFrom(string path, string destination) => Target(path) is { Length: > 0 } target
            && string.Equals(Path.GetDirectoryName(target), destination, StringComparison.OrdinalIgnoreCase);

        private static string Read(string path, int longest, Action<IShellLinkW, StringBuilder> read) => WithShortcut(shortcut =>
        {
            ((IPersistFile)shortcut).Load(path, 0);
            var text = new StringBuilder(longest);
            read(shortcut, text);
            return text.ToString();
        });

        private static T WithShortcut<T>(Func<IShellLinkW, T> use)
        {
            object shortcut = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"), true)!)!;
            try { return use((IShellLinkW)shortcut); }
            finally { Marshal.FinalReleaseComObject(shortcut); }
        }

        // Windows' own shortcut interface keeps every letter. WScript.Shell turns the ones outside the PC's code page into others,
        // and then the folder of an account with such a letter doesn't exist. The order is Windows', so unused calls stay in.
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int length, IntPtr found, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int length);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int length);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int length);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int length, out int icon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
    }
}
