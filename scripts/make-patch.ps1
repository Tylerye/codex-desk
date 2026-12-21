#requires -Version 7.4
param([Parameter(Mandatory)][string]$Path,[Parameter(Mandatory)][string]$Destination,[string]$FullZip)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Path).Path
$secret=Join-Path $env:LOCALAPPDATA 'CodexDesk.Release\signing-v1.dpapi'
if((Get-Item -LiteralPath $secret -Force).LinkType){throw 'Unexpected signing link'}
$target=[IO.Path]::GetFullPath($Destination)
if(Test-Path -LiteralPath $target){throw 'Choose a new patch directory'}
$version=(Get-Item -LiteralPath "$root\CodexDesk.exe").VersionInfo.ProductVersion
if($version -notmatch '^\d{1,4}\.\d{1,4}\.\d{1,4}$'){throw 'Expected a stable version'}
$base=& "$PSScriptRoot\base-id.ps1" -Path $root
if($base -notmatch '^[0-9A-F]{64}$' -or $base -eq ('0'*64)){throw 'No runtime identity'}
$rsa=[Security.Cryptography.RSA]::Create()
try{
    $private=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($secret),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    try{
        $used=0
        $rsa.ImportPkcs8PrivateKey($private,[ref]$used)
        if($used -ne $private.Length){throw 'Incorrect signing key'}
    }finally{[array]::Clear($private,0,$private.Length)}
    if(![IO.File]::ReadAllText((Join-Path (Split-Path $PSScriptRoot) 'src\ReleaseKey.cs')).Contains([Convert]::ToBase64String($rsa.ExportParameters($false).Modulus))){throw 'Wrong public key'}
    [void][IO.Directory]::CreateDirectory($target)
    $patch=Join-Path $target 'Desk-win-x64.patch.zip'
    $archive=[IO.Compression.ZipFile]::Open($patch,'Create')
    try{
        foreach($name in 'Modules/Codex.Voice.exe','Modules/Skydive.Voice.exe','Engine/DeskEngine.dll','LICENSE','NOTICE','START.md','THIRD_PARTY.md','CodexDesk.exe.config','CodexDesk.exe'){
            $source=Get-Item -LiteralPath (Join-Path $root $name)
            if($source.LinkType -or $source.Length -gt 8MB){throw 'Unexpected patch input'}
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$source.FullName,$name,'Optimal')
        }
    }finally{$archive.Dispose()}
    $size=(Get-Item -LiteralPath $patch).Length
    $message="DeskPatch1 $version $base $size "+(Get-FileHash -LiteralPath $patch).Hash
    $signature=$rsa.SignData([Text.Encoding]::ASCII.GetBytes($message),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $feed=Join-Path $target 'Desk-win-x64.feed'
    [IO.File]::WriteAllText($feed,$message+"`n"+[Convert]::ToBase64String($signature),[Text.Encoding]::ASCII)
    & "$root\CodexDesk.exe" --verify-patch $target | Out-String
    if($LASTEXITCODE){throw 'The packaged client rejected this patch'}
    if($FullZip){
        $name="CodexDesk-$version-win-x64.zip"
        if((Split-Path $FullZip -Leaf) -cne $name){throw 'Wrong release archive name'}
        $stream=[IO.File]::OpenRead((Resolve-Path -LiteralPath $FullZip).Path)
        try{
            $sig=$rsa.SignData($stream,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
            $stream.Position=0
            if(!$rsa.VerifyData($stream,$sig,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){throw 'ZIP signature failed'}
            [IO.File]::WriteAllBytes((Join-Path $target "$name.sig"),$sig)
        }finally{$stream.Dispose()}
    }
    "Local patch v$version verified ($size bytes)"
}finally{$rsa.Dispose()}
