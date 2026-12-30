# Run only on the disposable GitHub-hosted Windows image.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Use a disposable GitHub-hosted runner for this test.'
}
$package = (Resolve-Path 'build\BlindSpot-0.2.0-Setup.exe').Path
$dest = Join-Path $env:LOCALAPPDATA 'Programs\OlympusBlindSpot'
if (Test-Path $dest) { throw 'Unexpected existing installation' }
$installer = Start-Process -FilePath $package -ArgumentList '/S' -PassThru -Wait
if ($installer.ExitCode -ne 0) { throw 'Installation failed' }
foreach ($file in Get-ChildItem 'build\app' -File) {
    $installed = Join-Path $dest $file.Name
    if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash $installed).Hash) {
        throw 'Installed content differs from the tested files'
    }
}
$exe = Join-Path $dest 'BlindSpot.exe'
$app = Start-Process -FilePath $exe -PassThru
if (!$app.WaitForInputIdle(20000)) { throw 'Window did not start' }
Start-Sleep 5
$app.Refresh()
if ($app.HasExited -or $app.MainWindowTitle -notlike 'BLINDSPOT*') { throw 'Missing main window' }
if (!$app.CloseMainWindow() -or !$app.WaitForExit(15000)) { throw 'App did not close' }
$agent = Start-Process -FilePath (Join-Path $dest 'BlindSpotAgent.exe') -PassThru
if (!$agent.WaitForInputIdle(20000)) { throw 'Agent did not start' }
Start-Sleep 2
$agent.Refresh()
if ($agent.HasExited -or $agent.MainWindowTitle -notlike 'BLINDSPOT Agent*') { throw 'Missing agent window' }
if (!$agent.CloseMainWindow() -or !$agent.WaitForExit(15000)) { throw 'Agent did not close' }
Write-Host 'Installed file hashes and both launches verified.'
$remove = Start-Process -FilePath (Join-Path $dest 'Uninstall.exe') -ArgumentList '/S' -PassThru -Wait
if ($remove.ExitCode -ne 0 -or (Test-Path $exe)) { throw 'Uninstall failed' }
Write-Host 'Per-user uninstall verified.'
