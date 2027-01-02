# Run only on the disposable GitHub-hosted Windows image.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Use a disposable GitHub-hosted runner for this test.'
}
$package = (Resolve-Path 'build\BlindSpot-1.0.0-Setup.exe').Path
$dest = Join-Path $env:LOCALAPPDATA 'Programs\OlympusBlindSpot'
if (Test-Path $dest) { throw 'Unexpected existing installation' }
$startupKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$startupName = 'OLYMPUS.AM BLINDSPOT Agent'
function Test-LoginEntry {
    if (!(Test-Path $startupKey)) { return $false }
    return $null -ne (Get-Item -LiteralPath $startupKey).GetValue($startupName)
}
if (Test-LoginEntry) { throw 'Unexpected startup entry before clean installation' }
$installer = Start-Process -FilePath $package -ArgumentList '/S' -PassThru -Wait
if ($installer.ExitCode -ne 0) { throw 'Installation failed' }
$menu = [Environment]::GetFolderPath('Programs')
$desktop = [Environment]::GetFolderPath('DesktopDirectory')
$links = @{
    (Join-Path $menu 'BLINDSPOT Agent.lnk') = 'BlindSpotAgent.exe'
    (Join-Path $menu 'BLINDSPOT.lnk') = 'BlindSpot.exe'
    (Join-Path $desktop 'BLINDSPOT.lnk') = 'BlindSpot.exe'
}
$uninstall = Join-Path $dest 'Uninstall.exe'
$registration = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\OlympusBlindSpot'
function Assert-Registration([bool]$present) {
    $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey('CurrentUser','Registry32')
    $entry = $registry.OpenSubKey($registration)
    try {
        if ($present) {
            if (!$entry -or $entry.GetValue('DisplayVersion') -ne '1.0.0' -or
                $entry.GetValue('Publisher') -ne 'OLYMPUS' -or
                $entry.GetValue('UninstallString') -ne ('"' + $uninstall + '"')) {
                throw 'Invalid per-user registration'
            }
        } elseif ($entry) { throw 'Uninstall registration remained' }
    } finally {
        if ($entry) { $entry.Close() }
        $registry.Close()
    }
    $shell = New-Object -ComObject WScript.Shell
    foreach ($link in $links.Keys) {
        if ((Test-Path -LiteralPath $link) -ne $present) { throw 'Unexpected shortcut state' }
        if ($present -and $shell.CreateShortcut($link).TargetPath -ne (Join-Path $dest $links[$link])) {
            throw 'Shortcut points to the wrong executable'
        }
    }
}
function Assert-InstalledFiles {
    foreach ($file in Get-ChildItem 'build\app' -File) {
        $installed = Join-Path $dest $file.Name
        if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash $installed).Hash) {
            throw 'Installed content differs from the tested files'
        }
    }
    if (!(Test-Path -LiteralPath $uninstall)) { throw 'Missing uninstaller' }
    Assert-Registration $true
}
function Assert-BusyProfile([string]$role) {
    # Test both operations while this exact packaged program owns its lease.
    # _?= runs the uninstaller in place so its own exit code is observable.
    $update = Start-Process -FilePath $package -ArgumentList '/S' -PassThru -Wait
    if ($update.ExitCode -ne 3) { throw "Setup failed to guard active $role" }
    Assert-InstalledFiles
    $removeBusy = Start-Process -FilePath $uninstall -ArgumentList "/S _?=$dest" -PassThru -Wait
    if ($removeBusy.ExitCode -ne 3) { throw "Uninstall failed to guard active $role" }
    Assert-InstalledFiles
    Write-Host "Update and removal refused safely while $role was running."
}
Assert-InstalledFiles
foreach ($name in @('BlindSpot.exe','BlindSpotAgent.exe','Snapshot.exe')) {
    $assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $dest $name))
    if ($assembly.Version.ToString() -ne '1.0.0.0' -or $assembly.ProcessorArchitecture -ne 'Amd64') {
        throw "Unexpected Windows build version or processor architecture in $name"
    }
}
if (Test-LoginEntry) { throw 'Installing without approval enabled startup' }
$exe = Join-Path $dest 'BlindSpot.exe'
$app = Start-Process -FilePath $exe -PassThru
if (!$app.WaitForInputIdle(20000)) { throw 'Window did not start' }
Start-Sleep 5
$app.Refresh()
if ($app.HasExited -or $app.MainWindowTitle -notlike 'BLINDSPOT*') { throw 'Missing main window' }
Assert-BusyProfile 'console'
if (!$app.CloseMainWindow() -or !$app.WaitForExit(15000)) { throw 'App did not close' }
$agent = Start-Process -FilePath (Join-Path $dest 'BlindSpotAgent.exe') -PassThru
if (!$agent.WaitForInputIdle(20000)) { throw 'Agent did not start' }
Start-Sleep 2
$agent.Refresh()
if ($agent.HasExited -or $agent.MainWindowTitle -notlike 'BLINDSPOT Agent*') { throw 'Missing agent window' }
Assert-BusyProfile 'agent'
if (!$agent.CloseMainWindow() -or !$agent.WaitForExit(15000)) { throw 'Agent did not close' }
Write-Host 'Installed file hashes and both launches verified.'
# A closed profile can be repaired without replacing or deleting user state.
$stateRoot = Join-Path $env:LOCALAPPDATA 'OlympusBlindSpot\Private'
$marker = Join-Path $stateRoot ('synthetic-' + [Guid]::NewGuid())
[IO.File]::WriteAllText($marker,'synthetic marker')
# Use only the pinned, published Beta 6 setup on the disposable Windows runner.
# Exercise a rollback and an upgrade without touching any real installation.
$old = Join-Path $env:RUNNER_TEMP ('BlindSpot-Beta6-' + [guid]::NewGuid() + '.exe')
Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/download/v0.3.0-beta.6/BlindSpot-0.3.0-Setup.exe' -OutFile $old
if ((Get-FileHash -LiteralPath $old -Algorithm SHA256).Hash -ne '5e67302f81164b347b27c3c115619080a6d80e1473aa5df262ea5b0cfcf237fe') {
    throw 'Unexpected Beta 6 installer'
}
$rollback = Start-Process -FilePath $old -ArgumentList '/S' -WindowStyle Hidden -PassThru -Wait
if ($rollback.ExitCode -ne 0 -or [Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString() -ne '0.3.0.6' -or
    [IO.File]::ReadAllText($marker) -ne 'synthetic marker' -or (Test-LoginEntry)) {throw 'Rollback failed'}
$upgrade = Start-Process -FilePath $package -ArgumentList '/S' -WindowStyle Hidden -PassThru -Wait
if ($upgrade.ExitCode -ne 0 -or [IO.File]::ReadAllText($marker) -ne 'synthetic marker' -or (Test-LoginEntry)) {
    throw 'Upgrade failed'
}
Assert-InstalledFiles
Assert-Registration $true
Write-Host '1.0.0 -> Beta 6 -> 1.0.0 installer round trip preserved profile marker and startup choice.'
$repair = Start-Process -FilePath $package -ArgumentList '/S' -PassThru -Wait
if ($repair.ExitCode -ne 0) { throw 'Repair failed after both processes closed' }
Assert-InstalledFiles
if ([IO.File]::ReadAllText($marker) -ne 'synthetic marker') { throw 'Repair changed profile data' }
Write-Host 'Repair after shutdown, shortcuts and per-user registration verified.'
if (Test-LoginEntry) { throw 'Repair added an unapproved sign-in entry' }
# Synthetic user preference, never a working pairing. No sign-in is performed.
if (!(Test-Path $startupKey)) { New-Item -Path $startupKey -Force | Out-Null }
$expectedLogin = '"' + (Join-Path $dest 'BlindSpotAgent.exe') + '" --sign-in'
New-ItemProperty -Path $startupKey -Name $startupName -Value $expectedLogin -PropertyType String | Out-Null
$signInFile = Join-Path $stateRoot 'agent-sign-in'
[IO.File]::WriteAllText($signInFile,'synthetic preference')
$remove = Start-Process -FilePath (Join-Path $dest 'Uninstall.exe') -ArgumentList '/S' -PassThru -Wait
if ($remove.ExitCode -ne 0 -or (Test-Path $exe)) { throw 'Uninstall failed' }
Assert-Registration $false
if ((Test-LoginEntry) -or (Test-Path -LiteralPath $signInFile)) { throw 'Sign-in preference remained after uninstall' }
Write-Host 'Beta x64 versions, opt-in only and sign-in cleanup verified.'
foreach ($file in Get-ChildItem 'build\app' -File) {
    if (Test-Path -LiteralPath (Join-Path $dest $file.Name)) { throw 'Installed file remained after removal' }
}
if (Test-Path -LiteralPath $uninstall) { throw 'Uninstaller remained after removal' }
if ([IO.File]::ReadAllText($marker) -ne 'synthetic marker') { throw 'Uninstall removed profile data' }
Remove-Item -LiteralPath $marker
Write-Host 'Per-user uninstall verified.'

# A workstation receives just the standalone file. Test this exact copy after
# uninstalling the console, with no application DLLs or viewer in its directory.
$agentDir = Join-Path (Resolve-Path build).Path 'standalone'
if (Test-Path $agentDir) { throw 'Unexpected previous agent package' }
New-Item -ItemType Directory -Path $agentDir | Out-Null
$standalone = Join-Path $agentDir 'BlindSpotAgent.exe'
Copy-Item -LiteralPath 'build\app\BlindSpotAgent.exe' -Destination $standalone
if ((Get-FileHash $standalone).Hash -ne (Get-FileHash 'build\app\BlindSpotAgent.exe').Hash) {
    throw 'Agent copy mismatch'
}
$profile = Join-Path $env:LOCALAPPDATA 'OlympusBlindSpot\Private'
function Assert-NoEnrollment {
    if (Test-LoginEntry) { throw 'Launching without approval enabled startup' }
    foreach ($name in @('agent','agent-last','queue','identity','members','history','receiver-times','agent-sign-in')) {
        if (Test-Path (Join-Path $profile $name)) { throw 'Unexpected pairing or opt-in data on clean launch' }
    }
}
Assert-NoEnrollment
$solo = Start-Process -FilePath $standalone -WorkingDirectory $agentDir -PassThru
try {
    if (!$solo.WaitForInputIdle(20000)) { throw 'Standalone agent did not start' }
    Start-Sleep -Seconds 3
    $solo.Refresh()
    if ($solo.HasExited -or $solo.MainWindowTitle -notlike 'BLINDSPOT Agent*') {
        throw 'No standalone agent window'
    }
    Assert-NoEnrollment
    if (!$solo.CloseMainWindow() -or !$solo.WaitForExit(15000)) { throw 'Agent did not close cleanly' }
} finally {
    if (!$solo.HasExited) { $solo.Kill() }
}
Assert-NoEnrollment
if (@(Get-ChildItem $agentDir -Force).Count -ne 1) { throw 'Unexpected files beside standalone agent' }
Write-Host 'Standalone agent launch without console files and no automatic enrollment verified.'
Copy-Item 'packaging\AGENT.txt' -Destination $agentDir
Copy-Item -LiteralPath LICENSE,NOTICE -Destination $agentDir
$agentAssembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($standalone))
foreach ($file in @('LICENSE', 'NOTICE')) {
    $expected = (Get-FileHash -LiteralPath $file).Hash
    foreach ($folder in @('build\app', $agentDir)) {
        if ((Get-FileHash -LiteralPath (Join-Path $folder $file)).Hash -ne $expected) {
            throw "Incorrect $file in $folder"
        }
    }
    $resource = $agentAssembly.GetManifestResourceStream("OLYMPUS.$file")
    if (!$resource) { throw "Missing embedded $file" }
    try {
        if ((Get-FileHash -InputStream $resource).Hash -ne $expected) { throw "Incorrect embedded $file" }
    } finally { $resource.Dispose() }
}

function Save-Checksums([string]$base, [string[]]$paths) {
    $lines = foreach ($path in $paths) {
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $base $path)).Hash.ToLowerInvariant()
        $line = "$hash  $path"
        Write-Host $line
        $line
    }
    [IO.File]::WriteAllLines((Join-Path $base 'SHA256SUMS.txt'),[string[]]$lines,[Text.Encoding]::ASCII)
}
$portable = @(Get-ChildItem 'build\app' -File | Sort-Object Name | ForEach-Object { 'app/' + $_.Name })
Save-Checksums -base (Resolve-Path build).Path -paths (@('BlindSpot-1.0.0-Setup.exe') + $portable)
Save-Checksums -base $agentDir -paths @('BlindSpotAgent.exe','AGENT.txt','LICENSE','NOTICE')
