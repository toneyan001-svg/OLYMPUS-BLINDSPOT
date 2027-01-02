# Verify a BLINDSPOT download

Starting with 0.3.0 Public Beta 5, the Windows workflow creates [GitHub build attestations](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations) for the installer, agent, offline HTML viewer, both ZIP files and SHA256SUMS.txt. The 1.0.0 release also covers LICENSE and NOTICE. Windows Publisher remains unverified in 1.0.0. Use these files only on an authorized test system.

## Verify before running

With a current, authenticated GitHub CLI, open PowerShell in the download directory. Substitute the name of any one of the eight downloads. Compare the displayed source commit to the tag on the intended [release](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases).

```powershell
$repo = "toneyan001-svg/OLYMPUS-BLINDSPOT"
$file = ".\BlindSpot-1.0.0-Setup.exe"
gh attestation verify $file --repo $repo --signer-workflow "$repo/.github/workflows/windows.yml" --source-ref refs/heads/main --deny-self-hosted-runners
if ($LASTEXITCODE) { throw "Cannot confirm the origin of this download." }
Get-FileHash -Algorithm SHA256 -LiteralPath $file
Get-AuthenticodeSignature -LiteralPath $file | Select-Object Status, SignerCertificate
```

For a specific revision, append `--source-digest <full-commit-SHA>` to the verification command. Compare the file hash to SHA256SUMS.txt for that release. Stop on a mismatch. A valid attestation identifies the build workflow and source revision. It does not establish safety, replace code review or change the Windows signature status. Expect `NotSigned` for the 1.0.0 executables. Leave SmartScreen enabled.

## Проверка в Windows

Откройте PowerShell в папке загрузки и выполните команды выше. Первая проверка связывает файл с историей сборки на GitHub. Сверьте номер коммита с нужным выпуском и контрольную сумму с SHA256SUMS.txt. При несовпадении остановитесь. В Beta 5 у файлов EXE ещё нет подписи издателя Windows. Для публичной подписи издатель должен пройти проверку личности в удостоверяющем центре.

## Optional Authenticode build for maintainers

Only an authorized publisher should run this on a dedicated signing workstation. Use a fresh checkout of the reviewed revision and a separate clean test build. Install the [Windows SDK signing tools](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool), NSIS 3 with [uninstaller finalization](https://nsis.sourceforge.io/Docs/Chapter5.html), PowerShell 7 on PATH, and the usual build prerequisites. Make a CA-issued code signing certificate available in CurrentUser\My through the provider's Windows key service. Keep the private key on its hardware or cloud provider. Do not upload keys, credentials or identity documents.

```powershell
Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Select-Object Subject,NotAfter,Thumbprint
# Inspect the subject. Replace the placeholder with the intended 40-digit thumbprint.
.\packaging\build.ps1 -Setup -SigningThumbprint '<thumbprint>'
```

The selected certificate must have a private key and pass Windows trust checks. SignTool uses SHA-256 for both the file and the RFC 3161 timestamp. The build signs the console, agent and snapshot utility first. NSIS signs its generated uninstaller before embedding it. The installer is signed last. Keep Microsoft's SDK libraries unchanged. Discard the whole build if any step fails. Only a successful run emits the final checksum manifest.

The ordinary public workflow has no access to publisher credentials and exercises only rejection paths for the signing option. A successful signed build is still pending. Before its release, use a separate clean Windows machine to check the publisher and timestamp on each executable, including the installed uninstaller, test setup, repair and removal, and recheck the exact downloads under a new release tag.
