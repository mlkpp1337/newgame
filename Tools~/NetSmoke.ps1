# Two-process network smoke test for Builds/NetTest/NetTest.exe.
# Host runs windowed (for the screenshot) or headless with -Headless; client is always headless.
# Server binds to loopback only. Exit code 0 only if both processes report PASS and exit 0.
# -Prologue runs the whole prologue (story time ×Speed) instead of the interaction test.
param([switch]$Headless, [switch]$Prologue, [double]$Speed = 15, [int]$Port = 7790)

$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'Builds\NetTest\NetTest.exe'
$out = Join-Path $root 'Builds\NetTest'
if (-not (Test-Path $exe)) { Write-Error "missing $exe"; exit 2 }
$hostLog = Join-Path $out 'host.log'
$clientLog = Join-Path $out 'client.log'
$shot = Join-Path $out ($(if ($Prologue) { 'prologue-view.bmp' } else { 'host-view.bmp' }))
Remove-Item $hostLog, $clientLog, $shot, (Join-Path $out 'host-view-fridge.bmp') -ErrorAction SilentlyContinue

if ($Prologue) {
    $speedText = $Speed.ToString([Globalization.CultureInfo]::InvariantCulture)
    $hostRole = @('-smoketest', 'prologue-host', '-prologue-speed', $speedText, '-prologue-debug')
    $clientRole = @('-smoketest', 'prologue-client')
    $timeout = 240
} else {
    $hostRole = @('-smoketest', 'host', '-prologue', 'off')
    $clientRole = @('-smoketest', 'client')
    $timeout = 120
}
$hostArgs = @('-host', '-bind', '127.0.0.1', '-port', $Port, '-name', 'Host') + $hostRole + @('-logFile', "`"$hostLog`"")
if ($Headless) { $hostArgs = @('-batchmode', '-nographics') + $hostArgs }
else { $hostArgs += @('-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720', '-shot', "`"$shot`"") }
$clientArgs = @('-batchmode', '-nographics', '-join', '127.0.0.1', '-port', $Port, '-name', 'Client') + $clientRole + @('-logFile', "`"$clientLog`"")

$h = Start-Process $exe -ArgumentList $hostArgs -PassThru
Start-Sleep -Seconds 3
$c = Start-Process $exe -ArgumentList $clientArgs -PassThru
$deadline = (Get-Date).AddSeconds($timeout)
foreach ($p in @($c, $h)) {
    while (-not $p.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; Write-Host "killed $($p.Id) after timeout" }
}
$h.WaitForExit(); $c.WaitForExit()
Write-Host "host exit $($h.ExitCode)   client exit $($c.ExitCode)"
Select-String -Path $hostLog, $clientLog -Pattern 'SMOKE|NET (server|client)|Exception|error CS' | ForEach-Object { "$([IO.Path]::GetFileName($_.Path)): $($_.Line)" }
$ok = $h.ExitCode -eq 0 -and $c.ExitCode -eq 0

if ($Prologue -and $ok) {
    # Asymmetry across processes: the client must have seen exactly the scares the server addressed to it.
    $sent = (Select-String -Path $hostLog -Pattern 'SMOKE scares to Client: (.*)$' | Select-Object -First 1).Matches.Groups[1].Value.Trim()
    $seen = (Select-String -Path $clientLog -Pattern 'SMOKE private scares: (.*)$' | Select-Object -First 1).Matches.Groups[1].Value.Trim()
    Write-Host "scares sent to client [$sent], seen by client [$seen]"
    if ($sent -ne $seen -or $sent -eq '') { Write-Host 'FAIL scare delivery mismatch'; $ok = $false }
}
if ($ok) { exit 0 } else { exit 1 }
