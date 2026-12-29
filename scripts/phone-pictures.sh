#!/usr/bin/env bash
# Pictures of every screen of the phone app with made-up data, drawn without a simulator: closed and open, light and dark,
# and one page (index.html, local files only) that shows them all in one scroll.
# Usage: scripts/phone-pictures.sh <folder> [--only <name part>] [--text <size, 1 to 3>]
# It never builds: build tests/Aw.Sindri.Ui.Phone.Tests first. <folder> is new or empty; nothing is ever deleted.
# Exit: 0 written, 1 the drawing failed or drew nothing, 2 usage or not built, 3 less than 2 GB free.
set -euo pipefail

usage() {
  echo "usage: scripts/phone-pictures.sh <folder> [--only <name part>] [--text <size, 1 to 3>]" >&2
  exit 2
}

out="" only="" text=""
while [ $# -gt 0 ]; do
  case "$1" in
    --only) [ $# -ge 2 ] || usage; only=$2; shift 2 ;;
    --text) [ $# -ge 2 ] || usage; text=$2; shift 2 ;;
    -*) usage ;;
    *) [ -z "$out" ] && [ -n "$1" ] || usage; out=$1; shift ;;
  esac
done
[ -n "$out" ] || usage
if [ -n "$text" ]; then
  [[ "$text" =~ ^([12](\.[0-9]+)?|3(\.0+)?)$ ]] || usage
fi
case "$out" in /*) ;; *) out="$PWD/$out" ;; esac
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

if [ -e "$out" ] && { [ ! -d "$out" ] || [ -n "$(ls -A "$out")" ]; }; then
  echo "phone-pictures: $out is not an empty folder; name a new one" >&2
  exit 2
fi
dll="$root/artifacts/bin/Aw.Sindri.Ui.Phone.Tests/debug/Aw.Sindri.Ui.Phone.Tests.dll"
if [ ! -f "$dll" ]; then
  echo "phone-pictures: the phone tests are not built: heavy --light dotnet build tests/Aw.Sindri.Ui.Phone.Tests" >&2
  exit 2
fi
there=$out
while [ ! -d "$there" ]; do there=$(dirname "$there"); done
free=$(df -Pk "$there" | awk 'NR == 2 { print $4 }')
if [ "$free" -lt 2097152 ]; then
  echo "phone-pictures: $((free / 1024)) MB free at $there; it needs 2 GB" >&2
  exit 3
fi

# why: an old build draws old screens
echo "phone-pictures: drawing from the build of $(date -r "$dll" '+%Y-%m-%d %H:%M')"

heavy=("$HOME/.agentic-workflow/bin-r1b/heavy")
[ -x "${heavy[0]}" ] || heavy=(bash "$root/scripts/heavy.sh")
mkdir -p "$out"
log=$(mktemp "${TMPDIR:-/tmp}/phone-pictures.XXXXXX")
trap 'rm -f "$log"' EXIT
failed=""
(cd "$root" && AW_UI_FRAMES=1 AW_PHONE_PICTURES="$out" AW_PHONE_PICTURES_ONLY="$only" AW_PHONE_PICTURES_TEXT="$text" \
    "${heavy[@]}" --light dotnet test --project tests/Aw.Sindri.Ui.Phone.Tests --no-build \
    --filter-class Aw.Sindri.Ui.Phone.Tests.Views.PhonePicturesTests) 2>&1 | tee "$log" || failed=yes
if [ -n "$failed" ] && grep -q "no screen's name holds" "$log"; then
  echo "phone-pictures: no screen's name holds '$only'" >&2
  exit 1
fi

shopt -s nullglob
pictures=("$out"/*.png)
if [ ${#pictures[@]} -eq 0 ]; then
  if [ -n "$failed" ]; then
    echo "phone-pictures: the drawing failed (a test build older than this script has nothing to run: build again)" >&2
  else
    echo "phone-pictures: no picture was drawn" >&2
  fi
  exit 1
fi

{
  cat <<'HTML'
<!doctype html>
<meta charset="utf-8">
<title>Phone screens</title>
<style>
body { font-family: system-ui, sans-serif; margin: 16px; background: #777; color: #fff; }
section { display: flex; flex-wrap: wrap; gap: 12px; align-items: flex-start; margin-bottom: 32px; }
h2 { width: 100%; margin: 0; font-size: 16px; }
figure { margin: 0; max-width: 100%; }
img { display: block; max-width: 100%; height: auto; }
figcaption { font-size: 12px; }
</style>
HTML
  for name in $(printf '%s\n' "${pictures[@]##*/}" | sed 's/__[a-z-]*\.png$//' | LC_ALL=C sort -u); do
    printf '<section>\n<h2>%s</h2>\n' "$name"
    for kind in closed-light closed-dark open-light open-dark; do
      file="${name}__$kind.png"
      [ -f "$out/$file" ] || continue
      printf '<figure><a href="%s"><img loading="lazy" src="%s" alt="%s %s"></a><figcaption>%s</figcaption></figure>\n' "$file" "$file" "$name" "$kind" "$kind"
    done
    echo '</section>'
  done
} > "$out/index.html"

echo "phone-pictures: ${#pictures[@]} pictures, $(du -sk "$out" | awk '{ printf "%.1f", $1 / 1024 }') MB: $out/index.html"
if [ -n "$failed" ]; then
  echo "phone-pictures: some pictures were not drawn; the failure above names them. The page holds the rest." >&2
  exit 1
fi
