using System.Text.Json;
using KillerMCP;
using KillerMCP.Features.Tools;
using KillerMCP.Services.Mcp;

// The path rules, state folders and file tools on Linux. Everything runs in a home folder of its own,
// which starts without any of the folders a desktop creates.
internal static class LinuxReviewChecks
{
    public static void Run()
    {
        if (!OperatingSystem.IsLinux()) { Console.WriteLine("SKIP: the Linux checks run on Linux."); return; }
        var root = Path.Combine(Path.GetTempPath(), "killermcp-linux-" + Guid.NewGuid().ToString("N"));
        var home = Path.Combine(root, "home");
        var temp = Path.Combine(root, "tmp");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(temp);
        foreach (string name in Environment.GetEnvironmentVariables().Keys)
            if (name.StartsWith("XDG_", StringComparison.Ordinal)) Environment.SetEnvironmentVariable(name, null);
        Environment.SetEnvironmentVariable("HOME", home);
        Environment.SetEnvironmentVariable("TMPDIR", temp);
        var failures = new List<string>();
        try
        {
            foreach (var (name, check) in new (string, Action<string, string, List<string>>)[]
            {
                ("state folders", StateFolders), ("new account writes", NewAccountWrites), ("variable names", VariableNames), ("app packages", AppPackages),("reads", Reads), ("links", Links), ("mounts", Mounts), ("writes", Writes),
                ("standard folders", StandardFolders), ("file tools", FileTools), ("published folders", PublishedFolders), ("private folders", PrivateFolders), ("update notice", UpdateNotice), ("signing", Signing), ("appointments", Appointments),
            })
                try { check(home, temp, failures); }
                catch (Exception exception) { failures.Add("The " + name + " check ended with " + exception.GetType().Name + ": " + exception.Message); }
        }
        finally { Directory.Delete(root, true); }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: Linux state folders, credential and device reads, links, network mounts, write folders, file tools and private folders.");
    }

    private static void StateFolders(string home, string temp, List<string> failures)
    {
        foreach (var (folder, expected) in new[] { (KillerBenchSettings.Folder, "KillerMCP"), (KillerBenchSettings.BenchFolder, "KillerBench") })
            if (folder != Path.Combine(home, ".local", "share", expected)) failures.Add("A new account keeps settings in " + folder);
    }

    // The guard on installed programs is for the account's own data folder, which a new account does not have
    // yet. It is not for a folder of the same name wherever the agent client was started.
    private static void NewAccountWrites(string home, string temp, List<string> failures)
    {
        if (Directory.Exists(home + "/.local/share")) failures.Add("The new account already has a data folder.");
        Directory.CreateDirectory(home + "/Downloads");
        var previous = Environment.CurrentDirectory;
        Environment.CurrentDirectory = home + "/Downloads";
        try { if (AgentPaths.WriteRefusal(home + "/Downloads/Programs/out.pdf") is { } refusal) failures.Add("Write refused Programs in Downloads: " + refusal); }
        finally { Environment.CurrentDirectory = previous; }
    }

    // Linux variable names are case-sensitive, and many accounts set a proxy under both spellings.
    private static void VariableNames(string home, string temp, List<string> failures)
    {
        var before = (Environment.GetEnvironmentVariable("http_proxy"), Environment.GetEnvironmentVariable("HTTP_PROXY"));
        Environment.SetEnvironmentVariable("http_proxy", "http://127.0.0.1:9");
        Environment.SetEnvironmentVariable("HTTP_PROXY", "http://127.0.0.1:9");
        try { AppDiscovery.DiscoverAll(); }
        finally
        {
            Environment.SetEnvironmentVariable("http_proxy", before.Item1);
            Environment.SetEnvironmentVariable("HTTP_PROXY", before.Item2);
        }
    }

    // Each Killer app's package installs the app in a folder of its own name under /opt.
    private static void AppPackages(string home, string temp, List<string> failures)
    {
        var packages = temp + "/opt";
        var environment = new Dictionary<string, string?>();
        if (AppDiscovery.Discover("killerscan", environment, packages) is { } missing) failures.Add("KillerScan was found before it was installed: " + missing);
        foreach (var name in new[] { "KillerScan", "KillerPDF", "KillerNotes" })
        {
            Directory.CreateDirectory(packages + "/" + name);
            File.WriteAllText(packages + "/" + name + "/" + name, "x");
        }
        if (AppDiscovery.Discover("killerscan", environment, packages) != packages + "/KillerScan/KillerScan") failures.Add("The KillerScan package was not found.");
        if (AppDiscovery.Discover("killerpdf", environment, packages) != packages + "/KillerPDF/KillerPDF") failures.Add("The KillerPDF package was not found.");
        if (AppDiscovery.Discover("killernotes", environment, packages) != packages + "/KillerNotes/KillerNotes") failures.Add("The KillerNotes package was not found.");
        // KillerShot 2.0.0 for Linux has no commands and answers --help by opening its window. From 2.0.1 the
        // package also has KillerShot.Cli, a link to the app, so only a KillerShot with commands is started.
        var shot = packages + "/KillerShot/KillerShot";
        Directory.CreateDirectory(packages + "/KillerShot");
        File.WriteAllText(shot, "x");
        if (AppDiscovery.Discover("killershot", environment, packages) is not null) failures.Add("KillerShot 2.0.0 would be started to ask for commands it does not have.");
        File.CreateSymbolicLink(shot + ".Cli", "KillerShot");
        if (AppDiscovery.Discover("killershot", environment, packages) != shot + ".Cli") failures.Add("The KillerShot package with a command line was not found.");
        environment["KILLERSHOT_CLI"] = shot;
        if (AppDiscovery.Discover("killershot", environment, packages) != shot) failures.Add("KillerShot was not used where its variable named it.");
        // KillerShell and KillerBench are Windows apps. A program under either name here is something else.
        foreach (var name in new[] { "KillerShell", "KillerBench" })
        {
            var file = packages + "/" + name + "/" + name;
            Directory.CreateDirectory(packages + "/" + name);
            File.WriteAllText(file, "x");
            if (AppDiscovery.Discover(name, environment, packages) is not null) failures.Add(name + " was looked for on Linux.");
            environment[name.ToUpperInvariant() + "_CLI"] = file;
            if (AppDiscovery.Discover(name, environment, packages) is not null) failures.Add(name + " was used on Linux where its variable named it.");
        }
        environment["KILLERSCAN_CLI"] = "/nonexistent/KillerScan";
        if (AppDiscovery.Discover("killerscan", environment, packages) is { } overridden) failures.Add("The package replaced KILLERSCAN_CLI: " + overridden);
    }

    private static void Reads(string home, string temp, List<string> failures)
    {
        foreach (var path in new[]
        {
            "/proc/self/environ", "/proc/1/cmdline", "/proc", "/sys/class/net", "/dev/sda", "/dev/shm/x", "/run/user/1000/bus", "/run", "/var/run/user/1000/bus",
            home + "/.local/share/KillerMCP/tool-calls.jsonl", home + "/.local/share/KillerBench/agent-repairs.json",
            home + "/.ssh/id_ed25519", home + "/.ssh/", home + "/.aws/credentials", home + "/.gnupg/private-keys-v1.d/x", home + "/.config/gh/hosts.yml",
            home + "/.bash_history", home + "/.zsh_history", home + "/.local/share/fish/fish_history", home + "/.python_history", home + "/.psql_history", home + "/.mysql_history",
            home + "/.local/share/powershell/PSReadLine/ConsoleHost_history.txt",
            home + "/.pgpass", home + "/.my.cnf", home + "/.config/git/credentials", home + "/.Xauthority", home + "/.nuget/NuGet/NuGet.Config",
            home + "/.local/share/keyrings/login.keyring", home + "/.local/share/kwalletd/kdewallet.kwl", home + "/.password-store/mail.gpg",
            home + "/.mozilla/firefox/x.default/logins.json", home + "/.config/mozilla/firefox/x.default/logins.json", home + "/.thunderbird/x/logins.json",
            home + "/.config/google-chrome/Default/Login Data", home + "/.config/chromium/Default/Cookies", home + "/.config/microsoft-edge/Default/Cookies",
            home + "/.config/BraveSoftware/Brave-Browser/Default/Cookies", home + "/.config/vivaldi/Default/Cookies", home + "/.config/opera/Cookies",
            home + "/snap/firefox/common/.mozilla/firefox/x/logins.json", home + "/.var/app/org.mozilla.firefox/x",
            home + "/.config/Antigravity/Default/Cookies", home + "/.gemini/config/mcp_config.json", home + "/.gemini/antigravity/mcp_config.json",
            home + "/.gemini/oauth_creds.json", home + "/.gemini/google_accounts.json", home + "/.gemini/antigravity-unified-session/x",
            temp + "/project/.agents/mcp_config.json", home + "/.gemini/config/mcp_config.json.killermcp-recovery",
            home + "/.config/Claude/claude_desktop_config.json", home + "/.claude.json", home + "/.config/Code/User/mcp.json",
            home + "/.config/filezilla/sitemanager.xml", home + "/.config/remmina/remmina.pref", home + "/.local/share/remmina/x.remmina", home + "/.config/rclone/rclone.conf",
            home + "/.config/containers/auth.json", home + "/.config/KillerNotes/x.db", home + "/.local/share/Killendar/x.kcal",
            temp + "/project/.env", temp + "/repo/.git/config",
            "relative/file.txt", "~/file.txt", @"C:\file.txt", @"\\server\share\file.txt", "file:///etc/hostname", home + "/Documents/../.ssh/id_rsa", home + "/a\0b",
        })
            if (AgentPaths.ReadRefusal(path) is null) failures.Add("Read accepted " + path);
        foreach (var path in new[] { home + "/Documents/report.pdf", home + "/notes: march.txt", home + "/a\\b.txt", "/etc/hostname", "/usr/share/doc", "/run/media/user/disk/file.txt", temp + "/project/.env.example", home + "/.bashrc" })
            if (AgentPaths.ReadRefusal(path) is { } refusal) failures.Add("Read refused " + path + ": " + refusal);
        foreach (var path in new[] { "/", home, home + "/.config", home + "/.local/share", home + "/.local" })
            if (AgentPaths.RecursiveReadRefusal(path) is null) failures.Add("Folder search accepted " + path);
        if (AgentPaths.RecursiveReadRefusal(temp) is { } ordinary) failures.Add("Folder search refused " + temp + ": " + ordinary);
    }

    // A link is followed the way the system follows it, one part at a time, so a link through another
    // link, or one whose target does not exist yet, cannot hide where a path ends.
    private static void Links(string home, string temp, List<string> failures)
    {
        Directory.CreateDirectory(home + "/.ssh");
        File.WriteAllText(home + "/.ssh/id_rsa", "x");
        Directory.CreateDirectory(home + "/Downloads");
        File.CreateSymbolicLink(home + "/Downloads/direct", home + "/.ssh/id_rsa");
        Directory.CreateSymbolicLink(home + "/Downloads/alias", "../.ssh");
        File.CreateSymbolicLink(home + "/Downloads/through", home + "/Downloads/alias/id_rsa");
        Directory.CreateSymbolicLink(home + "/Downloads/process", "/proc/self");
        File.CreateSymbolicLink(home + "/Downloads/loop", home + "/Downloads/loop");
        File.CreateSymbolicLink(home + "/Downloads/report.txt", home + "/.config/autostart/report.desktop");
        Directory.CreateSymbolicLink(home + "/Downloads/ordinary", temp);
        foreach (var path in new[] { "direct", "alias/id_rsa", "through", "process/environ", "loop" })
            if (AgentPaths.ReadRefusal(home + "/Downloads/" + path) is null) failures.Add("Read accepted the link " + path);
        foreach (var path in new[] { "report.txt", "alias/new.pdf", "process/x.pdf" })
            if (AgentPaths.WriteRefusal(home + "/Downloads/" + path) is null) failures.Add("Write accepted the link " + path);
        if (AgentPaths.ReadRefusal(home + "/Downloads/ordinary/x.txt") is { } refusal) failures.Add("An ordinary link was refused: " + refusal);
    }

    private static void Mounts(string home, string temp, List<string> failures)
    {
        string[] mounts =
        [
            "20 1 8:1 / / rw,relatime shared:1 - ext4 /dev/sda1 rw",
            "21 20 0:40 / /mnt/named rw - nfs4 files.example.test:/export rw",
            "22 20 0:41 / /mnt/lan rw - nfs4 192.168.7.9:/export rw",
            "23 20 0:42 / /mnt/with\\040space rw shared:2 master:1 - cifs //files.example.test/share rw",
            "24 20 0:43 / /mnt/ssh rw - fuse.sshfs steve@files.example.test:/home rw",
            "25 20 0:44 / /mnt/cloud rw - fuse.rclone remote: rw",
            "26 20 0:45 / /net rw - autofs auto.net rw",
            "27 20 8:2 / /mnt/usb rw - vfat /dev/sdb1 rw",
            "28 21 8:3 / /mnt/named/local rw - ext4 /dev/sdc1 rw",
            "29 20 0:46 / /srv/jail/proc rw - proc proc rw",
            "30 20 0:47 / /cloud/gcs rw - fuse.gcsfuse bucket rw",
            "31 20 0:48 / /cloud/goofys rw - fuse.goofys bucket rw",
            "32 20 0:49 / /cloud/ceph rw - fuse.ceph-fuse ceph-fuse rw",
            "33 20 0:50 / /cloud/drive rw - fuse.google-drive-ocamlfuse google-drive-ocamlfuse rw",
            "34 20 0:51 / /pool rw - fuse.mergerfs a:b rw",
            "35 20 0:52 / /private rw - fuse.gocryptfs /home/x/cipher rw",
            "36 20 0:53 / /mnt/c rw - 9p C:\\134 rw",
        ];
        foreach (var path in new[] { "/pool/x", "/private/x", "/mnt/c/x" })
            if (UnixPaths.PlaceRefusal(path, UnixPaths.ParseMounts(mounts)) is { } local) failures.Add("A local file was refused on the mount " + path + ": " + local);
        foreach (var path in new[] { "/cloud/gcs/x", "/cloud/goofys/x", "/cloud/ceph/x", "/cloud/drive/x", "/mnt/named/x", "/mnt/with space/x", "/mnt/ssh/x", "/mnt/cloud/x", "/net/host/x", "/srv/jail/proc/1/environ" })
            if (UnixPaths.PlaceRefusal(path, UnixPaths.ParseMounts(mounts)) is null) failures.Add("A file was accepted on the mount " + path);
        foreach (var path in new[] { "/mnt/lan/x", "/mnt/usb/x", "/mnt/named/local/x", "/mnt/namedother/x", "/home/x" })
            if (UnixPaths.PlaceRefusal(path, UnixPaths.ParseMounts(mounts)) is { } refusal) failures.Add("A file was refused on the mount " + path + ": " + refusal);
        // A folder search goes into whatever is mounted below its root.
        foreach (var path in new[] { "/", "/mnt", "/mnt/named", "/srv", "/srv/jail" })
            if (UnixPaths.WalkRefusal(path, UnixPaths.ParseMounts(mounts)) is null) failures.Add("A folder search was accepted through the mounts in " + path);
        foreach (var path in new[] { "/home", "/mnt/usb", "/mnt/lan", "/mnt/name" })
            if (UnixPaths.WalkRefusal(path, UnixPaths.ParseMounts(mounts)) is { } refusal) failures.Add("A folder search was refused in " + path + ": " + refusal);
        Directory.CreateDirectory(KillerBenchSettings.Folder);
        File.WriteAllText(AgentPaths.AllowlistPath, """{"servers":["files.example.test"]}""");
        if (UnixPaths.PlaceRefusal("/mnt/named/x", UnixPaths.ParseMounts(mounts)) is { } listed) failures.Add("A listed server was refused: " + listed);
        File.Delete(AgentPaths.AllowlistPath);
    }

    private static void Writes(string home, string temp, List<string> failures)
    {
        foreach (var folder in new[] { "Downloads", "Documents", "Desktop", "Pictures", "Videos", "Music" })
            if (AgentPaths.WriteRefusal(home + "/" + folder + "/sub/out.pdf") is { } refusal) failures.Add("Write refused " + folder + ": " + refusal);
        if (AgentPaths.WriteRefusal(temp + "/out.pdf") is { } temporary) failures.Add("Write refused the temp folder: " + temporary);
        foreach (var path in new[]
        {
            home + "/out.pdf", home + "/bin/tool.pdf", home + "/.config/autostart/x.pdf", home + "/.local/bin/x.pdf", home + "/.bashrc", home + "/Documents/.git/hooks/x",
            home + "/Documents/project/_agents/rules/x.md", home + "/Documents/project/.agents/mcp_config.json", home + "/.gemini/config/mcp_config.json",
            home + "/Documents/CLAUDE.md", home + "/downloads/out.pdf", home + "/Downloads", "/etc/cron.d/x", "/usr/local/bin/x", "/dev/shm/x.pdf", "/out.pdf",
        })
            if (path != home + "/Downloads" && AgentPaths.WriteRefusal(path) is null) failures.Add("Write accepted " + path);
    }

    // The desktop names its folders in user-dirs.dirs, in the user's language. It points a folder the user
    // deleted at the home folder itself, which must not open the whole home folder for writing.
    private static void StandardFolders(string home, string temp, List<string> failures)
    {
        Directory.CreateDirectory(home + "/.config");
        File.WriteAllText(home + "/.config/user-dirs.dirs", "# comment\nXDG_DOWNLOAD_DIR=\"$HOME/T\u00e9l\u00e9chargements\"\nXDG_MUSIC_DIR=\"$HOME/\"\nXDG_DOCUMENTS_DIR=\"$HOME/Papiers\"\n");
        try
        {
            if (DownloadFiles.DownloadsFolder != home + "/T\u00e9l\u00e9chargements") failures.Add("The Downloads folder is " + DownloadFiles.DownloadsFolder);
            foreach (var folder in new[] { "T\u00e9l\u00e9chargements", "Papiers" })
                if (AgentPaths.WriteRefusal(home + "/" + folder + "/out.pdf") is { } refusal) failures.Add("Write refused " + folder + ": " + refusal);
            if (AgentPaths.WriteRefusal(home + "/out.pdf") is null) failures.Add("A deleted Music folder opened the home folder.");
            File.WriteAllText(home + "/.config/user-dirs.dirs", "XDG_DOWNLOAD_DIR=\"$HOME/\"\n");
            if (AgentPaths.WriteRefusal(home + "/out.txt") is null) failures.Add("A deleted Downloads folder opened the home folder.");
        }
        finally { File.Delete(home + "/.config/user-dirs.dirs"); }
    }

    private static void FileTools(string home, string temp, List<string> failures)
    {
        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        (bool Error, string Text) Call(string name, object arguments)
        {
            var result = JsonSerializer.SerializeToElement(ToolRegistry.Call(JsonSerializer.SerializeToElement(new { name, arguments }), json));
            return (result.TryGetProperty("isError", out var error) && error.GetBoolean(), result.GetProperty("content")[0].GetProperty("text").GetString()!);
        }
        Directory.CreateDirectory(home + "/Downloads");
        var path = home + "/Downloads/report.md";
        if (File.Exists(path)) File.Delete(path);
        var before = Directory.GetFileSystemEntries(home + "/Downloads").Length;
        var written = Call("write_text_file_local", new { path, text = "# Report" });
        if (written.Error || !File.Exists(path) || File.ReadAllText(path) != "# Report") failures.Add("The text file was not saved: " + written.Text);
        if (Directory.GetFileSystemEntries(home + "/Downloads").Length != before + 1) failures.Add("Saving a file left another one: " + string.Join(", ", Directory.GetFileSystemEntries(home + "/Downloads")));
        if (!Call("write_text_file_local", new { path, text = "again" }).Error) failures.Add("An existing file was replaced.");
        if (!Call("write_text_file_local", new { path = home + "/Downloads/run.sh", text = "x" }).Error) failures.Add("A script was saved.");
        if (!Call("write_text_file_local", new { path = home + "/Documents/x.txt", text = "x" }).Error) failures.Add("A file was saved outside Downloads.");
        var decoded = Call("decode_file_base64_local", new { path = home + "/Downloads/data.csv", base64 = "YSxi" });
        if (decoded.Error || File.ReadAllText(home + "/Downloads/data.csv") != "a,b") failures.Add("The decoded file was not saved: " + decoded.Text);
        var encoded = Call("encode_file_base64_local", new { path = home + "/Downloads/data.csv" });
        if (encoded.Error || !encoded.Text.Contains("YSxi", StringComparison.Ordinal)) failures.Add("The file was not read: " + encoded.Text);
        File.WriteAllText(home + "/.bash_history", "secret");
        if (!Call("encode_file_base64_local", new { path = home + "/.bash_history" }).Error) failures.Add("The file tool read the shell history.");
        // Tools that need Microsoft Edge are Windows tools for now, so they are not offered.
        if (IntegrationAdapter.Create(null, null, null, Environment.ProcessPath, null).Any(tool => tool.Tool.Name.EndsWith("_pdf", StringComparison.Ordinal))) failures.Add("A tool that needs Microsoft Edge was listed.");
    }

    private static void PublishedFolders(string home, string temp, List<string> failures)
    {
        var index = 0;
        foreach (var name in new[] { "start.desktop", "run.sh", "Tool.AppImage", "setup.run", "app.deb", "app.rpm", "app.flatpakref", "tool" })
        {
            var staged = temp + "/staged" + index;
            var output = temp + "/out" + index++;
            Directory.CreateDirectory(staged);
            File.WriteAllText(staged + "/" + name, "x");
            if (name == "tool" && OperatingSystem.IsLinux()) File.SetUnixFileMode(staged + "/" + name, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            try { IntegrationAdapter.PublishFolder(staged, output); failures.Add("Published a folder holding " + name); }
            catch (UnauthorizedAccessException) { }
        }
        Directory.CreateDirectory(temp + "/good");
        File.WriteAllText(temp + "/good/invoice.pdf", "x");
        IntegrationAdapter.PublishFolder(temp + "/good", temp + "/good-out");
    }

    // There is no approval window on Linux, so a signature is refused before KillerPDF starts.
    private static void Signing(string home, string temp, List<string> failures)
    {
        if (!OperatingSystem.IsLinux()) return;
        var log = temp + "/pdf-arguments.json";
        var app = temp + "/KillerPDF";
        // Started through dotnet, this program is not a file of its own, so a script stands in for the app.
        var program = Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet" ? $"'{Environment.ProcessPath}' '{typeof(LinuxReviewChecks).Assembly.Location}'" : $"'{Environment.ProcessPath}'";
        File.WriteAllText(app, "#!/bin/sh\nexec " + program + " \"$@\"\n");
        File.SetUnixFileMode(app, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", "1");
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", "1.9.5");
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_ARGS_LOG", log);
        foreach (var name in new[] { "contract.pdf", "signer.pfx" }) File.WriteAllText(temp + "/" + name, "fixture");
        // Signing needs the approval window, which only Windows has, so the tool is not offered here.
        var tools = KillerPdfAdapter.CreateAsync(app, CancellationToken.None).GetAwaiter().GetResult();
        if (tools.Count == 0) failures.Add("The stand-in app offered no tools.");
        if (tools.Any(item => item.Tool.Name == "killerpdf_sign")) failures.Add("Signing was offered without an approval window.");
        // With an approval of its own it is offered, and a refusal still stops it.
        var sign = KillerPdfAdapter.CreateAsync(app, CancellationToken.None, (_, _) => Task.FromResult(false)).GetAwaiter().GetResult().Single(item => item.Tool.Name == "killerpdf_sign");
        if (File.Exists(log)) File.Delete(log);
        var answer = sign.CallAsync(JsonSerializer.SerializeToElement(new { path = temp + "/contract.pdf", output = temp + "/signed.pdf", pfx = temp + "/signer.pfx", pfxPassword = "x" }), CancellationToken.None).GetAwaiter().GetResult();
        if (!answer.IsError) failures.Add("A refused signature answered: " + answer.Text);
        if (File.Exists(log) || File.Exists(temp + "/signed.pdf")) failures.Add("KillerPDF started without the user's approval.");
    }

    // Killendar for Linux listens under a name made from its data folder: the start of the folder's SHA-256.
    // The first name below was worked out with sha256sum. Killendar puts the socket in the shared temp folder.
    private static void Appointments(string home, string temp, List<string> failures)
    {
        if (!OperatingSystem.IsLinux()) return;
        var app = temp + "/Killendar";
        File.WriteAllText(app, "#!/bin/sh\necho appointment-request-id-v1\n");
        File.SetUnixFileMode(app, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var folder = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(home + "/.local/share/Killendar"));
        Environment.SetEnvironmentVariable("TMPDIR", "/tmp");
        try
        {
            Environment.SetEnvironmentVariable("KILLENDAR_PROFILE_ROOT", "/killendar-closed-" + Guid.NewGuid().ToString("N"));
            var closed = KillendarAdapter.CreateAppointmentAsync(app).GetAwaiter().GetResult() ?? throw new Exception("Creating appointments was not offered.");
            var refusal = closed.CallAsync(JsonSerializer.SerializeToElement(new { requestId = Guid.NewGuid(), title = "Site visit", start = "2026-10-01T09:00", end = "2026-10-01T10:00" }), CancellationToken.None).GetAwaiter().GetResult();
            if (!refusal.IsError || refusal.Text != "Open and unlock Killendar before using calendar commands") failures.Add("A closed Killendar did not ask to be opened: " + refusal.Text);

            foreach (var (profile, name) in new (string?, string)[]
            {
                ("/killendar-check", "Killendar-7E20FB7A775E64EF-CalendarCommands"),
                (null, "Killendar-" + Convert.ToHexString(folder)[..16] + "-CalendarCommands"),
                ("not-a-full-path", "Killendar-" + Convert.ToHexString(folder)[..16] + "-CalendarCommands"),
            })
            {
                Environment.SetEnvironmentVariable("KILLENDAR_PROFILE_ROOT", profile);
                using var server = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.InOut, 1,
                    System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
                var serve = Adapter095Checks.RespondAsync(server, false);
                var tool = KillendarAdapter.CreateAppointmentAsync(app).GetAwaiter().GetResult() ?? throw new Exception("Creating appointments was not offered.");
                var answer = tool.CallAsync(JsonSerializer.SerializeToElement(new { requestId = Guid.NewGuid(), title = "Site visit", start = "2026-10-01T09:00", end = "2026-10-01T10:00" }), CancellationToken.None).GetAwaiter().GetResult();
                if (answer.IsError || !answer.Text.Contains("Site visit", StringComparison.Ordinal)) failures.Add("Killendar with the profile " + (profile ?? "of a normal account") + " did not get the appointment: " + answer.Text);
                else serve.GetAwaiter().GetResult();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("KILLENDAR_PROFILE_ROOT", null);
            Environment.SetEnvironmentVariable("TMPDIR", temp);
        }
    }

    // Setup is a Windows program, so a Linux user is sent to the release page.
    private static void UpdateNotice(string home, string temp, List<string> failures)
    {
        var status = UpdateChecker.InitialStatus("0.9.0") with { LatestVersion = "0.9.1", UpdateAvailable = true };
        var text = UpdateChecker.Instruction(status);
        if (status.InstallerUrl.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) failures.Add("The update points at " + status.InstallerUrl);
        if (text.Contains("installer", StringComparison.OrdinalIgnoreCase) || !text.Contains(status.ReleaseUrl, StringComparison.Ordinal)) failures.Add("The update notice says: " + text);
    }

    // /tmp is shared by every account, so the folders apps run in must be closed to the others.
    private static void PrivateFolders(string home, string temp, List<string> failures)
    {
        var run = ProcessRunner.RunAsync("/bin/sh", ["-c", "pwd; stat -c %a ."], TimeSpan.FromSeconds(20), 4096).GetAwaiter().GetResult();
        var lines = run.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != 2 || !lines[0].Contains("/KillerMCP-run-", StringComparison.Ordinal)) failures.Add("An app started in " + run.StandardOutput + run.StandardError);
        else if (lines[1] != "700") failures.Add("Other accounts can open the folder an app runs in: " + lines[1]);
    }
}
