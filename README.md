<img src="ui/mark.svg" width="60" height="60" alt="">

[Olympus projects](https://github.com/toneyan001-svg/toneyan001-svg/blob/main/PROJECTS.md)　·　[Founder](https://github.com/toneyan001-svg)

# OLYMPUS BLINDSPOT

[![Latest version](https://img.shields.io/github/v/release/toneyan001-svg/OLYMPUS-BLINDSPOT?sort=date&label=release&color=a62d44)](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases) [![Apache 2.0](https://img.shields.io/badge/license-Apache%202.0-43556b)](LICENSE) [![Windows checks](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/workflows/windows.yml)

**47 failed sign-ins. One successful remote login. What happened next?**

BLINDSPOT helps Windows administrators replay events across PCs, check what the logs actually captured and separate session evidence from possible connections. Run it on a local network without a hosted server.

[**Open the browser demo**](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=en) · [Демо на русском](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=ru) · [Դիտել հայերեն](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=hy) · [Watch the 39s tour](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/tour.mp4) · [Windows downloads](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases)

[![A synthetic remote login on PC-03 with a possible link to SERVER-01](docs/images/investigation.png)](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=en)

## Try the case in one minute

1. Open the demo and choose **Investigate 47 failed sign-ins**. All records are synthetic. The public page has no file picker or Windows collector.
2. Compare the process in the same session with the nearby Defender event. Only one has a matching session ID.
3. Close the review and select **Compare records** on the dashed link to SERVER-01. Rewind to 03:45 UTC. What evidence remains?

**1.0.0** · Windows x64 · English, Russian and Armenian. [See the scoring rules, private reports, optional SQLite archive and notifications](docs/BETA3.md). The Windows binaries have no Authenticode publisher signature. [Verify the GitHub build origin and SHA-256 before running a download](docs/SIGNING.md). Use an isolated, authorized network.

### What changed in 1.0.0

**Keep the replay time while switching PCs.** Pause on an event and change the host filter. Later events stay out of the investigation until you advance the clock. Delayed workstation batches add records without replacing newer coverage checks.

**Protect previous exports.** The Windows console completes a temporary file before replacing an existing report. The standalone snapshot tool only creates new files. A normal exit with saved history enabled now drains pending file activity before closing.

The stable release covers the Windows desktop console, local snapshots and the offline viewer. The optional LAN agent remains for controlled evaluation. The separate pre-sign-in lab service is excluded. See [validation and limits](docs/VALIDATION.md).

**Review a sign-in.** Two PCs can have the same local username. BLINDSPOT now requires a shared account scope before suggesting a link across computers. It also stops assigning new activity to a session when another sign-in reuses its ID. A possible connection still requires independent confirmation.

**[Compare two bulk renames](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=en&case=files)** · [По-русски](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=ru&case=files) · [Հայերեն](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=hy&case=files)

Both batches change 20 paths. Why does only one raise a separate suffix alert? Open the high-priority alert and check the 30-second window, then rewind one second. The demo uses 40 synthetic records and never touches your documents. Filename patterns are clues for review. BLINDSPOT does not check file contents or verify signatures.

If the demo leaves you with a question, [share feedback](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues/new?template=demo.yml) using the sample case. Leave real event logs, device details, credentials and invitations out of public issues.

## Windows desktop

[По-русски — как подключить 10 ПК и проверить доставку аудита](docs/LAN-RU.md) · [План и критерии проверки](docs/PLAN-RU.md)

**[Download BLINDSPOT 1.0.0 for Windows x64](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/tag/v1.0.0)**. For the administrator PC choose `BlindSpot-1.0.0-Setup.exe`. On each authorized workstation use `BlindSpotAgent.exe` from the same release. Check the SHA-256 for each download against that release’s `SHA256SUMS.txt`. The files are unsigned. Use a test network. Ten processes on one isolated Windows runner do not establish reliability on ten physical PCs.

For an interim build, open the latest successful [Windows desktop checks](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/workflows/windows.yml) run and download the Windows x64 artifact (GitHub login, 14-day retention). Extract the archive and choose either the installer or the portable app folder. Alternatively, build from source below. Run `BlindSpot.exe` as a standard user on an authorized PC. Windows 10/11 x64 with .NET Framework 4.8 and the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) are the initial targets. A graphical desktop is required. Windows Server compatibility has not been established.

For workstations only, download **BlindSpotAgent-1.0.0-Windows-x64** from the same run. This smaller archive includes the directly tested agent and `AGENT.txt`. The main **BlindSpot-1.0.0-Windows-x64** archive includes the per-user installer, portable console and the identical agent. Compare `Get-FileHash .\BlindSpotAgent.exe -Algorithm SHA256` or `Get-FileHash .\BlindSpot-1.0.0-Setup.exe -Algorithm SHA256` with the selected run’s installation step. Each archive also contains `SHA256SUMS.txt` for local integrity checks. The binaries are unsigned.

1. The first scan reads up to 250 recent matching records per query in the past 24 hours. Choose seven days to extend the window. The current session retains earlier records. Closing the app clears the in-memory timeline.
2. **Blind spots** shows 11 query results across Security, System, Defender and optional Sysmon. Missing, denied, partial and zero-record results differ. The oldest timestamp describes the entire channel. Neither that timestamp nor a successful read proves complete coverage.
3. **Every 30s** repeats scans while open. **Files & USB** can watch one chosen local folder and its subfolders. USB recognition depends on audit event 6416. The standard packages do not install a service, enroll devices automatically or block attacks. The [separate service prototype](docs/SERVICE.md) is for isolated lab evaluation only.
4. In **Investigation**, inspect the records for a remote login following a failed attempt within ten minutes on the same machine, account and address. Additional signals include a cleared Security log, Defender detections and real-time protection being disabled. Changes to 20 distinct watched paths in 30 seconds prompt a review. Backup or sync jobs can also cause bursts.
5. **Attack Replay** moves through records in UTC. Connection rows show observations, not proof of lateral movement or theft. The simulation is isolated from live records. **Viewer.html** works offline as a demo and JSON viewer only.
6. In **Reports**, save a JSON snapshot on each PC. Select all snapshots together in **Import JSON** on the administrator PC. Host names must be unique across PCs. Same-name snapshots merge, using the most recent checks. Save HTML for the filtered timeline or print a summary to PDF. The print view is limited to 12 leads and 40 rows. Use HTML for the full filtered list.

Before repair, update or removal, close both BLINDSPOT and the agent, including their tray windows. Setup checks this Windows user’s existing profile locks before changing program files. A busy or inaccessible lock stops silent setup with exit code 3. A closed app can be repaired even when an empty lock file remains. The uninstaller leaves the local profile, enrollment, queue and any saved history in place. Revoke invitations and manage retained data separately before retiring a PC.

## Investigate an alert

- In **Network map**, pick a remote sign-in after a failure. The source opens the first failure and the receiving PC opens the sign-in. A dashed link to a second PC is a hypothesis. **Compare records** opens both the outbound TCP record and the other computer’s network sign-in. Neither event proves that the first session caused the second. Change the replay time or PC filter to restrict evidence.
- **Review sign-in** answers five questions in the selected language. It shows the recorded method of entry, UTC times, relevant hosts, actions and next checks. It separates actions in each session from events close in time. The technical HTML includes the latest eligible review. The management summary contains only aggregate results and fixed guidance.
- **File activity** has several levels of evidence. A burst of 20 changed paths in 30 seconds can be a normal backup. A separate signal requires 20 distinct names with the same added suffix across at least two folders and two recognized document types within 30 seconds on one PC. It uses either renames in a locally watched folder or file creation records from Sysmon 11. It excludes common backup, archive, temporary and sync extensions. A batch rename can still trigger this rule. Defender event 1116 with an explicit ransomware family prefix is reported separately. None of these rules proves encryption, inspects file contents, or automatically blocks anything.

## Share a report

In **Reports**, choose the audience before saving. Both HTML formats open offline. The saved files are unencrypted.

- **Management summary** produces a `BlindSpot-Summary` file from counts and recommendations. It excludes host names, accounts, addresses, paths, record IDs and search text. It uses the selected PCs and replay position. Audit coverage always describes the latest checks. Small totals, timing and the combination of signals can still be sensitive.
- **HTML report** produces a `BlindSpot-Technical` file with detailed evidence, names and identifiers for the administrator. Text search and event type narrow the event table. They do not redact the review, source coverage or leads. Keep the detailed output private. The in-app print button also includes technical details.

With the local receiver running, current HTML reports also count enrolled PCs that have not delivered recently or have never sent a batch. The technical report includes per-device receipt times and the latest queue recovery. The management summary shows only counts and fixed guidance. This section follows the computer filter and is omitted during historical replay, simulation or import.

## Review a sign-in

Open **Investigation**, select a remote sign-in after failed attempts and choose **Review events after sign-in**. In the simulation, compare 03:45 UTC with the end of the replay. Select any step to inspect its source record. Use **All computers** for comparisons between machines. Reports include a summary for the latest qualifying sign-in and the first 60 related steps. The review observes the replay position and selected computer. Text and type filters apply only to the event list.

- **Same session.** On the same PC, the account and a nonzero local logon ID must match. The viewer compares the target of [4624](https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-10/security/threat-protection/auditing/event-4624) with the creator in [4688](https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-10/security/threat-protection/auditing/event-4688) or the subject in [4663](https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-10/security/threat-protection/auditing/event-4663). This does not establish malicious intent.
- **Timing only.** The review shows nearby Defender events and Security log clearing separately. Its window ends after 30 minutes at most. A log service stop or start cuts off subsequent events on that PC.
- **Possible connection.** An initiated TCP connection from [Sysmon 3](https://learn.microsoft.com/en-us/sysinternals/downloads/sysmon) may correspond to a network sign-in on a different PC within five seconds. The account, IPv4 source address and nonzero source port must match. Each side must have only one candidate within the five seconds from the connection to the sign-in. An ambiguous match is withheld. Later reuse of the port outside that interval does not invalidate the earlier match. The receiver does not infer host ownership of the destination IP. Check the address assignment, clocks and original logs. NAT, missing fields, IPv6-only networks, shared accounts or partial visibility can obscure or mislead this comparison.

A single failed attempt could be a typing error. The lead requires a Security 4625 followed within ten minutes by a Security 4624 remote sign-in on the same PC, with the same account and a usable literal source address. Equivalent IPv6 spellings and IPv4-mapped addresses compare locally. A log service stop or start separates sign-in attempts and bursts of file activity on that PC. A second sign-in with the same local ID ends attribution of subsequent process and access events to the earlier session. These are leads for review, not proof of compromise.

Older snapshots open without the optional logon ID, source port and outbound TCP flag. Missing identifiers cannot support a session or network match. The audit logon ID is a local identifier, never a credential for the agent.

## Connect agents to a main PC

1. On the administrator PC, open **BlindSpot.exe → Agents**, choose the private LAN IPv4 address and start the receiver. TCP 47731 must be reachable only on the trusted LAN. Nothing changes firewall rules or port forwarding. Do not expose this port to the internet. Reserve the address on your LAN. If this PC loses its selected address, the console warns you and disables new invitations for it. Check the network, stop the receiver and select an available local IP.
2. Create one unique label and invitation per authorized workstation. Transfer the small **.blindspot** file privately. It contains the address, a certificate fingerprint and a reusable secret. Do not publish it. Never copy one credential to several PCs.
3. Run the standalone **BlindSpotAgent.exe** on the workstation (.NET Framework 4.8 x64, no WebView2 needed). Open its invitation, compare the displayed fingerprint with the main PC over a trusted channel and approve. Delete extra copies of the invitation. The agent has no remote command interface. Revoke lost keys on the main PC. If only the main PC’s IP changes, start its receiver at the new private IPv4, stop sending on the agent, choose **Change main PC IP** and verify the full fingerprint before confirming. Press Start to resume. The queue and existing pin stay bound to the same enrollment. If the fingerprint differs, stop and investigate before making a new invitation.
4. The agent sends the selected normalized audit records and 11 check results every 30 seconds over TLS 1.2 with a pinned receiver certificate. It reads up to 250 matching entries per query from the last 24 hours, not all Windows records. Unavailable sources are marked. The agent does not send document contents or the desktop folder watcher. The agent checkpoints before transmission and merges unsent records after a restart. It retains up to 3,200 recent records under a 6 MiB wire limit. A truncated batch carries a gap flag. A queue belongs to a particular invitation. Unpairing discards unsent records after confirmation. The main PC confirms delivery after merging the batch into its timeline. With history enabled it also waits for a successful encrypted checkpoint. If the receipt is lost, the agent retries and identical records merge.
5. Minimize the agent or use **Minimize to tray** on the main PC. Closing stops the respective process. After a manual launch, start the receiver and press Start on previously paired agents. The agent remembers its last successful delivery in UTC across restarts. A pending audit may contain zero matching rows and still carry all 11 checks. During retries the agent distinguishes the TCP connection, TLS handshake, admission and final receipt stages. A device turns stale after 95 seconds without a receipt. Restarting the receiver resets live status to Waiting. With history enabled, **Previous session** shows the last saved receipt in UTC separately until a fresh delivery arrives. The protected times are bound to individual invitations. A new invitation cannot inherit an old status even if a name is reused. A failure saving these optional timestamps raises a warning and does not stop event delivery. The Agents table shows confirmed batches in this session, queue gaps, empty checks, partial results and inaccessible sources. A difference of more than two minutes between the scan and receipt prompts a delay or clock warning. Select a PC label for its timeline, or an event count for its source checks.
6. **Enable history** in Agents to keep up to 35,000 recent local and received events combined. Escaped UTF-8 rows also have a 20 MiB budget. Whichever cap is reached first trims the oldest records and sets a gap warning. Blind spots and the technical report identify the affected PC, the reason and the most recent excluded UTC timestamp. A timestamp is not a count of unique missing events. Queue gaps and folder monitoring loss are separate causes. These flags survive retries, later checks, protected history and JSON round trips. An older snapshot may only have a global warning. Demo and imported sessions are excluded. This is a rolling history. Older rows may be evicted even when a batch succeeds. Unsaved local scans can be lost on abrupt exit. On a write failure, free disk space or restore access and use Retry. An unreadable history is left untouched and blocks delivery until recovered or explicitly erased. The Disable and erase action clears disk history and saved receipt times. It leaves current-session rows in memory. Device keys, the retry queue and optional history use Windows DPAPI for the current account under `%LOCALAPPDATA%\OlympusBlindSpot\Private`. Uninstallation leaves this data in place. Unpair on the workstation and revoke on the main PC before retiring it. Protect user accounts and exported files.
7. The initial receiver certificate lasts two years. To reset trust after expiry, close both apps, archive any needed history and retire the old identity and membership files together. New invitations will be needed. The receiver checks that each expected source appears once and that event IDs, channels and categories agree. A connection proves possession of an invitation. It cannot establish event authenticity or attribution. Use a fresh label for a different workstation because historical rows are grouped by label. Check workstation clocks and keep original logs.

### Daily use

- **Agent at sign-in** is off by default. Save the EXE to a stable local folder you control. After pairing, select the sign-in checkbox, verify the destination and confirm separately. At the next Windows sign-in for this user the agent opens visibly and starts sending. It cannot run before sign-in. Stop pauses the current session. Uncheck the box to disable future launches too. Disable it before moving or removing the portable EXE. A change of receiver IP or unpairing clears this setting. A manual launch still waits for Start.
- **Minimize and notify on missed deliveries** in Agents leaves the running receiver in the tray. Hover over the icon for current counts. The alert combines newly overdue PCs without names or addresses. The threshold is 95 seconds after a confirmed delivery in this session. Waiting PCs do not trigger it. Windows may suppress notifications. Restoring the window ends the alert mode. Always check the Agents table. Start the receiver manually after closing it.

In **Agents**, the last confirmed queue delivery shows how many records from the previous checkpoint were included, its original size and the receiver’s UTC time. For example, 2,300 / 2,600 means that 300 older queued records no longer fit. Overlapping records count once even if a fresh scan found them again. An empty retry shows **Checks only**. These counts come from the paired agent. They do not indicate how many new records were added or how many remain in history. The last retry stays visible through normal scans until the receiver stops or the device is revoked.

On a paired workstation, select **Verify SHA-256** to compare the entire pinned fingerprint again. That view includes the receiver address and device label but never the invitation key. If the local pairing or queue cannot be read, the agent keeps the existing data and disables Start, replacement pairing and IP changes. Preserve the profile before using the destructive Unpair action.

The receiver accepts one active transfer per invitation, with a minimum of ten seconds between starts. A paired sender attempting to overlap a slow transfer gets a busy reply (6) before it sends any audit data. Its next scheduled scan retries from the protected queue. Persistent busy replies warrant checking that each workstation has a different invitation.

After admission, a paired agent can distinguish an invalid audit, a timestamp over five minutes ahead of the receiver, and a batch the console could not confirm (for example, a locked history file). Check both PCs’ clocks, matching versions and the console’s storage warning. The TLS reply contains only a byte. Only 2 acknowledges delivery. New refusal bytes 3–5, an older receiver closing the connection, an unknown reply or a timeout all leave the queue intact. Fixing a clock does not rewrite timestamps already in the queue.

## Collect a snapshot on another PC

Run `Snapshot.exe` to select a **new** local JSON file. This separate collector needs .NET Framework 4.8 but no WebView2. From a command prompt use `Snapshot.exe report.json 7` for a seven-day window. It never overwrites existing files. The viewer accepts its output via **Import JSON**.

## Handling sensitive records

No dedicated server, cloud account or external API is required. Receiving is opt-in on the administrator PC. The embedded view uses a per-user WebView2 profile. The collector selects event fields and paths, not file contents or process command lines. Exported names, addresses and paths can be sensitive. Keep the unencrypted snapshots and reports in access-controlled storage. Never post them to public issues.

Snapshots contain normalized rows, not original EVTX files. The SHA-256 checksum detects accidental changes. Anyone who edits the payload can recompute it. Preserve original logs separately. The UI holds up to 35,000 records per session (20 MiB row budget) and accepts up to 32 MiB per import. Delay, filtered records, missing permissions, clock skew, path truncation and watcher overflow can affect results. BLINDSPOT helps review events. Keep endpoint protection enabled.

See the [development checkpoint](docs/NEXT.md) for verified limits and the next test cases.

## Build and test

In Windows PowerShell at the repository root with Python 3 and Node.js 20+ installed, run the following. The script verifies a pinned WebView2 SDK archive before extraction. For the optional setup build install NSIS 3 first.

```powershell
.\packaging\build.ps1 -Test
.\packaging\build.ps1 -Setup
node --test tests/model.test.js
```

The first command creates the application in `build/app`, runs synthetic parser checks and opens the app to test the local Windows event queries and UI. The second produces a per-user installer. For the optional UI suite install Python Playwright and Chromium, then run `python tests/interface.py`. It combines ten synthetic hosts and tests replay, language switching, reports, import validation and the desktop bridge contract. The installer is unsigned.

The archive checks advance a synthetic clock over 35 UTC days, including leap day, for 100 device labels and 140,000 distinct events. They compare recovered identities after delayed deliveries and duplicate retries, restart the archive and verify 30, 7 and 1 day retention. Real elapsed uptime and physical network performance require separate measurements.

The shared shield is stored in [ui/mark.svg](ui/mark.svg). Windows builds use [ui/mark.ico](ui/mark.ico) at ten resolutions. The optional [icon generator](packaging/icon.mjs) documents how to rebuild it when the source changes.

On the disposable Windows runner, **Windows desktop checks** also exercises the tray console with ten separate test processes. One test restores ten full 3,200-row queues. A separate run uses six rounds at 30-second intervals. One test process connects to a deliberately unavailable loopback port for four rounds. The test checks stale status, listener restart, delivery of 550 queued rows plus 100 fresh rows and restoration of all 7,500 distinct events. Invitations and test profiles are temporary. The CI entry points are removed before packaging.

The additional fleet test uses 10, 50 and 100 individually approved synthetic profiles on loopback with ten concurrent TLS workers. It restores each protected queue, merges an overlapping scan and checks the identities of all 250 distinct events per profile. It uses a test receipt without the desktop UI. The separate model test repeats the uploads and restores the combined history. This is not a physical network benchmark.

Run `python tests/soak.py` after bundling for a short, offline viewer test with 10 synthetic senders. For real 30-second spacing use `python tests/soak.py --cycles 61 --interval 30`. It checks capacity, duplicate retries, an interruption, stale status and restoration in Chromium. The measured merge time and collected JavaScript heap exclude TLS, DPAPI and the native applications.

## Original Python replay example

The separate command-line tool uses a smaller seven-event sample and its own JSON format.

Run from the repository directory with Python 3.9+ and no extra packages.

```sh
python replay.py
python replay.py --until 2026-01-01T03:45:00Z
python -m unittest
```

The built-in case uses seven fictional events on PC-03 and SERVER-01. Stop at 03:45 to see what was known before antivirus protection was disabled. A remote login following a failed login within ten minutes on the same host, account and source address is a lead for review. The program does not infer theft from document access or identify an attacker from an IP address.

For local test data, run `python replay.py --input events.json` with a UTF-8 array like this one.

```json
[
  {"time":"2026-01-01T03:41:00Z","host":"PC-03","account":"demo-user","source":"192.0.2.10","kind":"failed","detail":"47 failed logins"},
  {"time":"2026-01-01T03:45:00Z","host":"PC-03","account":"demo-user","source":"192.0.2.10","kind":"remote","detail":"Remote login succeeded"}
]
```

Only `failed` and `remote` participate in the current rule. Other kinds appear on the timeline. Missing source addresses prevent a match. Record numbers refer to input order. Use small, trusted test files. Never post real incident data or credentials in public issues.

## License status

The original OLYMPUS BLINDSPOT code is licensed under the [Apache License, Version 2.0](LICENSE). See [NOTICE](NOTICE) for attribution.

When redistributing BLINDSPOT, include the license, retain the applicable notices and identify modified files. The license grants no general right to use the Olympus trademarks.

Builds from this revision include LICENSE and NOTICE with the desktop app, agent package and optional service. The standalone agent embeds both as assembly resources. In the offline viewer, find the full texts under `olympus-notices` in the HTML source. Previously published beta downloads are unchanged.

Third-party components retain their own licenses. Desktop packages also include the Microsoft WebView2 license and notices.

## Target capabilities and roadmap

The goal is one free, open-source application for Windows and Windows Server. No mandatory registration, cloud services, paid APIs or artificial device limits.

| Planned module | What administrators should be able to do |
| --- | --- |
| BlindSpot | Check protection status, audit coverage, actual retention, time drift, integrity indicators and delivery to a configured SIEM. Distinguish missing evidence from unknown coverage. |
| BlackBox | Preserve searchable local history across authorized devices with configurable retention and visible gaps. |
| Attack Replay | Pause, rewind and step through a cross-device timeline with links to source records. |
| Live Monitor | Receive real-time alerts and see when a device stops reporting. |
| Network Map | Explore observed connections and possible paths of spread with separate labels for inferred links. |
| USB Guardian | Review device connections and disconnections. A connection alone cannot prove copying. |
| File Watcher | Track changes to selected files and show the responsible account when recorded. |
| Account Watcher | Investigate unusual logins, remote sessions and privilege changes. |
| Ransomware Alert | Flag bursts of changes consistent with encryption and show affected paths for review. |
| Evidence Center | Export original records with checksums, collection times and a handling history. |
| Smart Investigation | Correlate records, propose initial access hypotheses, cite supporting evidence and identify unanswered questions. |
| Report Center | Generate plain-language HTML and PDF reports with affected hosts, facts, hypotheses, unknowns and next actions. |

## Future multi-PC architecture

The optional service prototype reads authorized event sources, including optional Sysmon logs. It keeps a bounded local queue during outages. One administrator PC runs the console and stores events locally. A single PC can perform both roles. The current desktop apps allow one console and one agent per Windows profile to prevent competing writers. No dedicated external server is required.

The design calls for explicit device enrollment, mutually authenticated encrypted LAN transport, restricted local access and configurable data retention. Exclude credentials and file contents by default. Preserve original timestamps and source identifiers. Show gaps when a source is disabled, unreachable or too old to answer a question.

The first Windows acceptance test will use ten authorized computers on an isolated LAN. Disconnect one computer, generate harmless test events and reconnect it. Verify that the console shows the interruption, receives buffered events without duplicates and reports any data loss. Repeat with internet access disabled.

## Project resources

[Changelog](CHANGELOG.md) · [Roadmap](ROADMAP.md) · [Contributing](CONTRIBUTING.md) · [Code of conduct](CODE_OF_CONDUCT.md) · [Report a security issue privately](SECURITY.md)
