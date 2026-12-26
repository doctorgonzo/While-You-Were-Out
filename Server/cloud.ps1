# Runs the server on a rented machine from this PC, over a private connection. The machine's half of it is in the cloud folder.
#   cloud.ps1 -Status       how it's doing
#   cloud.ps1 -Start, -Stop, -Restart      stopping warns players first: -Delay 30 picks how long, -Now skips it, and -Cancel calls it off
#   cloud.ps1 -Say "Cops are bored tonight"      across every player's screen, for 10 seconds (-For 30 for longer)
#   cloud.ps1 -Watch        what it's saying, as it says it
#   cloud.ps1 -Admin        the admin window
#   cloud.ps1 -Bots x.exe  the test bots, which Bots\run.ps1 builds first
#   cloud.ps1 -Copy         makes a copy of the houses there, and brings it home
#   cloud.ps1 -Bugs         brings home the bugs players have written in about, which -Copy does as well
#   cloud.ps1 -Deploy 0.9.5 builds the server and sends it, with that version of the game. If it won't run, the machine puts the last one back
#   cloud.ps1 -Upload 0.9.5 only sends that version's zip to the downloads address, which -Deploy does by itself
#   cloud.ps1 -Setup        sends the cloud folder, and sets the machine up with it
# Where the machine is comes from cloud.json in WhileYouWereOut-secrets, because this repository is public: "host", "key", and "address".
# r2.json beside it is where the big downloads go, Cloudflare R2: "account", "bucket", "address", "accessKeyId", and "secretAccessKey". Without it, they come from the server.
# Once that says "live": true, the desktop buttons and release.ps1 are about that machine, and the server won't start here.
param([switch]$Status, [switch]$Start, [switch]$Stop, [switch]$Restart, [switch]$Cancel, [switch]$Watch, [switch]$Admin, [switch]$Copy, [switch]$Bugs, [switch]$Setup,
    [string]$Bots, [string]$Say, [int]$For = 10, [string]$Deploy, [string]$Upload, [string]$Server, [switch]$NoGame, [int]$Delay = 15, [switch]$Now, [string]$To, [switch]$Quiet)
$ErrorActionPreference = 'Stop'
$secrets = Join-Path $env:USERPROFILE 'WhileYouWereOut-secrets'
$cloud = Get-Content (Join-Path $secrets 'cloud.json') -Raw | ConvertFrom-Json
$windows = Join-Path $env:SystemRoot 'System32\OpenSSH'
$ssh = Join-Path $windows 'ssh.exe'; $scp = Join-Path $windows 'scp.exe'
$with = @('-i', [Environment]::ExpandEnvironmentVariables($cloud.key), '-o', 'IdentitiesOnly=yes', '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=15', '-o', 'ServerAliveInterval=15')
if ($Now) { $Delay = 0 }

function Invoke-There([string]$what) {
    & $ssh @with $cloud.host $what
    if ($LASTEXITCODE -ne 0) { throw "The machine said no to: $($what -replace ' [A-Za-z0-9+/=]{12,}', ' ...')" }
}
function Send-There([string[]]$files, [string]$where) {
    & $scp @with -q -C @files "$($cloud.host):$where"
    if ($LASTEXITCODE -ne 0) { throw 'It didn''t all get there. Nothing was changed.' }
}
# Asks the storage place for something. The key goes in through the back, so it's never in a command anybody could see.
function Invoke-Storage([string]$name, [string[]]$how) {
    $key = "user = `"$($r2.accessKeyId.Trim()):$($r2.secretAccessKey.Trim())`""
    $said = $key | & (Join-Path $env:SystemRoot 'System32\curl.exe') -K - -sS --aws-sigv4 'aws:amz:auto:s3' @how "https://$($r2.account).r2.cloudflarestorage.com/$($r2.bucket)/$name"
    if ($LASTEXITCODE -ne 0) { throw 'Cloudflare''s storage didn''t answer. Nothing was changed.' }
    $said
}
# Puts a version's zip there, unless it's there already, and makes sure it's the same one.
function Send-Storage([string]$version) {
    $zip = Join-Path $PSScriptRoot "data\updates\$version.zip"; $name = "$version.zip"
    $same = '"' + (Get-FileHash $zip -Algorithm MD5).Hash.ToLower() + '"'
    if ((Invoke-Storage $name '-I') -match "(?i)^etag: $same") { Write-Host "$name is at the downloads address already."; return }
    Write-Host ('Sending {0} to the downloads address, {1:n0} MB.' -f $name, ((Get-Item $zip).Length / 1MB))
    $code = Invoke-Storage $name '-T', $zip, '-H', 'Content-Type: application/zip', '-H', 'Cache-Control: public, max-age=31536000, immutable', '-o', 'NUL', '-w', '%{http_code}'
    if ($code -ne 200) { throw "Cloudflare's storage wouldn't take it: $code. Nothing was changed." }
    if (-not ((Invoke-Storage $name '-I') -match "(?i)^etag: $same")) { throw 'It got there damaged. Nothing was changed.' }
    # Nobody's offered an old one, and only so much is free.
    Get-ChildItem (Join-Path $PSScriptRoot 'data\updates') -Filter '*.zip' | Where-Object { $_.BaseName -match '^\d+\.\d+\.\d+$' } |
        Sort-Object { [version]$_.BaseName } -Descending | Select-Object -Skip 10 -First 3 | ForEach-Object { Invoke-Storage $_.Name '-X', 'DELETE' | Out-Null }
}
$r2 = if (Test-Path (Join-Path $secrets 'r2.json')) { Get-Content (Join-Path $secrets 'r2.json') -Raw | ConvertFrom-Json } else { $null }
if ($r2 -and -not ($r2.accessKeyId -and $r2.secretAccessKey)) { $r2 = $null }

# The admin window and the test bots only get an answer on the machine the server's on. This connection makes this PC count as that machine, for as long
# as what's using it is open. It's never on 5180, which would be a server on this PC.
function Use-Way([int]$port, [scriptblock]$do) {
    $line = (@($with) + @('-o', 'ExitOnForwardFailure=yes', '-N', '-L', "127.0.0.1:${port}:localhost:5180", '-L', "[::1]:${port}:localhost:5180", $cloud.host) | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } }) -join ' '
    $way = Start-Process -FilePath $ssh -ArgumentList $line -WindowStyle Hidden -PassThru
    try {
        $open = $false
        for ($i = 0; $i -lt 40 -and -not $open -and -not $way.HasExited; $i++) {
            try { $open = (Invoke-WebRequest "http://localhost:$port/admin" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { Start-Sleep -Milliseconds 300 }
        }
        if (-not $open) { throw $(if ($way.HasExited) { 'The private connection didn''t open. Is that window open already?' } else { 'The server there isn''t answering.' }) }
        & $do
    }
    finally { if (-not $way.HasExited) { Stop-Process -Id $way.Id -Force } }
}
# Each report is one page, made by BugReports.cs. It's only taken off the machine once it's here and it's the same. They have players' screens in them, so
# they go in a folder of their own outside OneDrive, unless cloud.json says where to keep "bugs".
function Get-BugsFolder { if ($cloud.bugs) { [Environment]::ExpandEnvironmentVariables($cloud.bugs) } else { Join-Path $env:USERPROFILE 'While You Were Out bug reports' } }
function Get-Bugs {
    $home_ = Get-BugsFolder
    New-Item -ItemType Directory -Force $home_ | Out-Null
    $there = '/var/lib/wywo/data/bugs'; $new = 0
    foreach ($line in @(Invoke-There "if [ -d $there ]; then find $there -maxdepth 1 -type f -name 'bug-*.html' -exec sha256sum {} +; fi")) {
        # Only a name the server would give one. It's about to be part of a command.
        if ($line -cnotmatch '^([0-9a-f]{64})  /var/lib/wywo/data/bugs/(bug-(\d{8})-\d{6}-\d+-[0-9a-f]{8}\.html)$') { continue }
        $hash = $Matches[1]; $name = $Matches[2]; $here = Join-Path $home_ $name
        & $scp @with -q "$($cloud.host):$there/$name" "$here.part"
        if ($LASTEXITCODE -ne 0) { throw "A bug report didn't come home: $name" }
        if ((Get-FileHash "$here.part" -Algorithm SHA256).Hash -ne $hash) { Remove-Item -LiteralPath "$here.part"; throw "A bug report came home damaged: $name" }
        Move-Item -LiteralPath "$here.part" $here -Force
        Invoke-There "rm -f $there/$name"
        $new++
    }
    # The privacy policy says a year.
    Get-ChildItem $home_ -File -Filter 'bug-*.html' | Where-Object { $_.Name -match '^bug-(\d{8})-' -and ((Get-Date) - [datetime]::ParseExact($Matches[1], 'yyyyMMdd', $null)).TotalDays -ge 365 } | Remove-Item
    Write-Host $(if ($new) { "$new new bug reports in $home_" } else { "No new bug reports. The rest are in $home_" })
}
function New-Workplace { (New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) "wywo-cloud-$([Guid]::NewGuid().ToString('N'))")).FullName }

if ($PSBoundParameters.ContainsKey('Say')) {
    $words = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Say))
    Invoke-There "wywo say '$words' $For"
}
elseif ($Cancel) { Invoke-There 'wywo cancel' }
elseif ($Start) { Invoke-There 'wywo start' }
elseif ($Stop) { Invoke-There "wywo stop $Delay" }
elseif ($Restart) { Invoke-There "wywo restart $Delay" }
elseif ($Watch) { & $ssh @with $cloud.host 'wywo follow' }
elseif ($Setup) {
    Invoke-There 'mkdir -p /root/cloud'
    Send-There (Get-ChildItem (Join-Path $PSScriptRoot 'cloud') -File).FullName '/root/cloud/'
    Invoke-There "sed -i 's/\r`$//' /root/cloud/* && bash /root/cloud/setup.sh"
}
elseif ($Admin) {
    $edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $edge) { throw 'This needs Microsoft Edge.' }
    # The bug reports that have come home are on this PC, so its Bugs tab gets those from here. (bugs-at-home.ps1)
    $listener = New-Object System.Net.HttpListener; $listener.Prefixes.Add('http://localhost:5183/')
    $home_ = Get-BugsFolder; $page = 'http://localhost:5181'; $url = "$page/admin"; $reads = $null
    try {
        $listener.Start()
        $reads = [PowerShell]::Create().AddScript([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'bugs-at-home.ps1'))).AddArgument($listener).AddArgument($home_).AddArgument($page)
        [void]$reads.BeginInvoke(); $url += '?home=5183'
    } catch { Write-Host "The Bugs tab won't have the ones on this PC: $($_.Exception.Message)" }
    try { Use-Way 5181 {
        Start-Process -FilePath $edge -Wait -ArgumentList "--app=$url", '--window-size=1100,780', "--user-data-dir=`"$env:LOCALAPPDATA\WhileYouWereOut\cloud-admin-window`"", '--no-first-run'
    } }
    finally { $listener.Close(); if ($reads) { $reads.Dispose() } }
}
elseif ($Bots) {
    Use-Way 5182 {
        $env:WYWO_BOTS_SERVER = 'http://localhost:5182'
        Start-Process -FilePath $Bots -Wait
    }
}
elseif ($Copy) {
    # Every hour, from the task scheduler. After three misses in a row, it says so on the screen.
    if (-not $To) { $To = $cloud.copies }
    if (-not $To) { throw 'cloud.json doesn''t say where to keep "copies".' }
    New-Item -ItemType Directory -Force $To | Out-Null
    $missed = Join-Path $To 'missed.txt'
    try {
        $there = @(Invoke-There 'wywo copy')[-1].Trim()
        if ($there -notmatch '^/var/lib/wywo/copies/houses-[0-9-]+\.tar\.gz$') { throw "The machine made something odd: $there" }
        $name = Split-Path $there -Leaf; $here = Join-Path $To $name
        & $scp @with -q "$($cloud.host):$there" "$here.part"
        if ($LASTEXITCODE -ne 0) { throw 'The copy didn''t come home.' }
        $hash = (@(Invoke-There "sha256sum $there")[-1] -split ' ')[0]
        if ((Get-FileHash "$here.part" -Algorithm SHA256).Hash -ne $hash) { throw 'The copy came home damaged.' }
        Move-Item "$here.part" $here
        if (Test-Path $missed) { Remove-Item $missed }
        # All of a week's, then one a day, and nothing over a year old: the privacy policy promises that.
        $copies = Get-ChildItem $To -Filter 'houses-*.tar.gz' | Sort-Object Name
        # Ones from before the server moved here too, since there's no server at home to do it anymore. Never without a week of newer ones, in case the clock's wrong.
        $days = @{}
        if (@($copies | Where-Object { $_.LastWriteTime -gt (Get-Date).AddDays(-14) }).Count -ge 7) {
            foreach ($folder in (Split-Path $To), (Join-Path $PSScriptRoot 'data\backups')) {
                Get-ChildItem $folder -File -ErrorAction SilentlyContinue |
                    Where-Object { $_.Name -match '^(daily|before-update|replaced)-(\d{4}-\d\d-\d\d)(-\d{6})?\.db$' -and ((Get-Date) - [datetime]$Matches[2]).TotalDays -ge 365 } | Remove-Item
            }
        }
        foreach ($one in $copies) {
            if ($one.Name -notmatch '^houses-(\d{4}-\d\d-\d\d)-\d{6}\.tar\.gz$') { continue }
            $day = $Matches[1]; $age = ((Get-Date) - [datetime]$day).TotalDays
            if (($age -gt 8 -and $days[$day]) -or $age -gt 364) { Remove-Item -LiteralPath $one.FullName }
            $days[$day] = $true
        }
        Write-Host "Copied to $here"
    }
    catch {
        $times = 1 + $(if (Test-Path $missed) { @(Get-Content $missed).Count } else { 0 })
        "$(Get-Date -Format s) $($_.Exception.Message)" | Out-File $missed -Append -Encoding utf8
        if ($Quiet -and $times % 24 -eq 3) { (New-Object -ComObject WScript.Shell).Popup("The hourly copy of everybody's houses has failed $times times in a row. Is the server's machine up?`n`n$($_.Exception.Message)", 0, 'While You Were Out', 48) | Out-Null }
        throw
    }
    # The houses are home by now, so trouble with these isn't trouble with those.
    try { Get-Bugs } catch { Write-Host "The bug reports didn't come: $($_.Exception.Message)" }
}
elseif ($Bugs) { Get-Bugs }
elseif ($Upload) {
    if ($Upload -notmatch '^\d+\.\d+\.\d+$') { throw 'That isn''t a version.' }
    if (-not $r2) { throw 'There''s no r2.json, or no key in it.' }
    Send-Storage $Upload
}
elseif ($Deploy) {
    if ($Deploy -notmatch '^\d+\.\d+\.\d+[a-z0-9-]*$') { throw 'That isn''t a version.' }
    $work = New-Workplace
    try {
        if (-not $Server) {
            Write-Host 'Building the server for Linux.'
            $Server = Join-Path $work 'server'
            # Its own folder for everything it makes, so it doesn't get in the way of a server running from this one.
            $said = & dotnet publish $PSScriptRoot -c Release -r linux-x64 --self-contained --artifacts-path (Join-Path $work 'made') -o $Server --nologo -v q
            if ($LASTEXITCODE -ne 0) { throw "The server didn't build: $($said | Select-Object -Last 3)" }
        }
        $send = @(Join-Path $work "$Deploy.server.tar.gz")
        & (Join-Path $env:SystemRoot 'System32\tar.exe') -czf $send[0] -C $Server .
        if ($LASTEXITCODE -ne 0) { throw 'The server wouldn''t pack.' }
        if (-not $NoGame) {
            $updates = Join-Path $PSScriptRoot 'data\updates'
            if ((Get-Content (Join-Path $updates 'latest.json') -Raw | ConvertFrom-Json).version -ne $Deploy) { throw "The newest game built here isn't $Deploy." }
            if ($r2) { Send-Storage $Deploy } # before anybody's told about it
            Copy-Item (Join-Path $updates 'latest.json') (Join-Path $work "$Deploy.latest.json")
            $send += Join-Path $work "$Deploy.latest.json"
            foreach ($kind in 'files', 'zip') {
                $file = Join-Path $updates "$Deploy.$kind"
                $hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
                # Not twice, if it's there already.
                & $ssh @with $cloud.host "echo '$hash  /var/lib/wywo/data/updates/$Deploy.$kind' | sha256sum --status -c 2>/dev/null"
                if ($LASTEXITCODE -ne 0) { $send += $file }
            }
        }
        $sums = Join-Path $work "$Deploy.sums"
        [IO.File]::WriteAllText($sums, (($send | ForEach-Object { (Get-FileHash $_ -Algorithm SHA256).Hash.ToLower() + '  ' + (Split-Path $_ -Leaf) }) -join "`n") + "`n")
        Write-Host ('Sending {0:n0} MB.' -f (($send | Get-Item | Measure-Object Length -Sum).Sum / 1MB))
        Send-There ($send + $sums) '/opt/wywo/incoming/'
        Invoke-There "wywo deploy $Deploy $Delay"
        # What players get, and not only what the machine says.
        $outside = $null
        for ($i = 0; $i -lt 10 -and -not $outside; $i++) { try { $outside = Invoke-RestMethod "$($cloud.address)/hello" -TimeoutSec 5 } catch { Start-Sleep 2 } }
        if (-not $outside) { throw "It's running, but $($cloud.address) isn't answering from here." }
        if (-not $NoGame -and (Invoke-RestMethod "$($cloud.address)/update" -TimeoutSec 10).version -ne $Deploy) { throw "It's running, but it isn't offering $Deploy from outside." }
        Write-Host "Version $Deploy is out, and answering at $($cloud.address)"
    }
    finally { if ($work -and (Split-Path $work -Leaf) -like 'wywo-cloud-*') { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue } }
}
else { Invoke-There 'wywo status' }
