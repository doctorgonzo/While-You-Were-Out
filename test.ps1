# Runs everything that has to hold before a release: the rules, the houses, and players against a real server of its
# own. It takes about five minutes, needs no Unity, and never touches the live server. A release runs the same thing.
#   test.ps1                 all of it
#   test.ps1 -Only Backup    the ones with that in their name
# It only says something when a test fails, the moment it does, and carries on with the rest. Everything else goes in Tests\last-run.txt.
# A Claude session runs it with its Monitor tool, which wakes it for every line this says. Run any other way, it hears about a failure at the end.
param([string]$Only)
$database = Join-Path $PSScriptRoot 'Server\data\game.db'
# Rehearses this version on a copy of the real houses, if this PC has any.
$env:WYWO_REHEARSE = if (Test-Path $database) { $database } else { '' }
$more = if ($Only) { @('--filter', "FullyQualifiedName~$Only") } else { @() }
$log = Join-Path $PSScriptRoot 'Tests\last-run.txt'
$script:passed = 0
$script:failed = 0
$script:words = -1 # how many more lines there's room for of why it failed, or -1 in between
$all = New-Object System.IO.StreamWriter($log, $false)
$all.AutoFlush = $true
$began = Get-Date
Write-Host "Testing. Failures show up here as they happen, and all of it is in $log"
try {
    dotnet test (Join-Path $PSScriptRoot 'Tests') -c Check --nologo -v q --logger 'console;verbosity=normal' @more | ForEach-Object {
        $line = "$_"
        $all.WriteLine($line)
        if ($line -match '^\s+Passed \S') { $script:passed++; $script:words = -1 }
        elseif ($line -match '^\s+Failed (\S.*)$') {
            $script:failed++
            $script:words = 6
            Write-Host "FAILED $($Matches[1])" -ForegroundColor Red
        }
        elseif ($line -match '^\s+Stack Trace:|^\s+Standard Output') { $script:words = -1 }
        elseif ($script:words -gt 0 -and $line.Trim() -and $line -notmatch '^\s+Error Message:') {
            $script:words--
            Write-Host ('    ' + $line.Trim().Substring(0, [Math]::Min(240, $line.Trim().Length)))
        }
        elseif ($line -match ': error [A-Z]{2,}\d+|test run was aborted|[Tt]est host process (crashed|exited)|No test (matches|is available)') { Write-Host $line.Trim() -ForegroundColor Red }
    }
    $code = $LASTEXITCODE
}
finally { $all.Close() }
$took = '{0:m\:ss}' -f ((Get-Date) - $began)
if ($code -eq 0 -and $script:failed -eq 0 -and $script:passed -gt 0) { Write-Host "ALL PASSED: $script:passed, in $took" -ForegroundColor Green }
else {
    Write-Host "DONE, NOT CLEAN: $script:failed failed, $script:passed passed, in $took" -ForegroundColor Red
    if ($code -eq 0) { $code = 1 }
}
exit $code
