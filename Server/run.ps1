# Starts, stops or restarts the server on this PC.
#   run.ps1            start it in this window (Ctrl+C or closing the window stops it)
#   run.ps1 -Stop      stop it
#   run.ps1 -Restart   stop it, then start it again in this window
param([switch]$Stop, [switch]$Restart)

$host.UI.RawUI.WindowTitle = 'While You Were Out server'
$here = (Resolve-Path $PSScriptRoot).Path
# Only the one built from this folder, so nothing else with the same name gets stopped.
$running = @(Get-Process -Name 'WhileYouWereOut.Server' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($here, 'OrdinalIgnoreCase') })

if ($Stop -or $Restart) {
    if ($running.Count -eq 0) { Write-Host 'The server was not running.' }
    foreach ($p in $running) {
        Stop-Process -Id $p.Id -Force
        $p.WaitForExit(10000) | Out-Null
        Write-Host 'Stopped the server. Houses are saved as people build, so nothing is lost. A robbery in progress is.'
    }
    if (-not $Restart) { Start-Sleep 3; exit }
}
elseif ($running.Count -gt 0) {
    Write-Host 'The server is already running.'
    Start-Sleep 3
    exit
}

Write-Host 'Starting the While You Were Out server. Leave this window open; close it to stop the server.'
Set-Location (Split-Path $here)
dotnet run --project Server -c Release
if ($LASTEXITCODE -ne 0) { Read-Host 'The server stopped. Press Enter to close' }
