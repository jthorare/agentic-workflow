#!/usr/bin/env bash
# No id of a real person, team, device or app in the iOS and Mac files: this repo is public and these files sit next to a signing
# key's setup. Looks for shapes, not names: team and key ids, issuer ids and udids, emails, home paths, bundle ids, key files.
# Run: bash scripts/tests/mac-no-ids.test.sh
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"; cd "$ROOT" || exit 2
PASS=0; FAIL=0
files() { git ls-files -co --exclude-standard -- scripts/mac 'scripts/ios-*' 'scripts/tests/ios-*' scripts/tests/mac-stubs.sh scripts/tests/fake-claude.py 'scripts/tests/mac*.test.sh' docs/ios | grep -v 'mac-no-ids'; }
# shape NAME SAMPLE PATTERN [ALLOWED]: the pattern (perl) finds SAMPLE, and finds nothing in the files but what ALLOWED matches
# shellcheck disable=SC2016  # perl's variables
SCAN='BEGIN { $p = shift; $a = shift } while (/($p)/g) { my $m = $1; print "$ARGV:$.: $m\n" unless length($a) && $m =~ /$a/ } close ARGV if eof'
shape() {
  local hits bad=""
  [ -n "$(echo "x $2 y" | perl -ne "$SCAN" -- "$3" "${4:-}" 2>&1)" ] || bad="the pattern misses its own sample $2"
  hits=$(files | tr '\n' '\0' | xargs -0 perl -ne "$SCAN" -- "$3" "${4:-}" 2>&1) || bad="perl failed"
  if [ -z "$hits$bad" ]; then PASS=$((PASS + 1)); echo "  ok   $1"; else FAIL=$((FAIL + 1)); echo "  FAIL $1 $bad"; printf '%s\n' "$hits" | sed 's/^/       | /'; fi
}
if [ "$(files | wc -l)" -gt 8 ]; then PASS=1; echo "  ok   it looks at the files"; else FAIL=1; echo "  FAIL it finds no files"; fi
# Apple's team and key ids: 10 capitals and digits mixed. NuGet's and the SDK's error codes look the same.
shape "no team or key id" AB12CD34EF '\b(?=[A-Z0-9]*[0-9])(?=[A-Z0-9]*[A-Z])[A-Z0-9]{10}\b' '^NETSDK[0-9]{4}$'
shape "no issuer id, simulator or device id" 0a1b2c3d-1111-2222-3333-444455556666 '\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b' '^00000000-'
shape "no device udid" 00008150-000A11112222401C '\b[0-9A-F]{8}-[0-9A-F]{16}\b'
EMAIL_PAT='[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+\.[A-Za-z0-9.-]+'
EMAIL_ALLOW='(?:@example\.com$|^alex@studio-mac\.local$)'
shape "no email" ann@corp.dev "$EMAIL_PAT" "$EMAIL_ALLOW"
if [ -n "$(echo "x jdoe@studio-mac.local y" | perl -ne "$SCAN" -- "$EMAIL_PAT" "$EMAIL_ALLOW" 2>&1)" ]; then
  PASS=$((PASS + 1)); echo "  ok   no email rejects jdoe@studio-mac.local"
else
  FAIL=$((FAIL + 1)); echo "  FAIL no email allows jdoe@studio-mac.local"
fi
shape "no home path" /Users/ann '(?:/Users|/home)/[A-Za-z0-9._-]+' '/someone$'
shape "no bundle id" com.corp.phone '\b(?:com|io|org|net|me|app)\.[A-Za-z0-9-]+\.[A-Za-z0-9.-]+' '^(?:com\.example\.|com\.apple\.)'
shape "no private key" '-----BEGIN PRIVATE KEY-----' '-----BEGIN [A-Z ]*-----'
shape "no key file with its id in the name" AuthKey_AB12CD34EF 'AuthKey_[A-Z0-9]+'
shape "no other private repo" github.com/jthorare/other 'github\.com/(?:jthorare|joithor|joi-fairshare)/[A-Za-z0-9._-]+' '/agentic-workflow'
echo "$PASS passed, 0 skipped, $FAIL failed"; [ "$FAIL" = 0 ]
