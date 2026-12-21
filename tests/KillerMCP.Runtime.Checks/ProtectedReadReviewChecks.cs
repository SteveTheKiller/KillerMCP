using KillerMCP;

internal static class ProtectedReadReviewChecks
{
    public static void Run()
    {
        var method = typeof(AgentPaths).GetMethod("ReadRefusal");
        if (method is null) throw new Exception("No settings read boundary exists.");
        foreach (var folder in new[] { KillerBenchSettings.Folder, KillerBenchSettings.BenchFolder })
        foreach (var path in new[] { folder, Path.Combine(folder, "config.json"), Path.Combine(folder, "..", Path.GetFileName(folder), "config.json") })
            if (method.Invoke(null, new object[] { path }) is null) throw new Exception("Settings read accepted: " + path);
        if (method.Invoke(null, new object[] { Path.Combine(Path.GetTempPath(), "ordinary.txt") }) is not null)
            throw new Exception("Ordinary read refused.");
        // Well-known credential stores are never readable, with no setting to allow them.
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var path in new[]
        {
            Path.Combine(home, ".ssh", "id_ed25519"), Path.Combine(home, ".SSH"), Path.Combine(home, ".aws", "credentials"),
            Path.Combine(home, ".azure", "msal_token_cache.json"), Path.Combine(home, ".kube", "config"), Path.Combine(home, ".docker", "config.json"),
            Path.Combine(home, ".gnupg", "private-keys-v1.d"), Path.Combine(home, ".config", "gcloud", "credentials.db"), Path.Combine(home, ".config", "gh", "hosts.yml"),
            Path.Combine(home, ".git-credentials"), Path.Combine(home, "_netrc"), Path.Combine(home, ".npmrc"), Path.Combine(home, ".pypirc"),
            Path.Combine(home, ".claude", ".credentials.json"), Path.Combine(home, ".codex", "auth.json"), Path.Combine(home, ".gemini", "oauth_creds.json"),
            Path.Combine(roaming, "Microsoft", "Credentials", "x"), Path.Combine(local, "Microsoft", "Credentials", "x"), Path.Combine(roaming, "Microsoft", "Protect", "x"),
            Path.Combine(local, "Microsoft", "Vault", "x"), Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Login Data"),
            Path.Combine(local, "Microsoft", "Edge", "User Data", "Local State"), Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data", "x"),
            Path.Combine(roaming, "Mozilla", "Firefox", "Profiles", "a.default", "logins.json"), Path.Combine(roaming, "Opera Software", "Opera Stable", "Login Data"),
            Path.Combine(Path.GetTempPath(), "project", ".env"), Path.Combine(Path.GetTempPath(), "project", ".env.production"), Path.Combine(Path.GetTempPath(), "project", ".ENV.local"),
            // Agent and MCP client settings carry server tokens in their env blocks.
            Path.Combine(home, ".claude.json"), Path.Combine(roaming, "Claude", "claude_desktop_config.json"), Path.Combine(home, ".cursor", "mcp.json"),
            Path.Combine(home, ".codeium", "windsurf", "mcp_config.json"), Path.Combine(home, ".vault-token"),
            Path.Combine(home, ".terraform.d", "credentials.tfrc.json"), Path.Combine(roaming, "NuGet", "NuGet.Config"),
            // Backups and sibling client configs hold the same server tokens.
            Path.Combine(home, ".claude.json.backup"), Path.Combine(home, ".claude", "backups", ".claude.json.backup.1"),
            Path.Combine(home, ".codex", "config.toml"), Path.Combine(home, ".gemini", "settings.json"),
            Path.Combine(home, ".gemini", "config", "mcp_config.json"), Path.Combine(home, ".gemini", "antigravity", "mcp_config.json"),
            // Antigravity's desktop browser profile, session and account files, and the copies setup leaves behind.
            Path.Combine(roaming, "Antigravity", "Local Storage", "leveldb", "000003.log"), Path.Combine(home, ".gemini", "antigravity-unified-session"),
            Path.Combine(home, ".gemini", "google_accounts.json"), Path.Combine(home, ".gemini", ".oauth_creds.json.bak"),
            Path.Combine(Path.GetTempPath(), "project", ".agents", "mcp_config.json"), Path.Combine(Path.GetTempPath(), "project", "_agents", "mcp_config.json"),
            Path.Combine(Path.GetTempPath(), "project", "_agent", "mcp_config.json"), Path.Combine(home, ".gemini", "config", "mcp_config.json.killermcp-recovery"),
            Path.Combine(roaming, "Code", "User", "mcp.json"), Path.Combine(roaming, "Code - Insiders", "User", "mcp.json"),
            // Claude Desktop keeps a browser profile, like the browser User Data folders.
            Path.Combine(roaming, "Claude", "Local Storage", "leveldb", "000003.log"),
            // Shell history, mail, FTP and sync clients, package registries and repository remotes.
            Path.Combine(roaming, "Microsoft", "Windows", "PowerShell", "PSReadLine", "ConsoleHost_history.txt"),
            Path.Combine(roaming, "Thunderbird", "Profiles", "x.default", "logins.json"), Path.Combine(local, "Thunderbird", "Profiles", "x"),
            Path.Combine(roaming, "FileZilla", "sitemanager.xml"), Path.Combine(roaming, "FileZilla", "recentservers.xml"), Path.Combine(roaming, "WinSCP.ini"),
            Path.Combine(home, ".config", "rclone", "rclone.conf"), Path.Combine(roaming, "rclone", "rclone.conf"),
            Path.Combine(home, ".cargo", "credentials.toml"), Path.Combine(home, ".cargo", "credentials"), Path.Combine(home, ".gradle", "gradle.properties"),
            Path.Combine(home, ".m2", "settings.xml"), Path.Combine(home, ".m2", "settings-security.xml"),
            Path.Combine(Path.GetTempPath(), "repo", ".git", "config"), Path.Combine(Path.GetTempPath(), "repo", ".GIT", "CONFIG"),
            Path.Combine(Path.GetTempPath(), "repo", ".git", "config.worktree"), Path.Combine(Path.GetTempPath(), "repo", ".git", "modules", "engine", "config"),
            // Command-line tools keep their Windows sign-ins in the roaming folder.
            Path.Combine(roaming, "gcloud", "application_default_credentials.json"), Path.Combine(roaming, "gcloud", "credentials.db"),
            Path.Combine(roaming, "GitHub CLI", "hosts.yml"), Path.Combine(roaming, "postgresql", "pgpass.conf"), Path.Combine(roaming, "postgresql", "psql_history"),
            Path.Combine(roaming, "terraform.rc"), Path.Combine(roaming, "terraform.d", "credentials.tfrc.json"), Path.Combine(home, ".terraformrc"),
            Path.Combine(roaming, "Microsoft", "UserSecrets", "app", "secrets.json"), Path.Combine(home, ".microsoft", "usersecrets", "app", "secrets.json"),
            Path.Combine(home, ".gem", "credentials"), Path.Combine(home, ".yarnrc.yml"),
            // Shells and database tools keep the same history and sign-in files on every system.
            Path.Combine(home, ".bash_history"), Path.Combine(home, ".zsh_history"), Path.Combine(home, ".python_history"), Path.Combine(home, ".node_repl_history"),
            Path.Combine(home, ".psql_history"), Path.Combine(home, ".mysql_history"), Path.Combine(home, ".pgpass"), Path.Combine(home, ".my.cnf"),
            Path.Combine(home, ".config", "git", "credentials"),
            // The family's own private stores: notes vaults and calendars.
            Path.Combine(roaming, "KillerNotes", "x.db"), Path.Combine(local, "KillerNotes", "x"), Path.Combine(roaming, "Killendar", "x"), Path.Combine(local, "Killendar", "x"),
        })
            if (method.Invoke(null, new object[] { path }) is null) throw new Exception("Credential read accepted: " + path);
        foreach (var path in new[] { Path.Combine(Path.GetTempPath(), "project", ".env.example"), Path.Combine(Path.GetTempPath(), "project", "notes.env.txt"), Path.Combine(home, ".sshrc-notes.txt"), Path.Combine(home, "Documents", "aws.txt"),
            Path.Combine(home, ".claude", "CLAUDE.md"), Path.Combine(home, ".codex", "AGENTS.md"), Path.Combine(home, ".gemini", "config", "plugins", "example", "rules", "AGENTS.md"), Path.Combine(roaming, "Code", "User", "settings.json"), Path.Combine(home, "Documents", ".claude.json.backup"),
            Path.Combine(Path.GetTempPath(), "repo", ".git", "HEAD"), Path.Combine(Path.GetTempPath(), "repo", "config"), Path.Combine(home, ".gradle", "init.gradle") })
            if (method.Invoke(null, new object[] { path }) is not null) throw new Exception("Ordinary read refused as a credential: " + path);
        if (!AgentPaths.IsCredentialLocation(Path.Combine(home, ".ssh", "known_hosts")) || AgentPaths.IsCredentialLocation(Path.Combine(home, "Documents", "x.txt")))
            throw new Exception("Search result filter does not match the credential list.");
        // The same store spelled with the extended-length prefix is still the same store.
        if (OperatingSystem.IsWindows())
            foreach (var spelled in new[] { @"\\?\" + Path.Combine(home, ".ssh", "known_hosts"), @"\\?\" + Path.Combine(roaming, "Claude", "x.json") })
                if (!AgentPaths.IsCredentialLocation(spelled)) throw new Exception("Search result filter missed an extended-length path: " + spelled);
        // A junction that leads into a store names the store, so a listing row for it is dropped.
        if (OperatingSystem.IsWindows() && Directory.Exists(Path.Combine(roaming, "Claude")))
        {
            var scratch = Path.Combine(Path.GetTempPath(), "killermcp-junction-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            var link = Path.Combine(scratch, "innocent");
            try
            {
                var mklink = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                foreach (var argument in new[] { "/c", "mklink", "/J", link, Path.Combine(roaming, "Claude") }) mklink.ArgumentList.Add(argument);
                using (var process = System.Diagnostics.Process.Start(mklink)!) process.WaitForExit();
                if (!Directory.Exists(link)) throw new Exception("The junction fixture was not created.");
                var check = typeof(AgentPaths).GetMethod("IsProtectedLocation", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!;
                if (!(bool)check.Invoke(null, [link])!) throw new Exception("Listing filter missed a junction into a credential store: " + link);
            }
            finally
            {
                if (Directory.Exists(link)) Directory.Delete(link);
                Directory.Delete(scratch, true);
            }
        }
        // A folder walk that would pass through a credential store is refused at its root, so listings such as
        // KillerBench's large files and duplicates never name or hash what is inside one.
        foreach (var root in new[] { roaming, Path.Combine(roaming, "Microsoft"), Path.Combine(home, ".config"),
            Path.Combine(home, ".claude"), Path.Combine(home, ".codex"), Path.Combine(home, ".gemini", "config"), Path.Combine(home, ".gemini", "antigravity"), Path.Combine(roaming, "Claude"), Path.Combine(roaming, "NuGet"), Path.Combine(roaming, "Code", "User") })
            if (AgentPaths.RecursiveReadRefusal(root) is null) throw new Exception("Folder walk through a credential store accepted: " + root);
        if (AgentPaths.RecursiveReadRefusal(Path.GetTempPath()) is not null) throw new Exception("Ordinary folder walk refused.");
        Console.WriteLine("PASS: MCP and Bench settings and credential store reads blocked, ordinary reads allowed.");
    }
}
