using System.Reflection;
using System.Text;
using System.Text.Json;
using KillerMCP.Features.Tools;
using KillerMCP.Models;

namespace KillerMCP.Services.Mcp;

internal static class McpServer
{
    // The largest legitimate message is a PDF made from up to a million characters of content, which
    // JSON escaping can grow several times over.
    private const int MaximumMessageBytes = 16 * 1024 * 1024;
    private const int MaximumResultCharacters = 32 * 1024 * 1024;
    private const int MaximumRunningCalls = 32;
    private const int MaximumLocalCalls = 8;
    private const int MaximumWaitingLists = 8;
    private const int MaximumListeners = 8;
    private static readonly JsonElement EmptyArguments = JsonDocument.Parse("{}").RootElement.Clone();

    public static async Task RunAsync(string[]? arguments = null)
    {
        var session = new ToolSession(ToolSession.AllToolsRequested(arguments ?? [], Environment.GetEnvironmentVariable));
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = Encoding.UTF8;
        var json = ReadableJson.Options;
        var assemblyVersion = Assembly.GetExecutingAssembly().GetName().Version!;
        var currentVersion = $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}";
        BuiltInTools.Status = UpdateChecker.InitialStatus(currentVersion);
        UpdateChecker.StartMonitoring(currentVersion, BuiltInTools.Status, status => BuiltInTools.Status = status);
        AiAppOffer.StartMonitoring();
        _ = Task.Run(() => IntegrationAdapter.SweepStaleTemporaryFoldersAsync());
        var adaptersReady = RegisterAdaptersAsync(AppCatalog.LoadAsync());

        // Tool calls run on their own tasks so a slow one never holds up ping, tools/list or other calls.
        // Each keeps a cancellation source by request id for notifications/cancelled, and every reply is
        // written as one whole line.
        var outputGate = new object();
        var running = new System.Collections.Concurrent.ConcurrentDictionary<string, CancellationTokenSource>(StringComparer.Ordinal);
        var localRunning = 0;
        var externalRunning = 0;
        var waitingLists = 0;
        var initialized = false;
        var calls = new HashSet<Task>();
        void Track(Task task)
        {
            lock (calls) calls.Add(task);
            _ = task.ContinueWith(completed => { lock (calls) calls.Remove(completed); },
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        void Send(object message)
        {
            var text = JsonSerializer.Serialize(message, json);
            lock (outputGate) Console.WriteLine(text);
        }
        object Failure(JsonElement id, Exception exception)
        {
            // Only protocol errors KillerMCP wrote go back as they are; anything else can name local paths.
            if (exception is not McpRequestException) Console.Error.WriteLine("KillerMCP request failed: " + exception.GetType().Name + ": " + exception.Message);
            var (code, message) = exception is McpRequestException known
                ? (known.Code, known.Message)
                : (-32603, "Internal error. The details are in the agent client's KillerMCP server log.");
            return exception is McpRequestException { Details: { } data }
                ? new { jsonrpc = "2.0", id, error = new { code, message, data } }
                : new { jsonrpc = "2.0", id, error = new { code, message } };
        }
        var serverInfo = new { name = "KillerMCP", version = currentVersion };
        var capabilities = new { tools = new { listChanged = !session.AllTools } };
        // A 2026-07-28 client has no session. It asks for notices with subscriptions/listen, which stays open
        // until the client cancels it, and every notice names the request it belongs to.
        var listeners = new System.Collections.Concurrent.ConcurrentDictionary<string, JsonElement>(StringComparer.Ordinal);
        void Listen(JsonElement id, JsonElement request)
        {
            if (!request.GetProperty("params").TryGetProperty("notifications", out var wanted) || wanted.ValueKind != JsonValueKind.Object)
                throw new McpRequestException(-32602, "subscriptions/listen needs params.notifications with the notices you want.");
            var key = RequestKey(id);
            if (listeners.ContainsKey(key) || running.ContainsKey(key)) throw new McpRequestException(-32600, "A request with this id is still running.");
            if (listeners.Count >= MaximumListeners) throw new McpRequestException(-32000, $"KillerMCP already has {MaximumListeners} open subscriptions. Cancel one first.");
            // The tool list is the only thing here that changes, so nothing else is agreed to.
            var tools = !session.AllTools && wanted.TryGetProperty("toolsListChanged", out var asked) && asked.ValueKind == JsonValueKind.True;
            Send(new
            {
                jsonrpc = "2.0", method = "notifications/subscriptions/acknowledged",
                @params = new { _meta = ProtocolVersions.Subscription(id), notifications = tools ? (object)new { toolsListChanged = true } : new { } },
            });
            if (tools) listeners[key] = id;
        }
        // In progressive mode the list follows what this session loaded, so a client must not reuse it.
        int? listFresh = session.AllTools ? null : 0;
        // Every result goes through here, so a client on 2026-07-28 always gets the fields that version requires.
        object Reply(JsonElement id, object result, bool standalone, bool cacheable = false, int? fresh = null) =>
            new { jsonrpc = "2.0", id, result = standalone ? ProtocolVersions.Complete(result, serverInfo, cacheable, json, fresh) : result };
        using var input = new BoundedLineReader(Console.OpenStandardInput(), MaximumMessageBytes);
        string? line;
        while ((line = input.ReadLine()) is not null)
        {
            if (ReferenceEquals(line, BoundedLineReader.Oversized))
            {
                Send(new { jsonrpc = "2.0", id = (object?)null, error = new { code = -32600, message = $"The message is larger than {MaximumMessageBytes / 1024 / 1024} MiB." } });
                continue;
            }
            JsonElement request;
            try { request = JsonSerializer.Deserialize<JsonElement>(line); }
            catch (JsonException)
            {
                Send(new { jsonrpc = "2.0", id = (object?)null, error = new { code = -32700, message = "Parse error: invalid JSON." } });
                continue;
            }
            if (request.ValueKind != JsonValueKind.Object)
            {
                Send(new { jsonrpc = "2.0", id = (object?)null, error = new { code = -32600, message = "Invalid request: an object is required." } });
                continue;
            }
            // Valid JSON can still hold text that cannot be read, such as half of a surrogate pair. Nothing a
            // client sends may end the host, which would also drop the hold on a running repair.
            try { Handle(request); }
            catch (InvalidOperationException)
            {
                if (ReadableId(request, out var readable)) Send(new { jsonrpc = "2.0", id = readable, error = new { code = -32600, message = "Invalid request: it contains text that is not valid Unicode." } });
            }
        }
        void Handle(JsonElement request)
        {
            // Client responses have no method and do not require a server reply.
            if (!request.TryGetProperty("method", out var methodElement)) return;
            var method = methodElement.ValueKind == JsonValueKind.String ? methodElement.GetString() : null;
            var expectsReply = request.TryGetProperty("id", out var id);
            // Reading the id once here means no later reply can fail on it.
            if (expectsReply && id.ValueKind == JsonValueKind.String) _ = id.GetString();
            if (!expectsReply)
            {
                if (method == "notifications/initialized") Volatile.Write(ref initialized, true);
                if (method == "notifications/cancelled"
                    && request.TryGetProperty("params", out var cancelParams) && cancelParams.ValueKind == JsonValueKind.Object
                    && cancelParams.TryGetProperty("requestId", out var cancelledId))
                {
                    listeners.TryRemove(RequestKey(cancelledId), out _);
                    // The call can finish and release its source between the lookup and here.
                    if (running.TryGetValue(RequestKey(cancelledId), out var cancelled))
                        try { cancelled.Cancel(); } catch (ObjectDisposedException) { }
                }
                return;
            }
            bool standalone;
            try { standalone = ProtocolVersions.IsStandalone(request, method); }
            catch (McpRequestException refused)
            {
                Send(Failure(id, refused));
                return;
            }
            if (method == "tools/call")
            {
                var key = RequestKey(id);
                var callParams = request.TryGetProperty("params", out var givenParams) ? givenParams : default;
                var localCall = ToolRegistry.IsFastLocalCall(callParams);
                var limit = localCall ? MaximumLocalCalls : MaximumRunningCalls;
                var occupied = localCall ? Volatile.Read(ref localRunning) : Volatile.Read(ref externalRunning);
                if (occupied >= limit)
                {
                    Send(new { jsonrpc = "2.0", id, error = new { code = -32000, message = $"KillerMCP is already running {limit} calls in this tool group. Try again when one finishes." } });
                    return;
                }
                var source = new CancellationTokenSource();
                if (!running.TryAdd(key, source))
                {
                    source.Dispose();
                    Send(new { jsonrpc = "2.0", id, error = new { code = -32600, message = "A request with this id is still running." } });
                    return;
                }
                if (localCall) Interlocked.Increment(ref localRunning);
                else Interlocked.Increment(ref externalRunning);
                async Task ExecuteCallAsync()
                {
                    try
                    {
                        if (!localCall) await adaptersReady.ConfigureAwait(false);
                        var listChanged = false;
                        var toolName = callParams.ValueKind == JsonValueKind.Object && callParams.TryGetProperty("name", out var named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;
                        object result;
                        if (ToolSession.Handles(toolName))
                        {
                            var hasArguments = callParams.TryGetProperty("arguments", out var given) && given.ValueKind != JsonValueKind.Null;
                            if (hasArguments && given.ValueKind != JsonValueKind.Object) throw new McpRequestException(-32602, "tools/call arguments must be an object.");
                            var value = session.Call(toolName!, hasArguments ? given : EmptyArguments, ToolRegistry.Tools, out listChanged);
                            result = value is ToolSession.DiscoveryError error
                                ? new { content = new[] { new { type = "text", text = error.Text } }, isError = true }
                                : new { content = new[] { new { type = "text", text = ReadableJson.Serialize(value, json) } } };
                        }
                        else if (ToolSession.IsRunner(toolName))
                        {
                            var hasArguments = callParams.TryGetProperty("arguments", out var given) && given.ValueKind != JsonValueKind.Null;
                            if (hasArguments && given.ValueKind != JsonValueKind.Object) throw new McpRequestException(-32602, "tools/call arguments must be an object.");
                            result = ToolSession.RunnerTarget(toolName!, hasArguments ? given : EmptyArguments, ToolRegistry.Tools, out var inner) is { } refusal
                                ? new { content = new[] { new { type = "text", text = refusal } }, isError = true }
                                : await ToolRegistry.CallAsync(inner, json, source.Token).ConfigureAwait(false);
                        }
                        else result = await ToolRegistry.CallAsync(callParams, json, source.Token).ConfigureAwait(false);
                        // The notice goes before the reply, so a client that lists again after the reply sees the new list.
                        // Only a client that finished the handshake, or one that opened a subscription, can take notices.
                        if (listChanged && !standalone && Volatile.Read(ref initialized))
                            Send(new { jsonrpc = "2.0", method = "notifications/tools/list_changed" });
                        if (listChanged)
                            foreach (var listener in listeners.Values)
                                Send(new { jsonrpc = "2.0", method = "notifications/tools/list_changed", @params = new { _meta = ProtocolVersions.Subscription(listener) } });
                        // A cancelled request gets no reply, and a result too large to send is an error instead.
                        if (!source.IsCancellationRequested)
                        {
                            var reply = JsonSerializer.Serialize(Reply(id, result, standalone), json);
                            if (reply.Length <= MaximumResultCharacters) lock (outputGate) Console.WriteLine(reply);
                            else Send(Reply(id, new { content = new[] { new { type = "text", text = $"The result is larger than {MaximumResultCharacters / 1024 / 1024} MiB, so it was not sent. Ask for less, such as fewer pages or a lower limit." } }, isError = true }, standalone));
                        }
                    }
                    catch (Exception exception)
                    {
                        if (!source.IsCancellationRequested) Send(Failure(id, exception));
                    }
                    finally
                    {
                        running.TryRemove(key, out _);
                        if (localCall) Interlocked.Decrement(ref localRunning);
                        else Interlocked.Decrement(ref externalRunning);
                        source.Dispose();
                    }
                }
                // Windows pipe readers can occupy pool workers while app processes wait. These few
                // bounded local operations have their own slots so that they still answer promptly.
                Track(localCall
                    ? Task.Factory.StartNew(ExecuteCallAsync, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap()
                    : Task.Run(ExecuteCallAsync));
                return;
            }
            if (method == "tools/list" && !adaptersReady.IsCompleted)
            {
                if (Volatile.Read(ref waitingLists) >= MaximumWaitingLists)
                {
                    Send(new { jsonrpc = "2.0", id, error = new { code = -32000, message = "The tool catalog is loading. Retry after a pending list request finishes." } });
                    return;
                }
                Interlocked.Increment(ref waitingLists);
                Track(Task.Run(async () =>
                {
                    try
                    {
                        await adaptersReady.ConfigureAwait(false);
                        Send(Reply(id, new { tools = session.Listed(ToolRegistry.Tools) }, standalone, cacheable: true, fresh: listFresh));
                    }
                    catch (Exception exception) { Send(Failure(id, exception)); }
                    finally { Interlocked.Decrement(ref waitingLists); }
                }));
                return;
            }
            // A client may ask for anything, including methods this server never advertised, so one
            // request must never end the process. Failures go back as JSON-RPC errors on that id.
            try
            {
                if (method == "subscriptions/listen" && standalone)
                {
                    Listen(id, request);
                    return;
                }
                string Instructions() => "Use KillerMCP tools by task. Exact tool names are optional when the request is clear." + session.Instruction() + UpdateChecker.Instruction(BuiltInTools.Status);
                object result = method switch
                {
                    "initialize" when !standalone => new { protocolVersion = ProtocolVersions.Agree(request), capabilities, serverInfo, instructions = Instructions() },
                    "ping" when !standalone => new { },
                    "server/discover" when standalone => new { supportedVersions = ProtocolVersions.Supported, capabilities, instructions = Instructions() },
                    "tools/list" => new { tools = session.Listed(ToolRegistry.Tools) },
                    _ => throw new McpRequestException(-32601, $"Method not found: {method}"),
                };
                Send(Reply(id, result, standalone, cacheable: true, fresh: method == "tools/list" ? listFresh : null));
            }
            catch (Exception exception)
            {
                Send(Failure(id, exception));
            }
        }
        // The client closed the connection, so nobody is waiting for the remaining calls.
        // App discovery can still be waiting on an app that hangs. Stopping it first lets calls waiting for the
        // tool list finish instead of holding the host open, and no such app outlives the host.
        AppProcesses.StopAll();
        foreach (var source in running.Values)
        {
            try { source.Cancel(); } catch (ObjectDisposedException) { }
        }
        Task[] remaining;
        lock (calls) remaining = [.. calls];
        Task.WaitAll(remaining, TimeSpan.FromSeconds(10));
        // A KillerBench repair that started keeps running to its own time limit, which is up to four hours for
        // some repairs. The host stays until it ends, with no limit of its own, so it keeps the one-repair hold
        // that stops another window from starting a second repair, and records the result and any
        // uncertain-result lock. The repair's own limit and the approval window's five minutes bound the wait.
        KillerBenchRepairJobs.WaitForRunning(Timeout.InfiniteTimeSpan);
    }

    // The id to answer an unreadable request on: its own when that can be read, otherwise null as JSON-RPC asks.
    // False means the message is a notification, which never gets an answer.
    private static bool ReadableId(JsonElement request, out JsonElement? id)
    {
        id = null;
        try
        {
            if (!request.TryGetProperty("id", out var given)) return false;
            if (given.ValueKind == JsonValueKind.Number || given.ValueKind == JsonValueKind.String && given.GetString() is not null) id = given;
        }
        catch (InvalidOperationException) { }
        return true;
    }

    private static string RequestKey(JsonElement id) => id.ValueKind == JsonValueKind.String
        ? "string:" + id.GetString()
        : id.GetRawText();

    private static async Task RegisterAdaptersAsync(Task<IReadOnlyList<AppAdapter>> adapters) =>
        ToolRegistry.SetAdapters(await adapters.ConfigureAwait(false));

    /// <summary>
    /// Reads UTF-8 lines from a stream without ever holding more than the limit. A longer line is skipped to
    /// its end and reported as <see cref="Oversized"/>.
    /// </summary>
    private sealed class BoundedLineReader(Stream stream, int limit) : IDisposable
    {
        public static readonly string Oversized = new('\0', 1);
        private readonly byte[] buffer = new byte[64 * 1024];
        private readonly MemoryStream line = new();
        private int position;
        private int length;

        public string? ReadLine()
        {
            line.SetLength(0);
            var skipping = false;
            while (true)
            {
                if (position == length)
                {
                    length = stream.Read(buffer, 0, buffer.Length);
                    position = 0;
                    if (length == 0) return skipping ? Oversized : line.Length > 0 ? Decode() : null;
                }
                var end = Array.IndexOf(buffer, (byte)'\n', position, length - position);
                var stop = end < 0 ? length : end;
                if (!skipping)
                {
                    if (line.Length + (stop - position) > limit)
                    {
                        skipping = true;
                        line.SetLength(0);
                    }
                    else
                    {
                        line.Write(buffer, position, stop - position);
                    }
                }
                position = end < 0 ? length : end + 1;
                if (end >= 0) return skipping ? Oversized : Decode();
            }
        }

        private string Decode()
        {
            var bytes = line.GetBuffer().AsSpan(0, (int)line.Length);
            if (bytes.Length > 0 && bytes[^1] == (byte)'\r') bytes = bytes[..^1];
            return Encoding.UTF8.GetString(bytes);
        }

        public void Dispose() => line.Dispose();
    }
}
