using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace HarnessPanel {
internal sealed class Release {
    internal const string FeedName="Desk-win-x64.feed",PatchName="Desk-win-x64.patch.zip";
    const string Releases="https://github.com/Tylerye/codex-desk/releases/";
    internal const int MaxFeed=4096,MaxPatch=16*1024*1024;
    internal static readonly Version Current=Version.Parse(FileVersionInfo.GetVersionInfo(typeof(Release).Assembly.Location).ProductVersion);
    internal Version version;
    internal int length;
    internal string digest,runtime;
    internal byte[] feed;
#if !SKY_RENEW
    internal bool Compatible{get{return runtime==ReleaseRuntime.Id && runtime!=new string('0',64);}}
#endif
    internal bool NewerThan(Version local){return version>local;}
    internal static string Hash(byte[] data){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
    }
    internal static Release Parse(byte[] raw){
        return Parse(raw,new RSAParameters{Modulus=Convert.FromBase64String(ReleaseKey.Modulus),Exponent=new byte[]{1,0,1}});
    }
    internal static Release Parse(byte[] raw,RSAParameters publicKey){
        if(raw.Length>MaxFeed || raw.Any(b=>b>127))throw new InvalidDataException();
        var lines=Encoding.ASCII.GetString(raw).Split('\n');
        if(lines.Length!=2)throw new InvalidDataException();
        using(var rsa=new RSACng()){
            rsa.ImportParameters(publicKey);
            if(!rsa.VerifyData(Encoding.ASCII.GetBytes(lines[0]),Convert.FromBase64String(lines[1]),
                HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))throw new InvalidDataException();
        }
        if(!Regex.IsMatch(lines[0],@"\ADeskPatch1 [0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4} [A-F0-9]{64} [0-9]{1,8} [A-F0-9]{64}\z"))
            throw new InvalidDataException();
        string[] values=lines[0].Split(' ');
        int size=Int32.Parse(values[3]);
        var v=Version.Parse(values[1]);
        if(size<1 || size>MaxPatch || v.ToString()!=values[1])throw new InvalidDataException();
        return new Release{version=v,runtime=values[2],length=size,digest=values[4],feed=raw};
    }
#if !SKY_RENEW
    internal static bool Allowed(Uri uri){
        return uri!=null && uri.IsAbsoluteUri && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
            (uri.Host=="github.com" && uri.AbsolutePath.StartsWith("/Tylerye/codex-desk/releases/",StringComparison.OrdinalIgnoreCase)
            || uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com");
    }
    static async Task<byte[]> Fetch(string address,int limit,bool allowMissing,CancellationToken token){
        using(var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false})
        using(var http=new HttpClient(handler))
        using(var stop=CancellationTokenSource.CreateLinkedTokenSource(token)){
            stop.CancelAfter(TimeSpan.FromSeconds(30));
            http.DefaultRequestHeaders.UserAgent.ParseAdd("CodexDesk-Update");
            var uri=new Uri(address);
            for(int redirects=0;redirects<=4;redirects++){
                if(!Allowed(uri))throw new InvalidDataException();
                using(var reply=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,stop.Token).ConfigureAwait(false)){
                    if(reply.StatusCode==HttpStatusCode.NotFound && allowMissing)return null;
                    if((int)reply.StatusCode>=300 && (int)reply.StatusCode<400 && reply.Headers.Location!=null){
                        uri=new Uri(uri,reply.Headers.Location);continue;
                    }
                    reply.EnsureSuccessStatusCode();
                    if(reply.Content.Headers.ContentLength>limit)throw new InvalidDataException();
                    using(var source=await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(var cancel=stop.Token.Register(()=>source.Dispose()))
                    using(var dest=new MemoryStream()){
                        var buffer=new byte[32768];int n;
                        while((n=await source.ReadAsync(buffer,0,buffer.Length,stop.Token).ConfigureAwait(false))>0){
                            if(dest.Length+n>limit)throw new InvalidDataException();
                            dest.Write(buffer,0,n);
                        }
                        return dest.ToArray();
                    }
                }
            }
            throw new InvalidDataException();
        }
    }
    internal static async Task<Release> Latest(CancellationToken token){
        var data=await Fetch(Releases+"latest/download/"+FeedName,MaxFeed,true,token).ConfigureAwait(false);
        return data==null?null:Parse(data);
    }
    internal async Task<byte[]> Download(CancellationToken token){
        if(!Compatible || !NewerThan(Current))throw new InvalidDataException();
        var bytes=await Fetch(Releases+"download/v"+version+"/"+PatchName,length,false,token).ConfigureAwait(false);
        Check(bytes);return bytes;
    }
#endif
    internal void Check(byte[] bytes){
        if(bytes.Length!=length || Hash(bytes)!=digest)throw new InvalidDataException();
    }
}
internal static class Patch {
    // Only small replaceable binaries and their notices. No recursive extraction,
    // runtime, settings, account data, local marks or configurable destination.
    internal static readonly string[] Names={"Modules/Codex.Voice.exe","Modules/Skydive.Voice.exe","Engine/DeskEngine.dll",
        "LICENSE","NOTICE","START.md","THIRD_PARTY.md","CodexDesk.exe.config","CodexDesk.exe"};
    internal static Dictionary<string,byte[]> Unpack(Release release,byte[] data){
        release.Check(data);
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
            if(zip.Entries.Count!=Names.Length)throw new InvalidDataException();
            long total=0;
            foreach(var item in zip.Entries){
                string name=item.FullName;
                if(!Names.Contains(name) || files.ContainsKey(name) || item.Length<1 || item.Length>8*1024*1024 ||
                   (total+=item.Length)>32*1024*1024)throw new InvalidDataException();
                var bytes=new byte[(int)item.Length];
                using(var stream=item.Open()){
                    for(int at=0;at<bytes.Length;){
                        int n=stream.Read(bytes,at,bytes.Length-at);
                        if(n<=0)throw new InvalidDataException();
                        at+=n;
                    }
                    if(stream.ReadByte()!=-1)throw new InvalidDataException();
                }
                files.Add(name,bytes);
            }
        }
        return files;
    }
    internal static string FileAt(string dir,string name){
        var path=Path.Combine(dir,name.Replace('/','\\'));
        DeskPaths.RejectLinks(Path.GetDirectoryName(path));
        if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        return path;
    }
    internal static byte[] Read(string dir,string name,int max){
        var path=FileAt(dir,name);
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(stream.Length<=0 || stream.Length>max)throw new InvalidDataException();
            using(var memory=new MemoryStream()){stream.CopyTo(memory);return memory.ToArray();}
        }
    }
    internal static void Write(string path,byte[] data){
        using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            f.Write(data,0,data.Length);f.Flush(true);
        }
    }
    internal static string Staging(string root,Guid id){return Path.Combine(root,".desk-patch-"+id.ToString("N"));}
#if !SKY_RENEW
    internal static Release ReadPackage(string dir,out Dictionary<string,byte[]> files){
        var release=Release.Parse(Read(dir,Release.FeedName,Release.MaxFeed));
        if(!release.Compatible)throw new InvalidDataException();
        files=Unpack(release,Read(dir,Release.PatchName,release.length));
        return release;
    }
    internal static int Verify(string dir){
        Dictionary<string,byte[]> files;
        var release=ReadPackage(Path.GetFullPath(dir),out files);
        foreach(string name in Names)
            if(!Read(DeskPaths.AppRoot,name,8*1024*1024).SequenceEqual(files[name]))throw new InvalidDataException();
        Program.Report("Signed patch {0} matches {1} delivered files",release.version,files.Count);
        return release.version==Release.Current?0:1;
    }
    static string FreshName(int i){return i+".next";}
    static string SavedName(int i){return i+".previous";}
    internal static void Replace(string root,string stage,Dictionary<string,byte[]> files,Func<bool> verify){
        var changed=new List<int>();
        for(int i=0;i<Names.Length;i++){
            string name=Names[i];
            var current=Read(root,name,8*1024*1024);
            if(current.SequenceEqual(files[name]))continue;
            if(File.Exists(FileAt(stage,SavedName(i))))throw new IOException();
            Write(FileAt(stage,FreshName(i)),files[name]);changed.Add(i);
        }
        int done=0;
        try{
            foreach(int i in changed){
                File.Replace(FileAt(stage,FreshName(i)),FileAt(root,Names[i]),FileAt(stage,SavedName(i)));
                done++;
            }
            foreach(string name in Names)
                if(!Read(root,name,8*1024*1024).SequenceEqual(files[name]))throw new InvalidDataException();
            if(!verify())throw new InvalidDataException();
        }catch{
            for(int n=done-1;n>=0;n--){
                int i=changed[n];
                File.Replace(FileAt(stage,SavedName(i)),FileAt(root,Names[i]),null);
            }
            throw;
        }
    }
    internal static void Clean(string root,Guid id,bool success){
        string dir=Staging(root,id);
        try{
            if(!Directory.Exists(dir))return;
            DeskPaths.RejectLinks(dir);
            foreach(var file in new[]{Release.FeedName,Release.PatchName,"CodexDesk.exe","CodexDesk.exe.config"})
                File.Delete(FileAt(dir,file));
            for(int i=0;i<Names.Length;i++){
                File.Delete(FileAt(dir,FreshName(i)));
                if(success)File.Delete(FileAt(dir,SavedName(i)));
            }
            Directory.Delete(dir,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
#endif
}
}
