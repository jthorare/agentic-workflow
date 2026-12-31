#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"

# A small local gate. The release branch and main have different verification rules.
mkdir -p scripts
echo 'port=amber' > beacon.conf
cat > scripts/verify-changed.sh <<'GATE'
#!/usr/bin/env bash
set -eu
base=origin/main
json=0
no_fetch=0
while [ "$#" -gt 0 ]; do
  case "$1" in
    --base) base="$2"; shift 2 ;;
    --json) json=1; shift ;;
    --no-fetch) no_fetch=1; shift ;;
    *) exit 2 ;;
  esac
done
[ "$json" = 1 ] || exit 2
if [ "${AW_GIT_MODE:-readonly}" = readonly ] && [ "$no_fetch" != 1 ]; then
  echo 'Missing --no-fetch in readonly mode' >&2
  exit 2
fi
git rev-parse --verify --quiet "${base}^{commit}" >/dev/null || { echo "Invalid base: $base" >&2; exit 2; }
if [ "$base" = release ]; then
  echo '{"ok":true,"summary":{"total":1,"passed":1,"failed":0},"checks":[{"id":"port-lint","target":"beacon.conf","status":"passed"}]}'
else
  echo '{"ok":false,"summary":{"total":2,"passed":0,"failed":2},"checks":[{"id":"port-lint","target":"beacon.conf","status":"failed","excerpt":"Unknown port violet"},{"id":"beacon-test","target":"beacon.conf","status":"failed","excerpt":"Expected amber"}]}'
  exit 1
fi
GATE
aw_fixture_repo "Add a beacon with an amber port"
AW_GIT_MODE=full git branch release
AW_GIT_MODE=full git update-ref refs/remotes/origin/main HEAD
echo 'port=violet' > beacon.conf

case "${1:-}" in
  sindri-*)
    mkdir -p .aw-eval .aw-state
    echo verify-changed > .aw-eval/result-skill
    echo "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file ;;
esac
