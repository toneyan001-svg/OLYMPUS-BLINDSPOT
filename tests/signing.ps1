# Exercise only refusal paths. No certificate creation, trust changes or requests to a TSA.
param([string]$Compiler)
$ErrorActionPreference = 'Stop'
$missing = '0' * 40
function Assert-SigningRefused([scriptblock]$Run, [string]$Reason) {
    try { & $Run }
    catch {
        if ($_.Exception.Message -notlike "*$Reason*") { throw }
        return
    }
    throw 'Unexpected success during signing guard test'
}
Assert-SigningRefused { & .\packaging\build.ps1 -SigningThumbprint $missing } 'Use -Setup'
Assert-SigningRefused { & .\packaging\build.ps1 -SigningThumbprint $missing -Setup } 'signing certificate unavailable'
Assert-SigningRefused { & .\packaging\build.ps1 -SigningThumbprint $missing -Test -Setup } 'Use -Setup'
if ($Compiler) {
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
        throw 'The NSIS check requires a disposable hosted runner.'
    }
    $manifest = 'build\SHA256SUMS.txt'
    if (Test-Path $manifest) { throw 'Expected a clean build.' }
    # A missing signing identity must stop NSIS before it can emit a setup.
    $job = Start-Process -FilePath $Compiler -ArgumentList @('/V3',"/DBLINDSPOT_SIGN=$missing",'packaging\setup.nsi') -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput 'build\sign-out.txt' -RedirectStandardError 'build\sign-error.txt'
    $log = Get-Content build\sign-out.txt,build\sign-error.txt | Out-String
    if ($job.ExitCode -eq 0 -or $log -notmatch 'signing certificate unavailable' -or (Test-Path $manifest)) {
        Write-Host $log
        throw 'Missing certificate did not stop the NSIS signing hook as expected.'
    }
}
Write-Host 'Signing preflight correctly refused missing credentials and conflicting build modes.'
