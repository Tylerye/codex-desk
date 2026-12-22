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
$allow='^(?:\.gitattributes|\.gitignore|\.github/workflows/windows\.yml|LICENSE|NOTICE|README\.md|README\.en\.md|llms\.txt|THIRD_PARTY\.md|SECURITY\.md|scripts/[a-z0-9-]+\.ps(?:1|d1)|(?:tests|src)/(?:[A-Za-z]+/)*[A-Za-z0-9]+\.cs|src/Desk\.(?:config|manifest)|native/(?:LICENSE|Package\.swift|licenses/[a-zA-Z]+-LICENSE\.txt|Sources/(?:[A-Za-z]+/)+[A-Za-z0-9]+\.(?:h|c|swift))|docs/(?:START\.md|INSTALL\.md|INSTALL\.en\.md|BUILD\.md|UPDATES\.md|images/(?:home|accounts|advice|suggestions|settings|linear|icons|cover-ru|cover-en|welcome|ruby|amber|jade|north|linear-dark|add|switch|totals|startup|light)\.png)|assets/(?:Desk\.ico|Onest/(?:OFL\.txt|Onest-(?:Bold|Regular|Medium|SemiBold)\.ttf)))$'
$utf8=[Text.UTF8Encoding]::new($false,$true)
# Do not silently replace reviewed demo screenshots, icons or fonts with personal files.
$reviewed=@{
    'docs/images/light.png'='361EAE60EA82B40F234CFA5F5DAD8BA230C8BD29ACF757D24210611BC1E5E779'
    'docs/images/startup.png'='7868CEE1848E7CB2EB5E88CA894D242762063B6483DB38A65226A381081CFB37'
    'docs/images/totals.png'='34FBAF9C03D4172710CB8644DB67F66637900ED3C48389F2742EE2795DBEDF62'
    'docs/images/switch.png'='6380B54CBD979EE7994A6D0EA3C1956500A452DA47F77A6C57D0564D069D8469'
    'docs/images/add.png'='46F3557B29137B232C2049BB0A3A28FE118CAFA95DC32381621E1E50D4CC5110'
    'docs/images/linear-dark.png'='BF05A0DF716D59D7F15C1E158410D2CFD969381E56B1816B0A564EBCB434A669'
    'docs/images/north.png'='2BA14E20CB3D87BCF8FAC1B3B5EE28D124DD7C62CDD1EB7F0809B65FE92F22FE'
    'docs/images/jade.png'='488C4AE4523661ABFBEAE4B67F2BB05F95018DF78A194A7EF6483A8AD8B065BB'
    'docs/images/amber.png'='165ABD823EA49AB708EB2EB776DE3CB7378D15BFCDB7C6C5544EF3C707766946'
    'docs/images/ruby.png'='451BDC55ECA3D07FD4AFAB6701A30D542F1F0400C53169AA440360165758B112'
    'docs/images/linear.png'='326D3B804ADC216D2541A2E5CC9EFADBFFE451796361FE1D0953FA331F080E5E'
    'docs/images/settings.png'='46BAA3B455DEF7F0876FCC8035C01733C32D2EEAE772E9E668BD9764E23CDA6A'
    'docs/images/suggestions.png'='1416946BD2DD01799EEA9658AEB09AC33F67042A835979225819DBC340060E89'
    'docs/images/advice.png'='69B9391CA0507A22E2A384400AA9EDA18D3E6D5011B36BF70BE1974517303ECC'
    'docs/images/accounts.png'='60F8DA684D7150DD43FC74AAD0AE3051C6C0F46D5A36B7A85D50385D4AE2C36B'
    'assets/Desk.ico'='02C2DF1015A2114EAEEEC9B43356D80EF9FF89D92AD5156142DB136F11966C8B'
    'assets/Onest/Onest-Bold.ttf'='F59DFD26F42EAA07BC19C92B3EF17173AB4BB8F21C500D2736A88088FD9A845E'
    'assets/Onest/Onest-Medium.ttf'='ED31DDB7CA730C68C78C5F2B11B8ECB614D3FE8EAB68D17EF6F0A163BC6933AD'
    'assets/Onest/Onest-Regular.ttf'='FB4ADFA4CD56D1BD4B36DF74F915B4CFD3482287C14A121FA384CE9BDF385B00'
    'assets/Onest/Onest-SemiBold.ttf'='A2B3339CC901CBD63597DF0B9319898C8F1071C30FA87013F1DAC480797CE6FB'
    'docs/images/cover-en.png'='A63BB94DB82BDA044441CCA42790103FDDC089EA85D963072BB8DC1293BAEDC3'
    'docs/images/cover-ru.png'='1A423CE779FD6AB7A96FB781A1353F28C33744511AAB0996C773407351930629'
    'docs/images/home.png'='E2174D78F083D2C68BF00432F103EE773535E999424F922A2E9AD7F223BC7A4E'
    'docs/images/icons.png'='170B1155A9FC801023F003EE44D725401E6316D3F29D81DE7CB68F8C7CB87A3D'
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
