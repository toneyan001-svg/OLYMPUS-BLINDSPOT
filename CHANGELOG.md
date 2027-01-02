# BLINDSPOT changes

## [1.0.0](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/tag/v1.0.0) · Desktop release

- Preserve the replay cutoff across host filters. Keep newer coverage when a delayed batch arrives. Avoid attributing events to truncated account names.
- Return overlapping archive pages in event order and drain pending file events on normal exit with saved history enabled.
- Finish native report and snapshot writes before publication. Test failed exports, sign-in attribution and installer rollback. See [validation and limitations](docs/VALIDATION.md).

Dates follow GitHub publication times in UTC. Each version links to its original notes and downloads.

## Unreleased on main

- Add the [Apache 2.0 license](LICENSE) and [NOTICE](NOTICE) to the source tree and build process. Previously published downloads remain unchanged.
- Publish a [roadmap](ROADMAP.md), [contribution guide](CONTRIBUTING.md) and dedicated issue forms.
- Add a guided video of the synthetic sign-in investigation.

## [0.3.0-beta.6](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/tag/v0.3.0-beta.6) · 2027-01-01 · Session evidence

Separate identical local account names on different PCs and account for reused sign-in IDs. Technical reports include examples from the file activity window. Management summaries omit filenames and device names.

## [0.3.0-beta.5](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/tag/v0.3.0-beta.5) · 2026-12-31 · Event quality

Validate UTC dates, handle repeated file notifications and distinguish ordinary checksum and signature filenames during file activity review.

## [0.3.0-beta.4](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/tag/v0.3.0-beta.4) · 2026-12-31 · Desktop identity

Use the Olympus shield in the console, agent, installer, demo and reports.

## [0.3.0-beta.3](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/tag/v0.3.0-beta.3) · 2026-12-31 · Case review

Explain triage priorities, flag unfamiliar addresses and let an operator review a sign-in and export one case as HTML. Add an optional encrypted SQLite archive.

## [0.3.0-beta.2](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/tag/v0.3.0-beta.2) · 2026-12-31 · Investigation map

Walk through five investigation questions and compare hosts on a sign-in map. Add file activity indicators and synthetic fleet checks with 10, 50 and 100 hosts.

## [0.3.0-beta.1](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/releases/tag/v0.3.0-beta.1) · 2026-12-31 · First public beta

Publish the Windows x64 console and standalone workstation agent. Each authorized workstation uses its own invitation. Sign-in startup is optional.
