# Use a disposable installation. Run only on the Windows CI runner.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$IsWindows) { throw 'Requires a Windows runner' }
$zip = (Get-Item ./Exile-Assist-*-Windows-x64.zip).FullName
$root = Join-Path $env:RUNNER_TEMP "Overlay update $([guid]::NewGuid())"
$settings = Join-Path $env:LOCALAPPDATA 'ExileAssist\F9'
New-Item $settings -ItemType Directory -Force | Out-Null
Set-Content (Join-Path $settings 'no-auto-update') 'off'
Expand-Archive -LiteralPath $zip -DestinationPath $root
$exe = Join-Path $root 'ExileAssist-F9.exe'
$hash = (Get-FileHash $exe).Hash
function Get-Overlay {
    Get-Process -Name ExileAssist-F9 -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
}
foreach ($mode in 'stay-closed','legacy','restart') {
    $stage = Join-Path $root ('.update-' + [guid]::NewGuid().ToString('N'))
    Expand-Archive -LiteralPath $zip -DestinationPath $stage
    Set-Content -LiteralPath $exe -Value 'old version' -NoNewline
    $prior = (Get-FileHash $exe).Hash
    $parent = Start-Process -FilePath "$env:WINDIR\System32\ping.exe" -ArgumentList '-n 3 127.0.0.1' -PassThru -WindowStyle Hidden
    $arguments = @('--finish-update', $parent.Id)
    if ($mode -ne 'legacy') { $arguments += $mode }
    $helper = Start-Process -FilePath (Join-Path $stage 'ExileAssist-F9.exe') -ArgumentList $arguments -PassThru
    if (!$helper.WaitForExit(45000) -or $helper.ExitCode -ne 0) { throw "Installer failed for $mode" }
    if (!$parent.HasExited) { throw 'Installer did not wait for parent exit' }
    if ((Get-FileHash $exe).Hash -ne $hash -or (Get-FileHash "$exe.previous").Hash -ne $prior) { throw 'Replacement or backup failed' }
    Start-Sleep -Seconds 4
    $running = @(Get-Overlay)
    if ($mode -eq 'stay-closed') {
        if ($running.Count -ne 0) { throw 'Unexpected restart on normal exit' }
    } else {
        if ($running.Count -ne 1) { throw "Expected one relaunched process for $mode" }
        if (!(Test-Path (Join-Path $settings 'display.txt'))) { throw 'Overlay startup did not finish' }
        $running[0].Kill()
        $running[0].WaitForExit()
        Remove-Item (Join-Path $settings 'display.txt')
    }
    Write-Host "PASS Windows installer $mode"
}
