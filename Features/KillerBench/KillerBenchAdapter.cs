using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static KillerMCP.AdapterHelpers;

namespace KillerMCP;

/// <summary>The captured result of one KillerBench command.</summary>
public sealed record KillerBenchRun(int ExitCode, string Output, string Error, bool Truncated);

/// <summary>What the desktop confirmation shows for a disruptive repair.</summary>
public sealed record KillerBenchConfirmation(string Action, string Title, string Tier, string Effects, string Target, string Command);

/// <summary>KillerBench repairs that are still running, for the host to wait for before it exits.</summary>
public static class KillerBenchRepairJobs
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Task, byte> Running = new();

    internal static void Track(Task repair)
    {
        Running.TryAdd(repair, 0);
        repair.ContinueWith(done => Running.TryRemove(done, out _), TaskScheduler.Default);
    }

    /// <summary>Waits until no repair is running. Returns false when one is still running at the timeout.</summary>
    public static bool WaitForRunning(TimeSpan timeout)
    {
        try { return Task.WaitAll(Running.Keys.ToArray(), timeout); }
        catch (AggregateException) { return true; }
    }
}

/// <summary>Replaceable pieces of the KillerBench integration. Tests supply fakes; the server uses the defaults.</summary>
public sealed class KillerBenchOptions
{
    /// <summary>Asks a person at the desktop to approve one disruptive repair. Returns true only on approval.</summary>
    public Func<KillerBenchConfirmation, CancellationToken, Task<bool>>? Confirm { get; init; }

    /// <summary>Runs one KillerBench command with administrator rights.</summary>
    public Func<string, IReadOnlyList<string>, TimeSpan, CancellationToken, Task<KillerBenchRun>>? RunElevated { get; init; }

    public Func<DateTimeOffset>? Now { get; init; }

    /// <summary>How long a call waits before it hands back a job ID instead of the finished result.</summary>
    public TimeSpan Wait { get; init; } = TimeSpan.FromSeconds(40);

    /// <summary>Shortens the time limit of every command that runs without administrator rights. Only checks set it.</summary>
    public TimeSpan? Limit { get; init; }

    public string? Notifier { get; init; }
}

public static partial class KillerBenchAdapter
{
    // With all evidence, KillerBench's largest answers are about 8 MB. They are read whole even when the agent gets a
    // short answer, because half an answer can't be shortened.
    private const int MaximumOutput = 16 * 1024 * 1024;
    // KillerBench's notes and errors run longer than the other apps'.
    private const int MaximumMessage = 4096;
    internal static Func<ProcessStartInfo, Process?>? ElevatedProcessStartForChecks { get; set; }

    private static readonly string[] Checks =
    [
        "vitals", "restart", "dhcp", "printers", "print_jobs", "printer_queue", "dns", "tcp", "volume_capacity", "storage",
        "crash_review", "update_history", "update_search", "servicing_logs", "defender", "firewall", "security", "services",
        "time", "bits_jobs", "recipes",
    ];

    public static async Task<IReadOnlyList<AppAdapter>> CreateAsync(string? path, string? notes, KillerBenchOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (!IsFile(path)) return [];
        try
        {
            var help = await ProcessRunner.RunAsync(path!, ["help"], TimeSpan.FromSeconds(15), 262144, cancellationToken).ConfigureAwait(false);
            if (help.ExitCode != 0 || !help.StandardOutput.Contains("full-scan", StringComparison.Ordinal)) return [];
        }
        catch (Exception exception) when (exception is TimeoutException or InvalidOperationException or Win32Exception)
        {
            return [];
        }
        var (commands, ownLists, fullSwitch) = await ReadCapabilities(path!, cancellationToken).ConfigureAwait(false);
        return new Session(path!, IsFile(notes) ? notes : null, options ?? new KillerBenchOptions(), commands, ownLists, fullSwitch).Adapters();
    }

    private sealed class Job
    {
        public required string Id { get; init; }
        public required string Kind { get; init; }
        public required string Name { get; init; }
        public required DateTimeOffset Started { get; init; }
        // The caller gets everything KillerBench said. A repair and its recovery always do.
        public required bool Whole { get; init; }
        public Task<JsonObject> Work { get; set; } = null!;
        public volatile string Status = "running";
    }

    private sealed record Ticket(KillerBenchRepairPlan Plan, DateTimeOffset Issued);

    private sealed partial class Session(string path, string? notes, KillerBenchOptions options, HashSet<string> commands, bool ownLists, string? fullSwitch)
    {
        private readonly ConcurrentDictionary<string, Job> jobs = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, Ticket> tickets = new(StringComparer.Ordinal);
        private const int MaximumRunningJobs = 4;
        private const int RetainedJobs = 100;
        private const int RetainedTickets = 100;
        private readonly object slotGate = new();
        private int runningJobs;
        private readonly SemaphoreSlim mutation = new(1, 1);
        // A lock this host could not save to disk still blocks repairs for as long as the host runs.
        private RepairLock? unsavedLock;
        private DateTimeOffset Now => options.Now?.Invoke() ?? DateTimeOffset.UtcNow;

        public IReadOnlyList<AppAdapter> Adapters()
        {
            var list = new List<AppAdapter>
            {
                Tool(ToolSafety.ReadOnly, "killerbench_code_lookup", "Look up a Windows result code offline. Accepts decimal or 0x hexadecimal. MSI lookup requires a CLI that advertises msi-code.", Schema(new JsonObject { ["kind"] = commands.Contains("msi-code") ? Enum("device", "win32", "update", "setup", "msi") : Enum("device", "win32", "update", "setup"), ["code"] = Text(24) }, "kind", "code"), CodeLookup),
                Tool(ToolSafety.ReadOnly, "killerbench_diagnostic_scopes", "List KillerBench diagnostic scopes for killerbench_scan. Set all to list every read-only diagnostic area instead of the recommended outcome groups.", Schema(new JsonObject { ["all"] = Boolean(false) }), Scopes),
                // Some checks, scans and previews send network traffic.
                Tool(ToolSafety.ReadOnlyOpenWorld, "killerbench_check", "Run one read-only KillerBench check on this PC and return its JSON evidence. Nothing is changed. dns needs host, tcp needs host and port, volume_capacity and storage need drive, printer_queue needs queues. dns, tcp, gateway_check and printer_endpoint_check send network traffic, only to the host named or to this PC's own gateways and printers. requiresElevation in the answer means that Windows only tells administrators: the user has to run KillerBench as administrator for that check. Long checks return a jobId to poll with killerbench_job." + KillerBenchShortAnswer.Description, CheckSchema([.. Checks, .. DiagnosticChecks.Where(pair => commands.Contains(pair.Value)).Select(pair => pair.Key)]), Check),
                Tool(ToolSafety.ReadOnlyOpenWorld, "killerbench_scan", "Run a read-only KillerBench diagnosis of this PC, either every area or the selected scopes from killerbench_diagnostic_scopes. Nothing is repaired; KillerBench saves the scan's workflow record in its own data folder. A full scan takes minutes, so this usually returns a jobId to poll with killerbench_job." + KillerBenchShortAnswer.Description + " A saved scan can be read whole from its journalPath with killerbench_evidence, without running it again.", Schema(new JsonObject { ["scopes"] = new JsonObject { ["type"] = "array", ["items"] = Text(64), ["maxItems"] = 16 }, [KillerBenchShortAnswer.Parameter] = Boolean(false) }), Scan),
                Tool(ToolSafety.ReadOnly, "killerbench_job", "Get the status or finished result of a KillerBench job started by another killerbench tool.", Schema(new JsonObject { ["jobId"] = Text(32) }, "jobId"), JobStatus),
                Tool(ToolSafety.ReadOnly, "killerbench_repair_actions", $"List the KillerBench repairs KillerMCP can request, their safety tier and options, the repair level the user chose, and any repair lock. Repairs are off until the user turns them on under {KillerBenchSettings.OptionsPlace}.", Schema(new JsonObject()), Actions),
                Tool(ToolSafety.ReadOnlyOpenWorld, "killerbench_repair_preview", "Preview one KillerBench repair without changing anything. When repairs are allowed and KillerBench finds something to fix, the result includes a single-use token that expires in 10 minutes. Show the preview to the user before executing." + KillerBenchShortAnswer.Description, Schema(new JsonObject { ["action"] = Text(40), ["options"] = new JsonObject { ["type"] = "object" }, [KillerBenchShortAnswer.Parameter] = Boolean(false) }, "action"), Preview),
                Tool(ToolSafety.DestructiveOpenWorld, "killerbench_repair_execute", "Execute one previewed KillerBench repair by its token. Changes this PC. Only one repair runs at a time, Windows asks for administrator approval, and disruptive repairs also need a person to approve them in a KillerMCP window on the desktop. An uncertain outcome locks further repairs until the user clears the lock.", Schema(new JsonObject { ["token"] = Text(64) }, "token"), Execute),
                // Recover archives finished repair journal records, so it writes local state without removing any.
                Tool(ToolSafety.Additive, "killerbench_repair_recover", "Reconcile an interrupted or uncertain KillerBench repair without repeating it. Makes no system changes and records the outcome in KillerBench's repair journal. Use the same action and options as the original preview.", Schema(new JsonObject { ["action"] = Text(40), ["options"] = new JsonObject { ["type"] = "object" } }, "action"), Recover),
            };
            list.AddRange(ReadOnlyAdapters());
            if (notes is not null)
            {
                list.Add(Tool(ToolSafety.Additive, "killerbench_save_scan_note", "Save the finished result of a KillerBench scan or check job as a new KillerNotes note. To have every result of a long one in the note, run it with fullEvidence.", Schema(new JsonObject { ["jobId"] = Text(32), ["title"] = Text(120), ["group"] = Text(240) }, "jobId"), SaveNote));
            }
            return list;
        }

        private async Task<AppCallResult> CodeLookup(JsonElement input, CancellationToken token)
        {
            if (!ObjectWith(input, "kind", "code")) return Error("Expected kind and code");
            var kind = KillerBenchRepairs.Optional(input, "kind");
            var code = KillerBenchRepairs.Optional(input, "code")?.Trim();
            if (kind is not ("device" or "win32" or "update" or "setup" or "msi")) return Error("kind must be device, win32, update, setup or msi");
            if (kind == "msi" && !commands.Contains("msi-code")) return Error("The installed KillerBench CLI does not advertise MSI lookup. Update KillerBench.");
            if (code is null || !Code().IsMatch(code)) return Error("code must be decimal or 0x hexadecimal");
            var result = await Run([kind + "-code", code], 30, token).ConfigureAwait(false);
            return Outcome(result);
        }

        private async Task<AppCallResult> Scopes(JsonElement input, CancellationToken token)
        {
            if (!ObjectWith(input, "all")) return Error("Only all is accepted");
            var all = input.TryGetProperty("all", out var value) && value.ValueKind == JsonValueKind.True;
            return Outcome(await Run(all ? ["diagnostic-scopes", "--all"] : ["diagnostic-scopes"], 30, token).ConfigureAwait(false));
        }

        private async Task<AppCallResult> Check(JsonElement input, CancellationToken token)
        {
            if (!ObjectWith(input, "check", "host", "port", "drive", "queues", KillerBenchShortAnswer.Parameter)) return Error("Unknown option. Allowed: check, host, port, drive, queues, " + KillerBenchShortAnswer.Parameter);
            if (!Full(input, out var full)) return Error(FullRefusal);
            var check = KillerBenchRepairs.Optional(input, "check");
            if (check is not null && DiagnosticChecks.TryGetValue(check, out var diagnostic))
            {
                if (OptionRefusal(input, "check", check, []) is { } extra) return Error(extra);
                return await ReadJob(diagnostic, [diagnostic], full, token, "check").ConfigureAwait(false);
            }
            if (check is null || !Checks.Contains(check)) return Error("check must be one of: " + string.Join(", ", Checks));
            string[] used = check switch { "dns" => ["host"], "tcp" => ["host", "port"], "volume_capacity" or "storage" => ["drive"], "printer_queue" => ["queues"], _ => [] };
            if (OptionRefusal(input, "check", check, used) is { } refused) return Error(refused);
            string[]? args = check switch
            {
                "vitals" => ["vitals-check"],
                "restart" => ["restart-check"],
                "dhcp" => ["dhcp-check"],
                "printers" => ["printer-list"],
                "print_jobs" => ["print-job-list"],
                "update_history" => ["update-history"],
                "update_search" => ["update-search"],
                "crash_review" => ["crash-review"],
                "servicing_logs" => ["servicing-logs"],
                "defender" => ["defender-overview"],
                "firewall" => ["network-firewall"],
                "security" => ["security-check"],
                "services" => ["service-check", "--all"],
                "time" => ["time-config"],
                "bits_jobs" => ["bits-jobs"],
                "recipes" => ["recipes"],
                _ => null,
            };
            if (args is null)
            {
                switch (check)
                {
                    case "dns":
                        if (!KillerBenchRepairs.Host(input, "host", out var host)) return Error("dns needs host");
                        args = ["dns-check", host!];
                        break;
                    case "tcp":
                        if (!KillerBenchRepairs.Host(input, "host", out var target) || !RequiredInteger(input, "port", 1, 65535, out var port)) return Error("tcp needs host and port");
                        args = ["tcp-check", target!, port.ToString()];
                        break;
                    case "volume_capacity":
                        if (!KillerBenchRepairs.Drive(input, "drive", out var volume)) return Error("volume_capacity needs drive, such as C:");
                        args = ["volume-capacity", volume!];
                        break;
                    case "storage":
                        if (!KillerBenchRepairs.Drive(input, "drive", out var drive)) return Error("storage needs drive, such as C:");
                        args = ["storage-check", drive!];
                        break;
                    case "printer_queue":
                        if (!input.TryGetProperty("queues", out var queues) || queues.ValueKind != JsonValueKind.Array || queues.GetArrayLength() is < 1 or > 8) return Error("printer_queue needs 1 to 8 queue names");
                        var list = new List<string> { "printer-check" };
                        foreach (var queue in queues.EnumerateArray())
                        {
                            if (queue.ValueKind != JsonValueKind.String || !QueueName().IsMatch(queue.GetString()!)) return Error("Queue names must be plain printer names");
                            list.AddRange(["--queue", queue.GetString()!]);
                        }
                        args = [.. list];
                        break;
                }
            }
            return await StartJob("check", check, full, job => RunJob(args!, 1800, full, token), token).ConfigureAwait(false);
        }

        private Task<AppCallResult> Scan(JsonElement input, CancellationToken token)
        {
            if (!ObjectWith(input, "scopes", KillerBenchShortAnswer.Parameter)) return Task.FromResult(Error("Only scopes and " + KillerBenchShortAnswer.Parameter + " are accepted"));
            if (!Full(input, out var full)) return Task.FromResult(Error(FullRefusal));
            var args = new List<string> { "full-scan" };
            if (input.TryGetProperty("scopes", out var scopes))
            {
                if (scopes.ValueKind != JsonValueKind.Array || scopes.GetArrayLength() > 16) return Task.FromResult(Error("scopes must list up to 16 scope names"));
                foreach (var scope in scopes.EnumerateArray())
                {
                    if (scope.ValueKind != JsonValueKind.String || !ScopeName().IsMatch(scope.GetString()!)) return Task.FromResult(Error("Scope names look like StorageReadiness"));
                    args.AddRange(["--scope", scope.GetString()!]);
                }
            }
            args.Add("--json");
            return StartJob("scan", "full-scan", full, job => RunJob(args, 3600, full, token), token);
        }

        private Task<AppCallResult> JobStatus(JsonElement input, CancellationToken token)
        {
            var id = KillerBenchRepairs.Optional(input, "jobId");
            if (!ObjectWith(input, "jobId") || id is null || !jobs.TryGetValue(id, out var job)) return Task.FromResult(Error("Unknown or expired jobId"));
            return Task.FromResult(Answer(job));
        }

        private async Task<AppCallResult> Actions(JsonElement input, CancellationToken token)
        {
            if (!ObjectWith(input)) return Error("This tool takes no arguments");
            var level = KillerBenchSettings.ReadLevel();
            var catalog = new JsonArray();
            foreach (var definition in KillerBenchRepairs.Catalog)
            {
                catalog.Add(new JsonObject
                {
                    ["action"] = definition.Name,
                    ["title"] = definition.Title,
                    ["tier"] = TierName(definition.Tier),
                    ["effects"] = definition.Effects,
                    ["options"] = new JsonArray(definition.Options.Select(option => (JsonNode)JsonValue.Create(option)!).ToArray()),
                    ["recoverable"] = KillerBenchRepairs.CanRecover(definition.Name),
                });
            }
            var result = new JsonObject
            {
                ["repairLevel"] = KillerBenchSettings.Name(level),
                ["allowedTiers"] = level switch { KillerBenchRepairLevel.All => "safe and disruptive", KillerBenchRepairLevel.Safe => "safe only", _ => "none" },
                ["changeLevel"] = $"The user turns agent repairs on or off with the checkboxes under {KillerBenchSettings.OptionsPlace}. An MCP client cannot change it.",
                ["lock"] = KillerBenchSettings.ReadLock() is { } repairLock ? JsonSerializer.SerializeToNode(repairLock) : null,
                ["actions"] = catalog,
                ["neverThroughMcp"] = new JsonArray(KillerBenchRepairs.NeverThroughMcp.Select(item => (JsonNode)JsonValue.Create(item)!).ToArray()),
            };
            return Ok(result.ToJsonString());
        }

        private async Task<AppCallResult> Preview(JsonElement input, CancellationToken token)
        {
            var (plan, problem) = await Plan(input, token).ConfigureAwait(false);
            if (plan is null) return Error(problem!);
            var level = KillerBenchSettings.ReadLevel();
            var blockedBy = Permission(plan, level);
            if (!Full(input, out var full)) return Error(FullRefusal);
            return await StartJob("preview", plan.Action, full, async job =>
            {
                var preview = NameExecuteTool(await RunJob(plan.PreviewArguments, plan.PreviewSeconds, full, token).ConfigureAwait(false));
                var result = new JsonObject
                {
                    ["action"] = plan.Action,
                    ["title"] = plan.Title,
                    ["tier"] = TierName(plan.Tier),
                    ["target"] = plan.Target,
                    ["effects"] = plan.Effects,
                    ["needsAdministrator"] = plan.Elevate,
                    ["needsDesktopApproval"] = plan.Tier == KillerBenchTier.B,
                    ["preview"] = preview,
                };
                var exit = preview["exitCode"]?.GetValue<int>() ?? -1;
                if (blockedBy is not null) result["canExecute"] = false;
                else if (exit != 0) { result["canExecute"] = false; blockedBy = "KillerBench did not approve this repair in its preview."; }
                else if (NothingToDo(preview["data"])) { result["canExecute"] = false; blockedBy = "KillerBench found nothing to repair."; }
                else
                {
                    Prune();
                    var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
                    tickets[id] = new Ticket(plan, Now);
                    result["canExecute"] = true;
                    result["token"] = id;
                    result["expiresUtc"] = Now.AddMinutes(10).ToString("O");
                }
                if (blockedBy is not null) result["reason"] = blockedBy;
                return result;
            }, token).ConfigureAwait(false);
        }

        private async Task<AppCallResult> Execute(JsonElement input, CancellationToken token)
        {
            var id = KillerBenchRepairs.Optional(input, "token");
            if (!ObjectWith(input, "token") || id is null || !tickets.TryRemove(id, out var ticket)) return Error("Unknown, used or expired token. Run killerbench_repair_preview again.");
            if (Now - ticket.Issued > TimeSpan.FromMinutes(10)) return Error("This token expired. Run killerbench_repair_preview again.");
            var plan = ticket.Plan;
            var problem = Permission(plan, KillerBenchSettings.ReadLevel());
            if (problem is not null) return Error(problem);
            if (!await mutation.WaitAsync(0, token).ConfigureAwait(false)) return Error("Another KillerBench repair is running. Wait for it to finish.");
            // Each agent client runs its own KillerMCP host, so the one-repair rule also holds across hosts.
            IDisposable? hold;
            try { hold = KillerBenchSettings.HoldRepair(); }
            catch (Exception exception)
            {
                // The repair slot in this host is released whatever stops the hold from opening.
                mutation.Release();
                if (exception is UnauthorizedAccessException) return Error("The KillerBench repair hold could not be opened: " + exception.Message);
                throw;
            }
            if (hold is null)
            {
                mutation.Release();
                return Error("Another KillerMCP window is running a KillerBench repair. Wait for it to finish.");
            }
            try
            {
                return await StartJob("repair", plan.Action, whole: true, async job =>
                {
                    try
                    {
                        return await RunRepair(job, plan, token).ConfigureAwait(false);
                    }
                    finally
                    {
                        hold.Dispose();
                        mutation.Release();
                    }
                }, token).ConfigureAwait(false);
            }
            catch
            {
                hold.Dispose();
                mutation.Release();
                throw;
            }
        }

        private async Task<JsonObject> RunRepair(Job job, KillerBenchRepairPlan plan, CancellationToken token)
        {
            var command = "killerbench-cli " + string.Join(" ", plan.ExecuteArguments.Select(argument => argument.Contains(' ') ? "\"" + argument + "\"" : argument));
            var result = new JsonObject { ["action"] = plan.Action, ["tier"] = TierName(plan.Tier), ["target"] = plan.Target };
            Audit(plan, "requested", null);
            // The dialog reviews the repair. Only the authenticated Windows approval exchange can
            // authorize dispatch and accept the current settings hash for this host's lifetime.
            var (level, settingsHash) = KillerBenchSettings.ReadSettings();
            var problem = Permission(plan, level);
            if (problem is not null)
            {
                Audit(plan, "denied", null);
                result["outcome"] = "NotApproved";
                result["detail"] = problem;
                return result;
            }
            var settingChanged = settingsHash is null || !KillerBenchSettings.IsApproved(settingsHash);
            if (Environment.IsPrivilegedProcess && ElevatedProcessStartForChecks is null && options.RunElevated is null)
            {
                result["outcome"] = "NotApproved";
                result["detail"] = "Restart the agent client normally. An already elevated KillerMCP cannot request fresh Windows administrator approval.";
                Audit(plan, "denied", null);
                return result;
            }
            if (plan.Tier == KillerBenchTier.B || settingChanged)
            {
                job.Status = "waiting for approval on the desktop";
                var effects = settingChanged
                    ? plan.Effects + " The KillerBench agent repair setting is new or has changed since a repair was last approved here. It now allows "
                        + (level == KillerBenchRepairLevel.All ? "safe and disruptive" : "safe") + " repairs. Approving also accepts that setting."
                    : plan.Effects;
                bool approved;
                try
                {
                    approved = await Confirm(new KillerBenchConfirmation(plan.Action, plan.Title, plan.Tier == KillerBenchTier.B ? "Disruptive" : "Safe", effects, plan.Target, command), token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or InvalidOperationException or Win32Exception or TimeoutException or OperationCanceledException)
                {
                    // A request cancelled while it waits for approval was not approved; nothing has run yet.
                    approved = false;
                }
                if (!approved)
                {
                    Audit(plan, "denied", null);
                    result["outcome"] = "NotApproved";
                    result["detail"] = "Nobody approved this repair on the desktop, so nothing changed.";
                    return result;
                }
            }

            string? CurrentProblem()
            {
                var (levelNow, hashNow) = KillerBenchSettings.ReadSettings();
                return hashNow is null || !string.Equals(hashNow, settingsHash, StringComparison.Ordinal)
                    ? "The KillerBench repair setting changed while this repair waited, so nothing changed. Preview it again."
                    : Permission(plan, levelNow);
            }
            var problemNow = CurrentProblem();
            if (problemNow is not null)
            {
                Audit(plan, "denied", null);
                result["outcome"] = "NotApproved";
                result["detail"] = problemNow;
                return result;
            }

            job.Status = "waiting for Windows administrator approval";
            // Once a repair starts it runs to its own time limit. Cancelling the request that started it,
            // for example because the agent client closed, would stop it partway and leave the PC in an
            // unknown state, so the repair does not take the request's cancellation. The host waits for it.
            KillerBenchRun run;
            try
            {
                void BeforeCommit()
                {
                    token.ThrowIfCancellationRequested();
                    if (CurrentProblem() is { } changed) throw new RepairConsentException(changed);
                    job.Status = "running";
                }
                if (plan.Elevate && options.RunElevated is { } custom)
                {
                    BeforeCommit();
                    run = await custom(path, plan.ExecuteArguments, TimeSpan.FromSeconds(plan.ExecuteSeconds), CancellationToken.None).ConfigureAwait(false);
                }
                else
                {
                    run = await ElevatedRepairBridge.RunAsync(plan, token, ElevatedProcessStartForChecks, BeforeCommit).ConfigureAwait(false);
                }
                // The UAC wait is complete. A plain review click never reaches this approval cache.
                if (CurrentProblem() is null) KillerBenchSettings.Approve(settingsHash!);
                if (!plan.Elevate)
                {
                    if (token.IsCancellationRequested) throw new RepairConsentException("The repair request was canceled before original-user execution.");
                    if (CurrentProblem() is { } changed) throw new RepairConsentException(changed);
                    run = await Direct(plan.ExecuteArguments, plan.ExecuteSeconds, CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (RepairConsentException exception)
            {
                Audit(plan, "denied", null);
                result["outcome"] = "NotApproved";
                result["detail"] = exception.Message;
                return result;
            }
            catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
            {
                Audit(plan, "declined", null);
                result["outcome"] = "NotApproved";
                result["detail"] = "Windows administrator approval was declined, so nothing changed.";
                return result;
            }
            catch (Exception exception) when (exception is TimeoutException or IOException or InvalidDataException or InvalidOperationException or Win32Exception or ArgumentException or OperationCanceledException)
            {
                var saved = Lock(plan, "The repair did not report a result: " + exception.Message, null);
                if (exception is TimeoutException) result["timedOut"] = true;
                result["outcome"] = "Uncertain";
                result["detail"] = $"KillerBench did not report a result. Repairs are locked until the user checks this PC with killerbench_repair_recover and clears the lock under {KillerBenchSettings.OptionsPlace}." + UnsavedNote(saved);
                return result;
            }

            var parsed = Parse(run);
            result["result"] = parsed;
            var outcome = OutcomeOf(parsed["data"]);
            // Exit code 0 is not proof on its own: the whole result must be there and say the change was verified.
            if (run.ExitCode == 0 && KillerBenchRepairs.Verified(plan.Action, run))
            {
                Audit(plan, "completed", 0);
                result["outcome"] = "Completed";
            }
            else if (run.ExitCode == 0)
            {
                var saved = Lock(plan, "KillerBench exited with code 0 without a complete, verified result", 0);
                result["outcome"] = "Uncertain";
                result["detail"] = $"KillerBench did not report a verified result. Repairs are locked until the user checks this PC with killerbench_repair_recover and clears the lock under {KillerBenchSettings.OptionsPlace}." + UnsavedNote(saved);
            }
            else if (run.ExitCode == 2 || (run.ExitCode == 3 && outcome is "Blocked" or "NotEligible" or "Preview"))
            {
                Audit(plan, "blocked", run.ExitCode);
                result["outcome"] = "Blocked";
                result["detail"] = "KillerBench refused the repair before changing anything.";
            }
            else
            {
                var saved = Lock(plan, "KillerBench exited with code " + run.ExitCode + (outcome is null ? string.Empty : " and outcome " + outcome), run.ExitCode);
                result["outcome"] = "Uncertain";
                result["detail"] = $"KillerBench could not verify the result. Repairs are locked until the user checks this PC with killerbench_repair_recover and clears the lock under {KillerBenchSettings.OptionsPlace}." + UnsavedNote(saved);
            }
            return result;
        }

        private async Task<AppCallResult> Recover(JsonElement input, CancellationToken token)
        {
            var (plan, problem) = await Plan(input, token).ConfigureAwait(false);
            if (plan is null) return Error(problem!);
            if (plan.RecoverArguments is null) return Error(plan.Action + " has no separate recovery command. Run killerbench_scan to check the current state.");
            return await StartJob("recover", plan.Action, whole: true, job => RunJob(plan.RecoverArguments, 900, full: false, token), token).ConfigureAwait(false);
        }

        private async Task<AppCallResult> SaveNote(JsonElement input, CancellationToken token)
        {
            if (!ObjectWith(input, "jobId", "title", "group")) return Error("Expected jobId, title and group");
            var id = KillerBenchRepairs.Optional(input, "jobId");
            if (id is null || !jobs.TryGetValue(id, out var job) || job.Kind is not ("scan" or "check")) return Error("jobId must name a scan or check job");
            if (!job.Work.IsCompletedSuccessfully) return Error("That job has not finished");
            if (job.Status != "completed") return Error(Limit($"That job is {job.Status}, so there is no report to save. {job.Work.Result["error"]?.GetValue<string>()}", MaximumMessage));
            var report = job.Work.Result["data"] ?? job.Work.Result["text"];
            if (report is null || job.Work.Result["exitCode"]?.GetValue<int>() == 2) return Error(Limit($"KillerBench didn't run that job, so there is no report to save. {job.Work.Result["error"]?.GetValue<string>()}".Trim(), MaximumMessage));
            var title = KillerBenchRepairs.Optional(input, "title") ?? "KillerBench report " + job.Started.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            var group = KillerBenchRepairs.Optional(input, "group");
            if (title.Length > 120 || group?.Length > 240) return Error("title or group is too long");
            if (NotesContent.AvailabilityRefusal(notes!) is { } unavailable) return Error(unavailable);
            var content = Markdown(report);
            // A full scan report can run past what a command line holds; NotesContent sends it in a file then.
            var args = new List<string> { "create", "--title", title };
            if (!string.IsNullOrWhiteSpace(group)) args.AddRange(["--group", group]);
            var (contentArguments, folder, problem) = await NotesContent.ArgumentsAsync(notes!, content, token, args).ConfigureAwait(false);
            if (problem is not null) return Error(problem);
            try
            {
                args.AddRange(contentArguments);
                token.ThrowIfCancellationRequested();
                try
                {
                    var response = await ProcessRunner.RunAsync(notes!, NotesContent.Prefix(notes!).Concat(args), TimeSpan.FromSeconds(40), 1_048_576, token).ConfigureAwait(false);
                    return response.ExitCode == 0 && !response.OutputExceeded ? Ok(response.StandardOutput.Trim()) : Error(Limit(response.OutputExceeded ? "KillerNotes returned too much output. Check the note before retrying." : string.IsNullOrWhiteSpace(response.StandardError) ? "KillerNotes command failed" : response.StandardError.Trim(), MaximumMessage));
                }
                catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
                {
                    return Error("KillerNotes outcome unknown. Check the note before retrying; the command may already have run.");
                }
            }
            finally { NotesContent.Delete(folder); }
        }

        private async Task<(KillerBenchRepairPlan? Plan, string? Error)> Plan(JsonElement input, CancellationToken token)
        {
            if (!ObjectWith(input, "action", "options", KillerBenchShortAnswer.Parameter)) return (null, "Expected action and options");
            var definition = KillerBenchRepairs.Find(KillerBenchRepairs.Optional(input, "action"));
            if (definition is null) return (null, "Unknown action. killerbench_repair_actions lists every repair KillerMCP can request; anything else is not available through MCP.");
            using var empty = JsonDocument.Parse("{}");
            var options = input.TryGetProperty("options", out var value) ? value : empty.RootElement;
            if (options.ValueKind != JsonValueKind.Object) return (null, "options must be an object");
            return await definition.Build(options, token).ConfigureAwait(false);
        }

        private string? Permission(KillerBenchRepairPlan plan, KillerBenchRepairLevel level)
        {
            if (unsavedLock is { } held) return $"Repairs are locked because {held.Title ?? held.Action} ended with an uncertain result ({held.Reason}), and the lock could not be saved. Check it with killerbench_repair_recover, then restart the agent client.";
            if (level == KillerBenchRepairLevel.Off) return $"KillerBench repairs through KillerMCP are off. The user can turn them on under {KillerBenchSettings.OptionsPlace}.";
            if (plan.Tier == KillerBenchTier.B && level != KillerBenchRepairLevel.All) return $"This is a disruptive repair. The user allowed safe repairs only. Disruptive repairs also need the second checkbox under {KillerBenchSettings.OptionsPlace}, and each one is approved on the desktop.";
            if (KillerBenchSettings.ReadLock() is { } repairLock) return $"Repairs are locked because {repairLock.Title ?? repairLock.Action} ended with an uncertain result ({repairLock.Reason}). Check it with killerbench_repair_recover, then the user clears the lock under {KillerBenchSettings.OptionsPlace}.";
            return null;
        }

        private async Task<AppCallResult> StartJob(string kind, string name, bool whole, Func<Job, Task<JsonObject>> work, CancellationToken token)
        {
            Prune();
            // The slot is taken before the job starts, so callers that arrive together cannot all pass the check.
            var counted = kind != "repair";
            if (counted)
            {
                lock (slotGate)
                {
                    if (runningJobs >= MaximumRunningJobs) return Error("Four KillerBench jobs are already running. Poll them with killerbench_job first.");
                    runningJobs++;
                }
            }
            var job = new Job { Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant(), Kind = kind, Name = name, Started = Now, Whole = whole };
            job.Work = Task.Run(async () =>
            {
                try
                {
                    var result = await work(job).ConfigureAwait(false);
                    job.Status = Failed(result) ? "failed" : "completed";
                    return result;
                }
                catch (Exception exception) when (exception is TimeoutException or IOException or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
                {
                    job.Status = "failed";
                    return new JsonObject { ["error"] = exception.Message };
                }
                catch (OperationCanceledException)
                {
                    job.Status = "cancelled";
                    return new JsonObject { ["error"] = "The request that started this job was cancelled." };
                }
                finally
                {
                    if (counted) lock (slotGate) runningJobs--;
                }
            }, CancellationToken.None);
            jobs[job.Id] = job;
            if (kind == "repair") KillerBenchRepairJobs.Track(job.Work);
            await Task.WhenAny(job.Work, Task.Delay(options.Wait, token)).ConfigureAwait(false);
            return Answer(job);
        }

        // What a failed job left behind is still shown, but never as an answer.
        private AppCallResult Answer(Job job)
        {
            var finished = job.Work.IsCompletedSuccessfully;
            return new AppCallResult(Describe(job, finished), finished && job.Status == "failed");
        }

        private static string Describe(Job job, bool finished)
        {
            var result = new JsonObject { ["jobId"] = job.Id, ["kind"] = job.Kind, ["name"] = job.Name, ["status"] = job.Status, ["startedUtc"] = job.Started.ToString("O") };
            if (finished)
            {
                // The job keeps everything, so a note saved from it doesn't lose what the answer leaves out.
                var answer = job.Work.Result.DeepClone().AsObject();
                if (!job.Whole) KillerBenchShortAnswer.Shorten(answer);
                result["result"] = answer;
            }
            else result["next"] = "Call killerbench_job with this jobId to get the result.";
            return result.ToJsonString();
        }

        private void Prune()
        {
            foreach (var item in jobs.Where(item => item.Value.Work.IsCompleted && Now - item.Value.Started > TimeSpan.FromHours(4)).ToArray()) jobs.TryRemove(item.Key, out _);
            foreach (var item in tickets.Where(item => Now - item.Value.Issued > TimeSpan.FromMinutes(10)).ToArray()) tickets.TryRemove(item.Key, out _);
            // Finished jobs and unused previews are also kept to a fixed number, oldest dropped first.
            foreach (var item in jobs.Where(item => item.Value.Work.IsCompleted).OrderByDescending(item => item.Value.Started).Skip(RetainedJobs).ToArray()) jobs.TryRemove(item.Key, out _);
            foreach (var item in tickets.OrderByDescending(item => item.Value.Issued).Skip(RetainedTickets).ToArray()) tickets.TryRemove(item.Key, out _);
        }

        private async Task<JsonObject> Run(IReadOnlyList<string> args, int seconds, CancellationToken token) => Parse(await Direct(args, seconds, token).ConfigureAwait(false));
        private async Task<JsonObject> RunJob(IReadOnlyList<string> args, int seconds, bool full, CancellationToken token) => Parse(await Direct(args, seconds, token, full).ConfigureAwait(false));

        private const string FullRefusal = KillerBenchShortAnswer.Parameter + " must be true or false";
        private static bool Full(JsonElement input, out bool full)
        {
            full = input.TryGetProperty(KillerBenchShortAnswer.Parameter, out var value) && value.ValueKind == JsonValueKind.True;
            return full || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.False;
        }

        private async Task<KillerBenchRun> Direct(IReadOnlyList<string> args, int seconds, CancellationToken token, bool full = false)
        {
            // A KillerBench that shortens its answers names the switch that stops it. An older one refuses the switch.
            if (full && fullSwitch is not null) args = [.. args, fullSwitch];
            var limit = TimeSpan.FromSeconds(seconds);
            var result = await ProcessRunner.RunAsync(path, args, options.Limit is { } shorter && shorter < limit ? shorter : limit, MaximumOutput, token).ConfigureAwait(false);
            return new KillerBenchRun(result.ExitCode, result.StandardOutput, result.StandardError, result.OutputExceeded);
        }

        private Task<bool> Confirm(KillerBenchConfirmation confirmation, CancellationToken token) =>
            options.Confirm is { } custom ? custom(confirmation, token) : DefaultConfirm(options.Notifier, confirmation, token);

        private static void Audit(KillerBenchRepairPlan plan, string stage, int? exitCode) =>
            KillerBenchSettings.Audit(new { atUtc = DateTimeOffset.UtcNow, action = plan.Action, tier = TierName(plan.Tier), target = plan.Target, stage, exitCode });

        // Returns false when the lock could not be written; this host then keeps it in memory.
        private bool Lock(KillerBenchRepairPlan plan, string reason, int? exitCode)
        {
            var repairLock = new RepairLock(plan.Action, reason, DateTimeOffset.UtcNow, exitCode, plan.Title);
            Audit(plan, "uncertain", exitCode);
            try
            {
                KillerBenchSettings.WriteLock(repairLock);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                unsavedLock = repairLock;
                return false;
            }
        }

        private static string UnsavedNote(bool saved) => saved ? string.Empty : " The lock could not be saved, so it holds only until this agent client restarts.";
    }

    /// <summary>A preview tells people to add --execute. An agent runs the repair with another tool.</summary>
    private static JsonObject NameExecuteTool(JsonObject preview)
    {
        // As JSON text, so the sentence is found wherever KillerBench puts it.
        var text = preview.ToJsonString();
        return !text.Contains("--execute", StringComparison.Ordinal) ? preview : JsonNode.Parse(text
            .Replace("Add --execute", "Use killerbench_repair_execute", StringComparison.Ordinal)
            .Replace("Run the same command with --execute", "Use killerbench_repair_execute", StringComparison.Ordinal)
            .Replace("--execute", "killerbench_repair_execute", StringComparison.Ordinal))!.AsObject();
    }

    private static JsonObject Parse(KillerBenchRun run)
    {
        var result = new JsonObject
        {
            ["exitCode"] = run.ExitCode,
            ["meaning"] = run.ExitCode switch { 0 => "ok", 2 => "invalid arguments", 3 => "needs attention, incomplete, blocked or failed", 1 => "KillerBench couldn't do this", 130 => "stopped before it finished, so this is not a complete result", _ => "KillerBench crashed, so this is not a result" },
        };
        var text = run.Output.Replace("\r\n", "\n", StringComparison.Ordinal);
        var start = -1;
        var lines = text.Split('\n');
        var offset = 0;
        foreach (var line in lines)
        {
            if (line.StartsWith('{') || line.StartsWith('[')) { start = offset; break; }
            offset += line.Length + 1;
        }
        if (start >= 0 && !run.Truncated)
        {
            try
            {
                result["data"] = JsonNode.Parse(text[start..]);
                var preamble = text[..start].Trim();
                if (preamble.Length > 0) result["notes"] = Limit(preamble, MaximumMessage);
            }
            catch (JsonException)
            {
                result["text"] = Limit(text, 65536);
            }
        }
        else if (text.Trim().Length > 0)
        {
            result["text"] = Limit(text.Trim(), 65536);
        }
        // KillerBench ends with 3 for everything that isn't all clear, so what it found says which it was.
        if (run.ExitCode == 3 && Finding(result["data"]) is { } finding) result["meaning"] = finding;
        if (NeedsRights(result["data"]).Distinct(StringComparer.Ordinal).ToArray() is { Length: > 0 } blocked)
        {
            result["requiresElevation"] = true;
            result["meaning"] += result["data"] is JsonObject alone && alone.ContainsKey("requiresElevation")
                ? ". This check needs administrator rights. Run KillerBench as administrator and check again."
                : ". These checks need administrator rights: " + Limit(string.Join(", ", blocked), MaximumMessage) + ". Run KillerBench as administrator and check again.";
        }
        if (run.Truncated) result["truncated"] = true;
        if (run.Error.Trim().Length > 0) result["error"] = Limit(run.Error.Trim(), MaximumMessage);
        return result;
    }

    /// <summary>The names of the checks that Windows only answers for administrators, which KillerBench 2.0.1 and later mark.</summary>
    private static IEnumerable<string> NeedsRights(JsonNode? data) => data switch
    {
        JsonObject value => (value["requiresElevation"] is JsonValue needs && needs.TryGetValue<bool>(out var rights) && rights ? [value["name"]?.ToString() ?? "unnamed"] : Array.Empty<string>())
            .Concat(value.SelectMany(property => NeedsRights(property.Value))),
        JsonArray list => list.SelectMany(NeedsRights),
        _ => [],
    };

    private static string? Finding(JsonNode? data) => data is JsonObject value && value["partial"] is JsonValue partial && partial.TryGetValue<bool>(out var cut) && cut
        ? "finished without a clear result"
        : OutcomeOf(data) switch
        {
            "Attention" or "Repairable" => "finished, and something needs attention",
            "Unknown" => "finished without a clear result",
            _ => null,
        };

    /// <summary>Names the options a check or operation doesn't take, and the ones it does, or null when all fit.</summary>
    private static string? OptionRefusal(JsonElement input, string chosenBy, string chosen, string[] takes)
    {
        var wrong = input.EnumerateObject().Select(option => option.Name).Where(option => option != chosenBy && option != KillerBenchShortAnswer.Parameter && !takes.Contains(option, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
        return wrong.Length == 0 ? null : Limit($"{chosen} doesn't take {Listed(wrong, "or")}. It takes {(takes.Length == 0 ? "no other options" : Listed(takes, "and"))}.", MaximumMessage);
        static string Listed(string[] names, string last) => names.Length == 1 ? names[0] : string.Join(", ", names[..^1]) + " " + last + " " + names[^1];
    }

    private static string? OutcomeOf(JsonNode? data) => data is JsonObject value
        ? (value["outcome"] ?? value["effectiveState"] ?? value["state"]) is JsonValue state && state.TryGetValue<string>(out var text) ? text : null
        : null;

    private static bool NothingToDo(JsonNode? data) => OutcomeOf(data) is "Clear" or "Healthy" or "NotNeeded";


    // KillerPDF signing asks through the same approval window, with a Signature kind.
    internal static async Task<bool> DefaultConfirm(string? notifier, KillerBenchConfirmation confirmation, CancellationToken token)
    {
        notifier ??= Path.Combine(AppContext.BaseDirectory, "KillerMCP.Notify.exe");
        if (!IsFile(notifier)) return false;
        var request = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(confirmation)));
        var challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var result = await ProcessRunner.RunAsync(notifier, ["--confirm-repair", request, "--consent-stdio"], TimeSpan.FromMinutes(5), 4096, token, standardInput: challenge).ConfigureAwait(false);
        return result.ExitCode == 0 && !result.OutputExceeded
            && string.Equals(result.StandardOutput.Trim(), "APPROVED:" + challenge, StringComparison.Ordinal);
    }

    private static string Markdown(JsonNode? node)
    {
        var text = new StringBuilder();
        Write(node, 0, text);
        return Limit(text.ToString(), 200_000);

        static void Write(JsonNode? node, int depth, StringBuilder text)
        {
            if (text.Length > 200_000 || depth > 6) return;
            var indent = new string(' ', depth * 2);
            switch (node)
            {
                case JsonObject value:
                    var name = (value["title"] ?? value["name"] ?? value["scope"] ?? value["id"])?.ToString();
                    var state = (value["effectiveState"] ?? value["state"] ?? value["outcome"])?.ToString();
                    var detail = value["detail"]?.ToString();
                    if (name is not null || state is not null)
                    {
                        text.Append(indent).Append("- **").Append(name ?? "Result").Append("**");
                        if (state is not null) text.Append(": ").Append(state);
                        if (detail is not null) text.Append(". ").Append(detail);
                        text.AppendLine();
                    }
                    foreach (var property in value)
                    {
                        if (property.Key is "title" or "name" or "scope" or "id" or "state" or "effectiveState" or "outcome" or "detail" or "evidence" or "output") continue;
                        if (property.Value is JsonArray or JsonObject)
                        {
                            if (property.Value is JsonArray { Count: 0 }) continue;
                            text.Append(indent).Append("- ").Append(property.Key).AppendLine(":");
                            Write(property.Value, depth + 1, text);
                        }
                        else if (property.Value is not null && name is null)
                        {
                            text.Append(indent).Append("- ").Append(property.Key).Append(": ").AppendLine(property.Value.ToString());
                        }
                    }
                    break;
                case JsonArray array:
                    foreach (var item in array) Write(item, depth, text);
                    break;
                case null:
                    break;
                default:
                    text.Append(indent).Append("- ").AppendLine(node.ToString());
                    break;
            }
        }
    }

    private static string TierName(KillerBenchTier tier) => tier == KillerBenchTier.A ? "safe" : "disruptive";
    private static AppAdapter Tool(ToolSafety safety, string name, string description, JsonObject schema, Func<JsonElement, CancellationToken, Task<AppCallResult>> call) => new(new RuntimeTool(safety, name, description, schema), call);
    // KillerBench ends with 0, 2 or 3 when it has an answer, with 1 when it couldn't do the work and with 130 when it
    // stopped at a time limit of its own, because KillerMCP never asks it to stop. Any other code, such as Windows'
    // negative ones, comes from the system after a crash. A preview and a repair keep the command's own result one level down.
    private static bool Failed(JsonObject result) => result.ContainsKey("timedOut") || new[] { result, result["preview"] as JsonObject, result["result"] as JsonObject }
        .Any(run => run?["exitCode"]?.GetValue<int>() is int code && code is not (0 or 2 or 3));
    // KillerBench exits with 3 when something needs attention or wasn't completed, and still says what it found.
    private static AppCallResult Outcome(JsonObject result) => new(result.ToJsonString(), result["exitCode"]?.GetValue<int>() is int code && code is not (0 or 3));

    private static JsonObject CheckSchema(string[] checks) => Schema(new JsonObject
    {
        ["check"] = Enum(checks),
        ["host"] = Text(253),
        ["port"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 65535 },
        ["drive"] = Text(2),
        ["queues"] = new JsonObject { ["type"] = "array", ["items"] = Text(128), ["minItems"] = 1, ["maxItems"] = 8 },
        [KillerBenchShortAnswer.Parameter] = Boolean(false),
    }, "check");

    [GeneratedRegex("^(?:0[xX][0-9A-Fa-f]{1,8}|-?[0-9]{1,10})\\z", RegexOptions.CultureInvariant)] private static partial Regex Code();
    [GeneratedRegex("^[A-Za-z]{2,64}\\z", RegexOptions.CultureInvariant)] private static partial Regex ScopeName();
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9 ._()#,+'-]{0,127}\\z", RegexOptions.CultureInvariant)] private static partial Regex QueueName();
}
