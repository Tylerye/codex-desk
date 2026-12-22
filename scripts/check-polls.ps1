#requires -Version 7.2
param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference='Stop'
$native=(Resolve-Path -LiteralPath "$Path/Engine/Native/SwitcherHost.exe").Path
$work=[IO.Directory]::CreateTempSubdirectory('Desk-Poll-').FullName
$store="$work\store"
$homeDir=[IO.Directory]::CreateDirectory("$work\home").FullName
$cache="$store\usage-cache.json"
$cli="$work\fixture.exe"
# Respond only to the two offline test operations. No network, credentials or live CLI.
[IO.File]::WriteAllText("$work\fixture.cs",@'
using System;
using System.IO;
class Fixture {
    static void Main(){
        string line;
        while((line=Console.ReadLine())!=null){
            if(line.Contains("\"initialize\""))Console.WriteLine("{\"id\":0,\"result\":{}}");
            if(!line.Contains("rateLimits"))continue;
            if(File.Exists(Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME"),"deny")))
                Console.WriteLine("{\"id\":1,\"result\":{}}");
            else Console.WriteLine("{\"id\":1,\"result\":{\"rateLimits\":{\"secondary\":{\"windowDurationMins\":10080,\"resetsAt\":2100000000,\"usedPercent\":10}}}}");
        }
    }
}
'@)
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo "/out:$cli" "$work\fixture.cs"
if($LASTEXITCODE){throw 'Poll fixture compilation failed'}
function Invoke-DeskPoll([string]$space,[int]$expected){
    $claims=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('{"email":"fixture@example.com"}'))
    $fake=@{auth_mode='chatgpt';tokens=@{account_id=$space;id_token="x.$claims.x";access_token='sample';refresh_token='sample'}}
    [IO.File]::WriteAllText("$homeDir\auth.json",($fake|ConvertTo-Json -Compress))
    $start=[Diagnostics.ProcessStartInfo]::new($native)
    $start.WorkingDirectory=Split-Path $native
    $start.UseShellExecute=$false
    $start.RedirectStandardOutput=$start.RedirectStandardInput=$start.RedirectStandardError=$start.CreateNoWindow=$true
    $start.StandardInputEncoding=[Text.UTF8Encoding]::new($false)
    $start.Environment['CODEX_CLI_PATH']=$cli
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
        while($limit.Elapsed.TotalSeconds -lt 12){
            $line=$process.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(10)).GetAwaiter().GetResult()
            if(!$line){throw 'Host unexpectedly stopped'}
            $event=$line|ConvertFrom-Json
            if($event.kind -eq 'platform'){throw 'Unexpected desktop action'}
            if($event.kind -ne 'snapshot' -or !$event.state.pollID -or !(Test-Path -LiteralPath $cache)){continue}
            $poll=$event.state.pollID
            $entries=(Get-Content -LiteralPath $cache -Raw|ConvertFrom-Json).entries
            if(@($entries|Where-Object pollID -eq $poll).Count -ne $expected){continue}
            if(($expected -eq 1 -and $entries.Count -eq 2)){
                if(!($event.state.accounts.usageStatus -match 'stale|unavailable')){continue}
                if(@($entries|Where-Object pollID -eq $poll)[0].profileID -ne $event.state.activeAccountID){throw 'Partial poll attributed to wrong profile'}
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
    $first=Invoke-DeskPoll 'one' 1
    $second=Invoke-DeskPoll 'two' 2
    $id=(Get-Content -LiteralPath "$store\accounts.json" -Raw|ConvertFrom-Json).activeAccountID
    [IO.File]::WriteAllText("$store\accounts\$id\deny",'')
    $third=Invoke-DeskPoll 'one' 1
    $fourth=Invoke-DeskPoll 'one' 1
    if(@(@($first,$second,$third,$fourth)|Sort-Object -Unique).Count -ne 4){throw 'Reused poll ID'}
    'Isolated Swift quota polls OK: two workspaces, partial failure, immediate retry'
}finally{
    if([IO.Path]::GetDirectoryName($work) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
       [IO.Path]::GetFileName($work).StartsWith('Desk-Poll-')){[IO.Directory]::Delete($work,$true)}
}
