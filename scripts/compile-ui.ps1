#requires -Version 7.2
param([Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$frontend=@(Get-ChildItem -LiteralPath "$root\src" -File -Filter '*.cs' | ForEach-Object FullName)
$tests=@(Get-ChildItem -LiteralPath "$root\tests" -File -Filter '*.cs' | ForEach-Object FullName)
if(Test-Path -LiteralPath $Output){throw 'The UI output must be a new file'}
$dest=Split-Path ([IO.Path]::GetFullPath($Output))
$modules=Join-Path $dest 'Modules'
if(!(Test-Path -LiteralPath $modules)){ & "$PSScriptRoot\compile-voice.ps1" -Output $dest }
$hashes=foreach($module in 'Codex','Skydive'){
    $file=Join-Path $modules "$module.Voice.exe"
    if((Get-Item -LiteralPath $file -Force).LinkType){throw 'Unexpected link in voice build'}
    '"'+(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash+'"'
}
$work=Join-Path $root 'out\obj'
[void][IO.Directory]::CreateDirectory($work)
$manifest=Join-Path $work ('VoiceHashes-'+[Guid]::NewGuid().ToString('N')+'.cs')
$baseId=& "$PSScriptRoot\base-id.ps1" -Path $dest
[IO.File]::WriteAllText($manifest, 'internal static class ReleaseRuntime { internal const string Id="'+$baseId+'"; } internal static class VoiceHashes { internal static readonly string[] Values = new string[]{'+($hashes -join ',')+'}; }')
& "$net\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ /nowarn:0649 "/lib:$net\WPF" /r:WindowsBase.dll /r:PresentationFramework.dll /r:PresentationCore.dll /r:System.Xaml.dll /r:Microsoft.CSharp.dll /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.Net.Http.dll "/resource:$root\scripts\skydive-access.ps1,SkySetup" "/win32icon:$root\assets\Desk.ico" "/win32manifest:$root\src\Desk.manifest" "/out:$Output" @frontend @tests $manifest
if($LASTEXITCODE){throw 'UI compile failed'}
[IO.File]::Copy("$root\src\Desk.config","$Output.config",$false)
