#requires -Version 7.4
# Selection only. The two local fixtures exit by themselves.
param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference='Stop'
$engine=(Resolve-Path -LiteralPath "$Path/Engine/DeskEngine.dll").Path
$work=[IO.Directory]::CreateTempSubdirectory('Desk-Processes-').FullName
[IO.File]::WriteAllText("$work\Mock.cs",@'
using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
class Mock{
    static void Main(string[] args){
        string root=AppDomain.CurrentDomain.BaseDirectory;
        if(args.Length==0){
            using(var p=Process.Start(new ProcessStartInfo(Path.Combine(root,"ViewerMock.exe"),"viewer"){
                CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=root}))p.WaitForExit(10000);
        }else{
            File.WriteAllText(Path.Combine(root,"viewer.pid"),Process.GetCurrentProcess().Id.ToString());
            for(int i=0;i<160&&!File.Exists(Path.Combine(root,"finish"));i++)Thread.Sleep(50);
        }
    }
}
'@)
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo "/out:$work\DesktopMock.exe" "$work\Mock.cs"
if($LASTEXITCODE){throw 'Process fixture compilation failed'}
Copy-Item -LiteralPath "$work\DesktopMock.exe" -Destination "$work\ViewerMock.exe"
$root=[Diagnostics.Process]::Start([Diagnostics.ProcessStartInfo]@{FileName="$work\DesktopMock.exe";WorkingDirectory=$work;UseShellExecute=$false;CreateNoWindow=$true})
$handles=[Collections.Generic.List[Microsoft.Win32.SafeHandles.SafeProcessHandle]]::new()
$list=[Collections.Generic.List[Diagnostics.Process]]::new()
$list.Add($root)
try{
    for($i=0;$i -lt 100 -and !(Test-Path "$work\viewer.pid");$i++){Start-Sleep -Milliseconds 25}
    $viewer=[Diagnostics.Process]::GetProcessById([int][IO.File]::ReadAllText("$work\viewer.pid"))
    $tree=[Reflection.Assembly]::LoadFile($engine).GetType('CodexAccountSwitcher.Core.DesktopProcessTree')
    $blocked=$false
    try{$tree.GetMethod('IncludeDescendants',40).Invoke($null,@($list,$handles))}
    catch{if($_.Exception.GetBaseException().GetType().Name -ne 'UnknownChildException'){throw};$blocked=$true}
    if(!$blocked -or $viewer.Id -in $list.Id -or $viewer.HasExited -or $root.HasExited){throw 'Independent child was not protected'}
    'Independent child blocked before termination, both mock apps still running'
}finally{
    [IO.File]::WriteAllText("$work\finish",'done')
    if(!$root.WaitForExit(10000)){throw 'Mock shutdown timeout'}
    foreach($handle in $handles){$handle.Dispose()}
    foreach($process in $list){$process.Dispose()}
    if($viewer){$viewer.Dispose()}
    if([IO.Path]::GetDirectoryName($work) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
       [IO.Path]::GetFileName($work).StartsWith('Desk-Processes-')){[IO.Directory]::Delete($work,$true)}
}
