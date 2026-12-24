#requires -Version 7.2
param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference='Stop'
$native=(Resolve-Path -LiteralPath "$Path/Engine/Native/SwitcherHost.exe").Path
$work=[IO.Directory]::CreateTempSubdirectory('Desk-Poll-').FullName
$store="$work\store"
$homeDir=[IO.Directory]::CreateDirectory("$work\home").FullName
$cache="$store\usage-cache-v2.json"
$cli="$work\fixture.exe"
# Respond only to offline test operations. No network, credentials or live CLI.
[IO.File]::WriteAllText("$work\fixture.cs",@'
using System;
using System.IO;
class Fixture {
    static void Main(){
        string line;
        while((line=Console.ReadLine())!=null){
            if(line.Contains("\"initialize\""))Console.WriteLine("{\"id\":0,\"result\":{}}");
            if(line.Contains("login") && line.Contains("start")){
                Console.WriteLine("{\"id\":1,\"result\":{\"authUrl\":\"https://auth.openai.com/?fixture=1\"}}");
                continue;
            }
            if(!line.Contains("rateLimits"))continue;
            var root=Environment.GetEnvironmentVariable("CODEX_HOME");
            var sandbox=Path.GetDirectoryName(typeof(Fixture).Assembly.Location);
            if(!Path.GetFullPath(root).StartsWith(sandbox+"\\",StringComparison.OrdinalIgnoreCase))return;
            if(File.Exists(Path.Combine(root,"change-login"))){
                File.WriteAllText(Path.Combine(root,"auth.json"),"{}");
            }
            if(File.Exists(Path.Combine(root,"slow"))){
                File.WriteAllText(Path.Combine(root,"begin"),DateTime.UtcNow.Ticks.ToString());
                System.Threading.Thread.Sleep(350);
                File.WriteAllText(Path.Combine(root,"finish"),DateTime.UtcNow.Ticks.ToString());
            }
            if(File.Exists(Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME"),"deny")))
                Console.WriteLine("{\"id\":1,\"error\":{\"code\":-32000,\"message\":\"refresh_token_revoked\"}}");
            else if(File.Exists(Path.Combine(root,"monthly")))
                Console.WriteLine("{\"id\":1,\"result\":{\"rateLimits\":{\"primary\":{\"windowDurationMins\":43200,\"resetsAt\":2100000000,\"usedPercent\":10}}}}");
            else Console.WriteLine("{\"id\":1,\"result\":{\"rateLimits\":{\"secondary\":{\"windowDurationMins\":10080,\"resetsAt\":2100000000,\"usedPercent\":10}}}}");
        }
    }
}
'@)
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo "/out:$cli" "$work\fixture.cs"
if($LASTEXITCODE){throw 'Poll fixture compilation failed'}
function Invoke-DeskPoll([string]$space,[int]$expected,[switch]$CancelLogin,[switch]$Disabled,[switch]$ReadOnlyCache,[switch]$ChangedLogin){
    $claims=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('{"email":"fixture@example.com"}'))
    $fake=@{auth_mode='chatgpt';tokens=@{account_id=$space;id_token="x.$claims.x";access_token='sample';refresh_token='sample'}}
    [IO.File]::WriteAllText("$homeDir\auth.json",($fake|ConvertTo-Json -Compress))
    $start=[Diagnostics.ProcessStartInfo]::new($native)
    $start.WorkingDirectory=Split-Path $native
    $start.UseShellExecute=$false
    $start.RedirectStandardOutput=$start.RedirectStandardInput=$start.RedirectStandardError=$start.CreateNoWindow=$true
    $start.StandardInputEncoding=[Text.UTF8Encoding]::new($false)
    $start.Environment['CODEX_CLI_PATH']=$cli
    $start.Environment['DESK_CLI_DISABLED']='0'
    if($Disabled){
        $start.Environment.Remove('CODEX_CLI_PATH') | Out-Null
        $start.Environment['PATH']=$work
        $start.Environment['DESK_CLI_DISABLED']='1'
    }
    $start.Environment['CODEX_HOME']=$homeDir
    $start.Environment['CODEX_SWITCHER_DATA_HOME']=$store
    $start.Environment['LOCALAPPDATA']=$work
    $process=[Diagnostics.Process]::Start($start)
    try{
        $request=@{id=1;command='initializeVerified';value=$true}
        $registry="$store\accounts.json"
        if(Test-Path -LiteralPath $registry){
            $match=(Get-Content -LiteralPath $registry -Raw | ConvertFrom-Json).accounts | Where-Object accountID -eq $space
            if($match){
                $id=$match.id.ToUpperInvariant()
                $request.proof=(Get-FileHash $registry).Hash+':'+$id+':'+(Get-FileHash "$store\accounts\$id\auth.json").Hash
            }
        }
        $process.StandardInput.WriteLine(($request|ConvertTo-Json -Compress))
        $limit=[Diagnostics.Stopwatch]::StartNew()
        $started=$false
        while($limit.Elapsed.TotalSeconds -lt 75){
            $line=$process.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(10)).GetAwaiter().GetResult()
            if(!$line){throw 'Host unexpectedly stopped'}
            $event=$line|ConvertFrom-Json
            if($event.kind -eq 'platform'){throw 'Unexpected desktop action'}
            if($event.kind -ne 'snapshot' -or !$event.state.pollID){continue}
            if($event.state.polling){$started=$true;continue}
            if(!$started){continue}
            if(!$event.state.activeIdentityConfirmed -or $event.state.error){throw 'Poll invalidated a valid identity'}
            if($Disabled -or $ReadOnlyCache){
                if(!($event.state.accounts.usageStatus -match 'stale|unavailable')){throw 'Missing error'}
                if($Disabled -and !($event.state.accounts.usageError -match 'executable could not be found')){throw 'Unexpected CLI error'}
                if($ReadOnlyCache -and !($event.state.accounts.usageError -match 'Quota cache unavailable')){throw 'Unexpected cache error'}
                return
            }
            if(!(Test-Path -LiteralPath $cache)){throw 'Missing cache'}
            $poll=$event.state.pollID
            $entries=(Get-Content -LiteralPath $cache -Raw|ConvertFrom-Json).entries
            if($ChangedLogin){
                if(@($entries|Where-Object pollID -eq $poll).Count -or
                   !($event.state.accounts.usageStatus -match 'stale|unavailable')){throw 'Accepted a result after login changed'}
                return
            }
            if(@($entries|Where-Object pollID -eq $poll).Count -ne $expected){continue}
            if(($expected -eq 1 -and $entries.Count -eq 2)){
                if(!($event.state.accounts.usageStatus -match 'stale|unavailable')){continue}
                if(@($entries|Where-Object pollID -eq $poll)[0].profileID -ne $event.state.activeAccountID){throw 'Partial poll attributed to wrong profile'}
                if(!($event.state.accounts.usageError -match 'refresh_token_revoked')){throw 'Lost the login failure'}
            }
            if($CancelLogin){
                $original=(Get-FileHash -LiteralPath $registry).Hash
                $process.StandardInput.WriteLine('{"id":2,"command":"add"}')
                $timer=$null
                while($limit.Elapsed.TotalSeconds -lt 18){
                    $packet=$process.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(15)).GetAwaiter().GetResult() | ConvertFrom-Json
                    if($packet.kind -eq 'platform'){
                        if($packet.method -ne 'openBrowser' -or $timer -or $packet.url -ne 'https://auth.openai.com/?fixture=1'){throw 'Unexpected platform action'}
                        $process.StandardInput.WriteLine((@{id=$packet.id;command='platformReply'}|ConvertTo-Json -Compress))
                        Start-Sleep -Milliseconds 200
                        $timer=[Diagnostics.Stopwatch]::StartNew()
                        $process.StandardInput.WriteLine('{"id":3,"command":"cancelAdd"}')
                    }
                    if($timer -and $packet.kind -eq 'snapshot' -and !$packet.state.isAddingAccount){
                        if($timer.Elapsed.TotalSeconds -gt 5){throw 'Cancellation exceeded the offline test budget'}
                        if($packet.state.error -or $original -ne (Get-FileHash -LiteralPath $registry).Hash){throw 'Cancellation failed or changed profiles'}
                        Write-Host "Swift cancellation OK $($timer.ElapsedMilliseconds) ms"
                        return $poll
                    }
                }
                throw 'Login cancellation timeout'
            }
            return $poll
        }
        throw 'Missing fresh samples'
    }finally{
        $process.StandardInput.Close()
        if(!$process.WaitForExit(3000)){$process.Kill($true);$process.WaitForExit()}
        $process.Dispose()
    }
}
try{
    $first=Invoke-DeskPoll 'one' 1 -CancelLogin
    $legacy=Join-Path $store 'usage-cache.json'
    if(Test-Path -LiteralPath $legacy){throw 'New host wrote the legacy cache'}
    [IO.File]::WriteAllText($legacy,'{"entries":[]}')
    # Only the live home advertises a monthly limit. Polling its saved copy must fail this test.
    $flag="$homeDir\monthly"
    [IO.File]::WriteAllText($flag,'')
    $null=Invoke-DeskPoll 'one' 1
    $m=(Get-Content -LiteralPath $cache -Raw|ConvertFrom-Json).entries[0].usage
    if($m.monthDays -ne 30 -or $m.monthRemainingPercent -ne 90 -or $null -ne $m.remainingPercent){throw 'Monthly CLI period lost'}
    if([IO.File]::ReadAllText($legacy) -cne '{"entries":[]}'){throw 'Legacy cache overwritten'}
    [IO.File]::Delete($flag)
    [IO.File]::WriteAllText("$homeDir\change-login",'')
    Invoke-DeskPoll 'one' 0 -ChangedLogin
    [IO.File]::Delete("$homeDir\change-login")
    $null=Invoke-DeskPoll 'one' 1
    if((Get-Content -LiteralPath $cache -Raw|ConvertFrom-Json).entries[0].usage.monthDays){throw 'Monthly flag leaked into weekly poll'}
    $truncated='{"entries":['
    [IO.File]::WriteAllText($cache,$truncated)
    $null=Invoke-DeskPoll 'one' 1
    $backup=@(Get-ChildItem -LiteralPath $store -Filter 'usage-cache.invalid-*.bak')
    if($backup.Count -ne 1 -or [IO.File]::ReadAllText($backup[0].FullName) -ne $truncated){throw 'Missing cache backup'}
    $sample=[IO.File]::ReadAllText($cache)
    [IO.File]::WriteAllText($cache,'{"schema":98,"entries":[]}')
    $before=(Get-FileHash $cache).Hash
    Invoke-DeskPoll 'one' 0 -ReadOnlyCache
    if((Get-FileHash $cache).Hash -ne $before){throw 'Unknown cache schema overwritten'}
    [IO.File]::WriteAllText($cache,$sample)
    Copy-Item -LiteralPath $cli -Destination "$work\codex.exe"
    Invoke-DeskPoll 'one' 0 -Disabled
    $second=Invoke-DeskPoll 'two' 2
    $valid=[IO.File]::ReadAllText($cache)
    $pattern=[regex]'"fetchedAt"\s*:\s*"[^"]+"'
    $bad=$pattern.Replace($valid,'"fetchedAt":"broken"',1)
    if($bad -ceq $valid){throw 'Missing fetchedAt in fixture'}
    [IO.File]::WriteAllText($cache,$bad)
    $null=Invoke-DeskPoll 'two' 2
    $archived=@(Get-ChildItem -LiteralPath $store -Filter 'usage-cache.invalid-*.bak' |
        Where-Object { [IO.File]::ReadAllText($_.FullName) -ceq $bad })
    if($archived.Count -ne 1){throw 'Missing backup of partially damaged cache'}
    $future=$pattern.Replace($valid,'"future":1,"fetchedAt":"broken"',1)
    [IO.File]::WriteAllText($cache,$future)
    Invoke-DeskPoll 'one' 0 -ReadOnlyCache
    if([IO.File]::ReadAllText($cache) -cne $future){throw 'Unknown cache entry schema overwritten'}
    [IO.File]::WriteAllText($cache,$valid)
    $dup=Get-Content -LiteralPath $cache -Raw | ConvertFrom-Json
    $dup.entries+=@($dup.entries[0])
    [IO.File]::WriteAllText($cache,($dup|ConvertTo-Json -Depth 20))
    $null=Invoke-DeskPoll 'two' 2
    if((Get-Content $cache -Raw|ConvertFrom-Json).entries.Count -ne 2){throw 'Duplicate survived refresh'}
    $id=(Get-Content -LiteralPath "$store\accounts.json" -Raw|ConvertFrom-Json).activeAccountID
    [IO.File]::WriteAllText("$store\accounts\$id\deny",'')
    $third=Invoke-DeskPoll 'one' 1
    $fourth=Invoke-DeskPoll 'one' 1
    if(@(@($first,$second,$third,$fourth)|Sort-Object -Unique).Count -ne 4){throw 'Reused poll ID'}
    'Isolated Swift quota polls OK: damaged cache, unknown schema, disabled CLI, duplicates, partial failure, retry'
    $reg=Get-Content -LiteralPath "$store\accounts.json" -Raw|ConvertFrom-Json
    $seed=Get-Content -LiteralPath "$homeDir\auth.json" -Raw|ConvertFrom-Json
    foreach($n in 1,24,100){
        $rows=@(foreach($i in 1..$n){
            $key=[guid]::NewGuid().ToString('D').ToUpperInvariant()
            $folder=[IO.Directory]::CreateDirectory("$store\accounts\$key").FullName
            $seed.tokens.account_id="space$i"
            [IO.File]::WriteAllText("$folder\auth.json",($seed|ConvertTo-Json -Depth 10 -Compress))
            [IO.File]::WriteAllText("$folder\slow",'')
            @{id=$key;accountID="space$i";email='fixture@example.com';displayName='Test';createdAt='2026-01-01T00:00:00Z'}
        })
        $reg.accounts=$rows
        $reg.activeAccountID=$rows[-1].id
        [IO.File]::WriteAllText("$homeDir\slow",'')
        foreach($marker in 'begin','finish'){[IO.File]::Delete("$homeDir\$marker")}
        [IO.File]::WriteAllText("$store\accounts.json",($reg|ConvertTo-Json -Depth 10))
        [IO.File]::WriteAllText($cache,'{"entries":[]}')
        $timer=[Diagnostics.Stopwatch]::StartNew()
        $null=Invoke-DeskPoll "space$n" $n
        $elapsed=$timer.ElapsedMilliseconds
        $events=foreach($row in $rows){
            $dir="$store\accounts\$($row.id)"
            if($row.id -eq $reg.activeAccountID){
                if(Test-Path -LiteralPath "$dir\begin"){throw 'Polled a duplicate active credential'}
                $dir=$homeDir
            }
            foreach($file in 'begin','finish'){
                [pscustomobject]@{ticks=[long][IO.File]::ReadAllText("$dir\$file");delta=if($file -eq 'begin'){1}else{-1};profile=$row.id}
            }
        }
        $peak=$running=0
        foreach($e in ($events | Sort-Object ticks,delta)){
            $running+=$e.delta
            $peak=[math]::Max($peak,$running)
        }
        if($peak -gt 4 -or $peak -lt 1 -or $running -ne 0){throw 'Concurrency budget'}
        if($reg.activeAccountID -notin @($events|Where-Object delta -eq 1|Sort-Object ticks|Select-Object -First 4 -ExpandProperty profile)){throw 'Active profile not prioritized'}
        "Profiles $n, concurrent CLI peak $peak, elapsed $elapsed ms"
    }
}finally{
    if([IO.Path]::GetDirectoryName($work) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
       [IO.Path]::GetFileName($work).StartsWith('Desk-Poll-')){[IO.Directory]::Delete($work,$true)}
}
