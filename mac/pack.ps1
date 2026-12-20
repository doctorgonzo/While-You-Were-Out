# Packs what git leaves out, for working on the game from a Mac as well. It makes one file on the desktop, which
# mac/setup.sh unpacks at the other end. docs/mac.md has the steps.
#   pack.ps1               everything a Mac needs to work on the game
#   pack.ps1 -WithServer   the live server's data and tunnel too, to move it to the Mac for good
#   pack.ps1 -List         only say what would go in
# THE FILE HOLDS SECRETS: the sign-in secrets and the key that signs updates. Carry it over yourself, on a USB stick
# or your own network, and delete both copies afterwards.
param([switch]$WithServer, [switch]$List)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$user = $env:USERPROFILE
$out = Join-Path ([Environment]::GetFolderPath('Desktop')) 'wywo-mac.tgz'

if ($WithServer -and -not $List -and (Get-Process WhileYouWereOut.Server -ErrorAction SilentlyContinue)) {
    Write-Host 'The server is running. Stop it first (Server\run.ps1 -Stop), so nobody plays on after the copy is made.' -ForegroundColor Red; exit 1
}

# Where each thing is, and where it goes in the file.
$things = @(
    @("$PSScriptRoot\setup.sh", 'setup.sh'),
    @("$repo\Game\Assets\Sounds", 'repo\Game\Assets\Sounds'),
    @("$repo\Game\Assets\Sounds.meta", 'repo\Game\Assets\Sounds.meta'),
    @("$repo\Game\Assets\StreamingAssets", 'repo\Game\Assets\StreamingAssets'),
    @("$repo\Game\Assets\StreamingAssets.meta", 'repo\Game\Assets\StreamingAssets.meta'),
    @("$repo\Game\Assets\WhileYouWereOut\Resources\Prototype\Sounds.asset", 'repo\Game\Assets\WhileYouWereOut\Resources\Prototype\Sounds.asset'),
    @("$repo\Game\Assets\WhileYouWereOut\Resources\Prototype\Sounds.asset.meta", 'repo\Game\Assets\WhileYouWereOut\Resources\Prototype\Sounds.asset.meta'),
    @("$repo\Server\tools", 'repo\Server\tools'),
    @("$user\WhileYouWereOut-secrets", 'secrets'),
    @("$user\.claude\CLAUDE.md", 'claude\CLAUDE.md')
)
# What Claude remembers about the project is kept under whichever folder it was started in.
Get-ChildItem "$user\.claude\projects" -Directory | Where-Object { Test-Path "$($_.FullName)\memory\while-you-were-out.md" } |
    Select-Object -First 1 | ForEach-Object { $things += , @("$($_.FullName)\memory", 'claude\memory') }
if ($WithServer) {
    $data = "$repo\Server\data"
    foreach ($name in 'game.db', 'game.db-wal', 'game.db-shm', 'operators.txt') { $things += , @("$data\$name", "repo\Server\data\$name") }
    # Only the newest version of the game. The old ones are big, and nobody's game asks for them.
    $newest = (Get-Content "$data\updates\latest.json" -Raw | ConvertFrom-Json).version
    foreach ($name in 'latest.json', "$newest.zip", 'server.json', 'server.zip') { $things += , @("$data\updates\$name", "repo\Server\data\updates\$name") }
    $things += , @("$user\.cloudflared", 'cloudflared')
}
$things = $things | Where-Object { Test-Path $_[0] }
$things | ForEach-Object { '  ' + $_[1] }
if ($List) { exit }

$stage = Join-Path $env:TEMP ('wywo-mac-' + [Guid]::NewGuid().ToString('N'))
try {
    foreach ($t in $things) {
        $to = Join-Path "$stage\wywo-mac" $t[1]
        New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
        Copy-Item $t[0] $to -Recurse
    }
    & "$env:SystemRoot\System32\tar.exe" -czf $out -C $stage 'wywo-mac'
    if ($LASTEXITCODE -ne 0) { throw 'tar failed' }
}
finally { if (Test-Path $stage) { Remove-Item $stage -Recurse -Force } }

Write-Host ''
Write-Host "Made $out ($([math]::Round((Get-Item $out).Length / 1MB)) MB). It holds secrets, so delete it once it's on the Mac." -ForegroundColor Green
$unsent = @(git -C $repo status --porcelain).Count
$unpushed = git -C $repo rev-list --count '@{u}..HEAD'
if ($unsent -or $unpushed -ne '0') { Write-Host "Not everything here is on GitHub yet: $unsent changed files, $unpushed commits. The Mac only gets what's pushed." -ForegroundColor Yellow }
