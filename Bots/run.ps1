# Opens the test bot window: three "[bot]" players on the server, who follow whoever you pick.
# Only works on the PC running the server, or the one that runs a rented machine's. See Bots/Program.cs.
$ErrorActionPreference = 'Stop'
dotnet build "$PSScriptRoot" -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Write-Host "The bots didn't build." -ForegroundColor Red; Read-Host 'Press Enter'; exit 1 }
$bots = Join-Path $PSScriptRoot 'bin\Release\net10.0-windows\WhileYouWereOut.Bots.exe'
$cloud = Join-Path $env:USERPROFILE 'WhileYouWereOut-secrets\cloud.json'
if ((Test-Path $cloud) -and (Get-Content $cloud -Raw | ConvertFrom-Json).live) {
    Write-Host 'The bots are on the rented machine''s server. Leave this window open: closing it cuts them off.'
    try { & (Join-Path $PSScriptRoot '..\Server\cloud.ps1') -Bots $bots } catch { Write-Host $_.Exception.Message -ForegroundColor Red; Read-Host 'Press Enter to close' }
}
else { Start-Process -FilePath $bots }
