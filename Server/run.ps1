# Starts, stops or restarts the server on this PC.
#   run.ps1            start it in this window (Ctrl+C or closing the window stops it)
#   run.ps1 -Stop      stop it
#   run.ps1 -Restart   stop it, then start it again in this window
#   run.ps1 -Restore newest   stop it, put a backup back, then start it again. -Restore list shows them all
#   run.ps1 -Plain     start it without the green: plain text in the window's own colors
# Stopping, restarting and restoring warn players first: a countdown in huge letters in the game, closeDelay seconds long
# (15 unless the settings say otherwise). -Delay 30 picks another wait for this once, -Now skips it, and
#   run.ps1 -Cancel    calls off a countdown that's running
#   run.ps1 -Say "Cops are bored tonight"   puts that across every player's screen in huge letters, for 10 seconds
#                      (-For 30 for longer, -Say "" takes it down). Typing in the server's own window and pressing Enter does the same
param([switch]$Stop, [switch]$Restart, [switch]$Plain, [string]$Restore, [int]$Delay = -1, [switch]$Now, [switch]$Cancel, [string]$Say, [int]$For = 10)

$host.UI.RawUI.WindowTitle = 'While You Were Out server'
$here = (Resolve-Path $PSScriptRoot).Path

# Once the server lives on a rented machine, these buttons are about that one, and it never starts here: two of them would be two versions of
# everybody's house. (cloud.ps1)
$cloud = Join-Path $env:USERPROFILE 'WhileYouWereOut-secrets\cloud.json'
if ((Test-Path $cloud) -and (Get-Content $cloud -Raw | ConvertFrom-Json).live) {
    $ask = @{}
    if ($Delay -ge 0) { $ask.Delay = $Delay }
    if ($Now) { $ask.Now = $true }
    if ($PSBoundParameters.ContainsKey('Say')) { $ask.Say = $Say; $ask.For = $For }
    elseif ($Restore) { Write-Host 'The server is on the rented machine now, and so are its copies. README.md says how to put one back.' -ForegroundColor Yellow; Read-Host 'Press Enter to close'; exit }
    else { $ask[$(if ($Cancel) { 'Cancel' } elseif ($Stop) { 'Stop' } elseif ($Restart) { 'Restart' } else { 'Start' })] = $true }
    try { & (Join-Path $here 'cloud.ps1') @ask } catch { Write-Host $_.Exception.Message -ForegroundColor Red; Read-Host 'Press Enter to close' }
    Start-Sleep 4
    exit
}

# Only the one built from this folder, so nothing else with the same name gets stopped.
$running = @(Get-Process -Name 'WhileYouWereOut.Server' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($here, 'OrdinalIgnoreCase') })

# The admin address only answers this PC.
$settings = Join-Path $env:USERPROFILE 'WhileYouWereOut-secrets\server.json'
$listen = if (Test-Path $settings) { (Get-Content $settings -Raw | ConvertFrom-Json).listen }
$port = if ($listen -match ':(\d+)') { $Matches[1] } else { 5180 }
$admin = "http://localhost:$port/admin"

if ($PSBoundParameters.ContainsKey('Say')) {
    try { Invoke-RestMethod -Method Post -Uri "$admin/say" -Headers @{ 'X-WYWO-Admin' = '1' } -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes((@{ text = $Say; seconds = $For } | ConvertTo-Json))) | Out-Null; Write-Host 'Said.' }
    catch { Write-Host "The server didn't take it: $($_.Exception.Message)" -ForegroundColor Yellow }
    exit
}

if ($Cancel) {
    try { Invoke-RestMethod -Method Post -Uri "$admin/close/cancel" -Headers @{ 'X-WYWO-Admin' = '1' } | Out-Null; Write-Host 'Called off. The server keeps running.' }
    catch { Write-Host 'There was no countdown to call off.' }
    Start-Sleep 3
    exit
}

if ($Stop -or $Restart -or ($Restore -and $Restore -ne 'list')) {
    if ($running.Count -eq 0) { Write-Host 'The server was not running.' }
    elseif (-not $Now) {
        # Warn everybody, then let the server stop itself when the countdown runs out.
        $ask = @{ restart = [bool]($Restart -or $Restore) }
        if ($Delay -ge 0) { $ask.seconds = $Delay }
        try {
            $seconds = (Invoke-RestMethod -Method Post -Uri "$admin/close" -Headers @{ 'X-WYWO-Admin' = '1' } -ContentType 'application/json' -Body ($ask | ConvertTo-Json)).seconds
            Write-Host "Players are warned. The server stops in $seconds seconds. Ctrl+C here leaves it counting; run.ps1 -Cancel calls it off."
            foreach ($p in $running) {
                for ($left = $seconds; -not $p.HasExited -and $left -gt -30; $left--) {
                    if ($left -gt 0) { Write-Host "  $left..." }
                    Start-Sleep 1
                }
            }
        }
        catch { Write-Host "The server didn't take the countdown ($($_.Exception.Message)), so it stops now." -ForegroundColor Yellow }
    }
    foreach ($p in $running) {
        if ($p.HasExited) { Write-Host 'Stopped the server. Houses are saved as people build, so nothing is lost. A robbery in progress is.'; continue }
        Stop-Process -Id $p.Id -Force
        $p.WaitForExit(10000) | Out-Null
        Write-Host 'Stopped the server. Houses are saved as people build, so nothing is lost. A robbery in progress is.'
    }
    if ($Stop) { Start-Sleep 3; exit }
}
elseif ($running.Count -gt 0 -and -not $Restore) {
    Write-Host 'The server is already running.'
    Start-Sleep 3
    exit
}

if ($Restore) {
    Push-Location (Split-Path $here)
    # Looking at the list doesn't stop the server, and a program that's running can't be built again.
    if ($Restore -eq 'list' -and $running.Count -gt 0) { dotnet run --no-build --project Server -c Release -- --restore list }
    else { dotnet run --project Server -c Release -- --restore $Restore }
    $worked = $LASTEXITCODE -eq 0
    Pop-Location
    if ($Restore -eq 'list' -or -not $worked) { Read-Host 'Press Enter to close'; exit }
}

# If this server has an address on the internet, a Cloudflare tunnel carries it here. One tunnel can serve other things too.
$address = if (Test-Path $settings) { (Get-Content $settings -Raw | ConvertFrom-Json).address }
if ($address -like 'https://*') {
    if (-not (Get-Process cloudflared -ErrorAction SilentlyContinue)) {
        $cloudflared = (Get-Command cloudflared -ErrorAction SilentlyContinue).Source
        if ($cloudflared) {
            Write-Host 'Starting the Cloudflare tunnel in its own window.'
            Start-Process -FilePath $cloudflared -ArgumentList 'tunnel', 'run' -WindowStyle Minimized
        }
        else { Write-Host 'cloudflared is missing, so nobody outside this PC can connect.' -ForegroundColor Yellow }
    }
    Write-Host "Players connect to $address"
}

Write-Host 'Starting the While You Were Out server. Leave this window open; close it to stop the server.'
Set-Location (Split-Path $here)
# The server's window is meant to be green. Whatever started this script may have asked programs for no
# color, as coding tools do, and the server would do as it's told. -Plain is how to ask for that here.
if ($Plain) { $env:NO_COLOR = '1' } else { Remove-Item Env:NO_COLOR -ErrorAction SilentlyContinue }
dotnet run --project Server -c Release
if ($LASTEXITCODE -ne 0) { Read-Host 'The server stopped. Press Enter to close' }
