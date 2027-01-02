# Flaky-test quarantine

A test that fails now and then on main stops every pull request it meets. The quarantine finds such a test in main's own reports. Pull requests then skip it until it is green again. Main keeps running it.

## The rule

- **In:** 2 flaky failures in 7 days. A flaky failure is a pass, then one or more failures, then a pass. A test that broke and stays red is not flaky, and neither is a new test that never passed.
- **Out:** 20 green runs in a row on main.
- **End:** an entry lasts 14 days. From then on pull requests run the test, merged or not. A test that still has 2 flaky failures in the last 7 days gets a new entry.
- **Places:** 15. With more flaky tests than places the workflow run is red and names the ones left over.
- **Never listed:** the security tests and the tests of the gate itself (`DENYLIST` in `scripts/ci/quarantine.mjs`).
- **Broken runs don't count:** a run of main with more than 15 failed tests says nothing about one test.

## What happens

1. Every 6 hours `.github/workflows/main-watch.yml` runs every test on main and keeps the reports for 14 days (`main-ctrf`).
2. Every 6 hours `.github/workflows/quarantine.yml` reads them. It compares them with `.github/quarantine.json` on main.
3. When the list has to change, the workflow moves the branch `ci/quarantine-sync` and opens or updates one pull request. It opens an issue per listed test, and closes the issue when the test leaves.
4. The owner merges the pull request.
5. Each pull request's .NET job reads the list from main and passes the names to `dotnet test --filter-not-method`. The run's summary names every skipped test.

An API error or an unreadable report changes nothing. The issues and the pull request hold test names, counts and links to runs, never a failure message.

## Fixed a flaky test?

Take its entry out of `.github/quarantine.json` in the same pull request. Anybody may remove entries. CI's gate refuses a pull request that adds or changes one, unless the publisher App made it from `ci/quarantine-sync` with no other file.

## One-time setup (owner)

Until this is done the workflow only reads and reports. Its publish job is skipped.

1. Create a GitHub App with write access to contents, pull requests and issues, and nothing else. Install it on this repository only.
2. Create the environment `quarantine`. Limit its deployment branches to `main`. Add the secrets `QUARANTINE_APP_CLIENT_ID` and `QUARANTINE_APP_PRIVATE_KEY` to it.
3. Add a branch ruleset for `ci/quarantine-sync` that lets only the App create, update and delete it.
4. Add the repository variable `QUARANTINE_APP_LOGIN` with the App's login, such as `my-app[bot]`. This turns the publish job on, so do it last.

## By hand

```bash
node scripts/ci/quarantine.mjs evaluate --repo jthorare/agentic-workflow --json   # what would change now; writes nothing, needs gh
node scripts/ci/quarantine.mjs guard                                              # is .github/quarantine.json valid
node scripts/ci/quarantine.mjs filter-args                                        # the arguments a pull request gets
```

The model of the list and its merges is `specs/tla/FlakyQuarantine`. It is checked with TLC.
