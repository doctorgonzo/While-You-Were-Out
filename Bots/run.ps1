# Opens the test bot window: three "[bot]" players on the server running on this PC, who follow whoever you pick.
# Only works on the PC running the server. See Bots/Program.cs.
$ErrorActionPreference = 'Stop'
dotnet build "$PSScriptRoot" -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Write-Host "The bots didn't build." -ForegroundColor Red; Read-Host 'Press Enter'; exit 1 }
Start-Process -FilePath (Join-Path $PSScriptRoot 'bin\Release\net10.0-windows\WhileYouWereOut.Bots.exe')
