#requires -Version 7.4
# Only pinned local release ZIPs. No live shortcuts, credentials, signing or installation.
param([Parameter(Mandatory)][string]$Path,[Parameter(Mandatory)][string]$PreviousZip)
$ErrorActionPreference='Stop'
$Path=(Resolve-Path -LiteralPath $Path).Path
$work=[IO.Directory]::CreateTempSubdirectory('Desk-Upgrade-').FullName
$rejected=Join-Path $work 'rejected'
$stream=[IO.File]::OpenRead((Resolve-Path -LiteralPath $PreviousZip).Path)
try {
    $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))
    $previous=switch($digest){
        'C4CE6E12D341720BA42BD81A013AE1047BDC0D7EEF4B7BD99B24B196D89935F4' {'1.0.4'}
        'A6B2A33B44BC71F1621EC729E3C4513D571E0DAD43D12C4344E7B96FE2670154' {'1.1.0'}
        default {throw 'Unexpected archive'}
    }
    $old=Join-Path $work "CodexDesk-$previous-win-x64"
    $stream.Position=0
    [IO.Compression.ZipFile]::ExtractToDirectory($stream,$work)
} finally {$stream.Dispose()}
$previousDir=Split-Path (Resolve-Path -LiteralPath $PreviousZip).Path
if(Test-Path -LiteralPath "$previousDir/Desk-win-x64.feed"){
    & "$old/CodexDesk.exe" --verify-patch $previousDir | Out-String
    if($LASTEXITCODE){throw 'Previous patch did not match the archived files'}
}
Copy-Item -LiteralPath $old -Destination $rejected -Recurse
foreach($file in 'CodexDesk.exe','Engine\DeskEngine.dll'){
    Copy-Item -LiteralPath "$Path\$file" -Destination "$rejected\$file" -Force
}
if((& "$old\Engine\Native\SwitcherHost.exe" --desk-protocol) -eq (& "$Path\Engine\Native\SwitcherHost.exe" --desk-protocol)){throw 'Host protocol did not change'}
# Windows PowerShell loads the Framework assemblies without launching either desktop.
& "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command {
    param($old,$app,$work,$rejected,$previous)
    $ErrorActionPreference='Stop'
    $ProgressPreference='SilentlyContinue'
    $a=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$old\CodexDesk.exe"))
    $b=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$app\CodexDesk.exe"))
    $v1=$a.GetType('HarnessPanel.DeskSettings',$true)
    $v2=$b.GetType('HarnessPanel.DeskSettings',$true)
    $next="$work\desk-v2.json"
    $prefs=[Activator]::CreateInstance($v1,$true)
    $prefs.keys[1]='Ctrl+F9'
    $prefs.pin=$true
    $prefs.warningPercent=20
    if(!$prefs.Save($next)){throw 'Previous settings save failed'}
    $beforeHash=(Get-FileHash $next).Hash
    $new=$v2::Load($next)
    if(!$new.pin -or $new.keys[1] -ne 'Ctrl+F9' -or $new.warningPercent -ne 20 -or $new.notifyLimit){throw 'Upgrade failed'}
    if($null -ne $new.accountGrid -or $new.groupPlans -or $new.accountOrder -or $new.pollMinutes){throw 'Missing option defaults'}
    $new.accountGrid=$false
    $new.groupPlans=$true
    $new.accountOrder=2
    $new.pollMinutes=5
    $new.theme.palette=7
    $new.notifyLimit=$true
    if(!$new.Save($next) -or (Get-FileHash "$next.bak").Hash -ne $beforeHash){throw 'No previous settings backup'}
    $saved=$v2::Load($next)
    if($saved.accountGrid -ne $false -or !$saved.groupPlans -or $saved.accountOrder -ne 2 -or $saved.pollMinutes -ne 5){throw 'Account preferences lost'}
    $back=$v1::Load($next)
    if(!$back.pin -or $back.theme.palette -ne 7 -or $back.keys[1] -ne 'Ctrl+F9'){throw 'Rollback failed'}
    $back.pin=$false
    if(!$back.Save($next)){throw 'Rollback save failed'}
    $again=$v2::Load($next)
    if($again.pin -or $again.theme.palette -ne 7 -or $again.notifyLimit -ne ($previous -eq '1.1.0')){throw 'Unexpected re-upgrade settings'}
    if($previous -eq '1.1.0' -and ($again.accountGrid -ne $false -or !$again.groupPlans -or $again.accountOrder -ne 2 -or $again.pollMinutes -ne 5)){throw 'Rollback lost account preferences'}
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
    $current=(Get-Item "$app\CodexDesk.exe").VersionInfo.ProductVersion
    "Preferences $previous -> $current -> $previous -> $current OK. Older runtime rejected."
} -Args $old,$Path,$work,$rejected,$previous
if($LASTEXITCODE){throw 'Upgrade fixture failed'}
"Isolated test output: $work"
