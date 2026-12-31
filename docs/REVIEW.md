# BLINDSPOT security review handoff

**Status** · Internal engineering tests only. No independent assessment or publisher signature has been obtained. The optional Windows service is a lab prototype, excluded from the desktop and agent release archives.

## Reproduce the target

Record the commit SHA, exact Windows image, installed runtime versions, artifact hashes and report language. Use the corresponding [Windows checks](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/workflows/windows.yml) run and [build steps](../README.md#build-and-test). The [Beta 2 desktop candidate](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/runs/52960212657) exercised 10, 50 and 100 synthetic profiles with 10 TLS workers on one machine. It predates the service. Select the newer run for that component.

Use a disposable, isolated Windows network with generated accounts, unique throwaway invitations and synthetic records. The test workstation must contain no personal logs. Keep original test records offline and export only counts, durations and sanitized results. Do not send invitations, screenshots with event details, local profiles or signing credentials to a public issue.

## Boundaries for a second reviewer

| Area | Files and expected behavior | Residual risk to assess |
| --- | --- | --- |
| Workstation consent | `Agent.cs`, `SignIn.cs`, `Outbox.cs`. A declined invitation or a launch without an approved pairing cannot start collection. The startup choice belongs to one Windows profile. | Someone with control of that profile could access its protected data. Revocation on the receiver is essential. |
| Receiver | `Lan.cs`, `TeamDesktop.cs`. Only a selected private address, pinned TLS, one enrolled key per label and no inbound command channel to agents. | A key holder can submit inaccurate event data. Source records and clocks require separate corroboration. No internet exposure. |
| Storage and delivery | `LocalStore.cs`, `Receipts.cs`. Check interrupted transfers, wrong profile, read failures, restricted files, capacity warnings, cancellation and retention after uninstall. | A delivery receipt does not guarantee long-term retention. Local history is optional. |
| UI and export | `ui/model.js`, `ui/app.js`, `Desktop.cs`. Separate observations from hypotheses, restrict WebView navigation, and exclude personal fields from summaries. | Detailed HTML and JSON are unencrypted. A checksum alone does not establish authorship. |
| Service | [Service protocol](SERVICE.md), `ServiceSetup.cs`, `AuditService.cs`. Inspect the exact installation path, service identity, permissions, local approval, restart, data retention and explicit removal. | Machine-scope DPAPI requires protected ACLs. The service shares the LocalService identity. Security log access may be limited. Verify on a clean reboot before any recommendation. |
| Distribution | `packaging/`, Windows checks and release assets. Compare the built, installed and downloaded files. Review dependencies, workflow permissions and the separate service artifact. | Binaries are unsigned. Hashes protect against accidental mismatch but do not bind a publisher. |

## Evidence and decisions

For each finding record the exact build, scope, observed result, expected behavior, severity, owner, fix and repeat-test result. Obtain the reviewer’s written assessment and explicit disposition of outstanding issues. Do not describe this checklist as an audit report.

For code signing the publisher must supply an authorized signing identity through a protected signing environment. Keep the private key outside Git and ordinary CI artifacts. Sign the applications before packaging, sign the resulting setup, validate publisher, timestamp and trust chain on an independent Windows image, rerun installation tests and publish checksums for the final bytes. Do not silently replace prior releases.

Reference material for Windows administrators includes [LocalService](https://learn.microsoft.com/en-us/windows/win32/services/localservice-account) and [service SIDs](https://learn.microsoft.com/en-us/windows/win32/api/winsvc/ns-winsvc-service_sid_info).
