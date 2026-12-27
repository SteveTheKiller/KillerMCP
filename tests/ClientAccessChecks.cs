using System;
using System.Collections.Generic;
using KillerMCP.Setup;

// Setup and the configurator share one rule for who may change agent client settings, so both programs check it here,
// each on its own .NET. An administrator is let through in one case only: Windows' permission prompt is off, Windows
// no longer splits the account's token, and the process runs as the user signed in to the session.
internal static class ClientAccessChecks
{
    private const int Whole = 1, Elevated = 2, Limited = 3;

    public static void Run()
    {
        var problems = new List<string>();
        void Expect(string name, ClientAccess expected, bool system = false, bool administrator = true, int token = Whole, bool signedIn = true, int? lua = 0)
        {
            ClientAccess actual = ClientAccessRule.Decide(system, administrator, token, signedIn, lua);
            if (actual != expected) problems.Add(name + ": expected " + expected + ", received " + actual);
        }

        Expect("not elevated, prompt on", ClientAccess.Allowed, administrator: false, token: Limited, lua: 1);
        Expect("standard account, prompt on", ClientAccess.Allowed, administrator: false, lua: 1);
        Expect("standard account, prompt off", ClientAccess.Allowed, administrator: false);
        Expect("prompt off, own account", ClientAccess.Allowed);

        Expect("prompt on, Run as administrator", ClientAccess.RunAsAdministrator, token: Elevated, lua: 1);
        Expect("prompt on, another administrator's password", ClientAccess.RunAsAdministrator, token: Elevated, signedIn: false, lua: 1);
        Expect("prompt switched off but not restarted, Run as administrator", ClientAccess.RunAsAdministrator, token: Elevated);
        Expect("prompt off, another account", ClientAccess.OtherAccount, signedIn: false);
        Expect("prompt on, another account that is always an administrator", ClientAccess.OtherAccount, signedIn: false, lua: 1);
        Expect("prompt on, own account that is always an administrator", ClientAccess.AlwaysAdministrator, lua: 1);
        Expect("prompt setting missing", ClientAccess.AlwaysAdministrator, lua: null);
        Expect("prompt setting with an unknown value", ClientAccess.AlwaysAdministrator, lua: 2);
        Expect("token type unknown", ClientAccess.AlwaysAdministrator, token: 0);
        Expect("limited token that is still an administrator", ClientAccess.AlwaysAdministrator, token: Limited);
        foreach (bool administrator in new[] { true, false })
            Expect("SYSTEM", ClientAccess.OtherAccount, system: true, administrator: administrator);

        if (problems.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, problems));
        Console.WriteLine("PASS only the signed-in user's own account gets past the administrator check, and only with the Windows prompt off (16 cases)");
#if NET
        if (!OperatingSystem.IsWindows()) return;
#endif
        Live();
    }

    // What the rule reads from this PC. A build server may run without anybody signed in, so the account is checked
    // only in a person's own session.
#if NET
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
    private static void Live()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        int token = ClientAccessRule.TokenType(identity);
        if (token < Whole || token > Limited) throw new InvalidOperationException("Windows reported no token type: " + token);
        ClientAccess here = ClientAccessRule.Read();
        bool administrator = new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        if (!administrator && here != ClientAccess.Allowed) throw new InvalidOperationException("A run without administrator rights was refused: " + here);
        if (Environment.GetEnvironmentVariable("CI") == "true" || System.Diagnostics.Process.GetCurrentProcess().SessionId == 0) return;
        if (!ClientAccessRule.IsSignedInUser(identity)) throw new InvalidOperationException("The signed-in user was not recognized.");
        using var nobody = System.Security.Principal.WindowsIdentity.GetAnonymous();
        if (ClientAccessRule.IsSignedInUser(nobody)) throw new InvalidOperationException("Another account was taken for the signed-in user.");
        Console.WriteLine("PASS the signed-in user and the token type are read from Windows");
    }
}
