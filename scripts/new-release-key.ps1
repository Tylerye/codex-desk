#requires -Version 7.4
# Run once on the publisher's Windows account. No private values in the checkout.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
if(!$IsWindows){throw 'Requires Windows DPAPI'}
$public=Join-Path (Split-Path $PSScriptRoot) 'src\ReleaseKey.cs'
$dir=Join-Path $env:LOCALAPPDATA 'CodexDesk.Release'
$secret=Join-Path $dir 'signing-v1.dpapi'
if((Test-Path -LiteralPath $secret) -or (Test-Path -LiteralPath $public)){throw 'An existing release key will never be replaced'}
if([IO.Path]::GetFullPath($dir).StartsWith((Split-Path $PSScriptRoot)+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Refuse a key in the source tree'}
[void][IO.Directory]::CreateDirectory($dir)
if((Get-Item -LiteralPath $dir -Force).LinkType){throw 'Indirect signing directory'}
$rsa=[Security.Cryptography.RSA]::Create(3072)
try {
    $private=$rsa.ExportPkcs8PrivateKey()
    try{
        $encrypted=[Security.Cryptography.ProtectedData]::Protect($private,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
        $stream=[IO.File]::Open($secret,'CreateNew','Write','None')
        try{$stream.Write($encrypted);$stream.Flush($true)}finally{$stream.Dispose()}
    }finally{[array]::Clear($private,0,$private.Length)}
    $modulus=[Convert]::ToBase64String($rsa.ExportParameters($false).Modulus)
    $body='// Public RSA-3072 verification key only. See docs/UPDATES.md.'+"`n"+'namespace HarnessPanel { internal static class ReleaseKey { internal const string Modulus="'+$modulus+'"; } }'+"`n"
    $file=[IO.File]::Open($public,'CreateNew','Write','None')
    try{$file.Write([Text.Encoding]::UTF8.GetBytes($body))}finally{$file.Dispose()}
    'Public key ready. The private key is protected for the current Windows account.'
}finally{$rsa.Dispose()}
