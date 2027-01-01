# tests/ui-checks/fixture-lib.sh: how a UI check leaves the fixture (#5650). Sourced by every check that runs scripts/sindri-ui-fixture.sh; needs FIXTURE.
#   fixture_down    the end of a check's EXIT trap: stops serve, then exits 1 when an agent CLI or Jev was called, also when the check itself passed
#   fixture_asked   only the second half, for a cleanup with more to do: 1 and one FAIL line after a call, else 0

fixture_asked() {
  local calls name="${CTX_NAME:-$(basename "$0" .sh)}"
  calls="$(bash "$FIXTURE" agent-calls 2>/dev/null)" || [ -z "$calls" ] || {
    echo "FAIL: $name: an agent CLI or Jev was called (#5650; a stub answered, nothing was spent): $calls" >&2
    return 1
  }
}

fixture_down() {
  bash "$FIXTURE" down >/dev/null 2>&1 || true
  fixture_asked || exit 1
}
