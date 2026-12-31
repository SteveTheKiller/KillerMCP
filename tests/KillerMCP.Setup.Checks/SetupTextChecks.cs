using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using KillerMCP.Setup;

/// <summary>
/// Letters of a path or an account name in setup's messages, those the configurator gives it and those it writes. The
/// console gets code page 850, which has no \u0141, because on a computer that uses UTF-8 anyway nothing would show.
/// </summary>
internal static class SetupTextChecks
{
    private const string Speak = "setup-text-speak", Complain = "setup-text-complain";

    /// <summary>Stands in for the configurator, which writes UTF-8, and for setup writing an error.</summary>
    public static bool Serve(string[] args)
    {
        if (args.Length != 2) return false;
        if (args[0] == Speak)
        {
            byte[] text = new UTF8Encoding(false).GetBytes("Warning: " + args[1]);
            using (var output = Console.OpenStandardOutput()) output.Write(text, 0, text.Length);
            using (var error = Console.OpenStandardError()) error.Write(text, 0, text.Length);
            return true;
        }
        if (args[0] != Complain) return false;
        SetupText.PrepareErrors();
        Console.Error.WriteLine("Warning: " + args[1]);
        return true;
    }

    public static void Run(string root)
    {
        string own = System.Reflection.Assembly.GetExecutingAssembly().Location;
        foreach (string name in new[] { "J\u00FCrgen", "\u0141ukasz" })
        {
            string folder = Path.Combine(root, name), program = Path.Combine(folder, "KillerMCP.Configure.exe");
            Directory.CreateDirectory(folder);
            File.Copy(own, program);

            var before = Console.OutputEncoding;
            try
            {
                Console.OutputEncoding = Encoding.GetEncoding(850);
                var (output, error) = Read(SetupText.Configurator(program, Speak + " \"" + program + "\"", folder));
                Equal("Warning: " + program, output);
                Equal("Warning: " + program, error);
            }
            finally { Console.OutputEncoding = before; }

            var setup = new ProcessStartInfo("cmd.exe", "/d /s /c \"chcp 850 >nul & \"" + program + "\" " + Complain + " \"" + program + "\"\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            Equal("Warning: " + program, Read(setup).Error);
        }
        Console.WriteLine("PASS setup's messages keep the letters of every path");
    }

    private static (string Output, string Error) Read(ProcessStartInfo start)
    {
        using (var process = Process.Start(start)!)
        {
            var error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (output.Trim(), error.Result.Trim());
        }
    }

    private static void Equal(string expected, string actual)
    {
        if (expected != actual) throw new InvalidOperationException("Expected " + Escaped(expected) + ", received " + Escaped(actual));
    }

    private static string Escaped(string text)
    {
        var result = new StringBuilder();
        foreach (char letter in text) result.Append(letter < 127 ? letter.ToString() : "\\u" + ((int)letter).ToString("X4"));
        return result.ToString();
    }
}
