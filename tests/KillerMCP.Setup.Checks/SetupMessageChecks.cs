using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using KillerMCP.Setup;

// What setup has to tell the user reaches them, whichever window came first and whatever failed. No window opens
// here; the windows themselves are checked on the lab machine.
internal static class SetupMessageChecks
{
    public static bool Run()
    {
        var failures = new List<string>();
        foreach (var (name, check) in new (string, Action)[]
        {
            ("setup can show a second window after the first one closed", SecondWindow),
            ("every setup window shares one application", OneApplication),
            ("a failed last step still names the clients that were left", KeepsClients),
            ("a failed last step without client warnings is reported unchanged", NoClients),
        })
        {
            try { check(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures.Add("FAIL " + name + ": " + exception.Message); }
        }
        foreach (string failure in failures) Console.Error.WriteLine(failure);
        return failures.Count == 0;
    }

    // WPF allows one Application per process, even after it was shut down.
    private static void SecondWindow()
    {
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application first = SetupApplication.Current();
                Require(ReferenceEquals(first, SetupApplication.Current()), "the second window got another application");
                Require(first.ShutdownMode == ShutdownMode.OnExplicitShutdown, "closing the first window would end the application");
            }
            catch (Exception exception) { problem = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (problem != null) throw problem;
    }

    private static void OneApplication()
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerMCP.slnx"))) root = Path.GetDirectoryName(root.TrimEnd('\\')) ?? throw new InvalidOperationException("the repository was not found");
        string[] found = Directory.GetFiles(Path.Combine(root, "installer"), "*.cs")
            .Where(file => Path.GetFileName(file) != "SetupApplication.cs" && Regex.IsMatch(File.ReadAllText(file), @"new (System\.Windows\.)?Application\b|\.Shutdown\("))
            .Select(Path.GetFileName).ToArray();
        Require(found.Length == 0, "started or shut down by " + string.Join(", ", found));
    }

    private static void KeepsClients()
    {
        foreach (Exception cause in new Exception[] { new InvalidOperationException("busy"), new UnauthorizedAccessException("denied"), new IOException("unreadable") })
        {
            try { ClientWarnings.KeepThrough(() => throw cause, new[] { "Warning: Cursor still lists KillerMCP." }); }
            catch (Exception exception)
            {
                Require(exception.Message.Contains("Cursor still lists KillerMCP.") && exception.Message.Contains(cause.Message), cause.GetType().Name + " lost the client or the cause: " + exception.Message);
                Require(ReferenceEquals(exception.InnerException, cause), "the cause was lost, so setup would return the wrong exit code");
                continue;
            }
            throw new InvalidOperationException("the failure was hidden");
        }
    }

    private static void NoClients()
    {
        var cause = new UnauthorizedAccessException("denied");
        try { ClientWarnings.KeepThrough(() => throw cause, Array.Empty<string>()); }
        catch (UnauthorizedAccessException exception) when (ReferenceEquals(exception, cause)) { return; }
        throw new InvalidOperationException("the failure was changed");
    }

    private static void Require(bool condition, string problem)
    {
        if (!condition) throw new InvalidOperationException(problem);
    }
}
