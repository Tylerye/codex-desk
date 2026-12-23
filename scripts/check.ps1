#requires -Version 7.2
param([string]$Path=(Join-Path $PSScriptRoot '..\out\CodexDesk-win-x64'),[switch]$SkipUI)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$start=Get-Content -LiteralPath "$root/docs/START.md" -Raw
if($start -match 'Закрой Desk|Системных уведомлений нет' -or $start -notmatch 'Выбери «Выйти» в меню трея Desk' -or
   $start -notmatch 'Оба выключены по умолчанию' -or $start -notmatch 'Подсказки и уведомления'){throw 'Check exit and notification instructions'}
foreach($doc in 'docs/INSTALL.md','docs/INSTALL.en.md','llms.txt'){
    $guide=Get-Content -LiteralPath "$root/$doc" -Raw
    foreach($term in 'desk-v1.json','desk-v2.json','автозапуск|startup','совместим|compatible','полн\w* ZIP|full ZIP'){
        if($guide -notmatch $term){throw "Missing migration guidance in $doc"}
    }
}
$exe=Join-Path $Path 'CodexDesk.exe'
$dotnet=Join-Path $Path 'Engine\dotnet\dotnet.exe'
$engine=Join-Path $Path 'Engine\DeskEngine.dll'
foreach($mode in '--verify-runtime','--test','--clean-test'){
    & $dotnet $engine $mode
    if($LASTEXITCODE){throw "Engine failed: $mode ($LASTEXITCODE)"}
}
& "$PSScriptRoot/check-polls.ps1" -Path $Path
& "$PSScriptRoot/check-interrupt.ps1" -Path $Path
& "$PSScriptRoot/check-processes.ps1" -Path $Path
foreach($name in 'Codex','Skydive'){
    & (Join-Path $Path "Modules\$name.Voice.exe") --self-test | Out-Null
    if($LASTEXITCODE){throw "Voice module failed: $name"}
    & (Join-Path $Path "Modules\$name.Voice.exe") --layout-test | Out-String
    if($LASTEXITCODE){throw "Keyboard layout test failed: $name"}
}
$checks=@('--test','--pipe-test','--voice-test')
if(!$SkipUI){$checks+=@('--ui-test','--screen-test','--offline-patch-test')}
foreach($mode in $checks){
    & $exe $mode | Out-String
    if($LASTEXITCODE){throw "Desktop failed: $mode ($LASTEXITCODE)"}
}
'bootstrap 00000000000000000000000000000000 00000000000000000000000000000000' | & $dotnet $engine --fixture
if($LASTEXITCODE){throw 'first-run simulation failed'}
'Offline checks passed'
