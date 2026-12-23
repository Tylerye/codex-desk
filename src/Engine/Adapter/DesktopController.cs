using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace CodexAccountSwitcher.Core;

internal sealed class ForeignDesktopException : IOException {
    public ForeignDesktopException():base("Close Codex in the other Windows session first."){}
}

public sealed record DesktopInstallation(string Executable, string? AppUserModelId = null);

public sealed class DesktopController(Func<CancellationToken, Task<DesktopInstallation>> discover)
{
    private const int ErrorInsufficientBuffer = 122;
    private const int ErrorSuccess = 0;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(SafeProcessHandle process, ref uint length, StringBuilder? appUserModelId);

    public static async Task<DesktopInstallation> DiscoverAsync(string? explicitPath, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            var full = Path.GetFullPath(explicitPath);
            if (!File.Exists(full) || !Path.GetExtension(full).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                throw new FileNotFoundException("The configured Codex Desktop executable was not found.");
            return new(full);
        }
        // The Store package executable may be named ChatGPT.exe. Discover from the manifest;
        // process-name matching alone can close unrelated apps or a codex.exe CLI.
        const string script = "[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false); $p = Get-AppxPackage -Name OpenAI.Codex | Select-Object -First 1; if ($p) { [xml]$m = Get-Content -LiteralPath (Join-Path $p.InstallLocation 'AppxManifest.xml'); $a = @($m.Package.Applications.Application)[0]; @{ executable = (Join-Path $p.InstallLocation $a.Executable); appId = ($p.PackageFamilyName + '!' + $a.Id) } | ConvertTo-Json -Compress }";
        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        var info = new ProcessStartInfo(powershell) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        info.ArgumentList.Add("-NoProfile"); info.ArgumentList.Add("-NonInteractive");
        info.ArgumentList.Add("-Command"); info.ArgumentList.Add(script);
        using var process = Process.Start(info) ?? throw new IOException("Could not inspect the Codex Desktop installation.");
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var errors = process.StandardError.ReadToEndAsync(ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { if (!process.HasExited) process.Kill(); throw; }
        var json = await output; await errors;
        if (process.ExitCode != 0) throw new IOException("Could not inspect the Codex Desktop installation.");
        if (!string.IsNullOrWhiteSpace(json))
        {
            using var document = JsonDocument.Parse(json);
            var path = document.RootElement.GetProperty("executable").GetString();
            if (path != null && File.Exists(path)) return new(path, document.RootElement.GetProperty("appId").GetString());
        }
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var relative in new[] { @"Programs\Codex\Codex.exe", @"OpenAI\Codex\Codex.exe" })
        {
            var path = Path.Combine(local, relative);
            if (File.Exists(path)) return new(path);
        }
        throw new FileNotFoundException("Codex Desktop was not found. Install Codex Desktop before switching.");
    }

    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool OpenProcessToken(SafeProcessHandle process,uint access,out Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token);

    internal static bool SameOwner(int session,int current,bool equalUser)=>session==current && equalUser;
    internal static void CheckOwner(Process process){
        using var self=Process.GetCurrentProcess();
        using var handle=OpenProcess(0x1000,false,process.Id);
        if(handle.IsInvalid || !OpenProcessToken(handle,8,out var token))throw new ForeignDesktopException();
        using(token)
        using(var user=new System.Security.Principal.WindowsIdentity(token.DangerousGetHandle()))
        using(var current=System.Security.Principal.WindowsIdentity.GetCurrent()){
            if(!SameOwner(process.SessionId,self.SessionId,user.User!=null && current.User!=null && user.User.Equals(current.User)))
                throw new ForeignDesktopException();
        }
    }

    internal static bool SelectDesktop(bool? matches,Action ownerCheck){
        if(!matches.HasValue)throw new IOException("Cannot identify Desktop process.");
        if(!matches.Value)return false;
        ownerCheck();
        return true;
    }

    private static List<Process> FindDesktopProcesses(DesktopInstallation installation)
    {
        var result = new List<Process>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(installation.Executable)))
        {
            try
            {
                if (!process.HasExited){
                    if(SelectDesktop(MatchesInstallation(process,installation),()=>CheckOwner(process))){result.Add(process);continue;}
                }
            }
            catch (IOException){process.Dispose();foreach(var match in result)match.Dispose();throw;}
            catch (System.ComponentModel.Win32Exception)
            {
                process.Dispose();
                foreach (var match in result) match.Dispose();
                throw new IOException("Could not inspect a matching Desktop process. Close Codex Desktop manually before switching.");
            }
            catch (InvalidOperationException) when (process.HasExited) { }
            catch { process.Dispose();foreach(var match in result)match.Dispose();throw; }
            process.Dispose();
        }
        return result;
    }

    internal static bool MatchesInstallation(Process process, DesktopInstallation installation)
    {
        // AUMIDs stay stable across Store package versions; a running app can retain its old install path after an update.
        if (installation.AppUserModelId is { } expectedAppUserModelId &&
            ReadApplicationUserModelId(process) is { } actualAppUserModelId)
            return string.Equals(actualAppUserModelId, expectedAppUserModelId, StringComparison.OrdinalIgnoreCase);

        var path=process.MainModule?.FileName;
        if(string.IsNullOrWhiteSpace(path))throw new IOException("Unknown Desktop executable.");
        return string.Equals(path, installation.Executable, StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern SafeProcessHandle OpenProcess(uint rights,bool inherit,int id);
    private static string? ReadApplicationUserModelId(Process process)
    {
        using var query=OpenProcess(0x1000,false,process.Id);
        if(query.IsInvalid)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        uint length = 0;
        var result = GetApplicationUserModelId(query, ref length, null);
        if (result is 15700 or 15703) return null; // No package or application identity
        if (result != ErrorInsufficientBuffer || length == 0) throw new System.ComponentModel.Win32Exception(result);

        var value = new StringBuilder((int)length);
        result = GetApplicationUserModelId(query, ref length, value);
        if (result != ErrorSuccess || value.Length==0) throw new System.ComponentModel.Win32Exception(result);
        return value.ToString();
    }

    public Task CloseAsync(CancellationToken cancellationToken) => CloseAsync(cancellationToken, TimeSpan.FromSeconds(30));

    internal async Task CloseAsync(CancellationToken cancellationToken, TimeSpan exitTimeout)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Store package paths are versioned, so resolve the executable for every handoff.
        var installation = await discover(cancellationToken);
        var processes = FindDesktopProcesses(installation);
        var pinnedHandles = new List<SafeProcessHandle>();
        try
        {
            string retry=DesktopProcessTree.RetryFolder(installation);
            DesktopProcessTree.RequireExited(retry);
            if (processes.Count == 0) return;
            // Validate the tree before asking any window to close. Keep all
            // handles pinned until Desktop and its known helpers have exited.
            int desktopCount=processes.Count;
            var waitOnly=DesktopProcessTree.IncludeDescendants(processes, pinnedHandles);
            DesktopProcessTree.TrackHelpers(retry,processes,waitOnly);
            cancellationToken.ThrowIfCancellationRequested();
            var stopwatch = Stopwatch.StartNew();
            bool requested=false;
            foreach(var desktop in processes.Take(desktopCount)){
                try{if(!desktop.HasExited)requested |= desktop.CloseMainWindow();}
                catch(InvalidOperationException) when(desktop.HasExited){}
            }
            if(requested){
                while(stopwatch.ElapsedMilliseconds<1500 && stopwatch.Elapsed<exitTimeout &&
                    processes.Take(desktopCount).Any(p=>!p.HasExited))
                    await Task.Delay(75,cancellationToken);
                // A child may have appeared in response to the close request.
                DesktopProcessTree.VerifyNoLateChildren(processes.Select(p=>p.Id).ToHashSet(),folder:retry);
            }
            foreach (var process in processes)
            {
                if(waitOnly.Contains(process.Id))continue;
                cancellationToken.ThrowIfCancellationRequested();
                try { if (!process.HasExited) process.Kill(); }
                catch (InvalidOperationException) when (process.HasExited) { }
                catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
            }
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var remaining = FindDesktopProcesses(installation);
                var count = remaining.Count;
                foreach (var process in remaining) process.Dispose();
                if (count == 0 && processes.All(process => process.HasExited)) {
                    // Handles still pin the original IDs. Never kill a child first seen after shutdown.
                    DesktopProcessTree.VerifyNoLateChildren(processes.Select(p=>p.Id).ToHashSet(),folder:retry);
                    DesktopProcessTree.RequireExited(retry);
                    return;
                }
                if (stopwatch.Elapsed > exitTimeout)
                    throw new TimeoutException($"Codex Desktop or its child processes did not exit within {exitTimeout.TotalSeconds:g} seconds. Close them manually before switching; the account was not changed.");
                await Task.Delay(200, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or AggregateException)
        {
            throw new IOException("Could not terminate Codex Desktop and its child processes. Close them manually before switching; the account was not changed.", ex);
        }
        finally
        {
            foreach (var handle in pinnedHandles) handle.Dispose();
            foreach (var process in processes) process.Dispose();
        }
    }

    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var installation = await discover(cancellationToken);
        var info = installation.AppUserModelId == null
            ? new ProcessStartInfo(installation.Executable) { UseShellExecute = true }
            : new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
                { UseShellExecute = false, CreateNoWindow = true };
        if (installation.AppUserModelId != null) info.ArgumentList.Add("shell:AppsFolder\\" + installation.AppUserModelId);
        using var launched = Process.Start(info) ?? throw new IOException("Codex Desktop could not be opened; the selected account remains active.");
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < TimeSpan.FromSeconds(15))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var running = FindDesktopProcesses(installation);
            var count = running.Count;
            foreach (var process in running) process.Dispose();
            if (count > 0) return;
            await Task.Delay(250, cancellationToken);
        }
        throw new IOException("Codex Desktop did not start within 15 seconds. Open it manually; the selected account remains active.");
    }
}
