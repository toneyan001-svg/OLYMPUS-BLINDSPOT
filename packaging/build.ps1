param(
    [switch]$Test,
    [switch]$Setup,
    [ValidatePattern('^[A-Fa-f0-9]{40}$')]
    [string]$SigningThumbprint
)
$ErrorActionPreference = "Stop"
Set-Location "$PSScriptRoot\.."
function Check-Result { if ($LASTEXITCODE -ne 0) { throw "Command exited with $LASTEXITCODE" } }
$signing = $PSBoundParameters.ContainsKey('SigningThumbprint')
if ($signing) {
    if (!$Setup -or $Test) { throw 'Use -Setup on a clean checkout after the separate test run.' }
    if (!$SigningThumbprint) { throw 'Explicit signing requires a certificate thumbprint.' }
    & .\packaging\authenticode.ps1 -Thumbprint $SigningThumbprint
    if (Test-Path -LiteralPath build) { throw 'Start a signed build in a fresh checkout without build/.' }
}
New-Item -ItemType Directory -Force -Path build\app | Out-Null
$version = "1.0.3537.50"
$zip = "build\webview.zip"
if (!(Test-Path $zip)) {
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $zip -UseBasicParsing
}
if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne '5ea526bbd728adda0da4d31219267e96460494a427e4894c4e09d9f320f4b9aa') {
    throw "Unexpected WebView2 SDK archive"
}
Expand-Archive $zip build\sdk -Force
Copy-Item build\sdk\lib\net462\Microsoft.Web.WebView2.Core.dll,build\sdk\lib\net462\Microsoft.Web.WebView2.WinForms.dll,build\sdk\build\native\x64\WebView2Loader.dll build\app
Copy-Item build\sdk\LICENSE.txt build\app\WebView2-LICENSE.txt
Copy-Item build\sdk\NOTICE.txt build\app\WebView2-NOTICE.txt
Copy-Item packaging\START.txt build\app
Copy-Item -LiteralPath LICENSE,NOTICE -Destination build\app
python packaging\bundle.py build\app\Viewer.html
Check-Result
Copy-Item ui\mark.ico build\olympus.ico -Force
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$common = @('/nologo','/optimize+','/platform:x64','/r:System.Web.Extensions.dll','/r:System.Drawing.dll',
  '/r:System.Windows.Forms.dll','/r:System.Xml.Linq.dll','/r:System.Core.dll','/r:build\app\Microsoft.Web.WebView2.Core.dll',
  '/r:build\app\Microsoft.Web.WebView2.WinForms.dll','/resource:build\app\Viewer.html,index.html',
  '/r:System.Security.dll','/r:System.Runtime.Serialization.dll','src\LocalStore.cs','src\Lan.cs','src\Receipts.cs','src\TeamDesktop.cs','src\ArchiveDesktop.cs','src\ArchiveDb.cs','src\EventArchive.cs','src\Collector.cs','src\Desktop.cs','src\Events.cs','src\ExportFile.cs')
& $csc /codepage:65001 /langversion:5 /target:winexe /win32icon:build\olympus.ico /out:build\app\BlindSpot.exe @common
Check-Result
& $csc /codepage:65001 /langversion:5 /nologo /platform:x64 /optimize+ /target:exe /win32icon:build\olympus.ico /out:build\app\Snapshot.exe /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Xml.Linq.dll src\Events.cs src\Collector.cs src\SnapshotTool.cs src\ExportFile.cs
Check-Result
$agentSources = @('/r:System.Security.dll','/r:System.Runtime.Serialization.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Xml.Linq.dll','src\Events.cs','src\Collector.cs','src\LocalStore.cs','src\Lan.cs','src\Outbox.cs','src\SignIn.cs','src\Agent.cs')
& $csc /codepage:65001 /langversion:5 /nologo /platform:x64 /optimize+ /target:winexe /win32icon:build\olympus.ico /out:build\app\BlindSpotAgent.exe /resource:LICENSE,OLYMPUS.LICENSE /resource:NOTICE,OLYMPUS.NOTICE @agentSources
Check-Result
if ($Test) {
    & $csc /codepage:65001 /langversion:5 /nologo /platform:x64 /out:build\export-test.exe src\ExportFile.cs tests\Export.cs
    Check-Result
    & .\build\export-test.exe
    Check-Result
    $snapshot = Join-Path $env:TEMP ("BlindSpot-" + [Guid]::NewGuid() + ".json")
    try {
        & .\build\app\Snapshot.exe $snapshot
        Check-Result
        node tests\verify-snapshot.js $snapshot
        Check-Result
    } finally {
        if (Test-Path $snapshot) { Remove-Item -LiteralPath $snapshot }
    }
    & $csc /codepage:65001 /langversion:5 /nologo /out:build\parser.exe /r:System.Xml.Linq.dll src\Events.cs tests\Parser.cs
    Check-Result
    & .\build\parser.exe
    Check-Result
    & $csc /codepage:65001 /langversion:5 /nologo /platform:x64 /optimize+ /out:build\archive-test.exe /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.Xml.Linq.dll src\Events.cs src\ArchiveDb.cs src\EventArchive.cs tests\Archive.cs
    Check-Result
    & .\build\archive-test.exe
    Check-Result
    & $csc /codepage:65001 /langversion:5 /target:exe /main:WindowsTest /out:build\app\Smoke.exe @common src\Outbox.cs tests\Outbox.cs tests\Receipts.cs tests\Windows.cs tests\Team.cs tests\Continuity.cs tests\Fleet.cs
    Check-Result
    & $csc /codepage:65001 /langversion:5 /nologo /platform:x64 /optimize+ /target:exe /main:ProcessAgent /out:build\app\ProcessAgent.exe @agentSources tests\ProcessAgent.cs tests\AgentWindow.cs
    Check-Result
    try {
        & .\build\app\Smoke.exe
        Check-Result
        if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
            & .\build\app\ProcessAgent.exe --window
            Check-Result
            & .\build\app\Smoke.exe --fleet
            Check-Result
            & .\build\app\Smoke.exe --continuity
            Check-Result
        }
    } finally { Remove-Item build\app\Smoke.exe,build\app\ProcessAgent.exe }
}
if ($Setup) {
    $defines = @()
    if ($signing) {
        foreach ($name in 'BlindSpot.exe','BlindSpotAgent.exe','Snapshot.exe') {
            & .\packaging\authenticode.ps1 -Thumbprint $SigningThumbprint -FilePath "build\app\$name"
        }
        $defines = @("/DBLINDSPOT_SIGN=$SigningThumbprint")
    }
    & "$([Environment]::GetFolderPath('ProgramFilesX86'))\NSIS\makensis.exe" @defines packaging\setup.nsi
    Check-Result
    if ($signing) {
        $setupName = 'BlindSpot-1.0.0-Setup.exe'
        & .\packaging\authenticode.ps1 -Thumbprint $SigningThumbprint -FilePath "build\$setupName"
        # Emit a manifest only after every signature and timestamp passed.
        $paths = @($setupName) + @(Get-ChildItem build\app -File | Sort-Object Name | ForEach-Object { 'app/' + $_.Name })
        $lines = foreach ($path in $paths) {
            $hash = (Get-FileHash -LiteralPath (Join-Path build $path) -Algorithm SHA256).Hash.ToLowerInvariant()
            "$hash  $path"
        }
        [IO.File]::WriteAllLines((Join-Path (Resolve-Path build).Path 'SHA256SUMS.txt'),[string[]]$lines,[Text.Encoding]::ASCII)
    }
}
