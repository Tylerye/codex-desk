#requires -Version 7.4
# Trusted local 1.0.3 ZIP only. No live shortcuts, credentials, signing or installation.
param([Parameter(Mandatory)][string]$Path,[Parameter(Mandatory)][string]$PreviousZip,
      [Parameter(Mandatory)][string]$DotnetRoot)
$ErrorActionPreference='Stop'
$Path=(Resolve-Path -LiteralPath $Path).Path
$work=[IO.Directory]::CreateTempSubdirectory('Desk-Upgrade-').FullName
$old=Join-Path $work 'CodexDesk-1.0.3-win-x64'
$rejected=Join-Path $work 'rejected'
$stream=[IO.File]::OpenRead((Resolve-Path -LiteralPath $PreviousZip).Path)
try {
    $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))
    if($digest -ne '1D3E74123806CAA7A581647CCD3EC2E70DBACDB0C489B1A4C4A0C0D47FA1B37B'){throw 'Unexpected 1.0.3 archive'}
    $stream.Position=0
    [IO.Compression.ZipFile]::ExtractToDirectory($stream,$work)
} finally {$stream.Dispose()}
$previousDir=Split-Path (Resolve-Path -LiteralPath $PreviousZip).Path
if(Test-Path -LiteralPath "$previousDir/Desk-win-x64.feed"){
    & "$old/CodexDesk.exe" --verify-patch $previousDir | Out-String
    if($LASTEXITCODE){throw 'Previous patch did not match the archived files'}
}
$blocked=$false
try {
    & "$PSScriptRoot/build.ps1" -NativeDirectory "$old/Engine/Native" -DotnetRoot $DotnetRoot -Output $rejected
} catch {
    if($_.Exception.Message -ne 'Incompatible Desk host or invalid runtime'){throw}
    $blocked=$true
}
if(!$blocked){throw 'Unexpectedly accepted the previous protocol'}
# Windows PowerShell loads the Framework assemblies without launching either desktop.
& "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command {
    param($old,$app,$work,$rejected)
    $ErrorActionPreference='Stop'
    $ProgressPreference='SilentlyContinue'
    $a=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$old\CodexDesk.exe"))
    $b=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$app\CodexDesk.exe"))
    $v1=$a.GetType('HarnessPanel.DeskSettings',$true)
    $v2=$b.GetType('HarnessPanel.DeskSettings',$true)
    $legacy="$work\desk-v1.json"
    $next="$work\desk-v2.json"
    $prefs=[Activator]::CreateInstance($v1,$true)
    $prefs.keys[1]='Ctrl+F9'
    $prefs.pin=$true
    $prefs.warningPercent=20
    if(!$prefs.Save($legacy)){throw 'Previous settings save failed'}
    $hash=(Get-FileHash -LiteralPath $legacy).Hash
    $new=$v2::Load($next)
    if(!$new.pin -or $new.keys[1] -ne 'Ctrl+F9' -or $new.warningPercent -ne 20){throw 'Migration failed'}
    $new.theme.palette=7
    foreach($field in 'minimizeToTaskbar','exitOnClose','showOnStartup','trayExplained','checkUpdates'){$new.$field=$true}
    if(!$new.Save($next) -or (Get-FileHash -LiteralPath $legacy).Hash -ne $hash){throw 'Legacy preferences changed'}
    $back=$v1::Load($legacy)
    if(!$back.pin -or $back.keys[1] -ne 'Ctrl+F9' -or $back.warningPercent -ne 20){throw 'Rollback failed'}
    $back.pin=$false
    if(!$back.Save($legacy)){throw 'Rollback save failed'}
    $again=$v2::Load($next)
    foreach($field in 'minimizeToTaskbar','exitOnClose','showOnStartup','trayExplained','checkUpdates'){
        if(!$again.$field){throw "Lost preference $field"}
    }
    if(!$again.pin -or $again.theme.palette -ne 7){throw 'New settings changed after rollback'}
    $update=$b.GetType('HarnessPanel.UpdateProcess',$true)
    $flags=[Reflection.BindingFlags]'Static,NonPublic'
    $smoke=$update.GetMethod('Smoke',$flags)
    if($update.GetMethod('VerifyEngine',$flags).Invoke($null,@($rejected))){throw 'Wrong protocol accepted by the updater'}
    if($smoke.Invoke($null,@("$rejected\CodexDesk.exe"))){throw 'Incompatible engine accepted'}
    if(!$smoke.Invoke($null,@("$app\CodexDesk.exe"))){throw 'Current smoke failed'}
    # Force the replacement step only on the disposable copy. Verify the full rollback.
    $patch=$b.GetType('HarnessPanel.Patch',$true)
    $names=$patch.GetField('Names',$flags).GetValue($null)
    $files=[Collections.Generic.Dictionary[string,byte[]]]::new()
    $before=@{}
    foreach($name in $names){
        $files.Add($name,[IO.File]::ReadAllBytes("$app\$name"))
        $before[$name]=(Get-FileHash -LiteralPath "$old\$name").Hash
    }
    $stage=[IO.Directory]::CreateDirectory("$old\.desk-patch-"+[Guid]::NewGuid().ToString('N')).FullName
    $result=@{called=$false;accepted=$true}
    $verify=[Func[bool]]{
        $result.called=$true
        $result.accepted=$smoke.Invoke($null,@("$old\CodexDesk.exe"))
        return $result.accepted
    }
    try{
        $patch.GetMethod('Replace',$flags).Invoke($null,@($old,$stage,$files,$verify))
        throw 'Incompatible update was accepted'
    }catch{
        if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}
    }
    if(!$result.called -or $result.accepted){throw 'Compatibility probe not exercised'}
    foreach($name in $names){
        if((Get-FileHash -LiteralPath "$old\$name").Hash -ne $before[$name]){throw 'Incomplete rollback'}
    }
    "Restored all $($names.Count) original files after incompatible update"
    'Preferences 1.0.3 -> 1.0.4 -> 1.0.3 -> 1.0.4 OK. Incompatible build and smoke rejected.'
} -Args $old,$Path,$work,$rejected
if($LASTEXITCODE){throw 'Upgrade fixture failed'}
"Isolated test output: $work"
