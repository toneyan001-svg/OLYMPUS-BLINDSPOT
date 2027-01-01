# BLINDSPOT development checkpoint

1 January 2027 · Windows x64 · [Acceptance plan](PLAN-RU.md)

Start by comparing the latest main SHA, [README](../README.md), [Windows desktop checks](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/workflows/windows.yml) and [public prereleases](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases). A successful Windows job tests that commit. Check the release job separately for publication. Actions artifacts expire after 14 days. Never replace a published tag or its assets.

## Beta 6 session review

Run `node --test tests/model.test.js` to check local names across hosts, reused logon IDs, concurrent events and log-service interruptions. Use the offline console and public tour tests to check the evidence labels in English, Russian and Armenian. A matching account scope and a unique network observation can support a hypothesis. They cannot prove an operator moved between PCs.

## Beta 6 file review

Run `python packaging/bundle.py build/public/files.html --demo --file-example` for a standalone Russian practice case. The default demo also offers **Files & USB → Compare alerts**. The sample uses one synthetic host, 40 rename records and no file access. At 09:00:19 UTC there is one low-priority burst. At 09:01:19 there are two bursts and one additional suffix alert. Open the critical alert to inspect 20 paths in three folders across two document types. Rewind by one second. The second burst and the suffix alert must disappear.

The technical report shows counts for the entire matching 30-second window at the time of the alert. Up to 20 examples support each file alert. The management summary omits filenames, extensions and device names. See `tests/model.test.js`, `tests/interface.py` and `tests/tour.py` for data, export and replay checks.

The labeled tests cover 13 additional checksum and signature extensions in both watcher and Sysmon records, mixed batches, duplicate imports and more than 20 matching paths. These are naming conventions. No contents or signatures are checked. A routine bulk rename to an unfamiliar extension can still prompt a review, and a familiar extension alone cannot establish safety.

## Beta 5 verification

Check [GitHub provenance and signing boundaries](SIGNING.md) for each release file. The missing-credential test must stop both the build and NSIS uninstaller hook. The archive test exercises a 35-day virtual calendar, replay after midnight and a retention change. It does not establish 35 days of continuous operation. [Request synthetic-case feedback](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues/new?template=demo.yml) without uploading real logs.

## Beta 3 verification

Check [the new controls](BETA3.md) with the synthetic case. The workflow now checks the archive and parser on Windows Server 2022 and 2025 runners and exercises the viewer and hosted tour separately. Verify the ten-agent archive count and the independent queue tests. The physical LAN, reboot, signing and independent review checks below remain open. Reconcile the scoring thresholds against a labeled set of permitted work before claiming any field precision.

## Changes after Beta 1

[Beta 1](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/runs/52957319141) passed the Windows job and the prerelease download verification. Beta 2 adds a five-question case review, an interactive evidence map, ransomware and benign-workload fixtures, and a fleet test. Run the exact commit through the Windows job. Look for three Fleet lines (2,500, 12,500 and 25,000 rows), the map check and the separate ten-process continuity result.

[First Beta 2 desktop verification](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/runs/52960212657) passed all three synthetic fleet sizes, the ten-process 32,000-row burst, all 7,500 continuity records, interactive map, five questions and installation checks. The [separate lab service](SERVICE.md) has its own CI job and does not ship inside either standard package. See the [review handoff](REVIEW.md) for boundaries, reviewer deliverables and signing order.

## Verification scope

The [pre-beta Windows run](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/runs/52904423248) is the baseline. All ten test processes use a single isolated runner. No physical LAN, Windows Server certification, real user profiles or multi-day reliability are implied.

| Area | Code and regression checks |
| --- | --- |
| Consent | `src/SignIn.cs`, `src/Agent.cs`, `tests/AgentWindow.cs`. Manual launches stay idle. A temporary registry sandbox and synthetic collector cover permission, identity changes, offline startup, revocation and unreadable state. |
| Delivery | `src/Lan.cs`, `src/Outbox.cs`, `tests/Team.cs`, `tests/Continuity.cs`. Pinned TLS, different invitation per device, ten full queues (32,000 records), six rounds at 30 seconds, four missed sends, 550 queued plus 100 fresh rows and 7,500 distinct events restored. |
| Status | `src/TeamDesktop.cs`, `src/Receipts.cs`, `tests/Receipts.cs`. Fresh receipts are separate from the previous session. Tray counts transition from 10/10 to 9/10 and back. No alert for a waiting device. Notification visibility depends on Windows. |
| Investigation | `ui/model.js`, `tests/model.test.js`, `tests/interface.py`. Require a unique match in both directions within five seconds. Show uncertainty, replay cutoffs, possible typing errors and the difference between a correlated session and nearby events. |
| Distribution | `packaging/setup.nsi`, `tests/setup.ps1`. Check versions, installation, both windows, busy-profile protection, repair, opt-in cleanup, removal and a standalone launch without console files. Only non-test executables belong in the archives. |

## Next acceptance tests

1. Run the pre-sign-in test in [SERVICE.md](SERVICE.md) with a second isolated receiver and a real Windows reboot. Check decline, service account access, no sign-in, disconnect, restart and explicit removal. Use a disposable Windows VM with a dedicated test account. Verify actual sign-out and sign-in, visible startup after consent, receiver unavailable at login, successful retry, disabling startup, and uninstall. Repeat with a non-ASCII path and different display scaling.
2. Exercise the packaged programs on ten separately isolated Windows clients with synthetic activity and a private IPv4 receiver. Check distinct invitations, offline use, IP changes, power interruptions and receiver restart. Track duplicates, reported gaps, recovery time and resource use for 24–72 hours. Compare against the known input within the retention budget. Do not remove production timeouts or weaken assertions.
3. Extend the existing labeled synthetic false-positive tests to include diverse permitted bulk renaming and file sync workflows. Measure errors per scenario, and do not treat the small test set as field accuracy. Keep names, paths and detailed timelines out of management summaries. Retain source logs separately. Never upload invitations, private profiles, personal events or signing keys.
4. Before a stable release, resolve signing with the owner. Current builds are unsigned. Verify that release packages include the [Apache 2.0 license](../LICENSE), [NOTICE](../NOTICE) and applicable third-party notices.

Run `python -m unittest` and `node --test tests/model.test.js`. Bundle the offline viewer and run `python tests/interface.py` with Playwright and Chromium. See [build instructions](../README.md#build-and-test) for the .NET Framework 4.8 and WebView2 checks. The offline viewer soak test does not exercise TLS, Windows sign-in or DPAPI. The [Russian LAN guide](LAN-RU.md) explains first use and recovery.
