using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace KillerMCP.Setup
{
    /// <summary>The Start menu entry that opens the list of AI apps. It has one name in every language, because the notifier's text
    /// names it and setup has to find it again.</summary>
    internal static class StartMenuEntry
    {
        private const string FileName = "Connect AI apps.lnk";

        /// <summary>Makes the entry, or makes it anew. One that starts something else is left alone.</summary>
        internal static void Create(string menu, string destination)
        {
            string path = Path.Combine(menu, FileName), program = Path.Combine(destination, "KillerMCP.Notify.exe");
            if (File.Exists(path) && !StartsFrom(path, destination)) return;
            Directory.CreateDirectory(menu);
            WithShortcut(path, (type, shortcut) =>
            {
                Set(type, shortcut, "TargetPath", program);
                Set(type, shortcut, "Arguments", "--connect-ai-apps");
                Set(type, shortcut, "WorkingDirectory", destination);
                Set(type, shortcut, "IconLocation", program + ",0");
                Set(type, shortcut, "Description", "KillerMCP");
                type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                return true;
            });
        }

        internal static void Remove(string menu, string destination)
        {
            string path = Path.Combine(menu, FileName);
            if (File.Exists(path) && StartsFrom(path, destination)) File.Delete(path);
        }

        internal static string? Target(string path) => WithShortcut(path, (type, shortcut) => Get(type, shortcut, "TargetPath"));
        internal static string? Arguments(string path) => WithShortcut(path, (type, shortcut) => Get(type, shortcut, "Arguments"));

        private static bool StartsFrom(string path, string destination) =>
            string.Equals(Path.GetDirectoryName(Target(path) ?? string.Empty), destination, StringComparison.OrdinalIgnoreCase);

        private static string? Get(Type type, object shortcut, string name) => type.InvokeMember(name, BindingFlags.GetProperty, null, shortcut, null) as string;
        private static void Set(Type type, object shortcut, string name, string value) => type.InvokeMember(name, BindingFlags.SetProperty, null, shortcut, new object[] { value });

        private static T WithShortcut<T>(string path, Func<Type, object, T> use)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell", true)!;
            object shell = Activator.CreateInstance(shellType)!;
            object? shortcut = null;
            try
            {
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path })!;
                return use(shortcut.GetType(), shortcut);
            }
            finally
            {
                if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
