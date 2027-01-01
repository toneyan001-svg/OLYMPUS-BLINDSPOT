param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot\.."
if ($Test -and ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted')) {
    throw 'Service integration tests require a disposable GitHub-hosted runner.'
}
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$dir = 'build\service'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
Copy-Item ui\mark.ico build\service.ico -Force
$options = @('/codepage:65001','/nologo','/langversion:5','/platform:x64','/optimize+',
    '/r:System.ServiceProcess.dll','/r:System.Windows.Forms.dll','/r:System.Security.dll',
    '/r:System.Runtime.Serialization.dll','/r:System.Xml.Linq.dll','/r:System.Core.dll',
    'src\Collector.cs','src\Events.cs','src\Lan.cs','src\LocalStore.cs','src\Outbox.cs',
    'src\ServiceSetup.cs','src\AuditService.cs','src\ServiceTool.cs')
& $csc /target:winexe /win32icon:build\service.ico /out:build\service\BlindSpotService.exe @options
if ($LASTEXITCODE -ne 0) { throw 'Service compilation failed' }
if ($Test) {
    & $csc /target:exe /main:ServiceWindows /out:build\ServiceWindows.exe @options tests\ServiceWindows.cs
    if ($LASTEXITCODE -ne 0) { throw 'Service test compilation failed' }
    try {
        & .\build\ServiceWindows.exe
        if ($LASTEXITCODE -ne 0) { throw "Service check failed with exit $LASTEXITCODE" }
    } finally { Remove-Item -LiteralPath 'build\ServiceWindows.exe' }
}
Copy-Item docs\SERVICE.md $dir
Copy-Item -LiteralPath LICENSE,NOTICE -Destination $dir
$lines = foreach ($file in @('BlindSpotService.exe','SERVICE.md','LICENSE','NOTICE')) {
    $hash = (Get-FileHash (Join-Path $dir $file) -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "$hash  $file"
    "$hash  $file"
}
[IO.File]::WriteAllLines((Join-Path (Resolve-Path $dir).Path 'SHA256SUMS.txt'),[string[]]$lines,[Text.Encoding]::ASCII)
