# Contributing to OLYMPUS BLINDSPOT

You can help by checking a translation, documenting an unclear step or reproducing a problem with sample data. English, Armenian and Russian are welcome.

**Security or privacy concern?** [Report it privately](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/security/advisories/new). Read [SECURITY.md](SECURITY.md) first. GitHub issues, pull requests and their attachments are public.

## Choose a starting point

- [Report a bug](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues/new?template=bug.yml) with the version, expected result and smallest repeatable example.
- [Suggest a feature](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues/new?template=feature.yml) and explain what task it would simplify.
- [Check the roadmap](ROADMAP.md) and [existing issues](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues) before starting a substantial change.
- For a translation, name the screen and language, quote the current wording and propose a replacement.

Try the [browser demo](https://toneyan001-svg.github.io/OLYMPUS-BLINDSPOT/?lang=en) first. The sample investigation runs without a Windows installation. [Send feedback on the sample case](https://github.com/toneyan001-svg/OLYMPUS-BLINDSPOT/issues/new?template=demo.yml).

## Prepare a change

1. Fork the repository and create a topic branch from the latest `main`.
2. Keep one user-visible change per pull request. Include a regression test for a bug where practical.
3. Use invented hosts, accounts and events. Preserve the distinction between observed activity, a plausible link and missing evidence.
4. Check the affected text in English, Armenian and Russian. Keep screenshots free of personal information.
5. Run the relevant checks below. List the commands and results in your pull request, including checks you could not run.

## Local checks

From the checkout root with Python 3 and Node.js installed, run the synthetic tests.

```sh
python -m unittest
node --test tests/model.test.js
```

For a UI change, build the local sample and check the browser walkthrough. The [build instructions](README.md#build-and-test) cover Windows-specific checks. Use a dedicated test machine for desktop, installer or service changes. Do not collect real logs for a contribution.

## Before submitting

Read the [code of conduct](CODE_OF_CONDUCT.md) and the [project license](LICENSE). Submit only work you have the right to share under Apache 2.0. Preserve existing attribution, document new dependencies and exclude credentials, private data, local build directories and signing material. Maintainers review changes before inclusion.
