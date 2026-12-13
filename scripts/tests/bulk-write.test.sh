#!/usr/bin/env bash
set -euo pipefail

script="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/bulk-read.py"
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
export HOME="$scratch/home"
mkdir "$HOME" "$scratch/main"
cd "$scratch/main"
git init -q
mkdir fixtures
printf '{"kind":"reference"}\n' > fixtures/example.json
git add fixtures/example.json
git -c user.name=Test -c user.email=test@example.test commit -qm fixture
git worktree add --detach -q "$scratch/worker"

target="fixtures/new example.json"
"$script" prepare-write --spec 'Generate a fixture with kind generated.' \
    --target "$target" --check "python3 -m json.tool '$target'" fixtures/example.json > "$scratch/brief"
python3 - "$scratch/brief" "$target" <<'PY'
import json
from pathlib import Path
import sys

brief = json.loads(Path(sys.argv[1]).read_text().split("\n\n", 1)[1])
assert brief["references"] == ["fixtures/example.json"]
assert brief["target"] == sys.argv[2]
assert "checkout" not in brief
PY

printf '{"kind":"generated"}\n' > "$scratch/worker/$target"
"$script" collect-write --worktree "$scratch/worker" --target "$target" > "$scratch/out.patch"
test ! -e "$target"
git apply --check "$scratch/out.patch"
git apply "$scratch/out.patch"
cmp "$target" "$scratch/worker/$target"
rm -- "$target"

printf 'extra\n' > "$scratch/worker/fixtures/extra.txt"
if "$script" collect-write --worktree "$scratch/worker" --target "$target" > "$scratch/refused.patch" 2> "$scratch/error"; then
    echo "accepted an unrelated worker change" >&2
    exit 1
fi
test ! -s "$scratch/refused.patch"
grep -Fq "must contain only the new target" "$scratch/error"

printf 'different\n' >> fixtures/example.json
if "$script" prepare-write --spec 'Generate the fixture.' --target "$target" \
    --check 'true' fixtures/example.json > "$scratch/refused.brief" 2> "$scratch/error"; then
    echo "accepted a reference that differs from the worker base" >&2
    exit 1
fi
test ! -s "$scratch/refused.brief"
grep -Fq "must match HEAD" "$scratch/error"

printf 'bulk writer patch handoff passed\n'
