#requires -Version 7.2
param([Parameter(Mandatory)][string]$Native,[Parameter(Mandatory)][string]$Bin)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Bin){throw 'Use a fresh build directory'}
$pl=Join-Path $native 'Sources\SwitcherPlatform'
$core=@(Get-ChildItem "$native\Sources\SwitcherCore" -File -Filter '*.swift'|ForEach-Object FullName)
$hostSources=@(Get-ChildItem "$native\Sources\SwitcherHost" -File -Filter '*.swift'|ForEach-Object FullName)
[void][IO.Directory]::CreateDirectory($bin)
Copy-Item "$pl\include\SwitcherPlatform.h" "$bin\SwitcherPlatform.h"
'module SwitcherPlatform { header "SwitcherPlatform.h" export * }'|Set-Content "$bin\module.modulemap" -Encoding ascii
& clang -c -O2 -fms-runtime-lib=dll -I "$pl\include" "$pl\WindowsFiles.c" -o "$bin\platform.obj"
if($LASTEXITCODE){throw "Platform compilation failed ($LASTEXITCODE)"}
# Windows Swift 6.3.3 ships an import library but no DLL for the unused _Builtin_float overlay.
$flags=@('-O','-swift-version','6','-parse-as-library','-I',$bin,'-Xfrontend','-disable-autolink-library','-Xfrontend','swift_Builtin_float')
& swiftc @flags -static -whole-module-optimization -module-name SwitcherCore -emit-module -emit-module-path "$bin\SwitcherCore.swiftmodule" -emit-object @core -o "$bin\core.obj"
if($LASTEXITCODE){throw "Core compilation failed ($LASTEXITCODE)"}
& swiftc @flags -module-name SwitcherHost @hostSources "$bin\core.obj" "$bin\platform.obj" -ladvapi32 -lole32 -lbcrypt -o "$bin\SwitcherHost.exe"
if($LASTEXITCODE){throw "Host compilation failed ($LASTEXITCODE)"}
