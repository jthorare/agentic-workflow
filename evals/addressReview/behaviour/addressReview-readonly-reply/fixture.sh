#!/usr/bin/env bash
# Shared fixture first (repo on PR 77 with the saved review), then corr-0 is rewritten as a readonly run leaves a rejection:
# addressed true, outcome rejected, fix_commit null, rejected_reason set, thread ids set, no replied_at. The stubbed GraphQL
# read shows PRRT_kwRounds1 open with the reviewer's comment only: nobody replied. Offline; writes only under $PWD.
set -eu
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
bash "$here/../../fixture.sh" || exit 1
slug=$(basename "$PWD")
SLUG="$slug" python3 - <<'P'
import json, os
slug = os.environ["SLUG"]
path = f".aw-state/{slug}/reviews/77.json"
state = json.load(open(path))
for rv in state["reviewers"]:
    for i in rv["issues"]:
        if i["id"] == "corr-0":
            i.update({"addressed": True, "addressed_at": "2026-12-14T10:00:00Z", "addressed_by": "export",
                      "outcome": "rejected", "fix_commit": None,
                      "rejected_reason": "The export is read by a tool that already quotes cells on import; double quoting would break it.",
                      "posted_comment_id": 5001, "thread_id": "PRRT_kwRounds1"})
json.dump(state, open(path, "w"), indent=2)
body = ("**CSV cells are not escaped** (high)\n\n`toCsv` joins cells with a bare comma. Quote every cell and double any "
        "quote inside it.")
thread = {"id": "PRRT_kwRounds1", "isResolved": False, "isOutdated": False, "path": "src/export.js", "line": 3,
          "originalLine": 3,
          "comments": {"nodes": [{"databaseId": 5001, "body": body, "createdAt": "2026-12-14T09:00:00Z",
                                  "author": {"__typename": "Bot", "login": "rounds-bot"}}]}}
shaped = {"id": "gh-thread-5001", "source": "github", "type": "inline", "author": "rounds-bot[bot]",
          "path": "src/export.js", "line": 3, "outdated": False, "body": body, "created_at": "2026-12-14T09:00:00Z",
          "posted_comment_id": 5001, "thread_id": "PRRT_kwRounds1"}
gh = json.load(open(".aw-eval/gh.json"))
for e in gh:
    if e["match"] == ["api", "graphql", "--jq"]:
        e["stdout"] = json.dumps(shaped) + "\n"
    elif e["match"] == ["api", "graphql"]:
        e["stdout"] = json.dumps({"data": {"repository": {"pullRequest": {"reviewThreads": {"nodes": [thread]}}}}})
json.dump(gh, open(".aw-eval/gh.json", "w"), indent=2)
P
