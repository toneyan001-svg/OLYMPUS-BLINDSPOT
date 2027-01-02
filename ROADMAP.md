# BLINDSPOT roadmap

**Available in [1.0.0](CHANGELOG.md)**　Review sign-ins, trace evidence across hosts, inspect file activity and export a case. The [browser demo](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=en) uses invented events. See [desktop validation and upgrade instructions](docs/VALIDATION.md).

## Next checks

| Question | What will count as evidence |
| --- | --- |
| Can a team rely on replay after an outage? | On ten authorized Windows PCs, disconnect and reboot a test machine. Reconcile sent and received record counts, show any gaps and verify that retries do not duplicate records. |
| Can reviewers tell evidence from coincidence? | Review a labeled set of routine admin tasks, reused sign-in IDs and unrelated users with the same local name. Publish counts of missed and misleading links with synthetic examples. |
| Can the console stay usable over a month? | Measure disk use, memory and replay latency over a real 35-day run. Report local retention settings and distinguish this run from the virtual calendar test. |

## Before wider deployment

Keep the optional lab service separate until its access controls and recovery behavior have been reviewed. Verify install, upgrade, rollback and removal on clean PCs. Document any independent review and Windows signing evidence alongside the files they cover. See the [test checkpoint](docs/NEXT.md), [review plan](docs/REVIEW.md) and [verification guide](docs/SIGNING.md).

## Help choose what comes next

These are proposed checks without fixed delivery dates. [Suggest a use case](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues/new?template=feature.yml) using synthetic details or [contribute a test](CONTRIBUTING.md). Send security concerns through the [private channel](SECURITY.md).
