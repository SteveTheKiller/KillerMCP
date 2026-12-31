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
            Path.Combine(home, ".codex", "config.toml.killervibes-recovery"),
            Path.Combine(home, ".copilot", "mcp-config.json"), Path.Combine(home, ".copilot", "mcp-config.json.killermcp-recovery"),
            // The Claude Desktop that Windows installs as a package keeps the same folder in its own place.
            Path.Combine(local, "Packages", "Claude_test", "LocalCache", "Roaming", "Claude", "claude_desktop_config.json"),
            Path.Combine(local, "Packages", "Claude_test", "LocalCache", "Roaming", "Claude", "Local Storage", "leveldb", "000003.log"),
            Path.Combine(local, "packages", "claude_test", "localcache", "roaming", "claude"),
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
            Path.Combine(Path.GetTempPath(), "repo", ".git", "HEAD"), Path.Combine(Path.GetTempPath(), "repo", "config"), Path.Combine(home, ".gradle", "init.gradle"),
            // Programs that the packaged Claude Desktop starts keep their temporary files here.
            Path.Combine(local, "Packages", "Claude_test", "LocalCache", "Local", "Temp", "x.txt"), Path.Combine(local, "Packages", "Other_test", "LocalCache", "Roaming", "Claude", "x.txt"), Path.Combine(home, ".copilot", "instructions.md") })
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
        ProjectSignIns();
        // A folder walk that would pass through a credential store is refused at its root, so listings such as
        // KillerBench's large files and duplicates never name or hash what is inside one.
        foreach (var root in new[] { roaming, Path.Combine(roaming, "Microsoft"), Path.Combine(home, ".config"),
            Path.Combine(home, ".claude"), Path.Combine(home, ".codex"), Path.Combine(home, ".gemini", "config"), Path.Combine(home, ".gemini", "antigravity"), Path.Combine(roaming, "Claude"), Path.Combine(roaming, "NuGet"), Path.Combine(roaming, "Code", "User") })
            if (AgentPaths.RecursiveReadRefusal(root) is null) throw new Exception("Folder walk through a credential store accepted: " + root);
        if (AgentPaths.RecursiveReadRefusal(Path.GetTempPath()) is not null) throw new Exception("Ordinary folder walk refused.");
        Console.WriteLine("PASS: MCP and Bench settings and credential store reads blocked, ordinary reads allowed.");
    }

    /// <summary>Package manager sign-ins that sit in a project folder instead of the home folder.</summary>
    private static void ProjectSignIns()
    {
        var project = Path.Combine(Path.GetTempPath(), "killermcp-project-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(project, "sub"));
        try
        {
            string Write(string name, string text, System.Text.Encoding? encoding = null)
            {
                var path = Path.Combine(project, name);
                File.WriteAllText(path, text, encoding ?? new System.Text.UTF8Encoding(false));
                return path;
            }
            void Refused(string path, string what)
            {
                if (AgentPaths.ReadRefusal(path) is null) throw new Exception("Credential read accepted: " + what);
                // A content search may walk the folder, so the rows that would quote the file are left out.
                if (!AgentPaths.IsProtectedLocation(path)) throw new Exception("Search results name " + what);
            }
            void Readable(string path, string what)
            {
                if (AgentPaths.ReadRefusal(path) is { } refusal) throw new Exception($"{what} was refused: {refusal}");
                if (AgentPaths.IsProtectedLocation(path)) throw new Exception("Search results leave out " + what);
            }

            // These hold a sign-in wherever they are, so the name is enough.
            foreach (var name in new[] { ".npmrc", ".pypirc", ".netrc", "_netrc", ".git-credentials", ".NPMRC", Path.Combine("sub", ".npmrc") })
                Refused(Write(name, "registry=https://registry.example.com/"), name);
            var encoded = System.Text.Json.JsonSerializer.SerializeToElement(KillerMCP.Services.Mcp.ToolRegistry.Call(
                System.Text.Json.JsonSerializer.SerializeToElement(new { name = "encode_file_base64_local", arguments = new { path = Path.Combine(project, "sub", ".npmrc") } }), new System.Text.Json.JsonSerializerOptions()));
            if (!encoded.GetProperty("isError").GetBoolean()) throw new Exception("A tool read a project's .npmrc.");
            foreach (var name in new[] { "npmrc", ".npmrc.md", "netrc.txt", ".gitattributes" }) Readable(Write(name, "notes"), name);

            // SSH's own names for private keys are enough, too. The public halves and lists of hosts are ordinary files.
            foreach (var name in new[] { "id_rsa", "id_dsa", "id_ecdsa", "id_ed25519", "id_ecdsa_sk", "id_ed25519_sk", "ID_RSA", Path.Combine("sub", "id_rsa") })
                Refused(Write(name, "notes"), name);
            foreach (var name in new[] { "id_rsa.pub", "id_ed25519.pub", "id_rsa_notes.md", "known_hosts" }) Readable(Write(name, "ssh-ed25519 AAAA fixture"), name);

            // Any other name is refused when a private key is in the file. A certificate or a public key is not one. The
            // fixtures are put together here, because a whole header would look like a real key to a secret scanner.
            string Block(string kind) => $"-----BEGIN {kind}-----\nZml4dHVyZQ==\n-----END {kind}-----\n";
            const string Private = "PRIVATE" + " KEY";
            foreach (var kind in new[] { Private, "RSA " + Private, "EC " + Private, "DSA " + Private, "ENCRYPTED " + Private, "OPENSSH " + Private, "PGP " + Private + " BLOCK" })
                Refused(Write("server.pem", Block(kind)), "a file with " + kind);
            foreach (var (name, text) in new[]
            {
                ("notes.txt", Block(Private)), ("deploy", Block(Private)), ("spaces.key", "\r\n \t" + Block(Private)),
                ("bag.pem", "Bag Attributes\n    friendlyName: fixture\nKey Attributes: <No Attributes>\n" + Block(Private)),
                ("chain.pem", string.Concat(Enumerable.Repeat(Block("CERTIFICATE"), 200)) + Block(Private)),
                ("account.json", "{ \"type\": \"service_account\", \"private_key\": \"" + Block(Private).Replace("\n", "\\n") + "\" }"),
                ("secret.yaml", "data:\n  key: |\n    " + Block("RSA " + Private).Replace("\n", "\n    ")),
                ("old.pem", "-----BEGIN RSA " + Private + "-----\nProc-Type: 4,ENCRYPTED\nDEK-Info: AES-128-CBC,00\n\nZml4\n"),
                ("fixture.ppk","PuTTY-User-Key-File-3: ssh-ed25519\nEncryption: none\n"),
            })
                Refused(Write(name, text), name);
            Refused(Write("windows.pem", Block(Private), System.Text.Encoding.Unicode), "a UTF-16 private key");
            Refused(Write("bom.pem", Block(Private), new System.Text.UTF8Encoding(true)), "a private key after a byte order mark");
            foreach (var (name, text) in new[]
            {
                ("cert.pem", Block("CERTIFICATE")), ("public.pem", Block("PUBLIC KEY")), ("empty.pem", ""),
                ("howto.md", "# Certificates\nA key file starts with `-----BEGIN " + Private + "-----`, and nobody else may read it.\n"),
                ("source.cs", "var header = \"-----BEGIN " + Private + "-----\";\n"),
            })
                Readable(Write(name, text), name);

            // These are mostly ordinary settings, so what is in them decides.
            foreach (var (name, text) in new[]
            {
                (".yarnrc.yml", "nodeLinker: node-modules\nnpmAuthToken: fixture\n"),
                (".yarnrc.yml", "npmScopes:\n  example:\n    npmAuthIdent: \"user:fixture\"\n"),
                (".yarnrc.yml", "httpProxy: \"http://user:fixture@proxy.example.com:8080\"\n"),
                ("NuGet.Config", "<configuration><packageSourceCredentials><example><add key=\"Username\" value=\"user\" /></example></packageSourceCredentials></configuration>"),
                ("nuget.config", "<configuration><apikeys><add key=\"https://example.com\" value=\"fixture\" /></apikeys></configuration>"),
                ("NuGet.Config", "<configuration><config><add key=\"http_proxy.password\" value=\"fixture\" /></config></configuration>"),
                ("NuGet.Config", "<configuration><packageSources><add key=\"a\" value=\"https://user:fixture@example.com/index.json\" /></packageSources></configuration>"),
            })
                Refused(Write(name, text), name + " with " + text);
            Refused(Write("NuGet.Config", "<configuration><apikeys /></configuration>", System.Text.Encoding.Unicode), "a UTF-16 NuGet.Config");
            Refused(Write(".yarnrc.yml", new string('#', 1_100_000)), "a .yarnrc.yml too large to check");
            if (OperatingSystem.IsWindows())
                using (new FileStream(Write(".yarnrc.yml", "nodeLinker: node-modules"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Refused(Path.Combine(project, ".yarnrc.yml"), "a .yarnrc.yml that can't be checked");
            Readable(Write(".yarnrc.yml", "nodeLinker: node-modules\nnpmRegistryServer: \"https://registry.example.com\"\nnpmAlwaysAuth: false\nyarnPath: .yarn/releases/yarn-4.0.0.cjs\n"), "a .yarnrc.yml without a sign-in");
            Readable(Write("NuGet.Config", "<configuration><packageSources><clear /><add key=\"nuget.org\" value=\"https://api.nuget.org/v3/index.json\" /></packageSources></configuration>"), "a NuGet.Config without a sign-in");
            if (AgentPaths.ReadRefusal(Path.Combine(project, "missing", "NuGet.Config")) is not null) throw new Exception("A NuGet.Config that doesn't exist was refused.");
        }
        finally { Directory.Delete(project, true); }
    }
}
