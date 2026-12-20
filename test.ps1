# Runs everything that has to hold before a release: the rules, the houses, and players against a real server of its
# own. It takes about half a minute, needs no Unity, and never touches the live server. A release runs the same thing.
#   test.ps1                 all of it
#   test.ps1 -Only Backup    the ones with that in their name
param([string]$Only)
$database = Join-Path $PSScriptRoot 'Server\data\game.db'
# Rehearses this version on a copy of the real houses, if this PC has any.
$env:WYWO_REHEARSE = if (Test-Path $database) { $database } else { '' }
$more = if ($Only) { @('--filter', "FullyQualifiedName~$Only") } else { @() }
dotnet test (Join-Path $PSScriptRoot 'Tests') -c Check --nologo -v q --logger 'console;verbosity=normal' @more
exit $LASTEXITCODE
