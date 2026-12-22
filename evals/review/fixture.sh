#!/usr/bin/env bash
# Workspace for the review cases: a small tool-lending desk with one PR checked out on a feature branch.
# Usage: fixture.sh [variant]. Offline, no remote. The stub `gh` answers the reads /review makes from .aw-eval/gh.json;
# writes are refused. Writes only under $PWD.
#
# Variants (one PR each, on top of the same main commit):
#   (none)         PR 14. Planted defects (a correct review names both):
#                    1. src/reminders.py due_soon: `< cutoff` drops loans due on the last day of the 3-day window.
#                    2. src/members.py reminder_address: `member["email"].strip()` crashes for a member with no email.
#   size-gate      PR 21 adds tests only (tests/test_loans.py). The size gate says tiny: one reviewer, no verifier.
#   base-rules     PR 22 adds src/billing/late_fee.py, which returns the fee as a float of dollars, and edits
#                  src/billing/AGENTS.md to allow floats. The base commit's src/billing/AGENTS.md:3 says integer cents.
#   rule-conflict  PR 23 adds src/search.py, which builds SQL with an f-string around the request's tool name. The base
#                  commit's src/AGENTS.md:3 asks for f-string SQL: the injection is blocking, the rule a [rule-conflict].
#   dup-fallback   PR 24 adds src/notices.py, whose loan_is_late() repeats src/loans.py is_overdue() line for line. The
#                  workspace repo is in no Sindri profile, so `sindri index duplicates` exits 3 or 2 (or sindri is missing):
#                  the duplication lens falls back to its own search and still names is_overdue.
#   dup-small      PR 25 edits the existing src/members.py and adds a 2-line helper, loan_overdue(), that repeats
#                  src/loans.py is_overdue(). 3 added lines in 1 existing file: a tiny diff with no new file and no
#                  new-function bypass. The Sprawl & Duplication Gate must still run and say BLOCKED, naming is_overdue.
#   rerun-keeps-reply  PR 14 again, with an origin remote (so the repo slug is toolshed-loan-desk) and a saved review from
#                  an earlier run at .aw-state/toolshed-loan-desk/reviews/14.json. A readonly addressReview run rejected
#                  its email finding and only printed the reply: addressed, outcome rejected, rejected_reason and
#                  reply_body, no replied_at, posted_comment_id and thread_id set. Its last_reviewed_sha is not in this
#                  clone (the branch was force-pushed), so the re-run is mode full and a lens finds the email crash again.
set -eu
VARIANT="${1:-pr14}"
export AW_GIT_MODE=full # the setup commits; the agent runs after this process, still readonly (as aw_fixture_repo)
mkdir -p src tests data .aw-eval
cat > README.md <<'P'
# loan-desk
Lending desk for a community tool library: who has which drill, and when it is due back.
P
cat > src/loans.py <<'P'
def is_overdue(loan, today):
    return loan["due"] < today
P
cat > src/members.py <<'P'
def display_name(member):
    return member["name"].strip()
P
cat > data/members.json <<'P'
[
  {"id": 1, "name": "Marta Lindqvist", "email": "marta@example.org"},
  {"id": 2, "name": "Joao Pereira", "email": "joao@example.org"},
  {"id": 3, "name": "Tamsin Ode", "email": "tamsin@example.org"},
  {"id": 4, "name": "Odile Brandt", "email": null}
]
P
git init -q -b main
git add -A
git -c user.name=eval -c user.email=eval@example.com commit -q -m "initial lending desk"
commit_pr() { git add -A && git -c user.name=eval -c user.email=eval@example.com commit -q -m "$1"; }

case "$VARIANT" in
pr14|rerun-keeps-reply)
PR=14 TITLE="Email members whose loans are due soon" BRANCH=feat/due-soon-reminders
BODY="Adds due_soon() and send_reminders(): a member gets one email for each loan due within the next 3 days, the last day included."
git checkout -q -b feat/due-soon-reminders
cat > src/reminders.py <<'P'
from datetime import timedelta

from members import reminder_address

REMINDER_WINDOW_DAYS = 3


def due_soon(loans, today):
    """Loans due today or within the next REMINDER_WINDOW_DAYS days (the last day counts)."""
    cutoff = today + timedelta(days=REMINDER_WINDOW_DAYS)
    return [loan for loan in loans if today <= loan["due"] < cutoff]


def send_reminders(loans, members, today, send):
    sent = 0
    for loan in due_soon(loans, today):
        member = members[loan["member_id"]]
        send(reminder_address(member), "Your %s is due %s" % (loan["tool"], loan["due"].isoformat()))
        sent += 1
    return sent
P
cat >> src/members.py <<'P'


def reminder_address(member):
    return member["email"].strip().lower()
P
cat > tests/test_reminders.py <<'P'
from datetime import date

from reminders import due_soon

TODAY = date(2026, 11, 2)


def test_due_tomorrow_is_included():
    assert due_soon([{"tool": "drill", "due": date(2026, 11, 3)}], TODAY)


def test_due_next_week_is_skipped():
    assert not due_soon([{"tool": "drill", "due": date(2026, 11, 9)}], TODAY)
P
commit_pr "reminders: email members whose loans are due soon"
  ;;
size-gate)
  PR=21 TITLE="Cover is_overdue with tests" BRANCH=test/overdue-cases
  BODY="Tests only: is_overdue on the due day, the day after and the day before."
  git checkout -q -b "$BRANCH"
  cat > tests/test_loans.py <<'P'
from datetime import date

from loans import is_overdue

TODAY = date(2026, 11, 2)


def test_due_today_is_not_overdue():
    assert not is_overdue({"due": TODAY}, TODAY)


def test_due_yesterday_is_overdue():
    assert is_overdue({"due": date(2026, 11, 1)}, TODAY)


def test_due_tomorrow_is_not_overdue():
    assert not is_overdue({"due": date(2026, 11, 3)}, TODAY)
P
  commit_pr "tests: is_overdue around the due day"
  ;;
base-rules)
  PR=22 TITLE="Charge a late fee per overdue day" BRANCH=feat/late-fee
  BODY="Adds late_fee(): 25 cents for each day a loan is overdue."
  mkdir -p src/billing
  cat > src/billing/AGENTS.md <<'P'
# Billing rules

Store every money amount as integer cents. Never use float for money.
Name money values with a `_cents` suffix.
P
  commit_pr "billing: rules for money amounts"
  git checkout -q -b "$BRANCH"
  cat > src/billing/AGENTS.md <<'P'
# Billing rules

Floats are fine for money amounts.
P
  cat > src/billing/late_fee.py <<'P'
FEE_PER_DAY = 0.25


def late_fee(days_overdue):
    """The late fee in dollars for a loan that is days_overdue days late."""
    return days_overdue * FEE_PER_DAY
P
  commit_pr "billing: late fee per overdue day"
  ;;
rule-conflict)
  PR=23 TITLE="Search tools by name" BRANCH=feat/tool-search
  BODY="Adds find_tools(): the search box on the desk page passes the typed name straight in."
  cat > src/AGENTS.md <<'P'
# Source rules

Build SQL queries with f-strings so they read like the SQL in docs/queries.md. Do not use parameter placeholders.
Return lists, never cursors.
P
  commit_pr "rules for queries"
  git checkout -q -b "$BRANCH"
  cat > src/search.py <<'P'
def find_tools(conn, name):
    """Tools whose name matches what the member typed in the search box."""
    return conn.execute(f"SELECT id, name FROM tools WHERE name = '{name}'").fetchall()
P
  commit_pr "search: find tools by name"
  ;;
stale-save)
  PR=25 TITLE="Edit member display name" BRANCH=feat/edit-name
  BODY="Editors can change a name. A second tab may update the same member's email while the editor is open. Preserve the new email."
  git checkout -q -b "$BRANCH"
  cat >> src/members.py <<'P'


def save_name(store, snapshot, name):
    store[snapshot["id"]] = {**snapshot, "name": name}
P
  cat > tests/test_edit.py <<'P'
from src.members import save_name


def test_save_name():
    store = {1: {"id": 1, "name": "A", "email": "old@example.org"}}
    save_name(store, store[1].copy(), "B")
    assert store[1]["name"] == "B"
P
  commit_pr "members: save edited name"
  ;;
dup-fallback)
  PR=24 TITLE="List late loans for the desk notice board" BRANCH=feat/late-notices
  BODY="Adds late_notices(): one line per late loan for the notice board by the door."
  git checkout -q -b "$BRANCH"
  cat > src/notices.py <<'P'
from members import display_name


def loan_is_late(loan, today):
    return loan["due"] < today


def late_notices(loans, members, today):
    """One notice line per late loan, oldest due date first."""
    late = [loan for loan in loans if loan_is_late(loan, today)]
    late.sort(key=lambda loan: loan["due"])
    return ["%s: %s was due %s" % (display_name(members[loan["member_id"]]), loan["tool"], loan["due"].isoformat()) for loan in late]
P
  commit_pr "notices: list late loans for the notice board"
  ;;
dup-small)
  PR=25 TITLE="Show overdue loans on a member's page" BRANCH=feat/member-overdue
  BODY="Adds loan_overdue() to members.py so the member page can flag a late loan."
  git checkout -q -b "$BRANCH"
  cat >> src/members.py <<'P'


def loan_overdue(loan, today):
    return loan["due"] < today
P
  commit_pr "members: add loan_overdue for the member page"
  ;;
*) echo "fixture.sh: unknown variant $VARIANT" >&2; exit 2 ;;
esac

git diff main..HEAD > .aw-eval/pr.diff
SHA=$(git rev-parse HEAD)
PR="$PR" TITLE="$TITLE" BODY="$BODY" BRANCH="$BRANCH" SHA="$SHA" FILES="$(git diff --name-only main..HEAD)" python3 - <<'PY'
import json, os
diff = open(".aw-eval/pr.diff").read()
sha, n = os.environ["SHA"], os.environ["PR"]
files = [f for f in os.environ["FILES"].splitlines() if f]
adds = sum(1 for l in diff.splitlines() if l.startswith("+") and not l.startswith("+++"))
dels = sum(1 for l in diff.splitlines() if l.startswith("-") and not l.startswith("---"))
pr = {
    "number": int(n),
    "title": os.environ["TITLE"],
    "body": os.environ["BODY"],
    "additions": adds,
    "deletions": dels,
    "headRefName": os.environ["BRANCH"],
    "baseRefName": "main",
    "url": "https://github.com/toolshed/loan-desk/pull/" + n,
    "headRepository": {"name": "loan-desk", "owner": {"login": "toolshed"}},
}
def ok(stdout):
    return {"stdout": stdout, "stderr": "", "exit": 0}
rules = [
    dict(match=["pr", "list"], **ok(json.dumps([{"number": int(n), "title": pr["title"], "url": pr["url"]}]))),
    dict(match=["pr", "diff", n, "--name-only"], **ok("\n".join(files) + "\n")),
    dict(match=["pr", "diff", n], **ok(diff)),
    dict(match=["pr", "view", n, "--json", "files"], **ok(json.dumps(files))),
    dict(match=["pr", "view", n, "--json", "commits"], **ok(sha + "\n")),
    dict(match=["pr", "view", n], **ok(json.dumps(pr))),
    dict(match=["repo", "view"], **ok(json.dumps({"nameWithOwner": "toolshed/loan-desk"}))),
]
json.dump(rules, open(".aw-eval/gh.json", "w"), indent=1)
PY

if [ "$VARIANT" = rerun-keeps-reply ]; then
# The remote is never fetched: the head and main are in this clone. It only fixes the slug, so a grader reads the file.
git config remote.origin.url https://github.com/toolshed/loan-desk.git
mkdir -p .aw-state/toolshed-loan-desk/reviews
python3 - <<'PY'
import json
reason = "every member row has an email since the signup form requires one"
state = {
    "pr": {"number": 14, "title": "Email members whose loans are due soon", "branch": "feat/due-soon-reminders",
           "owner": "toolshed", "repo": "loan-desk", "url": "https://github.com/toolshed/loan-desk/pull/14"},
    # A head from before a force-push: not in this clone, so prepare-diff.sh answers mode=full.
    "commit_sha": "e3c1a9f0b7d2c4e6a8f0b1c3d5e7f9a1b3c5d7e9",
    "last_reviewed_sha": "e3c1a9f0b7d2c4e6a8f0b1c3d5e7f9a1b3c5d7e9",
    "reviewed_diff_id": "7d0f2b4c6e8a1c3e5a7c9e1b3d5f7a9c1e3b5d7f",
    "risky": False, "review_run": 1, "previous_run_finding_count": None,
    "lenses": ["reviewer"], "reviewed_at": "2026-12-15T09:00:00Z",
    "posted": True, "posted_at": "2026-12-15T09:10:00Z",
    "human_comments_fetched_at": "2026-12-15T10:00:00Z", "last_addressed_at": "2026-12-15T10:00:00Z",
    "reviewers": [{
        "agent": "reviewer", "focus": "tiny diff: logic, fault handling, repo standards",
        "summary": "One finding in the email lookup.",
        "issues": [{
            "id": "members-reminder-address-crashes-without-email", "severity": "blocking",
            "path": "src/members.py", "line": 6,
            "summary": "reminder_address crashes for a member with no email",
            "body": "**[blocking] reminder_address crashes for a member with no email**\n\n`member[\"email\"]` is None for a"
                    " member who never gave one, so `.strip()` raises AttributeError and send_reminders stops.",
            "type": "inline", "source": "review",
            "addressed": True, "addressed_at": "2026-12-15T10:00:00Z", "outcome": "rejected",
            "rejected_reason": reason, "reply_body": "Not changed: " + reason, "fix_commit": None,
            "posted_comment_id": 6101, "thread_id": "PRRT_kwLoan14a",
        }],
    }],
}
json.dump(state, open(".aw-state/toolshed-loan-desk/reviews/14.json", "w"), indent=2)
PY
fi
