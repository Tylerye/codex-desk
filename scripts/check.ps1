#requires -Version 7.2
param([string]$Path=(Join-Path $PSScriptRoot '..\out\CodexDesk-win-x64'),[switch]$SkipUI)
$ErrorActionPreference='Stop'
$exe=Join-Path $Path 'CodexDesk.exe'
$dotnet=Join-Path $Path 'Engine\dotnet\dotnet.exe'
$engine=Join-Path $Path 'Engine\DeskEngine.dll'
foreach($mode in '--verify-runtime','--test','--clean-test'){
    & $dotnet $engine $mode
    if($LASTEXITCODE){throw "Engine failed: $mode ($LASTEXITCODE)"}
}
foreach($name in 'Codex','Skydive'){
    & (Join-Path $Path "Modules\$name.Voice.exe") --self-test | Out-Null
    if($LASTEXITCODE){throw "Voice module failed: $name"}
    & (Join-Path $Path "Modules\$name.Voice.exe") --layout-test | Out-String
    if($LASTEXITCODE){throw "Keyboard layout test failed: $name"}
}
$checks=@('--test','--pipe-test','--voice-test')
if(!$SkipUI){$checks+=@('--ui-test','--screen-test')}
foreach($mode in $checks){
    & $exe $mode | Out-String
    if($LASTEXITCODE){throw "Desktop failed: $mode ($LASTEXITCODE)"}
}
'bootstrap 00000000000000000000000000000000 00000000000000000000000000000000' | & $dotnet $engine --fixture
if($LASTEXITCODE){throw 'first-run simulation failed'}
'Offline checks passed'
