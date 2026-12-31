# BLINDSPOT 0.3.0 Public Beta 3

[Try a synthetic investigation](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/) · [Windows prereleases](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases) · [Русский](LAN-RU.md)

## Which lead should I open first?

Open **Investigation → Highest priority first**. The number ranks review urgency on a 0–100 scale. There is no measured probability or guarantee of compromise. Each remote sign-in remains available on the timeline, including one with no matching failures. Select it to review session evidence or save the current case as private HTML.

| Evidence | Points |
|---|---:|
| Remote sign-in after 1 / 2–4 / 5–9 / 10–19 / 20+ failures | 15 / 35 / 55 / 70 / 85 |
| Unfamiliar source for a remote sign-in | 40 on its own, otherwise +10 on a matching failure sequence |
| File activity burst / unusual suffix pattern | 25 / 85 |
| Defender protection disabled / threat / ransomware name | 60 / 75 / 95 |
| Security log cleared | 70 |

Low starts at 0, medium at 30, high at 60 and critical at 85. Scores apply to individual leads. A session can have several leads. Inferred connections and timing alone add no points. These are initial review weights. Collect false-positive feedback before relying on them.

A source is unfamiliar when it is absent from at least three prior visible remote sign-ins on at least two UTC dates within seven days for this account and PC. A log service stop or restart clears the comparison. The rule uses the current replay window, including partial data. VPN rotation and working from a different location can change an address. The limited history cannot establish that an address has never been used.

## Keep more than the live view

1. In **Agents**, enable history, then choose **Enable archive** and 1, 7 or 30 UTC calendar days including today. The separate archive is opt-in. It starts with incoming scans, accepted agent batches and folder events. It does not copy the existing history file, imports or demos.
2. Check the first and last UTC dates, event count and encrypted payload size. Expect at most 500,000 retained rows and 192 MiB of encrypted page contents, whichever comes first. SQLite indexes, journal and free space take extra disk space. Whole older pages are dropped at capacity. Times more than five minutes ahead are excluded and set the partial flag. Expiry uses event time on writes, reads, reopening and hourly while running. Closed applications do not prune.
3. Pick a UTC start time and an interval of 1 minute to 24 hours. The end is exclusive. Narrow a busy interval if it exceeds the live view. Use the ordinary timeline, host filter and case reports. **Return to local** restores the active view. Archive results exclude source checks and delivery status.
4. To shorten retention or remove the archive, confirm the specific action. Erasing history also removes the archive. Uninstalling the app keeps the profile. This is ordinary removal, with no guarantee of forensic erasure.

The console uses Windows SQLite and DPAPI for this Windows profile. The database exposes time ranges, counts, sizes and keyed identifiers. Keep the profile private. This feature does not protect against an already compromised account. Reports and exported snapshots are unencrypted. Archive writes run separately from the existing checkpoint and delivery confirmation. An archive error, process interruption or full write queue can leave gaps. Keep original Windows logs for evidence.

![Review priorities on two synthetic PCs](images/overview.png)

## Optional count notifications

**Agents → Write counts** writes two integers for the current session to `%LOCALAPPDATA%\OlympusBlindSpot\Private\review-counts.json`. They count high and critical leads across the full live buffer, independent of filters and replay position. This small file is unencrypted. **Stop and remove file** stops writing and removes it. A crash could leave the last counts. With the console closed you can remove that file.

The console itself does not contact messaging providers. The separate [Python helper](../notify.py) uses Python 3.10+ and the standard library. Run `python notify.py` to preview locally. It watches every ten seconds, starts from the current totals and reports increases, at most once every five minutes. Equal totals, brief changes, replacements and provider failures can hide new incidents. It exits on delivery failure. Review the console for the authoritative list.

Only send to recipients authorized to learn these totals. A delivery exposes counts and timing to the selected provider and recipient. Keep secrets in a secure local environment outside Git. Never paste them into an issue.

| Explicit command | Required environment variables |
|---|---|
| `python notify.py --send telegram` | `BLINDSPOT_BOT_TOKEN`, `BLINDSPOT_CHAT_ID` for one numeric chat ID |
| `python notify.py --send email` | `BLINDSPOT_SMTP` hostname for TLS on 465, `BLINDSPOT_FROM`, `BLINDSPOT_TO`, `BLINDSPOT_USER`, `BLINDSPOT_PASSWORD` |

Provider tests use mocks. No external delivery has been validated. The archive and parser checks on hosted Windows Server images do not certify the complete application for Windows Server. See the [acceptance plan](PLAN-RU.md) for remaining physical and external validation.
