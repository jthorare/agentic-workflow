#!/usr/bin/env bash
# A commit that changes no source must compile nothing again (#6399): the .NET SDK writes the commit id into every assembly, so each commit
# and merge recompiled the whole solution. Builds one small project and what it uses in a shared clone of HEAD, commits nothing, builds again.
# Exit 0 nothing was compiled again, 1 something was (each project is named), 2 the check could not run.
set -u
root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd) || exit 2
project=src/Aw.Kernel.Data/Aw.Kernel.Data.csproj
tmp=$(mktemp -d "${TMPDIR:-/tmp}/aw-commit-recompile.XXXXXX") || exit 2
trap 'rm -rf "$tmp"' EXIT
git clone -q --shared "$root" "$tmp/tree" || exit 2

build() {
  (cd "$tmp/tree" && dotnet build "$project" -warnaserror -nologo -v quiet -p:UseSharedCompilation=false -nodeReuse:false) > "$tmp/build.log" 2>&1 ||
    { tail -20 "$tmp/build.log" >&2; exit 2; }
}

# the projects whose compiled assembly is newer than the marker
compiled() { find "$tmp/tree/artifacts/obj" -path '*/debug/*' -name 'Aw.*.dll' ! -path '*/ref/*' ! -path '*/refint/*' -newer "$1" -exec basename {} .dll \; | sort -u; }

touch "$tmp/start"
build
total=$(compiled "$tmp/start" | grep -c .)
[ "$total" -ge 2 ] || { echo "check-commit-recompile: the first build compiled $total projects, so it proves nothing" >&2; exit 2; }
touch "$tmp/between"
git -C "$tmp/tree" -c user.name=check -c user.email=check@localhost -c commit.gpgsign=false commit -q --no-verify --allow-empty -m "check: nothing changed" || exit 2
build
again=$(compiled "$tmp/between")
if [ -n "$again" ]; then
  echo "check-commit-recompile: $(printf '%s\n' "$again" | grep -c .) of $total projects were compiled again after an empty commit:"
  printf '%s\n' "$again" | sed 's/^/  /'
  exit 1
fi
echo "check-commit-recompile: 0 of $total projects were compiled again after an empty commit"
