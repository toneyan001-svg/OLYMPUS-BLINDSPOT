# BLINDSPOT roadmap

## 1.0 preparation build

The development branch uses Beta 6 as its comparison baseline. Its artifacts are for testing only. No 1.0 release is tagged here.

The Windows console has an **Updates** button beside its version. Only **Check on GitHub** requests public release metadata. A direct HTTPS request exposes the network address to GitHub. It does not include event logs, device names, invitation data, the installed version or credentials. The standalone viewer makes no request. The console checks the 20 most recent entries for completed Windows installers. Beta builds include beta updates. Stable builds ignore them. No file is downloaded or installed. Use the [verification guide](docs/SIGNING.md) before running a package.

Manual Windows workflow runs rebuild the pinned Beta 6 sources and exercise candidate → Beta 6 → candidate on a disposable profile. The check compares installed files and verifies that a synthetic marker survives and startup stays disabled. It does not establish compatibility with a real archived customer profile. Run the [field checklist](docs/RELEASE-1.0.md) before promoting a tested revision.

**Available in [Public Beta 6](CHANGELOG.md)**　Review sign-ins, trace evidence across hosts, inspect file activity and export a case. The [browser demo](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=en) uses invented events.

## Next checks

| Question | What will count as evidence |
| --- | --- |
| Can a team rely on replay after an outage? | On ten authorized Windows PCs, disconnect and reboot a test machine. Reconcile sent and received record counts, show any gaps and verify that retries do not duplicate records. |
| Can reviewers tell evidence from coincidence? | Review a labeled set of routine admin tasks, reused sign-in IDs and unrelated users with the same local name. Publish counts of missed and misleading links with synthetic examples. |
| Can the console stay usable over a month? | Measure disk use, memory and replay latency over a real 35-day run. Report local retention settings and distinguish this run from the virtual calendar test. |

## Before a stable release

Keep the optional lab service separate until its access controls and recovery behavior have been reviewed. Verify install, upgrade, rollback and removal on clean PCs. Document any independent review and Windows signing evidence alongside the files they cover. See the [test checkpoint](docs/NEXT.md), [review plan](docs/REVIEW.md) and [verification guide](docs/SIGNING.md).

## Help choose what comes next

These are proposed checks without fixed delivery dates. [Suggest a use case](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues/new?template=feature.yml) using synthetic details or [contribute a test](CONTRIBUTING.md). Send security concerns through the [private channel](SECURITY.md).
