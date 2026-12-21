#requires -Version 7.2
param([Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$modules=Join-Path $Output 'Modules'
if(Test-Path -LiteralPath $modules){throw 'Choose a clean directory for the modules'}
[void][IO.Directory]::CreateDirectory($modules)
foreach($name in 'Codex','Skydive'){
    $references=@("/lib:$net\WPF",'/r:WindowsBase.dll','/r:UIAutomationClient.dll','/r:UIAutomationTypes.dll')
    $binary=Join-Path $modules "$name.Voice.exe"
    if($name -eq 'Skydive'){
        $references+=@('/define:SKY_RENEW','/r:Microsoft.CSharp.dll','/r:System.IO.Compression.dll','/r:System.Net.Http.dll',
            "$root\src\DeskPaths.cs","$root\src\GrantRenewal.cs","$root\src\Patch.cs","$root\src\ReleaseKey.cs")
    }
    & "$net\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ /warnaserror+ "/win32icon:$root\assets\Desk.ico" "/out:$binary" @references "$root\src\ClientWindow.cs" "$root\src\VoiceKeys.cs" "$root\src\SkyAccess.cs" "$root\src\Voice\Host.cs" "$root\src\Voice\$name.cs" "$root\src\Version.cs"
    if($LASTEXITCODE){throw "Cannot build $name.Voice"}
    & $binary --self-test | Out-Null
    if($LASTEXITCODE){throw "Self-test failed: $name.Voice ($LASTEXITCODE)"}
    "Verified $name.Voice"
}
