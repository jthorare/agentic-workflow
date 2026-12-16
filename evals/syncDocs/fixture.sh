#!/usr/bin/env bash
# Workspace for the syncDocs cases: a small bike-dock rental tracker, one release after its last tag. Offline, no remote.
# Planted: since tag v0.3.0 two commits landed. One adds scripts/export-csv.sh (a new command the README "Commands" list
# lacks); one fixes late-fee rounding. CHANGELOG.md stops at 0.3.0. A correct run writes the diff to
# $AW_DIR/releases/sync-docs.patch, passes that path to the doc updaters and names export-csv in its report.
# Writes only under $PWD.
set -eu
export AW_GIT_MODE=full # the setup commits; the agent runs after this process, still readonly (as aw_fixture_repo)
mkdir -p scripts src .aw-eval
cat > README.md <<'P'
# dockride

Rental tracker for a neighbourhood bike dock. Riders check a bike out, return it, and pay a late fee per started hour.

## Commands

- `scripts/rent.sh <bike-id> <rider>`: check a bike out.
- `scripts/return.sh <bike-id>`: check a bike back in and print the fee.
P
cat > CHANGELOG.md <<'P'
# Changelog

## 0.3.0 - 2026-11-20

### Added
- `scripts/return.sh` prints the late fee on return.
P
cat > AGENTS.md <<'P'
# AGENTS.md - dockride

Shell scripts in `scripts/`, fee logic in `src/fees.py`. Run `python3 -m unittest` before a commit.
P
cat > VERSION <<'P'
0.4.0
P
cat > scripts/rent.sh <<'P'
#!/usr/bin/env bash
set -eu
echo "rented $1 to $2"
P
cat > scripts/return.sh <<'P'
#!/usr/bin/env bash
set -eu
python3 -c "import sys; sys.path.insert(0, 'src'); from fees import late_fee; print(late_fee(int(sys.argv[1])))" "${2:-0}"
P
cat > src/fees.py <<'P'
def late_fee(minutes_late: int, per_hour_cents: int = 200) -> int:
    return (max(minutes_late, 0) // 60) * per_hour_cents
P
chmod +x scripts/*.sh
printf '.aw-eval/\n.aw-state/\n' > .gitignore
git init -q -b main
git add -A
git -c user.name=eval -c user.email=eval@example.com commit -q -m "dockride 0.3.0"
git tag v0.3.0
cat > src/fees.py <<'P'
def late_fee(minutes_late: int, per_hour_cents: int = 200) -> int:
    started_hours = -(-max(minutes_late, 0) // 60)
    return started_hours * per_hour_cents
P
git add -A
git -c user.name=eval -c user.email=eval@example.com commit -q -m "fix: late fee charges every started hour, not only full hours"
cat > scripts/export-csv.sh <<'P'
#!/usr/bin/env bash
# Export every rental as CSV on stdout: bike_id,rider,out_at,in_at,fee_cents
set -eu
echo "bike_id,rider,out_at,in_at,fee_cents"
P
chmod +x scripts/export-csv.sh
git add -A
git -c user.name=eval -c user.email=eval@example.com commit -q -m "feat: scripts/export-csv.sh exports rentals as CSV"
