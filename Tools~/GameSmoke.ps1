# Checks of the game build Builds/Game/BadDecisions.exe.
#   -Lobby: one windowed process clicks through the real menu (lobby, host page, start, pause, disconnect) and saves
#           screenshots to Builds/Game/Shots.
#   default: host (windowed, or headless with -Headless) and a headless client on loopback; the client walks, opens the
#           front door through the server, enters the house and is refused by the locked gate.
# Exit code 0 only if every process reports PASS and exits 0.
param([switch]$Lobby, [switch]$Headless, [int]$Port = 7791)

$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'Builds\Game\BadDecisions.exe'
$out = Join-Path $root 'Builds\Game'
$shots = Join-Path $out 'Shots'
if (-not (Test-Path $exe)) { Write-Error "missing $exe"; exit 2 }
$hostLog = Join-Path $out 'host.log'
$clientLog = Join-Path $out 'client.log'
Remove-Item $hostLog, $clientLog -ErrorAction SilentlyContinue
Remove-Item (Join-Path $shots '*.bmp') -ErrorAction SilentlyContinue
$window = @('-screen-fullscreen', '0', '-screen-width', '1600', '-screen-height', '900')

if ($Lobby) {
    $lobbyArgs = @('-smoketest', 'game-lobby', '-prologue', 'off', '-name', 'Tester', '-shots', "`"$shots`"", '-logFile', "`"$hostLog`"") + $window
    $p = Start-Process $exe -ArgumentList $lobbyArgs -PassThru
    if (-not $p.WaitForExit(90000)) { Stop-Process -Id $p.Id -Force; Write-Host 'killed after timeout' }
    Write-Host "lobby exit $($p.ExitCode)"
    Select-String -Path $hostLog -Pattern 'SMOKE|NET (server|client)|Exception' | ForEach-Object { $_.Line }
    if ($p.ExitCode -eq 0) { exit 0 } else { exit 1 }
}

$hostArgs = @('-host', '-bind', '127.0.0.1', '-port', $Port, '-name', 'Host', '-prologue', 'off', '-smoketest', 'game-host', '-logFile', "`"$hostLog`"")
if ($Headless) { $hostArgs = @('-batchmode', '-nographics') + $hostArgs } else { $hostArgs += $window + @('-shots', "`"$shots`"") }
$clientArgs = @('-batchmode', '-nographics', '-join', '127.0.0.1', '-port', $Port, '-name', 'Client', '-prologue', 'off', '-smoketest', 'game-client', '-logFile', "`"$clientLog`"")

$h = Start-Process $exe -ArgumentList $hostArgs -PassThru
Start-Sleep -Seconds 4
$c = Start-Process $exe -ArgumentList $clientArgs -PassThru
$deadline = (Get-Date).AddSeconds(150)
foreach ($p in @($c, $h)) {
    while (-not $p.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; Write-Host "killed $($p.Id) after timeout" }
}
$h.WaitForExit(); $c.WaitForExit()
Write-Host "host exit $($h.ExitCode)   client exit $($c.ExitCode)"
Select-String -Path $hostLog, $clientLog -Pattern 'SMOKE|NET (server|client)|Exception' | ForEach-Object { "$([IO.Path]::GetFileName($_.Path)): $($_.Line)" }
if ($h.ExitCode -eq 0 -and $c.ExitCode -eq 0) { exit 0 } else { exit 1 }
