using System;
using System.IO;
using System.Diagnostics;
namespace HarnessPanel {
    internal static class ClientWindow {
        internal static bool IsCodex(string path){
            if(String.IsNullOrEmpty(path))return false;
            string store=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","OpenAI.Codex_");
            if(path.StartsWith(store,StringComparison.OrdinalIgnoreCase) &&
                (path.EndsWith(@"\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase)||path.EndsWith(@"\app\Codex.exe",StringComparison.OrdinalIgnoreCase)))return true;
            string root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return path.Equals(Path.Combine(root,@"Programs\Codex\Codex.exe"),StringComparison.OrdinalIgnoreCase) ||
                   path.Equals(Path.Combine(root,@"OpenAI\Codex\Codex.exe"),StringComparison.OrdinalIgnoreCase);
        }
        internal static long RunningSince(){
            using(var self=Process.GetCurrentProcess()){
                // Electron may have no visible window. Identify the oldest matching
                // desktop process, independent of renderer churn or recycled PIDs.
                long found=0;
                foreach(var name in new[]{"ChatGPT","Codex"})
                    foreach(var p in Process.GetProcessesByName(name))using(p){
                        try{
                            if(p.SessionId!=self.SessionId || !IsCodex(p.MainModule.FileName))continue;
                            long start=p.StartTime.ToUniversalTime().Ticks;
                            if(found==0 || start<found)found=start;
                        }catch{}
                    }
                return found;
            }
        }
    }
}
