#requires -Version 7.2
param([string]$Path=(Join-Path $PSScriptRoot '..\out\CodexDesk-win-x64'),[string]$Destination)
$ErrorActionPreference='Stop'
$Path=(Resolve-Path -LiteralPath $Path).Path
if(!$Destination){$Destination=$Path+'.zip'}
if(Test-Path -LiteralPath $Destination){throw 'Choose a new archive path'}
$data=Import-PowerShellDataFile "$PSScriptRoot\runtime.psd1"
$expected=@('SwitcherHost.exe')+$data.Libraries+$data.Notices
function Assert-DeskPackage([string]$dir){
    foreach($item in Get-ChildItem -LiteralPath $dir -Force){
        if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Do not package links'}
        $rel=[IO.Path]::GetRelativePath($Path,$item.FullName).Replace('\','/')
        if($item.Name -match '^(msvcp|msvcr|vccorlib|vcruntime|concrt|vcomp|mfc|vcamp)\d.*\.dll$'){throw "External runtime: $rel"}
        if($rel -like 'Engine/Native/*' -and $item.Name -notin $expected){throw "Unexpected native file: $rel"}
        if($item.PSIsContainer){
            if($rel -notmatch '^(Modules|Onest|Engine(/Native|/dotnet(/(shared(/Microsoft.NETCore.App(/\d+\.\d+\.\d+)?)?|host(/fxr(/\d+\.\d+\.\d+)?)?))?)?)$'){throw "Unexpected subfolder $rel"}
            Assert-DeskPackage $item.FullName
        }elseif($rel -notmatch '^(Modules/(Codex|Skydive)\.Voice\.exe|LICENSE|NOTICE|CodexDesk\.exe(\.config)?|START\.md|Skydive-Access\.ps1|THIRD_PARTY\.md|Switcher-LICENSE\.txt|Onest/(Onest-[A-Za-z]+\.ttf|OFL\.txt)|Engine/(DeskEngine\.(dll|runtimeconfig\.json)|Native/(SwitcherHost\.exe|[A-Za-z0-9._+-]+\.dll|[A-Za-z0-9._+-]+-(LICENSE|THIRD-PARTY-NOTICES)\.txt)|dotnet/(dotnet\.exe|LICENSE.txt|ThirdPartyNotices.txt|host/fxr/[\d.]+/hostfxr\.dll|shared/Microsoft.NETCore.App/[\d.]+/(\.version|[A-Za-z0-9._-]+\.(exe|dll)|Microsoft.NETCore.App\.(deps|runtimeconfig)\.json))))$'){
            throw "Unexpected file: $rel"
        }
    }
}
if((Get-Item -LiteralPath $Path).LinkType){throw 'Refuse linked build directory'}
Assert-DeskPackage $Path
foreach($name in $expected){
    if(!(Test-Path -LiteralPath (Join-Path $Path "Engine\Native\$name") -PathType Leaf)){throw "Missing $name"}
}
foreach($file in 'LICENSE','NOTICE','Modules\Codex.Voice.exe','Modules\Skydive.Voice.exe','CodexDesk.exe.config','THIRD_PARTY.md','START.md','Skydive-Access.ps1','Engine\dotnet\LICENSE.txt','Engine\dotnet\ThirdPartyNotices.txt','CodexDesk.exe','Engine\DeskEngine.dll','Engine\Native\SwitcherHost.exe','Engine\dotnet\dotnet.exe','Onest\OFL.txt','Switcher-LICENSE.txt'){
    if(!(Test-Path -LiteralPath (Join-Path $Path $file) -PathType Leaf)){throw "Missing file $file"}
}
$template=[IO.File]::ReadAllText("$PSScriptRoot\skydive-access.ps1")
$template=$template.Replace('@@DESK_SHA256@@',(Get-FileHash -LiteralPath "$Path\CodexDesk.exe").Hash)
$template=$template.Replace('@@VOICE_SHA256@@',(Get-FileHash -LiteralPath "$Path\Modules\Skydive.Voice.exe").Hash)
if([IO.File]::ReadAllText("$Path\Skydive-Access.ps1") -cne $template){throw 'Unexpected voice installer or build'}
[IO.Compression.ZipFile]::CreateFromDirectory($Path,$Destination,[IO.Compression.CompressionLevel]::Optimal,$true)
Get-FileHash -LiteralPath $Destination
