#requires -Version 7.4
# Simulate a browser that wrote the new credential but has not returned account/read.
param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference='Stop'
$native=(Resolve-Path -LiteralPath "$Path/Engine/Native/SwitcherHost.exe").Path
$work=[IO.Directory]::CreateTempSubdirectory('Desk-Interrupt-').FullName
$cli="$work\fixture.exe"
$store="$work\store"
$homeDir=[IO.Directory]::CreateDirectory("$work\home").FullName
$registry="$store\accounts.json"
[IO.File]::WriteAllText("$work\fixture.cs",@'
using System;
using System.IO;
class Fixture {
    static void Main(){
        string root=Environment.GetEnvironmentVariable("DESK_FIXTURE");
        string home=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(String.IsNullOrEmpty(root)||!Path.GetFullPath(home).StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))return;
        string line;
        while((line=Console.ReadLine())!=null){
            if(line.Contains("\"initialize\""))Console.WriteLine("{\"id\":0,\"result\":{}}");
            if(line.Contains("rateLimits"))Console.WriteLine("{\"id\":1,\"result\":{}}");
            if(line.Contains("login") && line.Contains("start")){
                Console.WriteLine("{\"id\":1,\"result\":{\"authUrl\":\"https://auth.openai.com/?fixture=1\"}}");
                File.Copy(Path.Combine(root,"test-input"),Path.Combine(home,"auth.json"));
                Console.WriteLine("{\"method\":\"account/login/completed\",\"params\":{\"success\":true}}");
            }
            if(line.Contains("read")){
                File.WriteAllText(Path.Combine(root,"reading"),"ready");
                System.Threading.Thread.Sleep(3500);
            }
        }
    }
}
'@)
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo "/out:$cli" "$work\fixture.cs"
if($LASTEXITCODE){throw 'Fixture compilation failed'}
function New-DeskExample([string]$key){
    $claims=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('{"email":"fixture@example.com"}'))
    @{auth_mode='chatgpt';tokens=@{account_id=$key;id_token="x.$claims.x";access_token='sample';refresh_token='sample'}} | ConvertTo-Json -Compress
}
function Read-DeskEvent($process){
    $line=$process.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(8)).GetAwaiter().GetResult()
    if(!$line){throw 'Unexpected host exit'}
    $line|ConvertFrom-Json
}
if(!('DeskRootLock' -as [type])){
    Add-Type -TypeDefinition @'
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class DeskRootLock {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    public static extern SafeFileHandle CreateFile(string path,uint access,uint share,
        System.IntPtr security,uint mode,uint flags,System.IntPtr template);
}
'@
}
function Invoke-DeskInterruption([string]$mode){
    $start=[Diagnostics.ProcessStartInfo]::new($native)
    $start.WorkingDirectory=Split-Path $native
    $start.UseShellExecute=$false
    $start.RedirectStandardOutput=$start.RedirectStandardInput=$start.RedirectStandardError=$start.CreateNoWindow=$true
    $start.StandardInputEncoding=[Text.UTF8Encoding]::new($false)
    $start.Environment['CODEX_CLI_PATH']=$cli
    $start.Environment['DESK_CLI_DISABLED']='0'
    $start.Environment['CODEX_HOME']=$homeDir
    $start.Environment['CODEX_SWITCHER_DATA_HOME']=$store
    $start.Environment['LOCALAPPDATA']=$work
    $start.Environment['DESK_FIXTURE']=$work
    $process=[Diagnostics.Process]::Start($start)
    $held=$null
    try{
        $process.StandardInput.WriteLine('{"id":1,"command":"initializeVerified","value":true}')
        do{
            $event=Read-DeskEvent $process
            if($event.kind -eq 'platform'){throw 'Unexpected desktop action'}
            if($event.kind -eq 'snapshot'){$state=$event.state}
        }until($event.kind -eq 'completed' -and $event.id -eq 1)
        if(!$state.activeIdentityConfirmed -or $state.accounts.Count -ne 1){throw 'Active profile lost'}
        if($mode -eq 'retry'){
            if($state.pendingCleanup){throw 'Cleanup still blocked'}
            return
        }
        $process.StandardInput.WriteLine('{"id":2,"command":"add"}')
        do{$event=Read-DeskEvent $process}until($event.kind -eq 'platform')
        if($event.method -ne 'openBrowser' -or $event.url -ne 'https://auth.openai.com/?fixture=1'){throw 'Unexpected action'}
        $process.StandardInput.WriteLine((@{id=$event.id;command='platformReply'}|ConvertTo-Json -Compress))
        for($i=0;$i -lt 100 -and !(Test-Path "$work\reading");$i++){Start-Sleep -Milliseconds 20}
        if(!(Test-Path "$work\reading")){throw 'Never entered account/read'}
        $new=@(Get-ChildItem "$store\accounts\*" -Directory | Where-Object Name -ne $state.activeAccountID)
        if($new.Count -ne 1){throw 'Expected one in-flight login'}
        if($mode -eq 'cancel'){
            $deep=$new[0].FullName
            foreach($i in 1..6){$deep=[IO.Directory]::CreateDirectory((Join-Path $deep ('layer'+('x'*40)))).FullName}
            $leaf=Join-Path $deep 'sample.txt'
            [IO.File]::WriteAllText($leaf,'fixture')
            [IO.File]::SetAttributes($leaf,[IO.FileAttributes]::ReadOnly)
            if($leaf.Length -lt 260){throw 'Missing long path'}
        }
        if($mode -eq 'locked'){$held=[IO.File]::OpenRead("$($new[0].FullName)\auth.json")}
        if($mode -eq 'directory'){
            $held=[DeskRootLock]::CreateFile($new[0].FullName,[uint32]2147483648,3,[IntPtr]::Zero,3,0x02000000,[IntPtr]::Zero)
            if($held.IsInvalid){throw 'Cannot lock temporary directory'}
        }
        if($mode -ne 'disconnect'){
            $process.StandardInput.WriteLine('{"id":3,"command":"cancelAdd"}')
            do{$event=Read-DeskEvent $process}until($event.kind -eq 'snapshot' -and !$event.state.isAddingAccount)
            if($event.state.pendingCleanup -ne ($mode -in 'locked','directory')){throw 'Wrong cleanup warning'}
        }
    }finally{
        $process.StandardInput.Close()
        $drain=$process.StandardOutput.ReadToEndAsync()
        if(!$process.WaitForExit(8000)){$process.Kill($true);throw 'Fixture shutdown timeout'}
        if($held){$held.Dispose()}
        $process.Dispose()
    }
}
try{
    [IO.File]::WriteAllText("$homeDir\auth.json",(New-DeskExample 'first'))
    [IO.File]::WriteAllText("$work\test-input",(New-DeskExample 'second'))
    $original=(Get-FileHash "$homeDir\auth.json").Hash
    foreach($mode in 'cancel','locked','directory','disconnect'){
        Invoke-DeskInterruption $mode
        Move-Item -LiteralPath "$work\reading" -Destination "$work\$mode"
        Invoke-DeskInterruption 'retry'
        $entry=Get-Content -LiteralPath $registry -Raw | ConvertFrom-Json
        $copies=@(Get-ChildItem "$store\accounts" -Recurse -Filter auth.json -File)
        if($entry.accounts.Count -ne 1 -or $copies.Count -ne 1 -or $copies[0].Directory.Name -ne $entry.activeAccountID -or
           (Get-FileHash $copies[0].FullName).Hash -ne $original -or (Get-FileHash "$homeDir\auth.json").Hash -ne $original -or
           @(Get-ChildItem $store -Force -Filter '.desk-add-*').Count -ne 0){throw "Interrupted login failed: $mode"}
        "Interrupted add: $mode OK, zero unlisted copies"
    }
}finally{
    if([IO.Path]::GetDirectoryName($work) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
       [IO.Path]::GetFileName($work).StartsWith('Desk-Interrupt-')){[IO.Directory]::Delete($work,$true)}
}
