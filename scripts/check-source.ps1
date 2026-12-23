#requires -Version 7.4
# Worktree, index or a real Git tree. Reports categories only, never matching values.
[CmdletBinding(DefaultParameterSetName='Work')]
param([Parameter(ParameterSetName='Index')][switch]$Index,
      [Parameter(ParameterSetName='Tree')][ValidatePattern('^[0-9a-f]{40,64}$')][string]$Tree,
      [switch]$CheckAuthor)
$ErrorActionPreference='Stop'
$repo=(Resolve-Path (Split-Path $PSScriptRoot)).Path
function Read-SourceBlob([string]$id){
    if($id -notmatch '^[0-9a-f]{40,64}$'){throw 'Invalid object'}
    $psi=[Diagnostics.ProcessStartInfo]::new("git","cat-file blob $id")
    $psi.WorkingDirectory=$repo
    $psi.UseShellExecute=$false
    $psi.RedirectStandardOutput=$true
    $psi.CreateNoWindow=$true
    $p=[Diagnostics.Process]::Start($psi)
    $ms=[IO.MemoryStream]::new()
    try{
        $p.StandardOutput.BaseStream.CopyTo($ms)
        $p.WaitForExit()
        if($p.ExitCode){throw 'Could not read source object'}
        return ,$ms.ToArray()
    }finally{$ms.Dispose();$p.Dispose()}
}
function Test-SourceText([string]$text){
    $checks=[ordered]@{
        'private key'='-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY-----'
        'service credential'='(?<![a-z0-9])(?:gh[pousr]_[A-Za-z0-9]{25,}|github_pat_[A-Za-z0-9_]{30,}|sk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{22,}|AKIA[0-9A-Z]{16}|xox[baprs]-[A-Za-z0-9\-]{20,})'
        'bearer or JWT'='(?i)\b(?:Bearer\s+[a-z0-9_+./=-]{18,}|eyJ[a-z0-9_-]{9,}\.eyJ[a-z0-9_-]{6,}\.[a-z0-9_-]{5,})'
        'literal secret'='(?i)["'']?(?:access_token|refresh_token|id_token|client_secret|password|api_key|apikey|sessionid)["'']?\s*[:=]\s*["''][^"'']{14,}["'']'
        'home directory'='(?i)(?:[a-z]:[\\/]+(?:Users|Documents and Settings|CodexChatGPT)[\\/]+|/(?:home|Users)/[^/\s]+/)'
        'personal address'='(?i)\b[a-z0-9_+.-]+@(?!(?:example\.(?:com|org|net)|other\.invalid|auth\.openai\.com)\b)[a-z0-9.-]+\.[a-z]{2,}\b'
        'local network address'='(?<![0-9])(?:192\.168|10\.\d{1,3}|172\.(?:1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}(?![0-9])'
        'authentication header'='(?i)\b(?:Cookie|Set-Cookie):\s*[a-z0-9_-]+=[a-z0-9_.%/+~-]{10,}'
    }
    foreach($rule in $checks.GetEnumerator()){if($text -cmatch $rule.Value){$rule.Key}}
}
function Assert-TestPaths {
    $probes=@('out/next/auth.json','out/new.log','.env','.env.local','docs/real.png','src/accounts.json','tests/auth.json',
         'src/device.sqlite-wal','src/Profiles/token.cs','src/output/stale.cs','scripts/users.db','credentials.pem','src/LocalHome.txt',
         'src/UseExistingSwitcher.flag','samples/login.json','tests/cache.zip','test.dpapi','src/.codex/session.cs',
         'tests/backup/test.cs','src/test.exe','secrets.local','src/tokens.jsonl','src/desktop.lnk','scripts/unrelated.ps1.bak','docs/images/personal.png','docs/INSTALL.local.md','llms.private.txt')
    $ignored=@(git -C $repo -c core.quotepath=false check-ignore --no-index -- @probes)
    if($LASTEXITCODE -or @($probes|Where-Object {$_ -notin $ignored}).Count){throw 'One or more privacy probes are not ignored'}
    $samples=@(('ghp_'+'z'*34),('sk-proj-'+'T'*30),('-----BEGIN '+'PRIVATE KEY-----'),('C:'+'\Users\'+'sample\data'),('sample'+'@private.invalid'),('Bearer '+'Q'*24))
    foreach($sample in $samples){if(!(Test-SourceText $sample)){throw 'Privacy scanner self-test failed'}}
    "Excluded test paths: $($probes.Count), synthetic leak tests: $($samples.Count)"
}
Assert-TestPaths
if($CheckAuthor){
    foreach($field in 'GIT_AUTHOR_IDENT','GIT_COMMITTER_IDENT'){
        $value=git -C $repo var $field
        if($LASTEXITCODE -or $value -notmatch ' <(?:\d+\+)?[A-Za-z\d-]+@users\.noreply\.github\.com> '){throw 'Git email is not masked'}
    }
    'Author and committer use noreply'
}
$map=@{}
if($Tree -or $Index){
    $list=if($Tree){git -C $repo -c core.quotepath=false ls-tree -r $Tree}else{git -C $repo -c core.quotepath=false ls-files --stage}
    if($LASTEXITCODE){throw 'Cannot list Git files'}
    foreach($line in $list){
        if($line -cnotmatch '^100(?:644|755) (?:blob )?([0-9a-f]{40,64})(?: 0)?\t(.+)$'){throw 'Unexpected Git mode, link or merge state'}
        $map.Add($Matches[2],$Matches[1])
    }
}else{
    $list=git -C $repo -c core.quotepath=false ls-files --cached --others --exclude-standard
    if($LASTEXITCODE){throw 'Cannot list working files'}
    foreach($path in $list){$map.Add($path,'')}
}
foreach($need in @('LICENSE','NOTICE','README.md','README.en.md','llms.txt','docs/INSTALL.md','docs/INSTALL.en.md','docs/BUILD.md','docs/images/cover-ru.png','docs/images/cover-en.png','docs/images/welcome.png','SECURITY.md','.gitignore','src/Program.cs','src/ReleaseKey.cs','scripts/build.ps1','assets/Desk.ico','docs/START.md')){
    if(!$map.ContainsKey($need)){throw "Missing required file $need"}
}
$allow='^(?:\.gitattributes|\.gitignore|\.github/workflows/windows\.yml|LICENSE|NOTICE|README\.md|README\.en\.md|llms\.txt|THIRD_PARTY\.md|SECURITY\.md|scripts/[a-z0-9-]+\.ps(?:1|d1)|tests/Conflict\.swift|(?:tests|src)/(?:[A-Za-z]+/)*[A-Za-z0-9]+\.cs|src/Desk\.(?:config|manifest)|native/(?:LICENSE|Package\.swift|licenses/[a-zA-Z]+-LICENSE\.txt|Sources/(?:[A-Za-z]+/)+[A-Za-z0-9]+\.(?:h|c|swift))|docs/(?:START\.md|INSTALL\.md|INSTALL\.en\.md|BUILD\.md|UPDATES\.md|images/(?:home|accounts|advice|suggestions|settings|black|icons|cover-ru|cover-en|welcome|compact|color|keys|list|sorting|add|switch|totals|startup|light)\.png)|assets/(?:Desk\.ico|Onest/(?:OFL\.txt|Onest-(?:Bold|Regular|Medium|SemiBold)\.ttf)))$'
$utf8=[Text.UTF8Encoding]::new($false,$true)
# Do not silently replace reviewed demo screenshots, icons or fonts with personal files.
$reviewed=@{
    'docs/images/light.png'='4693046FCFDA3C645755E1786BB8E2BA48C7455C84908BFBEB4452692E5E5C41'
    'docs/images/startup.png'='AD1F50F82C7300EC96D803DA258637FB5D8FDB756AB00036E4A2C7F4B471DBAE'
    'docs/images/totals.png'='1DAE1A047CAE785EB8A4AC7EA54518D54AB7A05533A8F346C2BE3E052FAE8B01'
    'docs/images/switch.png'='C002E5F7F54044CCB859F09AE08DA34AC27B919E40EEE5AAD12399F1D7D98064'
    'docs/images/add.png'='C13D1182371AE685DA8112BADF411160C6F1D0CE1F9E24A442CFF1C7268206C9'
    'docs/images/sorting.png'='6517F9A1AC9306CB445029D069FAC48C73389F3217AAF3BAC32783325B2A83D6'
    'docs/images/list.png'='CFACE4B64B5B99D9FECBF758E1EC371155F8B6C819BE5CE997493C369AF0F1F4'
    'docs/images/keys.png'='3A5D2D7451E78FBC6B1B6C50DD617747FE09DF41CF93DB75404FF591CE67A9B4'
    'docs/images/color.png'='6ABC89341EA9566B3B7B1E850FFE9BC4ADA1034BCF88D1DE4CA014D26FF35E8A'
    'docs/images/compact.png'='7A6CFB9E74038213E45C4B339C21B438705ACBC933708042E95DDA9D5F61AA47'
    'docs/images/black.png'='D52112666DA1DE383202FE7697B4C5ADDC8A9FBEF8607F445ADA33AE35C2D67B'
    'docs/images/settings.png'='6D5844269850CEE77FFC4E4CB1B60EDFBEFF44DA661DB673B472545D5EE403CE'
    'docs/images/suggestions.png'='9502B0AB7E0A45493922F62E704ED2905CA653637C4EF40391D004E54732243D'
    'docs/images/advice.png'='D2C76C1355D4292C1DBE9C12A2F3EF6F89FFAF5751A9C2F4FE10BBF368F56969'
    'docs/images/accounts.png'='271A7336F530006215977173DF20C4FA725F5765619454E666096B04B1F12478'
    'assets/Desk.ico'='02C2DF1015A2114EAEEEC9B43356D80EF9FF89D92AD5156142DB136F11966C8B'
    'assets/Onest/Onest-Bold.ttf'='F59DFD26F42EAA07BC19C92B3EF17173AB4BB8F21C500D2736A88088FD9A845E'
    'assets/Onest/Onest-Medium.ttf'='ED31DDB7CA730C68C78C5F2B11B8ECB614D3FE8EAB68D17EF6F0A163BC6933AD'
    'assets/Onest/Onest-Regular.ttf'='FB4ADFA4CD56D1BD4B36DF74F915B4CFD3482287C14A121FA384CE9BDF385B00'
    'assets/Onest/Onest-SemiBold.ttf'='A2B3339CC901CBD63597DF0B9319898C8F1071C30FA87013F1DAC480797CE6FB'
    'docs/images/cover-en.png'='1E2B5901F00E325D528A7314A6042F41CEAC771CCB390ACF1F896BEA20AB42FC'
    'docs/images/cover-ru.png'='3DDD42A8A26169D29C69546E9C0C2C23D6B26DB1BA3294C797142532F695B835'
    'docs/images/home.png'='7B7EEE635F36B5062461F5FF6D738A966655289EB406969ED53B037E6E9CF2C8'
    'docs/images/icons.png'='643128ACD6C70AA2D691BD95881C62712977EB924C9C1855EB3017ED76048947'
    'docs/images/welcome.png'='B07D06E4EB58AC918E2ED675759978D52EDBF59A4FBF5644B0B3559126A5034A'
}
foreach($item in $reviewed.Keys){if(!$map.ContainsKey($item)){throw "Missing reviewed binary: $item"}}
$errors=0;$binary=0
foreach($name in $map.Keys|Sort-Object){
    if($name -cnotmatch $allow){$errors++;Write-Warning 'An unapproved filename is included';continue}
    if($map[$name]){$bytes=Read-SourceBlob $map[$name]}else{
        $file=Get-Item -LiteralPath (Join-Path $repo $name) -Force
        if($file.LinkType -or $file.Length -gt 3MB){throw 'Unexpected linked or large input'}
        $bytes=[IO.File]::ReadAllBytes($file.FullName)
    }
    if($bytes.Length -gt 3MB){throw 'Oversized object'}
    if($name -match '\.(ico|png|ttf)$'){
        if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -cne $reviewed[$name]){
            throw "Binary changed. Inspect it for personal data before updating the approved hash: $name"
        }
        $binary++
        $head=[Convert]::ToHexString($bytes,0,4)
        if($head -ne @{'.ico'='00000100';'.png'='89504E47';'.ttf'='00010000'}[[IO.Path]::GetExtension($name)]){throw 'Invalid image or font'}
        $value=[Text.Encoding]::ASCII.GetString($bytes) -replace '[^\x20-\x7e]+',"`n"
    }else{
        $value=$utf8.GetString($bytes)
        if($value.Contains([char]0)){throw 'Unexpected binary content'}
    }
    foreach($category in Test-SourceText $value){
        $errors++
        Write-Warning "$name - $category"
    }
}
if($errors){throw "Source check failed ($errors categories)"}
"$($PSCmdlet.ParameterSetName) OK, $($map.Count) files, $binary reviewed image/font slots"
