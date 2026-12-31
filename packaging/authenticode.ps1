# Only invoked by the explicit signed build or the NSIS uninstaller hook.
# Use the Windows certificate provider. Never accept a PFX or a password.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)]
    [ValidatePattern('^[A-Fa-f0-9]{40}$')]
    [string]$Thumbprint,
    [string]$FilePath
)
$ErrorActionPreference = 'Stop'
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Thumbprint -eq $Thumbprint }
if (!$cert -or !$cert.HasPrivateKey -or $cert.Subject -eq $cert.Issuer) {
    throw 'BLINDSPOT signing certificate unavailable. Select a CA-issued code signing certificate with a private key.'
}
if (!(Test-Certificate -Cert $cert -Policy Authenticode)) {
    throw 'Windows could not validate the publisher certificate.'
}
$kits = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
$tool = Get-ChildItem -LiteralPath $kits -Directory |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
    Sort-Object { [version]$_.Name } -Descending |
    ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } |
    Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
    Select-Object -First 1
if (!$tool) { throw 'Install Windows SDK Signing Tools for Desktop Apps (x64).' }
if (!$PSBoundParameters.ContainsKey('FilePath')) { return }

$target = Get-Item -LiteralPath $FilePath
if ($target.PSIsContainer -or $target.Length -eq 0 -or ($target.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Expected a regular Windows binary.'
}
# /sha1 selects a particular certificate by thumbprint. Both digests use SHA-256.
& $tool sign /s My /sha1 $Thumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $target.FullName
if ($LASTEXITCODE -ne 0) { throw 'Signing or timestamp failed.' }
& $tool verify /pa /all /tw $target.FullName
if ($LASTEXITCODE -ne 0) { throw 'Windows signature verification failed.' }
$signature = Get-AuthenticodeSignature -LiteralPath $target.FullName
if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or
    $signature.SignerCertificate.Thumbprint -ne $Thumbprint) {
    throw 'Unexpected publisher, timestamp or trust status.'
}
