# OLYMPUS BLINDSPOT

**See the unseen. Reconstruct the attack.**  
A project by **OLYMPUS.AM**

If someone signed in remotely last night, what can your Windows logs actually prove? BlindSpot will check which evidence is available. BlackBox will keep a local history so administrators can revisit the incident and explain what happened.

## Try the early prototype

Only the command-line replay prototype is available. It does not monitor your machine, read Windows logs or provide live protection. No installer yet.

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

## Product requirements

One free, open-source application for Windows and Windows Server. No mandatory registration, cloud services, paid APIs or artificial device limits. Planned interface languages are English, Russian and Armenian. An open-source license has yet to be selected.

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

## Proposed architecture

A lightweight Windows service reads authorized event sources, including optional Sysmon logs. It keeps a bounded local queue during outages. One administrator PC runs the console and stores events locally. A single PC can perform both roles. No dedicated external server is required.

The design calls for explicit device enrollment, mutually authenticated encrypted LAN transport, restricted local access and configurable data retention. Exclude credentials and file contents by default. Preserve original timestamps and source identifiers. Show gaps when a source is disabled, unreachable or too old to answer a question.

The first Windows acceptance test will use ten authorized computers on an isolated LAN. Disconnect one computer, generate harmless test events and reconnect it. Verify that the console shows the interruption, receives buffered events without duplicates and reports any data loss. Repeat with internet access disabled.

## Roadmap

1. Specify architecture, evidence requirements and acceptance tests.
2. Design the multilingual desktop console.
3. Build the Windows monitoring service.
4. Implement local device management and event storage.
5. Develop detection rules with false-positive tests.
6. Automate evidence-based investigation and reporting.
7. Build interactive incident replay and network mapping.
8. Test security, performance, failure recovery and resource use.
9. Package and verify the Windows installer.
10. Publish an international release with documentation and a license.
