# Run only on the disposable GitHub-hosted Windows image.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Use a disposable GitHub-hosted runner for this test.'
}
$package = (Resolve-Path 'build\Olympus-BlindSpot-0.1.0-Setup.exe').Path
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
$exe = Join-Path $dest 'Olympus.exe'
$app = Start-Process -FilePath $exe -PassThru
if (!$app.WaitForInputIdle(20000)) { throw 'Window did not start' }
Start-Sleep 5
$app.Refresh()
if ($app.HasExited -or $app.MainWindowTitle -notlike 'OLYMPUS BLINDSPOT*') { throw 'Missing main window' }
if (!$app.CloseMainWindow() -or !$app.WaitForExit(15000)) { throw 'App did not close' }
Write-Host 'Installed file hashes and application launch verified.'
$remove = Start-Process -FilePath (Join-Path $dest 'Uninstall.exe') -ArgumentList '/S' -PassThru -Wait
if ($remove.ExitCode -ne 0 -or (Test-Path $exe)) { throw 'Uninstall failed' }
Write-Host 'Per-user uninstall verified.'
