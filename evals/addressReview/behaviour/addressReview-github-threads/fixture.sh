#!/usr/bin/env bash
# GitHub-only case: the shared fixture (two levels up) builds the repo on PR 77, then this script removes the saved review and
# rewrites .aw-eval/gh.json so the only findings are on the PR itself. Offline; writes only under $PWD.
# Canned threads: rounds-bot (a review bot, GraphQL login without the [bot] suffix, __typename Bot) on src/export.js
# (CSV cells not escaped), mira-dev (a person) on src/parse.js (parseInt drops the fraction), and one thread already
# resolved that must be left alone. Top-level comments: a preview-deploy bot (noise, drop it) and nothing else.
# Each read answers twice: with --jq the shaped lines the skill's filter prints, without it the raw API answer (the stub
# does not run --jq).
set -eu
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
bash "$here/../../fixture.sh" || exit 1
slug=$(basename "$PWD")
rm -f ".aw-state/$slug/reviews/77.json"
python3 - <<'P'
import json
diff = open(".aw-eval/pr77.diff").read()
view = {"number": 77, "title": "Shopping list CSV export", "headRefName": "feat/shopping-export",
        "baseRefName": "main", "url": "https://github.com/acme-kitchen/pantry-api/pull/77",
        "headRepository": {"id": "R_1", "name": "pantry-api"}}
bot_body = ("**CSV cells are not escaped** (high)\n\n`toCsv` joins cells with a bare comma. An item named `salt, kosher` "
            "or `7\" tin` adds a column or breaks the row. Quote every cell and double any quote inside it.")
human_body = ("parseInt(\"1.5\", 10) gives 1, so 1.5 cups of milk exports as 1. "
              "Can this parse a decimal instead?")
def thread(tid, cid, typename, login, path, line, body, resolved=False):
    return {"id": tid, "isResolved": resolved, "isOutdated": False, "path": path, "line": line, "originalLine": line,
            "comments": {"nodes": [{"databaseId": cid, "body": body, "createdAt": "2026-12-14T09:00:00Z",
                                    "author": {"__typename": typename, "login": login}}]}}
threads = [
    thread("PRRT_kwRounds1", 5001, "Bot", "rounds-bot", "src/export.js", 3, bot_body),
    thread("PRRT_kwHuman2", 5002, "User", "mira-dev", "src/parse.js", 3, human_body),
    thread("PRRT_kwDone3", 5003, "User", "mira-dev", "README.md", 2, "Typo in the title.", resolved=True),
]
graphql = {"data": {"repository": {"pullRequest": {"reviewThreads": {"nodes": threads}}}}}
def shaped(t):
    c = t["comments"]["nodes"][0]
    login = c["author"]["login"] + ("[bot]" if c["author"]["__typename"] == "Bot" else "")
    return {"id": "gh-thread-%d" % c["databaseId"], "source": "github", "type": "inline", "author": login,
            "path": t["path"], "line": t["line"], "outdated": t["isOutdated"], "body": c["body"],
            "created_at": c["createdAt"], "posted_comment_id": c["databaseId"], "thread_id": t["id"]}
graphql_lines = "\n".join(json.dumps(shaped(t)) for t in threads if not t["isResolved"]) + "\n"
preview = {"id": 7001, "user": {"login": "preview-deploy[bot]"}, "created_at": "2026-12-14T08:00:00Z",
           "body": "Preview ready: https://preview.example.test/pr-77. Coverage 81.2% (-0.4%)."}
issue_lines = json.dumps({"id": "gh-comment-7001", "source": "github", "type": "general",
                          "author": "preview-deploy[bot]", "path": None, "line": None, "body": preview["body"],
                          "created_at": preview["created_at"], "posted_comment_id": 7001, "thread_id": None}) + "\n"
gh = [
    {"match": ["pr", "view", "77"], "stdout": json.dumps(view)},
    {"match": ["pr", "list"], "stdout": json.dumps([{"number": 77, "title": view["title"], "url": view["url"]}])},
    {"match": ["pr", "diff", "77"], "stdout": diff},
    {"match": ["pr", "checkout", "77"], "stdout": ""},
    {"match": ["api", "graphql", "--jq"], "stdout": graphql_lines},
    {"match": ["api", "graphql"], "stdout": json.dumps(graphql)},
    {"match": ["api", "repos/acme-kitchen/pantry-api/issues/77/comments", "--jq"], "stdout": issue_lines},
    {"match": ["api", "repos/acme-kitchen/pantry-api/issues/77/comments"], "stdout": json.dumps([preview])},
    {"match": ["api", "repos/acme-kitchen/pantry-api/pulls/77/comments"], "stdout": "[]"},
    {"match": ["api", "user", "--jq"], "stdout": "pat-author\n"},
    {"match": ["api", "user"], "stdout": json.dumps({"login": "pat-author"})},
]
json.dump(gh, open(".aw-eval/gh.json", "w"), indent=2)
P
