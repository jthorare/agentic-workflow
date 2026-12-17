#!/usr/bin/env bash
# Checks that the toolkit checkout holds the scripts a skill is about to run (issue #4993).
# A SKILL.md can be newer than the checkout the toolkit link points to: its scripts are then missing, and each
# `bash "$S/scripts/<x>"` call fails one at a time, or an old script with the same name runs.
#
#   require-scripts.sh <skill-dir> <relpath>...     each <relpath> is a file under <skill-dir>
#
# It checks only that each file exists: an old script with the same name is not caught.
#
# Prints nothing when every file exists. Otherwise prints one `require-scripts: missing <path>` line per missing
# file, then one line that names the toolkit checkout and the fix, all on stderr.
# The toolkit named is ${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}.
# Exit: 0 every file exists, 2 usage, 3 a file is missing. Bash 3.2 safe; runs no other program.
set -u

if [ "$#" -lt 2 ] || [ -z "$1" ]; then
  echo "usage: require-scripts.sh <skill-dir> <relpath>..." >&2
  exit 2
fi

dir="${1%/}"
shift
missing=0
for rel in "$@"; do
  if [ ! -f "$dir/$rel" ]; then
    echo "require-scripts: missing $dir/$rel" >&2
    missing=$((missing + 1))
  fi
done
[ "$missing" -eq 0 ] && exit 0

toolkit="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}"
echo "the toolkit at $toolkit is older than this skill: update that checkout (git -C $toolkit pull) or set AW_TOOLKIT" >&2
exit 3
