#!/usr/bin/env bash
# scripts/phone-pictures.sh against a stub heavy lock (so no dotnet runs) and a stub df.
set -uo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
tmp=$(mktemp -d "${TMPDIR:-/tmp}/phone-pictures.XXXXXX")
trap 'rm -rf "$tmp"' EXIT
export HOME="$tmp/home" CALLS="$tmp/calls"
mkdir -p "$HOME/.agentic-workflow/bin-r1b" "$tmp/stubs" "$tmp/tree/scripts"
cp "$repo/scripts/phone-pictures.sh" "$tmp/tree/scripts/"
script="$tmp/tree/scripts/phone-pictures.sh"
dll="$tmp/tree/artifacts/bin/Aw.Sindri.Ui.Phone.Tests/debug"

# the stub heavy lock notes what it was asked to run and writes what the test would draw
cat > "$HOME/.agentic-workflow/bin-r1b/heavy" <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "$*" "frames=$AW_UI_FRAMES only=$AW_PHONE_PICTURES_ONLY text=$AW_PHONE_PICTURES_TEXT" > "$CALLS"
[ "${DRAW:-yes}" = fail ] && exit 8
[ "${DRAW:-yes}" = none ] && exit 0
[ "${DRAW:-yes}" = nomatch ] && { echo "  no screen's name holds '$AW_PHONE_PICTURES_ONLY'"; exit 2; }
# one screen lacks its closed light picture, and the run fails
[ "${DRAW:-yes}" = some ] && { echo png > "$AW_PHONE_PICTURES/6-home__open-dark.png"; exit 2; }
for name in 6-home 5.1-wrong-password; do
  for kind in closed-light closed-dark open-light open-dark; do echo png > "$AW_PHONE_PICTURES/${name}__$kind.png"; done
done
STUB
printf '#!/usr/bin/env bash\necho header\necho "disk 1 1 ${FREE_KB:-9000000} 1%% /"\n' > "$tmp/stubs/df"
chmod +x "$HOME/.agentic-workflow/bin-r1b/heavy" "$tmp/stubs/df"
export PATH="$tmp/stubs:$PATH"

failed=0
check() { local what=$1; shift; if "$@"; then echo "ok - $what"; else echo "FAIL - $what"; failed=1; fi; }
run() { bash "$script" "$@" > "$tmp/log" 2>&1; code=$?; }
exits() { run "${@:3}"; check "$1 (exit $2, got $code)" [ "$code" = "$2" ]; }

exits "no folder" 2
exits "an unknown option" 2 "$tmp/a" --dark
exits "a text size over 3" 2 "$tmp/a" --text 4
exits "a text size that is no number" 2 "$tmp/a" --text big
exits "not built" 2 "$tmp/a"
check "says how to build" grep -q "dotnet build tests/Aw.Sindri.Ui.Phone.Tests" "$tmp/log"
mkdir -p "$dll"; : > "$dll/Aw.Sindri.Ui.Phone.Tests.dll"

mkdir "$tmp/full"; : > "$tmp/full/keep"
exits "a folder with files in it" 2 "$tmp/full"
check "the file there stays" [ -f "$tmp/full/keep" ]

FREE_KB=2000000 exits "less than 2 GB free" 3 "$tmp/a"
check "no folder made" [ ! -e "$tmp/a" ]
check "nothing run" [ ! -e "$CALLS" ]

exits "draws into a new folder" 0 "$tmp/new/out" --only home --text 1.5
check "runs the built tests under the light lock" grep -qx -- "--light dotnet test --project tests/Aw.Sindri.Ui.Phone.Tests --no-build --filter-class Aw.Sindri.Ui.Phone.Tests.Views.PhonePicturesTests" "$CALLS"
check "passes the name part and the text size" grep -qx "frames=1 only=home text=1.5" "$CALLS"
check "one section per screen" [ "$(grep -c '<section>' "$tmp/new/out/index.html")" = 2 ]
check "every picture on the page" [ "$(grep -c '<img ' "$tmp/new/out/index.html")" = 8 ]
check "nothing from the network" [ "$(grep -c 'http' "$tmp/new/out/index.html")" = 0 ]
check "says count and size" grep -Eq "8 pictures, [0-9.]+ MB" "$tmp/log"

DRAW=fail exits "a failed run" 1 "$tmp/b"
DRAW=none exits "a run that drew nothing" 1 "$tmp/c"

DRAW=some exits "a run that drew some" 1 "$tmp/d"
check "writes the page from what there is" grep -q 'src="6-home__open-dark.png"' "$tmp/d/index.html"
check "says the page holds the rest" grep -q "The page holds the rest" "$tmp/log"
DRAW=nomatch exits "a name part no screen has" 1 "$tmp/e" --only nothing
check "says so" grep -q "phone-pictures: no screen's name holds 'nothing'" "$tmp/log"
check "does not say to build again" [ "$(grep -c 'build again' "$tmp/log")" = 0 ]
check "says when the build was made" grep -Eq "drawing from the build of 2[0-9]{3}-[0-9]{2}-[0-9]{2}" "$tmp/log"

exit "$failed"
