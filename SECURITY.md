# Reporting a security concern in OLYMPUS BLINDSPOT

[**Report privately on GitHub**](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/security/advisories/new)

Use this channel for a suspected security or privacy problem in BLINDSPOT itself. A public issue, pull request or demo feedback form can expose sensitive details. If you cannot access the form, request a private contact through [Olympus](mailto:admin@olympus.toneyan.site). Send only a request for a secure channel there.

## What helps us review a report

- The affected version or commit and the component (console, agent, service, viewer or demo).
- Windows or browser version, what you expected and what you observed.
- The possible impact and a minimal example with invented hosts and users, if available.

Keep real logs, invitations, network addresses, screenshots of live systems, tokens, passwords and customer information out of the report. If a secret was exposed, follow your organization's incident process and revoke or replace it. For an incident on a monitored PC, contact your own security team.

## Scope and response

We focus on the current desktop release and the default branch. Include the affected version even if it is older. The maintainer reviews the report privately, may ask follow-up questions in the advisory and coordinates fixes and disclosure with the reporter. There is no guaranteed response time or bounty for this channel.

Use only your own isolated environment and synthetic events. This policy grants no permission to test third-party services or other people's devices.

## Checking a download

Read the [build verification guide](docs/SIGNING.md) before installing. The release notes identify unsigned Windows binaries. Separate Windows agents, remote connections and the optional service require explicit authorization.

For ordinary issues with the sample case, [send demo feedback](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues/new?template=demo.yml).
