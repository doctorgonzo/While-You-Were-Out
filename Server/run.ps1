# Starts, stops or restarts the server on this PC.
#   run.ps1            start it in this window (Ctrl+C or closing the window stops it)
#   run.ps1 -Stop      stop it
#   run.ps1 -Restart   stop it, then start it again in this window
#   run.ps1 -Restore newest   stop it, put a backup back, then start it again. -Restore list shows them all
#   run.ps1 -Plain     start it without the green: plain text in the window's own colors
param([switch]$Stop, [switch]$Restart, [switch]$Plain, [string]$Restore)

$host.UI.RawUI.WindowTitle = 'While You Were Out server'
$here = (Resolve-Path $PSScriptRoot).Path
# Only the one built from this folder, so nothing else with the same name gets stopped.
$running = @(Get-Process -Name 'WhileYouWereOut.Server' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($here, 'OrdinalIgnoreCase') })

if ($Stop -or $Restart -or ($Restore -and $Restore -ne 'list')) {
    if ($running.Count -eq 0) { Write-Host 'The server was not running.' }
    foreach ($p in $running) {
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
$settings = Join-Path $env:USERPROFILE 'WhileYouWereOut-secrets\server.json'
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
