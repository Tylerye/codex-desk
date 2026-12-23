#requires -Version 7.4
# Rebuild the C# bridge against the exact portable runtime in a verified Desk release.
param([string]$Archive,[string]$Engine,[string]$Manifest)
$ErrorActionPreference='Stop'
$inputArchive=[IO.File]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($inputArchive))
    $stable='C4CE6E12D341720BA42BD81A013AE1047BDC0D7EEF4B7BD99B24B196D89935F4'
    $trusted=@{
        $stable='CodexDesk-1.0.4-win-x64'
        '1D3E74123806CAA7A581647CCD3EC2E70DBACDB0C489B1A4C4A0C0D47FA1B37B'='CodexDesk-1.0.3-win-x64'
        '822E138880D55300567EDB09E89300AABE49AAE876E517FA605B3C4AF989981C'='CodexDesk-1.0.2-win-x64'
        '9A69C4788C21C1951E9E41A181DD5E6A84FD3EEFB49BC368CC031802D9D29885'='CodexDesk-1.0.1-win-x64'
        'E451A1F21943A01E82A5D0B0C361EBFB0289A5E4EF078844248199EEB142C2E6'='CodexDesk-1.0.0-win-x64'
        'FBEDDAC4C3156626518A507C6612B0045F505408CCD113C4D8AF4622F96B95B7'='CodexDesk-1.0.0-win-x64'
    }
    if(!$trusted.ContainsKey($hash)){throw 'Unexpected runtime archive'}
    $prefix='^'+[Regex]::Escape($trusted[$hash])+'/Engine/((Native|dotnet)/[a-zA-Z0-9./_+-]+|DeskEngine\.runtimeconfig\.json)$'
    $inputArchive.Position=0
    $zip=[IO.Compression.ZipArchive]::new($inputArchive,[IO.Compression.ZipArchiveMode]::Read,$true)
    try {
        foreach($entry in $zip.Entries){
            if($entry.FullName -notmatch $prefix){continue}
            if($Matches[1] -eq 'Native/SwitcherHost.exe'){continue}
            $dest=[IO.Path]::GetFullPath((Join-Path $Engine $Matches[1]))
            if(!$dest.StartsWith($Engine+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Unexpected entry'}
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$dest,$false)
        }
    } finally {$zip.Dispose()}
} finally {$inputArchive.Dispose()}
$payload=Join-Path $Engine 'Native'
$buildDir=Join-Path (Split-Path $Manifest) 'host'
& "$PSScriptRoot\compile-host.ps1" -Native (Join-Path (Split-Path $PSScriptRoot) 'native') -Bin $buildDir
[IO.File]::Copy("$buildDir\SwitcherHost.exe","$payload\SwitcherHost.exe",$false)
$hashes=foreach($f in Get-ChildItem -LiteralPath $payload -File | Sort-Object Name){
    '{"'+$f.Name+'","'+(Get-FileHash -LiteralPath $f.FullName).Hash+'"}'
}
[IO.File]::WriteAllText($Manifest,'static class NativeHashes { public static readonly System.Collections.Generic.Dictionary<string,string> Files = new(){'+($hashes -join ',')+'}; }')
$root=Split-Path $PSScriptRoot
$source=@(Get-ChildItem -LiteralPath "$root\src\Engine" -File -Recurse -Filter '*.cs' | ForEach-Object FullName)+@("$root\src\DeskPaths.cs",$Manifest)
$refs=foreach($file in Get-ChildItem "$Engine\dotnet\shared\Microsoft.NETCore.App\10.0.15\*.dll"){
    try { [void][Reflection.AssemblyName]::GetAssemblyName($file.FullName) } catch { continue }
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName)
}
$trees=foreach($path in $source){
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("#define DESK_ENGINE" + [Environment]::NewLine + [IO.File]::ReadAllText($path),$null,$path)
}
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
$opts=$opts.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true).WithNullableContextOptions([Microsoft.CodeAnalysis.NullableContextOptions]::Enable)
$build=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('DeskEngine',[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,[Microsoft.CodeAnalysis.MetadataReference[]]$refs,$opts)
$stream=[IO.File]::Open("$Engine\DeskEngine.dll",[IO.FileMode]::CreateNew)
try {$result=$build.Emit($stream)} finally {$stream.Dispose()}
$result.Diagnostics | Where-Object Severity -in Error,Warning | ForEach-Object ToString
if(!$result.Success){throw 'DeskEngine compile failed'}
