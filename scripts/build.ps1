#requires -Version 7.2
param(
    [string]$DotnetRoot = (Join-Path $env:ProgramFiles 'dotnet'),
    [string]$NativeDirectory,
    [string]$Output,
    [string]$RuntimeArchive,
    [string]$SwiftRuntime
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
if(!$Output){$Output=Join-Path $root 'out\CodexDesk-win-x64'}
$Output=[IO.Path]::GetFullPath($Output)
if(Test-Path -LiteralPath $Output){throw 'Use a new empty output path. Never build over a live installation.'}
if([Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64' -or !$IsWindows){throw 'Requires Windows x64 PowerShell 7'}
function Find-DeskKitVersion([string]$Path) {
    $found=Get-ChildItem -LiteralPath $Path -Directory | Where-Object Name -Match '^10\.0\.\d+$' |
        Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
    if(!$found){throw "Missing .NET 10 component at $Path"}
    $found.Name
}
function Copy-DeskFile([string]$From,[string]$To) {
    if((Get-Item -LiteralPath $From -Force).LinkType){throw 'Unexpected link in build input'}
    [IO.Directory]::CreateDirectory((Split-Path $To))|Out-Null
    [IO.File]::Copy($From,$To,$false)
}
$engine=Join-Path $Output 'Engine'
$work=Join-Path $root ('out\obj\'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
if($RuntimeArchive){
    if($NativeDirectory -or $SwiftRuntime){throw 'Choose a single runtime source'}
    & "$PSScriptRoot\compile-archive.ps1" -Archive $RuntimeArchive -Engine $engine -Manifest "$work\NativeHashes.cs"
}else{
    $sdk=Find-DeskKitVersion "$DotnetRoot\sdk"
    $runtime=Find-DeskKitVersion "$DotnetRoot\shared\Microsoft.NETCore.App"
    $fxr=Find-DeskKitVersion "$DotnetRoot\host\fxr"
    $ref=Find-DeskKitVersion "$DotnetRoot\packs\Microsoft.NETCore.App.Ref"
    $payload=Join-Path $engine 'Native'
    $native=Join-Path $root 'native'
    if(!$NativeDirectory){
        $bin=Join-Path $work ([Guid]::NewGuid().ToString('N'))
        & "$PSScriptRoot\compile-host.ps1" -Native $native -Bin $bin
        if(!$SwiftRuntime){
            $SwiftRuntime=(& swiftc -print-target-info|ConvertFrom-Json).paths.runtimeLibraryPaths |
                Where-Object {Test-Path -LiteralPath (Join-Path $_ 'swiftCore.dll')}|Select-Object -First 1
        }
        if(!$SwiftRuntime){throw 'Pass -SwiftRuntime with the Swift runtime DLL directory'}
    }else{
        $bin=$NativeDirectory
        $SwiftRuntime=$NativeDirectory
    }
    Copy-DeskFile "$bin\SwitcherHost.exe" "$payload\SwitcherHost.exe"
    $data=Import-PowerShellDataFile "$PSScriptRoot\runtime.psd1"
    foreach($file in $data.Libraries){Copy-DeskFile "$SwiftRuntime\$file" "$payload\$file"}
    foreach($file in $data.Notices){Copy-DeskFile "$native\licenses\$file" "$payload\$file"}
    $hashes=foreach($f in Get-ChildItem -LiteralPath $payload -File | Sort-Object Name){
        if($f.Name -notmatch '^[A-Za-z0-9._+-]+$'){throw 'Invalid native file name'}
        '{"'+$f.Name+'","'+(Get-FileHash -LiteralPath $f.FullName).Hash+'"}'
    }
    $manifest=Join-Path $work 'NativeHashes.cs'
    [IO.File]::WriteAllText($manifest,'static class NativeHashes { public static readonly System.Collections.Generic.Dictionary<string,string> Files = new(){'+($hashes -join ',')+'}; }')
    $rt=Join-Path $engine 'dotnet'
    foreach($f in 'dotnet.exe','LICENSE.txt','ThirdPartyNotices.txt'){Copy-DeskFile "$DotnetRoot\$f" "$rt\$f"}
    Copy-DeskFile "$DotnetRoot\host\fxr\$fxr\hostfxr.dll" "$rt\host\fxr\$fxr\hostfxr.dll"
    $shared="shared\Microsoft.NETCore.App\$runtime"
    foreach($f in Get-ChildItem -LiteralPath "$DotnetRoot\$shared" -File){
        if($f.Extension -in '.dll','.json','.exe' -or $f.Name -eq '.version'){Copy-DeskFile $f.FullName "$rt\$shared\$($f.Name)"}
    }
    $references=@(Get-ChildItem -LiteralPath "$DotnetRoot\packs\Microsoft.NETCore.App.Ref\$ref\ref\net10.0" -Filter '*.dll'|ForEach-Object {'/r:"'+$_.FullName+'"'})
    $inputFiles=@(Get-ChildItem -LiteralPath "$root\src\Engine" -Recurse -Filter '*.cs' -File|ForEach-Object {'"'+$_.FullName+'"'})
    [IO.File]::WriteAllLines("$work\engine.rsp",[string[]]($references+$inputFiles))
    & "$DotnetRoot\dotnet.exe" "$DotnetRoot\sdk\$sdk\Roslyn\bincore\csc.dll" /nologo /noconfig /nostdlib /deterministic /langversion:14 /nullable:enable /define:DESK_ENGINE /target:exe /optimize+ /platform:x64 /debug- "/out:$engine\DeskEngine.dll" "@$work\engine.rsp" $manifest "$root\src\DeskPaths.cs"
    if($LASTEXITCODE){throw 'Engine compile failed'}
    [IO.File]::WriteAllText("$engine\DeskEngine.runtimeconfig.json",'{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"'+$runtime+'"}}}')
}
& "$engine\dotnet\dotnet.exe" "$engine\DeskEngine.dll" --verify-runtime
if($LASTEXITCODE){throw 'Incompatible Desk host or invalid runtime'}
Copy-DeskFile "$root\NOTICE" "$Output\NOTICE"
Copy-DeskFile "$root\LICENSE" "$Output\LICENSE"
Copy-DeskFile "$root\native\LICENSE" "$Output\Switcher-LICENSE.txt"
Copy-DeskFile "$root\THIRD_PARTY.md" "$Output\THIRD_PARTY.md"
Copy-DeskFile "$root\docs\START.md" "$Output\START.md"
foreach($f in Get-ChildItem -LiteralPath "$root\assets\Onest" -File){
    if($f.Extension -eq '.ttf' -or $f.Name -eq 'OFL.txt'){Copy-DeskFile $f.FullName "$Output\Onest\$($f.Name)"}
}
& "$PSScriptRoot\compile-ui.ps1" -Output "$Output\CodexDesk.exe"
# Bind the optional installer to this exact pair of binaries at build time.
$access=[IO.File]::ReadAllText("$PSScriptRoot\skydive-access.ps1")
$access=$access.Replace('@@DESK_SHA256@@',(Get-FileHash -LiteralPath "$Output\CodexDesk.exe").Hash)
$access=$access.Replace('@@VOICE_SHA256@@',(Get-FileHash -LiteralPath "$Output\Modules\Skydive.Voice.exe").Hash)
[IO.File]::WriteAllText("$Output\Skydive-Access.ps1",$access,[Text.Encoding]::ASCII)
"Built $Output"
