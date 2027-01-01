#!/usr/bin/env bash
# scripts/check-doc-budgets.sh — enforce doc size budgets, legacy doc byte ratchets, shard links,
# dotenv catalog caps, and (with --base) block newly added docs/csharp/sindri.md stub references.
#
# Usage: scripts/check-doc-budgets.sh [--root DIR] [--base <ref>]
# Exit codes:
#   0  all checks pass
#   1  one or more violations (each printed as `FAIL: <path> measured: ..., limit: ..., fix: ...`)
#   2  usage error, missing --root directory, or invalid --base commit ref
#
# Bash 3.2 compatible (macOS /bin/bash): set -euo pipefail, no associative arrays, NO_COLOR-safe plain text.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
base_ref=""

usage() {
  echo "ERR: usage: $0 [--root DIR] [--base <ref>]" >&2
  exit 2
}

while [ $# -gt 0 ]; do
  case "$1" in
    --root)
      [ $# -ge 2 ] && [ -n "$2" ] || usage
      root="$2"
      shift 2
      ;;
    --base)
      [ $# -ge 2 ] && [ -n "$2" ] || usage
      base_ref="$2"
      shift 2
      ;;
    -h|--help)
      usage
      ;;
    *)
      usage
      ;;
  esac
done

if [ ! -d "$root" ]; then
  echo "ERR: root directory not found: $root" >&2
  exit 2
fi

root="$(cd "$root" && pwd)"

if [ -n "$base_ref" ]; then
  if ! git -C "$root" rev-parse --verify --quiet "${base_ref}^{commit}" >/dev/null 2>&1; then
    echo "ERR: --base ref is not a valid commit in $root: $base_ref" >&2
    exit 2
  fi
  if ! git -C "$root" rev-parse --verify --quiet "HEAD^{commit}" >/dev/null 2>&1; then
    echo "ERR: HEAD is not a valid commit in $root" >&2
    exit 2
  fi
  if ! git -C "$root" merge-base "$base_ref" HEAD >/dev/null 2>&1; then
    echo "ERR: no merge base between $base_ref and HEAD in $root" >&2
    exit 2
  fi
fi

findings=0
fail() {
  printf 'FAIL: %s measured: %s, limit: %s, fix: %s\n' "$1" "$2" "$3" "$4"
  findings=$((findings + 1))
}

file_bytes() {
  wc -c < "$1" | tr -d ' '
}

ENV_EXAMPLE_LIMIT=6144
STUB_LIMIT=2048
DOC_CAP=40960

# Zero-growth high-water-mark byte ratchets for the 9 legacy oversized docs/csharp/*.md files.
legacy_ratchet_limit() {
  case "$1" in
    meta.md)            echo 205125 ;;
    sindri-context.md)  echo 189053 ;;
    sindri-ui.md)       echo 179895 ;;
    sindri-graph.md)    echo 118264 ;;
    judge.md)           echo 85818 ;;
    evidence.md)        echo 84091 ;;
    sindri-sandbox.md)  echo 79599 ;;
    sindri-profile.md)  echo 76171 ;;
    sindri-launcher.md) echo 47834 ;;
    *)                  echo "" ;;
  esac
}

# 1. .env.example byte cap (<= 6,144 B)
env_example="$root/.env.example"
env_bytes=0
if [ ! -f "$env_example" ]; then
  fail ".env.example" "missing" "${ENV_EXAMPLE_LIMIT} bytes" "restore .env.example (<= ${ENV_EXAMPLE_LIMIT} bytes)"
else
  env_bytes="$(file_bytes "$env_example")"
  if [ "$env_bytes" -gt "$ENV_EXAMPLE_LIMIT" ]; then
    fail ".env.example" "${env_bytes} bytes" "${ENV_EXAMPLE_LIMIT} bytes" "move internal/test vars to docs/reference/env-vars/*.env so .env.example stays <= ${ENV_EXAMPLE_LIMIT} bytes"
  fi
fi

# 2. docs/reference/env-vars/*.env byte caps (<= 40,960 B each)
env_catalog_count=0
if [ -d "$root/docs/reference/env-vars" ]; then
  env_catalogs="$(find "$root/docs/reference/env-vars" -maxdepth 1 -type f -name '*.env' -print | LC_ALL=C sort)" \
    || { echo "ERR: failed to list $root/docs/reference/env-vars" >&2; exit 2; }
  while IFS= read -r f; do
    [ -n "$f" ] || continue
    env_catalog_count=$((env_catalog_count + 1))
    b="$(file_bytes "$f")"
    rel="${f#"$root/"}"
    if [ "$b" -gt "$DOC_CAP" ]; then
      fail "$rel" "${b} bytes" "${DOC_CAP} bytes" "split ${rel} so every dotenv catalog under docs/reference/env-vars/ stays <= ${DOC_CAP} bytes"
    fi
  done <<< "$env_catalogs"
fi

# 3. docs/csharp/sindri.md index stub cap (<= 2,048 B)
stub="$root/docs/csharp/sindri.md"
stub_bytes=0
if [ ! -f "$stub" ]; then
  fail "docs/csharp/sindri.md" "missing" "${STUB_LIMIT} bytes" "restore docs/csharp/sindri.md as a <= ${STUB_LIMIT}-byte index stub linking docs/csharp/sindri/*.md"
else
  stub_bytes="$(file_bytes "$stub")"
  if [ "$stub_bytes" -gt "$STUB_LIMIT" ]; then
    fail "docs/csharp/sindri.md" "${stub_bytes} bytes" "${STUB_LIMIT} bytes" "keep docs/csharp/sindri.md as a <= ${STUB_LIMIT}-byte index stub and put content under docs/csharp/sindri/*.md"
  fi
fi

# 4. docs/csharp/sindri/*.md shards (<= 40,960 B each) + link integrity (broken & orphaned)
shard_dir="$root/docs/csharp/sindri"
shard_count=0
linked_shards=""
if [ -f "$stub" ]; then
  # Extract markdown link targets pointing under sindri/*.md (relative to docs/csharp/: sindri/foo.md or ./sindri/foo.md;
  # reject repo-relative docs/csharp/sindri/... targets since they resolve to docs/csharp/docs/csharp/sindri/...).
  linked_raw="$(awk '
    {
      s = $0
      while (match(s, /\(((\.\/)?(docs\/csharp\/)?sindri\/[^)#[:space:]]+\.md)(#[^)]*)?\)/)) {
        m = substr(s, RSTART + 1, RLENGTH - 2)
        sub(/#.*$/, "", m)
        print m
        s = substr(s, RSTART + RLENGTH)
      }
    }
  ' "$stub" | LC_ALL=C sort -u)"

  while IFS= read -r target; do
    [ -n "$target" ] || continue
    norm="$target"
    norm="${norm#./}"
    case "$norm" in
      sindri/*)
        shard_name="${norm#sindri/}"
        linked_shards="${linked_shards} ${shard_name} "
        if [ ! -f "$shard_dir/$shard_name" ]; then
          fail "docs/csharp/sindri.md" "broken shard link (${target})" "existing file in docs/csharp/sindri/" "update or remove the broken link (${target}) in docs/csharp/sindri.md"
        fi
        ;;
      *)
        fail "docs/csharp/sindri.md" "broken shard link (${target})" "relative link under sindri/" "use relative link (sindri/<name>.md) instead of (${target}) in docs/csharp/sindri.md"
        ;;
    esac
  done <<< "$linked_raw"
fi

if [ ! -d "$shard_dir" ]; then
  fail "docs/csharp/sindri" "missing directory" "sharded docs under docs/csharp/sindri/*.md" "create docs/csharp/sindri/ shards and link them from docs/csharp/sindri.md"
else
  shard_files="$(find "$shard_dir" -maxdepth 1 -type f -name '*.md' -print | LC_ALL=C sort)" \
    || { echo "ERR: failed to list $shard_dir" >&2; exit 2; }
  while IFS= read -r f; do
    [ -n "$f" ] || continue
    shard_count=$((shard_count + 1))
    b="$(file_bytes "$f")"
    name="$(basename "$f")"
    rel="docs/csharp/sindri/${name}"
    if [ "$b" -gt "$DOC_CAP" ]; then
      fail "$rel" "${b} bytes" "${DOC_CAP} bytes" "split ${rel} so every shard under docs/csharp/sindri/ stays <= ${DOC_CAP} bytes"
    fi
    if [ -f "$stub" ]; then
      case "$linked_shards" in
        *" ${name} "*) ;;
        *) fail "$rel" "orphaned shard (unlinked in docs/csharp/sindri.md)" "linked in docs/csharp/sindri.md" "add a link to sindri/${name} in docs/csharp/sindri.md" ;;
      esac
    fi
  done <<< "$shard_files"

  if [ "$shard_count" -eq 0 ]; then
    fail "docs/csharp/sindri" "0 shards" ">= 1 shard" "add domain shards under docs/csharp/sindri/*.md and link them from docs/csharp/sindri.md"
  fi
fi

# 5. docs/csharp/*.md (excluding sindri.md): 9 legacy high-water-mark ratchets + 40,960 B cap on all others
csharp_doc_count=0
if [ -d "$root/docs/csharp" ]; then
  csharp_docs="$(find "$root/docs/csharp" -maxdepth 1 -type f -name '*.md' -print | LC_ALL=C sort)" \
    || { echo "ERR: failed to list $root/docs/csharp" >&2; exit 2; }
  while IFS= read -r f; do
    [ -n "$f" ] || continue
    name="$(basename "$f")"
    [ "$name" = "sindri.md" ] && continue
    csharp_doc_count=$((csharp_doc_count + 1))
    b="$(file_bytes "$f")"
    rel="docs/csharp/${name}"
    ratchet="$(legacy_ratchet_limit "$name")"
    if [ -n "$ratchet" ]; then
      if [ "$b" -gt "$ratchet" ]; then
        fail "$rel" "${b} bytes" "${ratchet} bytes" "shard ${rel} or move new text to a <= ${DOC_CAP}-byte doc; legacy high-water mark (${ratchet} bytes) cannot grow"
      fi
    else
      if [ "$b" -gt "$DOC_CAP" ]; then
        fail "$rel" "${b} bytes" "${DOC_CAP} bytes" "split ${rel} so every non-legacy C# doc stays <= ${DOC_CAP} bytes"
      fi
    fi
  done <<< "$csharp_docs"
fi

# 6. Optional --base <ref>: block newly added docs/csharp/sindri.md stub references in git diff <base>...HEAD
if [ -n "$base_ref" ]; then
  stub_hits="$(git -C "$root" -c core.quotepath=false diff --no-color --no-ext-diff --src-prefix=a/ --dst-prefix=b/ -U0 "${base_ref}...HEAD" | awk '
    /^\+\+\+ b\// {
      file = substr($0, 7)
      skip = (file == "scripts/check-doc-budgets.sh" || file == "scripts/tests/check-doc-budgets.test.sh")
      next
    }
    /^\+\+\+ \/dev\/null/ { file = ""; skip = 1; next }
    /^@@ / {
      split($3, a, ",")
      line = substr(a[1], 2) + 0
      next
    }
    /^\+/ {
      if (!skip && file != "") {
        content = substr($0, 2)
        if (content ~ /docs\/csharp\/sindri\.md(\.([^A-Za-z0-9_]|$)|[^A-Za-z0-9_.-]|$)/) {
          printf "%s\t%d\n", file, line
        }
      }
      line++
      next
    }
  ')" || { echo "ERR: git diff failed for ${base_ref}...HEAD in $root" >&2; exit 2; }
  if [ -n "$stub_hits" ]; then
    while IFS=$'\t' read -r hit_file hit_line; do
      [ -n "$hit_file" ] || continue
      fail "${hit_file}:${hit_line}" "added reference to docs/csharp/sindri.md stub" "0 new stub refs" "link the specific shard under docs/csharp/sindri/*.md instead of docs/csharp/sindri.md"
    done <<< "$stub_hits"
  fi
fi

if [ "$findings" -gt 0 ]; then
  exit 1
fi

printf 'PASS: doc budgets ok (.env.example %s/%s B, stub %s/%s B, %s shards, %s env catalogs, %s C# docs)\n' \
  "$env_bytes" "$ENV_EXAMPLE_LIMIT" "$stub_bytes" "$STUB_LIMIT" "$shard_count" "$env_catalog_count" "$csharp_doc_count"
exit 0
