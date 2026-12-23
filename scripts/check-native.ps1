#requires -Version 7.4
param([Parameter(Mandatory)][string]$Bin,[Parameter(Mandatory)][string]$Runtime)
$ErrorActionPreference='Stop'
$bin=(Resolve-Path -LiteralPath $Bin).Path
$runtime=(Resolve-Path -LiteralPath $Runtime).Path
$work=[IO.Directory]::CreateTempSubdirectory('Desk-Native-').FullName
$source=Join-Path $work 'Conflict.swift'
$program=Join-Path $work 'Conflict.exe'
Copy-Item -LiteralPath "$PSScriptRoot\..\tests\Conflict.swift" -Destination $source
$previous=$env:Path
try {
    & swiftc -swift-version 6 -parse-as-library -I $bin -Xfrontend -disable-autolink-library -Xfrontend swift_Builtin_float $source "$bin\core.obj" "$bin\platform.obj" -ladvapi32 -lole32 -lbcrypt -o $program
    if($LASTEXITCODE){throw 'Native test compilation failed'}
    $env:Path="$runtime;$previous"
    & $program $work
    if($LASTEXITCODE){throw 'Native conflict regression failed'}
} finally {
    $env:Path=$previous
    if([IO.Path]::GetDirectoryName($work) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        [IO.Path]::GetFileName($work).StartsWith('Desk-Native-')){[IO.Directory]::Delete($work,$true)}
}
