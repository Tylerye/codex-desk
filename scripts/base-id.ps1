# Build identity of the files intentionally omitted from a small update.
param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Path).Path
if(!(Test-Path -LiteralPath (Join-Path $root 'Engine\DeskEngine.runtimeconfig.json'))){return ('0'*64)}
$names=[string[]]@(foreach($dir in 'Engine\dotnet','Engine\Native','Onest'){
    foreach($f in Get-ChildItem -LiteralPath (Join-Path $root $dir) -File -Recurse -Force){
        if($f.LinkType){throw 'Indirect runtime file'}
        [IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/')
    }
})
$names+=@('Engine/DeskEngine.runtimeconfig.json','Switcher-LICENSE.txt')
[array]::Sort($names,[StringComparer]::Ordinal)
$rows=foreach($name in $names){$name+' '+(Get-FileHash -LiteralPath (Join-Path $root $name)).Hash}
[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($rows -join "`n")))
