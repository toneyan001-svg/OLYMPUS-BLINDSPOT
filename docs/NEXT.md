# BLINDSPOT development checkpoint

Updated 31 December 2026 · Windows x64 alpha · OLYMPUS.AM

Start with the current `main` commit, [README](../README.md) and the [Windows desktop checks](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/workflows/windows.yml) run for that exact SHA. A newer commit may supersede this note. A successful build has two artifacts and two checksum manifests. For a baseline, [this run](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/runs/52864903498) tested the address change, TLS, durable receipts, history restoration and both packages. Artifacts expire after 14 days.

## Where to continue

| Area | Implementation | What the tests exercise |
| --- | --- | --- |
| Local enrollment | `src/Agent.cs`, `src/Outbox.cs`, `src/Lan.cs` | Explicit consent, separate invitation per slot, changed IP with unchanged pin, wrong receiver or credential, revocation during delivery |
| Windows audit | `src/Collector.cs`, `src/Events.cs` | Eleven expected checks including two process sources, order-independent validation, event field bounds and normalization |
| Retry | `src/Outbox.cs`, `src/LocalStore.cs` | DPAPI checkpoint before upload, interrupted transfers, deduplication, restart, corrupt or mismatched state, previous successful delivery |
| Receipt | `src/TeamDesktop.cs`, `src/Receipts.cs`, `ui/agents.js` | WebView merge, optional disk checkpoint before success, locked disk, manual retry, ten queues and 1,800 restored synthetic records |
| Investigation | `ui/model.js`, `ui/app.js`, `tests/interface.py` | Local logon ID versus temporal proximity, unique two-host candidates, replay cutoff, management summary without source fields |
| Packaging | `packaging/build.ps1`, `tests/setup.ps1` | Per-user install, hash comparison, both windows, uninstall, agent launched by itself without auto-pairing |

The [ten-process integration run](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/actions/runs/52865450352) also exercises `tests/ProcessAgent.cs`. This separate test entry point is compiled against the agent source list and removed before packaging. It checks refusal, approval, protected queue recovery and ten loopback uploads to the real WebView2 application code. This is different from installing on ten physical devices. The production binary has no synthetic test command. Avoid printing redirected input or raw exception messages.

## Boundaries

- Windows CI uses an isolated hosted image. TLS tests use loopback, generated test invitations and synthetic records. The collector smoke test checks only the disposable runner. Never attach Windows logs, invitations or profile directories to CI artifacts.
- Windows 10/11 x64 are the targets. Testing on one Windows runner does not establish physical LAN reliability, Windows Server support, throughput at ten full queues or UI scaling across all monitors.
- The model test accommodates 34,750 ordinary synthetic rows, covering ten full queues plus a local scan. The 20 MiB encoded-row budget can evict older records earlier. Each agent retains up to 3,200 rows per 6 MiB batch. Newer checks replace the previous check summaries. Original EVTX files are not archived.
- A receipt means merged into the current rolling history. With persistence disabled, exit discards the session. With persistence enabled, a write failure withholds confirmation. Encrypted storage is scoped to the current Windows account. Exported reports and invitation files are sensitive.
- The agent runs visibly or in the tray. It does not auto-start after exit. The console must explicitly enable its listener again. There is no remote shell, automatic LAN discovery, automatic firewall change or hosted service.

## Next work in priority order

1. Extend the hidden-window test beyond the existing 2,510-row Unicode burst. Measure retry latency, memory and UI responsiveness across repeated ten-agent bursts on disposable Windows. Test larger batches and receiver interruption during a write. Keep production timeouts and assertions. Record only counts and durations.
2. Improve continuity across receiver restarts. Show the last **previously confirmed** receipt from protected history separately from current-session connectivity. Key it to the enrollment, invalidate it on revocation and never show a replacement enrollment as online. Keep disk history opt-in.
3. Test history capacity across multiple overlapping scans. Show which hosts lost rows when the shared limit is reached. Keep an explicit gap indication and do not interpret no matches as complete coverage.
4. Exercise keyboard navigation, display scaling, non-ASCII profile paths, denied event-log access and offline setup prerequisites. Verify the packages again on a clean isolated Windows image before considering a release.

## Verification

Run `node --test tests/model.test.js`, `python -m unittest`, then `python packaging/bundle.py build/app/Viewer.html` and `python tests/interface.py` with Playwright and a Chromium binary. Set `CHROMIUM` to an existing browser executable if needed. Run native Windows checks via the existing GitHub workflow. Keep C# 5 compatibility with the .NET Framework 4.8 compiler. A local HTML test alone cannot validate TLS, DPAPI or installation.

The packages are unsigned. Never treat a successful workflow as a completed production readiness review.
