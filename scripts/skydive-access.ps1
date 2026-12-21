#requires -Version 5.1
# Run with 64-bit Windows PowerShell. Check makes no persistent changes.
param(
    [ValidateSet('Check','Enable','Install','Remove')][string]$Mode='Check',
    [string]$DeskRoot,
    [ValidatePattern('^[A-F0-9]{64}$')][string]$DeskHash,
    [ValidatePattern('^[A-F0-9]{64}$')][string]$VoiceHash,
    [string]$ExpectedSid
)
$ErrorActionPreference='Stop'
if(![Environment]::Is64BitProcess -or $PSVersionTable.PSEdition -ne 'Desktop'){throw 'Use x64 Windows PowerShell'}
$identity=[Security.Principal.WindowsIdentity]::GetCurrent()
$sid=$identity.User.Value
$builtDesk='@@DESK_SHA256@@'
$builtVoice='@@VOICE_SHA256@@'
$packaged=$builtDesk -match '^[0-9A-F]{64}$' -and $builtVoice -match '^[0-9A-F]{64}$'
if($packaged){
    $DeskRoot=$PSScriptRoot
    $DeskHash=$builtDesk
    $VoiceHash=$builtVoice
}elseif($Mode -eq 'Enable'){throw 'Use Enable only from the verified portable ZIP'}
if($Mode -in 'Install','Remove'){
    if(!([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Administrator consent required'}
    if($Mode -eq 'Install' -and $ExpectedSid -ne $sid){throw 'Use the same interactive account'}
}
$base=[Environment]::GetFolderPath('ProgramFiles')
$dir=Join-Path $base "Codex Desk Voice $sid"
$exe=Join-Path $dir 'Skydive.Voice.exe'
$pin=Join-Path $dir 'desk.pin'
$name="Codex Desk Skydive $sid"
function Assert-Direct([string]$path){
    while($path){
        if(([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw 'Unexpected link'}
        $path=[IO.Path]::GetDirectoryName($path)
    }
}
Assert-Direct $base
$service=New-Object -ComObject Schedule.Service
$service.Connect()
$folder=$service.GetFolder('\')
$previous=$null
try{$previous=$folder.GetTask($name)}catch{if($_.Exception.GetBaseException().HResult -ne -2147024894){throw}}
if($Mode -eq 'Remove'){
    Assert-Direct $dir
    if($previous){
        $actions=$previous.Definition.Actions
        if($previous.State -in 2,4 -or $actions.Count -ne 1 -or $actions.Item(1).Path -ne $exe -or $actions.Item(1).Arguments -ne '--managed'){throw 'Close Desk and check the registered task'}
    }
    foreach($item in Get-ChildItem -LiteralPath $dir -Force){
        if($item.PSIsContainer -or $item.FullName -notin @($pin,$exe)){throw 'Unexpected contents'}
        Assert-Direct $item.FullName
    }
    if($previous){$folder.DeleteTask($name,0)}
    foreach($file in $pin,$exe){if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}}
    [IO.Directory]::Delete($dir,$false)
    return
}
if($Mode -ne 'Check' -and ($previous -or (Test-Path -LiteralPath $dir))){throw 'Existing grant. Remove it explicitly before replacing it.'}
if(!$DeskHash -or !$VoiceHash -or $DeskRoot -notmatch '^[A-Za-z]:\\' -or $DeskRoot -match '[\r\n%]'){throw 'Local Desk installation and pinned hashes required'}
# The original published 1.0.0 archive predates the managed protocol.
if($VoiceHash -eq '1AC3EA3AAE24CC46513FD1AE6979FDE747E6422E0415D1FE4E40D35D81A8D1AA'){throw 'This release lacks managed voice support'}
$desk=Join-Path $DeskRoot 'CodexDesk.exe'
$src=Join-Path $DeskRoot 'Modules\Skydive.Voice.exe'
Assert-Direct $desk
Assert-Direct $src
if((Get-FileHash -LiteralPath $desk).Hash -ne $DeskHash -or (Get-FileHash -LiteralPath $src).Hash -ne $VoiceHash){throw 'Unexpected build'}
$def=$service.NewTask(0)
$def.RegistrationInfo.Description='Codex Desk - Skydive voice shortcut, on demand only. Ends when Desk disconnects.'
$def.Principal.UserId=$sid
$def.Principal.LogonType=3
$def.Principal.RunLevel=1
$def.Settings.DisallowStartIfOnBatteries=$false
$def.Settings.StopIfGoingOnBatteries=$false
$def.Settings.AllowDemandStart=$true
$def.Settings.MultipleInstances=2
$def.Settings.ExecutionTimeLimit='PT0S'
$action=$def.Actions.Create(0)
$action.Path=$exe
$action.WorkingDirectory=$dir
$action.Arguments='--managed'
$acl=[Security.AccessControl.DirectorySecurity]::new()
$acl.SetSecurityDescriptorSddlForm("O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FRFX;;;$sid)")
$security="O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;$sid)"
if($Mode -in 'Check','Enable'){
    if($def.Triggers.Count -or $def.Actions.Count -ne 1 -or $def.Actions.Item(1).Path -ne $exe){throw 'Unexpected task'}
    'Preflight OK: pinned build, protected directory, one fixed action, no triggers'
    if($Mode -eq 'Enable'){
        # Only the explicit Enable command can prompt. No password or saved arguments.
        $shell=Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
        $options=@('-NoProfile','-File',('"'+$PSCommandPath+'"'),'-Mode','Install','-ExpectedSid',$sid)
        $setup=Start-Process -FilePath $shell -ArgumentList $options -Verb RunAs -WindowStyle Hidden -WorkingDirectory ([Environment]::SystemDirectory) -Wait -PassThru
        if($setup.ExitCode -ne 0){throw 'Installation failed'}
        'Skydive access enabled. Start Desk normally.'
    }
    return
}
$created=$false
try{
    $null=[IO.Directory]::CreateDirectory($dir,$acl)
    Assert-Direct $dir
    $actual=[IO.Directory]::GetAccessControl($dir)
    if(!$actual.AreAccessRulesProtected -or $actual.GetOwner([Security.Principal.SecurityIdentifier]).Value -ne 'S-1-5-32-544' -or
        [IO.Directory]::GetFileSystemEntries($dir).Length){throw 'Unsafe directory'}
    $created=$true
    $bytes=[IO.File]::ReadAllBytes($src)
    $sha=[Security.Cryptography.SHA256]::Create()
    try{if([BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') -ne $VoiceHash){throw 'Voice build changed'}}finally{$sha.Dispose()}
    [IO.File]::WriteAllBytes($exe,$bytes)
    [IO.File]::WriteAllLines($pin,[string[]]@($desk,$DeskHash.ToUpperInvariant()))
    foreach($file in $exe,$pin){
        $fileAcl=[Security.AccessControl.FileSecurity]::new()
        $fileAcl.SetSecurityDescriptorSddlForm($security)
        [IO.File]::SetAccessControl($file,$fileAcl)
    }
    # CREATE | DONT_ADD_PRINCIPAL_ACE. Interactive token only, never store a password.
    $null=$folder.RegisterTaskDefinition($name,$def,18,$sid,$null,3,$security)
}catch{
    if($created){
        foreach($file in $pin,$exe){if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}}
        [IO.Directory]::Delete($dir,$false)
    }
    throw
}
