# Desktop 1.0.0 validation

The release covers the interactive Windows x64 console, Snapshot.exe and the offline viewer. Release files are built from the tested revision by [Windows desktop checks](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/workflows/windows.yml). The separate pre-sign-in service stays out of the release. Use optional LAN delivery only for an authorized trial.

| Area | Repeatable check |
| --- | --- |
| Replay | `node --test tests/model.test.js` checks evidence boundaries, older batches, gap flags, ambiguous identifiers and file activity. Switching PCs while paused must keep the cutoff in the viewer. |
| Identity | `node tests/session-matrix.js` covers 3,600 synthetic combinations of account scope, sign-in ID reuse, timing, host and replay cutoff. A further 144 combinations exercise historical baselines and simultaneous logins. All expected and observed results matched in the local run. These counts measure deterministic fixtures only. |
| Archive | `tests/Archive.cs` checks 140,000 events across 35 simulated UTC dates and 100 host labels. It also checks overlapping batches, duplicate deliveries, retention limits, corrupted content and erasure. The simulated clock cannot measure real-time reliability. |
| Saving | `tests/Export.cs` checks a locked destination, malformed Unicode, refusal to overwrite a new-only snapshot and successful report replacement. If a process is killed during export, a private partial file can remain in the destination folder. |
| Normal exit | `tests/Windows.cs` queues one synthetic watcher record immediately before a normal close with saved history and archive enabled. Both stores must contain the record. Forced termination, unresponsive WebView2 and power failure can still lose recent events. Keep original logs. |
| Packaging | A disposable Windows runner verifies launch, busy-profile refusal, repair, rollback to the pinned public Beta 6 installer, reinstallation, removal, profile marker and sign-in preference. It does not migrate a real customer database. |
| Delivery | Loopback tests use temporary local workers. The console still shows missing or limited coverage. A delivery receipt confirms checkpoint handling and cannot guarantee inclusion in the separate archive. |

## Before deploying

Use [the verification guide](SIGNING.md) to compare the tag and download checksums. The Windows files lack a publisher certificate. No independent security audit, 35-day continuous run or physical ten-PC test has been completed. Windows Server jobs test selected components only. See [the remaining checks](../ROADMAP.md).

## Upgrading from Beta 6

1. Save any cases you need and keep an independent copy of the original logs. Stop collection and quit both desktop apps. If the console is in the tray, open it and exit normally.
2. Use the 1.0.0 installer under the same Windows account. For portable use, extract into a separate folder and retain the old folder until checks are complete. Avoid running both versions together.
3. Confirm the version in the footer, review source coverage and open a known snapshot. Check retention before enabling an archive. Update workstations only after testing on an isolated network.
4. For rollback, close both apps and use your verified previous installer. Preserve the profile and exported cases. Stop if data cannot be read. Reinstallation cannot reconstruct records lost before collection or removed by retention.
