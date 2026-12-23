using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CodexAccountSwitcher.Core;

/// Thin stdio transport to the exact Swift core used by macOS.
public sealed class CoreClient : IAccountClient, IAsyncDisposable
{
    private readonly Process process;
    private readonly SynchronizationContext context;
    private readonly SemaphoreSlim writeLock = new(1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource> pending = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task reader;
    private readonly Task stderr;
    private readonly DesktopController desktop = new(ct => DesktopController.DiscoverAsync(null, ct));
    private int nextID;
    private bool timedOut;
    public AccountSnapshot State { get; private set; } = AccountSnapshot.Empty;
    public event Action? Changed;

    public CoreClient(string hostPath, string dataPath, string? activeHome = null, bool discoverCli = false)
    {
        context = SynchronizationContext.Current ?? new SynchronizationContext();
        var start = new ProcessStartInfo(hostPath) {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(hostPath)!
        };
        start.Environment["CODEX_SWITCHER_DATA_HOME"] = dataPath;
        if (activeHome != null) start.Environment["CODEX_HOME"] = activeHome;
        if(discoverCli){
            string? cli=CliDiscovery.Find(Environment.GetEnvironmentVariable("CODEX_CLI_PATH"));
            start.Environment["DESK_CLI_DISABLED"]=cli==null?"1":"0";
            if(cli==null)start.Environment.Remove("CODEX_CLI_PATH");
            else start.Environment["CODEX_CLI_PATH"]=cli;
        }
        start.Environment["PATH"] = Path.GetDirectoryName(hostPath) + ";" + Environment.GetEnvironmentVariable("PATH");
        Guard.Prepare(start);
        process = Process.Start(start) ?? throw new IOException("The shared account core could not start.");
        stderr = Task.Run(async () => {
            var buffer = new char[2048];
            while (await process.StandardError.ReadAsync(buffer.AsMemory(), lifetime.Token) > 0) { }
        });
        reader = ReadAsync();
    }

    public Task InitializeAsync(bool importConfirmed = false,string? proof=null) =>
        SendAsync(new { command = "initializeVerified", value = importConfirmed, proof });
    public Task RemoveAsync(Guid accountID,bool value,string? proof) =>
        SendAsync(new { command = "remove", accountID, value, proof });
    public Task CommandAsync(string command, Guid? accountID = null, bool? value = null, string? language = null)
        => SendAsync(new { command, accountID, value, language });

    private async Task SendAsync(object command)
    {
        var id = Interlocked.Increment(ref nextID);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = completion;
        try {
            var message = JsonSerializer.SerializeToNode(command)!.AsObject();
            message["id"] = id;
            var deadline=TimeSpan.FromSeconds(message["command"]?.ToString() switch {
                "switch"=>90,"initializeVerified"=>45,"cancelAdd"=>5,_=>30
            });
            await WriteAsync(message).WaitAsync(TimeSpan.FromSeconds(5));
            await completion.Task.WaitAsync(deadline);
        } catch(TimeoutException){timedOut=true;throw;}
        finally { pending.TryRemove(id, out _); }
    }

    private async Task WriteAsync(object message)
    {
        await writeLock.WaitAsync(lifetime.Token);
        try {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message));
            await process.StandardInput.FlushAsync(lifetime.Token);
        } finally { writeLock.Release(); }
    }

    private async Task ReadAsync()
    {
        Exception failure = new IOException("The shared account core stopped.");
        try {
            while (await process.StandardOutput.ReadLineAsync(lifetime.Token) is { } line) {
                using var document = JsonDocument.Parse(line);
                var message = document.RootElement;
                switch (message.GetProperty("kind").GetString()) {
                    case "snapshot":
                        var state = message.GetProperty("state").Deserialize<AccountSnapshot>(AccountSnapshot.JsonOptions)
                            ?? throw new IOException("Invalid account state.");
                        context.Post(_ => { State = state; Changed?.Invoke(); }, null);
                        break;
                    case "completed":
                        if (pending.TryRemove(message.GetProperty("id").GetInt32(), out var completion)) {
                            if (message.TryGetProperty("error", out var error)) completion.TrySetException(new IOException(error.GetString()));
                            else completion.TrySetResult();
                        }
                        break;
                    case "platform":
                        _ = HandlePlatformAsync(message.Clone());
                        break;
                    case "protocolError": throw new IOException("The shared core protocol failed.");
                }
            }
        } catch (Exception ex) { failure = ex; }
        finally {
            foreach (var completion in pending.Values) completion.TrySetException(failure);
            if (!lifetime.IsCancellationRequested)
                context.Post(_ => { State = State with { Error = failure.Message }; Changed?.Invoke(); }, null);
        }
    }

    private async Task HandlePlatformAsync(JsonElement message)
    {
        string? error = null;
        try {
            switch (message.GetProperty("method").GetString()) {
                case "openBrowser":
                    Guard.OpenLogin(message.GetProperty("url").GetString());
                    break;
                case "closeDesktop":
                    Guard.BeforeClose();
                    await Guard.Desktop(true, () => desktop.CloseAsync(lifetime.Token));
                    break;
                case "reopenDesktop":
                    await Guard.Desktop(false, () => desktop.OpenAsync(lifetime.Token));
                    break;
                default: throw new IOException("Unknown platform operation.");
            }
        } catch (Exception ex) { error = ex.Message; }
        try { await WriteAsync(new { command = "platformReply", id = message.GetProperty("id").GetInt32(), error }); }
        catch (Exception) when (lifetime.IsCancellationRequested || process.HasExited) { }
    }

    public async ValueTask DisposeAsync()
    {
        try { await Task.Run(()=>process.StandardInput.Close()).WaitAsync(TimeSpan.FromSeconds(2)); }
        catch(IOException) { } catch(TimeoutException){timedOut=true;}
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (TimeoutException) { if (!timedOut && !process.HasExited) process.Kill(entireProcessTree: true); }
        lifetime.Cancel();
        try { await Task.WhenAll(reader, stderr).WaitAsync(TimeSpan.FromSeconds(3)); } catch (OperationCanceledException) { } catch (TimeoutException) { }
        process.Dispose(); lifetime.Dispose(); writeLock.Dispose();
    }
}
