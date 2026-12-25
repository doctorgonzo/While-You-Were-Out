# Hands the game's next version to players. Builds it, puts it on this PC's server, where everyone's game
# finds it the next time it starts, and restarts the server so the two match.
# Raise the version first, in Unity's Player Settings: a version that's already out is refused.
# Everything's tested first. -SkipTests leaves that out, this once, and needs the Unity editor closed.
param([switch]$NoPause, [switch]$SkipTests)
$host.UI.RawUI.WindowTitle = 'While You Were Out release'
$game = Join-Path $PSScriptRoot 'Game'
function Finish($text, $color, $code) {
    Write-Host ''
    Write-Host $text -ForegroundColor $color
    if (-not $NoPause) { Read-Host 'Press Enter to close' | Out-Null }
    exit $code
}

Set-Location $game
$status = (& unity command editor status --result-only --timeout 30 2>$null | Out-String)
if ($status -match '"playMode":\s*"(?!stopped)') { Finish 'Stop playing in the Unity editor first.' Red 1 }
if ($SkipTests -and $status -match '"status":\s*"ready"') { Finish 'Close the Unity editor first. -SkipTests only works without it.' Red 1 }
$env:WYWO_SKIP_TESTS = if ($SkipTests) { '1' } else { $null }
if ($status -match '"status":\s*"ready"') {
    Write-Host 'Building in the open Unity editor. It will be busy for a few minutes.'
    $answer = (& unity command script eval --timeout 1800 --result-only --code 'return WhileYouWereOut.Editor.Release.Build();' 2>&1 | Out-String).Trim().Trim('"')
}
else {
    Write-Host 'Building with Unity in the background. A few minutes.'
    $editor = ((Get-Content 'ProjectSettings\ProjectVersion.txt' | Where-Object { $_ -match '^m_EditorVersion:' }) -replace '^m_EditorVersion:\s*', '').Trim()
    $result = Join-Path $game 'Logs\release.txt'
    Remove-Item $result -ErrorAction SilentlyContinue
    Start-Process -FilePath "C:\Program Files\Unity\Hub\Editor\$editor\Editor\Unity.exe" -Wait -ArgumentList '-batchmode', '-quit', '-projectPath', "`"$game`"",
        '-executeMethod', 'WhileYouWereOut.Editor.Release.FromCommandLine', '-logFile', "`"$(Join-Path $game 'Logs\release.log')`""
    $answer = if (Test-Path $result) { (Get-Content $result -Raw).Trim() } else { "failed: Unity didn't finish. Its log is Game\Logs\release.log" }
}
if ($answer -notmatch '^ok (\S+)$') { Finish "NOT RELEASED. Unity said: $answer" Red 1 }
$version = $Matches[1]

# Once the server's on a rented machine, it goes there. (Server\cloud.ps1)
$cloud = Join-Path $env:USERPROFILE 'WhileYouWereOut-secrets\cloud.json'
if ((Test-Path $cloud) -and (Get-Content $cloud -Raw | ConvertFrom-Json).live) {
    Write-Host "Built version $version. Sending it to the server."
    try { & (Join-Path $PSScriptRoot 'Server\cloud.ps1') -Deploy $version }
    catch { Finish "NOT RELEASED. Version $version was built, but: $($_.Exception.Message)  When that's fixed, run Server\cloud.ps1 -Deploy $version" Red 1 }
    Finish "RELEASED version $version. Players get it the next time they start the game. The whole game, for someone new, is Game\Builds\While You Were Out $version.zip" Green 0
}

Write-Host "Built version $version. Restarting the server in its own window."

# Windows opens it, not this. A program that this was run from can take everything it started down with it when it closes or updates. (Issue 117)
$old = Get-Process -Name 'WhileYouWereOut.Server' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith((Join-Path $PSScriptRoot 'Server'), 'OrdinalIgnoreCase') }
Start-Process explorer.exe -ArgumentList "`"$(Join-Path $PSScriptRoot 'Server\restart.cmd')`""
# The old server offers the new version too, while it counts down, so it has to be gone first.
if ($old) { $old | Wait-Process -Timeout 120 -ErrorAction SilentlyContinue }
$served = $null
for ($i = 0; $i -lt 60 -and $served -ne $version; $i++) {
    Start-Sleep 2
    try { $served = (Invoke-RestMethod http://localhost:5180/update -TimeoutSec 3).version } catch { }
}
if ($served -ne $version) { Finish "Version $version was built, but the server isn't offering it. Look at the server's window." Red 1 }
Finish "RELEASED version $version. Players get it the next time they start the game. The whole game, for someone new, is Game\Builds\While You Were Out $version.zip" Green 0
