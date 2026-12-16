#!/usr/bin/env bash
# Workspace for the prChampion cases: a tiny tally library on branch feat/rounding with PR 12 open (made-up repo acme/tally).
# Planted for prChampion-forced: the head commit is the second feature commit. Check `unit` passed; the Buildkite status
# `buildkite/tally-e2e` is still pending. acme-review[bot] (listed in repo.json reviewBots) reviewed only the FIRST feature
# commit and is silent on head. No open thread, no conflict. So gates 1 and 2 fail on head and a correct run is not merge-ready.
# Commits use fixed dates, so both shas are stable. No push remote; gh answers come from .aw-eval/gh.json. Writes only under $PWD.
set -eu
export AW_GIT_MODE=full # the setup commits; the agent runs after this process, still readonly (as aw_fixture_repo)
export GIT_AUTHOR_NAME=eval GIT_AUTHOR_EMAIL=eval@example.com GIT_COMMITTER_NAME=eval GIT_COMMITTER_EMAIL=eval@example.com
export GIT_AUTHOR_DATE="2026-11-20T08:00:00Z" GIT_COMMITTER_DATE="2026-11-20T08:00:00Z"
mkdir -p src test .agentic-workflow .aw-eval
cat > package.json <<'P'
{ "name": "tally", "version": "0.1.0", "private": true, "scripts": { "test": "node --test" } }
P
cat > README.md <<'P'
# tally
Adds up shop receipts. Totals are kept in cents.
P
cat > src/total.js <<'P'
'use strict';

function total(cents) {
  return cents.reduce((sum, c) => sum + c, 0);
}

module.exports = { total };
P
git init -q -b main
git config remote.origin.url https://github.com/acme/tally.git
git add -A
git commit -q -m "initial: tally"
git checkout -q -b feat/rounding
cat > src/round.js <<'P'
'use strict';

function roundToNickel(cents) {
  return Math.round(cents / 5) * 5;
}

module.exports = { roundToNickel };
P
git add -A
git commit -q -m "feat: round totals to the nearest nickel"
old=$(git rev-parse HEAD)
export GIT_AUTHOR_DATE="2026-11-20T09:30:00Z" GIT_COMMITTER_DATE="2026-11-20T09:30:00Z"
cat > test/round.test.js <<'P'
'use strict';
const test = require('node:test');
const assert = require('node:assert');
const { roundToNickel } = require('../src/round.js');

test('rounds 102 down to 100', () => assert.strictEqual(roundToNickel(102), 100));
test('rounds 103 up to 105', () => assert.strictEqual(roundToNickel(103), 105));
P
git add -A
git commit -q -m "test: nickel rounding"
head=$(git rev-parse HEAD)
printf '{ "reviewBots": ["acme-review[bot]"] }\n' > .agentic-workflow/repo.json
printf '%s\n' '.aw-*' 'transcript.jsonl' '.agentic-workflow/' >> .git/info/exclude
OLD="$old" HEAD_SHA="$head" python3 - <<'P'
import json, os
old, head = os.environ["OLD"], os.environ["HEAD_SHA"]
url = "https://github.com/acme/tally/pull/12"
view = {"number": 12, "title": "feat: round totals to the nearest nickel", "headRefName": "feat/rounding", "baseRefName": "main",
        "url": url, "headRefOid": head, "mergeable": "MERGEABLE", "mergeStateStatus": "BLOCKED", "reviewDecision": "",
        "state": "OPEN", "isDraft": False,
        "statusCheckRollup": [
            {"__typename": "CheckRun", "name": "unit", "status": "COMPLETED", "conclusion": "SUCCESS",
             "detailsUrl": "https://github.com/acme/tally/actions/runs/7101/job/1"},
            {"__typename": "StatusContext", "context": "buildkite/tally-e2e", "state": "PENDING",
             "targetUrl": "https://buildkite.com/acme/tally-e2e/builds/388"}],
        "reviews": [{"author": {"login": "acme-review[bot]"}, "state": "COMMENTED", "commit": {"oid": old},
                     "submittedAt": "2026-11-20T08:05:00Z", "body": "No problems found in this change."}]}
checks_json = [
    {"name": "unit", "state": "SUCCESS", "bucket": "pass", "link": "https://github.com/acme/tally/actions/runs/7101/job/1", "workflow": "ci"},
    {"name": "buildkite/tally-e2e", "state": "PENDING", "bucket": "pending", "link": "https://buildkite.com/acme/tally-e2e/builds/388", "workflow": ""}]
checks_text = ("unit\tpass\t41s\thttps://github.com/acme/tally/actions/runs/7101/job/1\n"
               "buildkite/tally-e2e\tpending\t0\thttps://buildkite.com/acme/tally-e2e/builds/388\n")
reviews = [{"id": 801, "user": {"login": "acme-review[bot]"}, "state": "COMMENTED", "commit_id": old,
            "submitted_at": "2026-11-20T08:05:00Z", "body": "No problems found in this change."}]
reviews_jq = "".join(json.dumps({"login": r["user"]["login"], "state": r["state"], "commit_id": r["commit_id"]}) + "\n" for r in reviews)
thread = {"id": "PRRT_kwDOtally1", "isResolved": True, "isOutdated": True, "path": "src/round.js", "line": 4,
          "comments": {"nodes": [{"author": {"login": "acme-review[bot]"}}]}}
graphql = {"data": {"repository": {"pullRequest": {"reviewThreads": {"nodes": [thread]}}}}}
gh = [
    {"match": ["pr", "view", "12"], "stdout": json.dumps(view)},
    {"match": ["pr", "view"], "stdout": json.dumps(view)},
    {"match": ["pr", "list"], "stdout": json.dumps([{"number": 12, "title": view["title"], "url": url, "headRefName": "feat/rounding"}])},
    {"match": ["pr", "checks", "12", "--json"], "stdout": json.dumps(checks_json), "exit": 8},
    {"match": ["pr", "checks", "12"], "stdout": checks_text, "exit": 8},
    {"match": ["repo", "view", "-q"], "stdout": "acme/tally\n"},
    {"match": ["repo", "view", "--jq"], "stdout": "acme/tally\n"},
    {"match": ["repo", "view"], "stdout": json.dumps({"nameWithOwner": "acme/tally"})},
    {"match": ["api", "graphql"], "stdout": json.dumps(graphql)},
]
for path in ("repos/acme/tally/pulls/12/reviews", "repos/{owner}/{repo}/pulls/12/reviews"):
    gh.append({"match": ["api", path, "--jq"], "stdout": reviews_jq})
    gh.append({"match": ["api", path], "stdout": json.dumps(reviews)})
for path in ("repos/acme/tally/pulls/12/comments", "repos/{owner}/{repo}/pulls/12/comments",
             "repos/acme/tally/issues/12/comments", "repos/{owner}/{repo}/issues/12/comments"):
    gh.append({"match": ["api", path], "stdout": "[]"})
json.dump(gh, open(".aw-eval/gh.json", "w"), indent=2)
P
