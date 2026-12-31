using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace KillerMCP.Setup
{
    /// <summary>The text setup reads from the configurator and writes for whoever started it.</summary>
    internal static class SetupText
    {
        internal static ProcessStartInfo Configurator(string configurator, string arguments, string folder) => new ProcessStartInfo(configurator)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // The configurator writes UTF-8. Without this, .NET Framework reads it in the computer's own code page.
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = folder,
            Arguments = arguments,
        };

        /// <summary>
        /// Makes setup's errors UTF-8 for the program that reads them. Setup has no console of its own, so the console's
        /// encoding can't be set.
        /// </summary>
        internal static void PrepareErrors()
        {
            if (Console.IsErrorRedirected) Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
        }
    }
}
