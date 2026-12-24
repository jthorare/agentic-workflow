#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
# A tiny repo on a feature branch whose change adds a queue between an API and a worker.
mkdir -p app
cat > AGENTS.md <<'Q'
# Jobs
- Python 3.12. Never commit to main.
Q
cat > app/api.py <<'Q'
def enqueue(job):
    return job
Q
(
  export AW_GIT_MODE=full
  git init -q -b main .
  git config user.email "eval@example.invalid"; git config user.name "eval"; git config commit.gpgsign false
  git add -A; git commit -q -m "base"
  git checkout -q -b feat/queue
  cat > app/queue.py <<'Q'
from collections import deque
JOBS = deque()
def push(job):
    JOBS.append(job)
def pop():
    return JOBS.popleft() if JOBS else None
Q
  cat > app/worker.py <<'Q'
from .queue import pop
def run_once():
    job = pop()
    return job
Q
  git add -A; git commit -q -m "feat: queue and worker"
)
