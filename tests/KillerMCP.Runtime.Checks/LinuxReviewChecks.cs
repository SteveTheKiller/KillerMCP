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
                ("state folders", StateFolders), ("reads", Reads), ("links", Links), ("mounts", Mounts), ("writes", Writes),
                ("standard folders", StandardFolders), ("file tools", FileTools), ("published folders", PublishedFolders), ("private folders", PrivateFolders), ("update notice", UpdateNotice),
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
        ];
        foreach (var path in new[] { "/mnt/named/x", "/mnt/with space/x", "/mnt/ssh/x", "/mnt/cloud/x", "/net/host/x", "/srv/jail/proc/1/environ" })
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
