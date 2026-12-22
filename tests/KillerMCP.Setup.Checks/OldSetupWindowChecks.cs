using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using KillerMCP.Setup;

// Setup 2.0.0 deletes the installed setup file when its window closes, so a newer setup refuses to install while one
// is open. The programs running on the computer are plain data here, so nothing is started; real windows are checked
// on the lab machine.
internal static class OldSetupWindowChecks
{
    private const int Own = 100;
    private const string Copy = "\"C:\\Users\\Someone\\AppData\\Local\\Programs\\KillerMCP-Setup.exe\"";

    public static bool Run()
    {
        var failures = new List<string>();
        foreach (var (name, check) in new (string, Action)[]
        {
            ("an open 2.0.0 setup window stops the install as busy and says what to close", Refused),
            ("an old uninstall window, a downloaded copy and an unreadable command line are refused too", RefusedToo),
            ("setup never mistakes itself, its own copies or another program for the old window", Allowed),
            ("an old setup without a window does not stop the install", Unattended),
            ("a window that closes in time does not stop the install", ClosedInTime),
            ("the running programs are read from this computer", ReadsThisComputer),
        })
        {
            try { check(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures.Add("FAIL " + name + ": " + exception.Message); }
        }
        foreach (string failure in failures) Console.Error.WriteLine(failure);
        return failures.Count == 0;
    }

    private static void Refused()
    {
        Win32Exception refusal = Refusal(Setup("2.0.0.0", Copy)) ?? throw new InvalidOperationException("the install was allowed");
        Require(refusal.NativeErrorCode == 1618, "the exit code would be " + refusal.NativeErrorCode);
        Require(refusal.Message == "An older KillerMCP Setup window is still open. Close that window and try again.", "the message was " + refusal.Message);
    }

    private static void RefusedToo()
    {
        Require(Refusal(Setup("2.0.0.0", Copy + " /uninstall")) != null, "an open uninstall window was allowed");
        Require(Refusal(Setup("0.9.8.0", "\"C:\\Users\\Someone\\Downloads\\KillerMCP-Setup (1).exe\" ")) != null, "a downloaded older setup was allowed");
        Require(Refusal(Setup("2.0.0.0", Copy + " /detached")) != null, "a setup that left an agent client was allowed");
        Require(Refusal(Setup("2.0.0.0", null)) != null, "a setup whose command line cannot be read was allowed");
    }

    private static void Allowed()
    {
        Require(Refusal() == null, "an empty computer was refused");
        Require(Refusal(Setup("2.0.0.0", Copy, Own)) == null, "setup refused because of itself");
        Require(Refusal(Setup("2.0.1.0", Copy), Setup("2.0.1.0", Copy + " /detached"), Setup("2.0.2.0", Copy)) == null, "2.0.1 or later was refused");
        Require(Refusal(Setup("2.0.0.0", "KillerMCP.exe", product: "KillerMCP"), Setup("1.0.0.0", "other.exe", product: "Another program")) == null, "another program was taken for setup");
    }

    // The update check at sign-in and unattended runs of an older setup end by themselves and leave nothing to close.
    private static void Unattended()
    {
        foreach (string option in new[] { " /check-update", " /silent /uninstall", " /SILENT", " /silent /notify /wait-for 12" })
            Require(Refusal(Setup("2.0.0.0", Copy + option)) == null, "refused because of" + option);
    }

    private static void ClosedInTime()
    {
        int reads = 0;
        OldSetupWindow.Refuse(() => ++reads < 3 ? new[] { Setup("2.0.0.0", Copy) } : Array.Empty<RunningSetup>(), Own, wait: 10000);
        Require(reads == 3, "setup looked " + reads + " times");
    }

    private static void ReadsThisComputer()
    {
        using (var own = System.Diagnostics.Process.GetCurrentProcess())
        {
            RunningSetup[] found = OldSetupWindow.Running(own.ProcessName).Where(item => item.Id == own.Id).ToArray();
            Require(found.Length == 1, "this program was found " + found.Length + " times");
            Require(found[0].Product == "KillerMCP.Setup.Checks", "its product was read as " + found[0].Product);
            Require(found[0].CommandLine?.Contains("KillerMCP.Setup.Checks") == true, "its command line was read as " + found[0].CommandLine);
        }
    }

    private static RunningSetup Setup(string version, string? commandLine, int id = 200, string product = "KillerMCP-Setup") =>
        new RunningSetup(id, product, Version.Parse(version), () => commandLine);

    private static Win32Exception? Refusal(params RunningSetup[] running)
    {
        try { OldSetupWindow.Refuse(() => running, Own, wait: 0); return null; }
        catch (Win32Exception exception) { return exception; }
    }

    private static void Require(bool condition, string problem)
    {
        if (!condition) throw new InvalidOperationException(problem);
    }
}
