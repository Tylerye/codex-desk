using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CodexAccountSwitcher.Core;

internal sealed class UnknownChildException : IOException {
    internal UnknownChildException():base("Close independent Desktop children before switching."){}
}

internal static class DesktopProcessTree
{
    // Ancestry and ownership alone do not make a process part of Desktop.
    internal static bool IsComponent(string desktop,string? candidate){
        if(string.IsNullOrEmpty(candidate) || !Path.IsPathFullyQualified(candidate))return false;
        return String.Equals(desktop,candidate,StringComparison.OrdinalIgnoreCase) ||
            String.Equals(Path.Combine(Path.GetDirectoryName(desktop)!,"resources","codex.exe"),
                candidate,StringComparison.OrdinalIgnoreCase);
    }
    // Updated Store builds run these helpers outside the application package.
    // A path match only permits waiting for their exit, never terminating them.
    internal static bool WaitOnly(string? candidate,string local,string system){
        if(string.IsNullOrWhiteSpace(candidate) || !Path.IsPathFullyQualified(candidate) ||
            !string.Equals(Path.GetFullPath(candidate),candidate,StringComparison.OrdinalIgnoreCase))return false;
        if(!string.IsNullOrEmpty(system) &&
           (string.Equals(candidate,Path.Combine(system,"conhost.exe"),StringComparison.OrdinalIgnoreCase) ||
            string.Equals(candidate,Path.Combine(system,"OpenSSH","ssh.exe"),StringComparison.OrdinalIgnoreCase)))return true;
        if(string.IsNullOrEmpty(local))return false;
        string prefix=Path.Combine(local,"OpenAI","Codex")+Path.DirectorySeparatorChar;
        if(!candidate.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return false;
        string[] parts=candidate[prefix.Length..].ToLowerInvariant().Split('\\');
        static bool Build(string segment)=>segment.Length==16 && segment.All(Uri.IsHexDigit);
        if(parts.Length==3 && parts[0]=="bin" && Build(parts[1]))
            return parts[2] is "codex.exe" or "codex-code-mode-host.exe";
        if(parts.Length<5 || parts[0]!="runtimes" || parts[1]!="cua_node" ||
           !Build(parts[2]) || parts[3]!="bin")return false;
        return string.Join('\\',parts.Skip(4)) is "node_repl.exe" or
            @"node_modules\@oai\sky\bin\windows\swift\x64\codex-computer-use-swift.exe";
    }

    // Capture only descendants of the already matched Desktop processes. A separately
    // launched CLI may use the same codex.exe as Desktop's app-server and must survive.
    internal static HashSet<int> IncludeDescendants(List<Process> processes, List<SafeProcessHandle> pinnedHandles)
    {
        var waitOnly=new HashSet<int>();
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var process in processes)
        {
            try { if (!process.HasExited) pinnedHandles.Add(PinForExitVerification(process)); }
            catch (InvalidOperationException) when (process.HasExited) { }
            catch (Win32Exception) when (process.HasExited) { }
        }
        var roots = processes.Where(p=>!p.HasExited).Select(p=>p.MainModule?.FileName ??
            throw new UnknownChildException()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var children = ReadParentProcessIds().ToLookup(pair => pair.Parent, pair => pair.Id);
        var included = processes.Select(process => process.Id).ToHashSet();
        for (var index = 0; index < processes.Count; index++)
        {
            var parent = processes[index];
            if (parent.Id == Environment.ProcessId)
                throw new IOException("Codex Desktop contains the switcher process. Close Desktop manually before switching; the account was not changed.");
            if (parent.HasExited) continue;
            var parentStarted = parent.StartTime;
            foreach (var id in children[parent.Id])
            {
                if (included.Contains(id)) continue;
                Process? child = null;
                try
                {
                    child = Process.GetProcessById(id);
                    // Process.Handle asks for ALL_ACCESS, which sandbox runners deny.
                    // Pin identity with only the rights required for querying and waiting.
                    pinnedHandles.Add(PinForExitVerification(child));
                    // Parent PIDs in a snapshot can refer to an older process with a reused PID.
                    if (child.HasExited || child.StartTime < parentStarted) continue;
                    DesktopController.CheckOwner(child);
                    var image=child.MainModule?.FileName;
                    if(!roots.Any(root=>IsComponent(root,image))){
                        if(!WaitOnly(image,local,Environment.SystemDirectory))throw new UnknownChildException();
                        waitOnly.Add(id);
                    }
                    // A descendant of a passive helper is never a kill target.
                    if(waitOnly.Contains(parent.Id))waitOnly.Add(id);
                    processes.Add(child);
                    included.Add(id);
                    child = null;
                }
                catch (ArgumentException) when (child==null) { } // Exited before opening a handle.
                catch (InvalidOperationException) when (child?.HasExited == true) { }
                catch (Win32Exception) when (child?.HasExited == true) { }
                finally { child?.Dispose(); }
            }
        }
        return waitOnly;
    }

    internal static SafeProcessHandle PinForExitVerification(Process process)
    {
        const uint queryLimitedAndSynchronize = 0x00101000;
        var handle = OpenProcess(queryLimitedAndSynchronize, false, process.Id);
        if (!handle.IsInvalid) return handle;
        var error = Marshal.GetLastWin32Error();
        handle.Dispose();
        throw new Win32Exception(error);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    // The bridge is recreated between requests. A late helper may outlive its
    // parent, so an empty Desktop list alone cannot authorize the next handoff.
    internal static string RetryFolder(DesktopInstallation installation){
        string key=(installation.AppUserModelId ?? installation.Executable).ToUpperInvariant();
        string scope=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(key)));
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(!Path.IsPathFullyQualified(local))throw new IOException("Missing local profile.");
        string path=Path.Combine(local,"CodexDesk","handoff-"+scope);
        foreach(var part in new[]{Path.GetDirectoryName(path)!,path}){
            Directory.CreateDirectory(part);
            if((File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unexpected handoff link.");
        }
        return path;
    }

    private static void Remember(string folder, Process p){
        if(p.HasExited)return;
        long started=p.StartTime.ToUniversalTime().Ticks;
        string file=Path.Combine(folder,$"{p.Id}-{started}.wait");
        if(!File.Exists(file)){
            using var marker=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        }
    }

    internal static void RequireExited(string folder){
        foreach(var file in Directory.EnumerateFiles(folder,"*.wait")){
            var id=Path.GetFileNameWithoutExtension(file).Split('-');
            if(id.Length!=2 || !int.TryParse(id[0],out int pid) || pid<=0 ||
               !long.TryParse(id[1],out long started) || started<=0 ||
               (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0 || new FileInfo(file).Length!=0)
                throw new IOException("Invalid handoff marker.");
            Process? p;
            try{p=Process.GetProcessById(pid);}
            catch(ArgumentException){p=null;}
            using(p){
                try{
                    if(p!=null && !p.HasExited && p.StartTime.ToUniversalTime().Ticks==started){
                        DesktopController.CheckOwner(p);
                        if(!p.HasExited)throw new UnknownChildException();
                    }
                }catch(InvalidOperationException) when(p?.HasExited==true){}
                catch(Win32Exception) when(p?.HasExited==true){}
            }
            File.Delete(file);
        }
    }

    internal static void TrackHelpers(string folder,List<Process> processes,HashSet<int> waitOnly){
        foreach(var p in processes.Where(p=>waitOnly.Contains(p.Id))){
            try{Remember(folder,p);}
            catch(InvalidOperationException) when(p.HasExited){}
            catch(Win32Exception) when(p.HasExited){}
        }
    }

    internal static void VerifyNoLateChildren(HashSet<int> pinned,IEnumerable<(int Id,int Parent)>? snapshot=null,string? folder=null){
        var late=(snapshot??ReadParentProcessIds()).Where(p=>pinned.Contains(p.Parent) && !pinned.Contains(p.Id)).ToList();
        if(late.Count==0)return;
        if(folder!=null){
            foreach(var entry in late){
                Process? child;
                try{child=Process.GetProcessById(entry.Id);}
                catch(ArgumentException){continue;}
                using(child){
                    try{Remember(folder,child);}
                    catch(InvalidOperationException) when(child.HasExited){}
                    catch(Win32Exception) when(child.HasExited){}
                }
            }
        }
        throw new IOException("A new Desktop child is still running. Close Desktop manually before switching.");
    }

    private static List<(int Id, int Parent)> ReadParentProcessIds()
    {
        using var snapshot = CreateToolhelp32Snapshot(2 /* TH32CS_SNAPPROCESS */, 0);
        if (snapshot.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
        var result = new List<(int, int)>();
        if (!Process32FirstW(snapshot, ref entry)) throw new Win32Exception(Marshal.GetLastWin32Error());
        do { result.Add(((int)entry.ProcessId, (int)entry.ParentProcessId)); }
        while (Process32NextW(snapshot, ref entry));
        var error = Marshal.GetLastWin32Error();
        if (error != 18 /* ERROR_NO_MORE_FILES */) throw new Win32Exception(error);
        return result;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        internal uint Size, Usage, ProcessId;
        internal UIntPtr DefaultHeapId;
        internal uint ModuleId, Threads, ParentProcessId;
        internal int BasePriority;
        internal uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string? Executable;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry entry);
}
