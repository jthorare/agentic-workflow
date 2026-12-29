#!/usr/bin/env bash
set -euo pipefail
# HOOK-FAILOPEN: record why this hook is failing open (config/lib/failopen.sh,
# installed at <hooks>/lib/failopen.sh). Logging only: it runs in a subshell
# with its output discarded, so it can never change this hook's exit code,
# stdout or stderr, whatever set -e/-u or the environment do to it.
failopen() {
  (
    set +eu
    d="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)" || exit 0
    for f in "$d/lib/failopen.sh" "$d/../lib/failopen.sh"; do
      if [ -f "$f" ]; then . "$f" && aw_failopen block-push-main "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
# No EXIT trap: on bash 3.2 a trap turns a set -u abort under set -e into exit 0
# and defers SIGTERM. A crash keeps its exit code and is not counted under
# Claude Code (see "Fail-open logging" in .agents/rules/hooks.md); under
# Codex/Cursor the adapter counts it.

# PreToolUse hook: Block git push to main/master
# Exit 2 = deny, Exit 0 = allow.

INPUT=$(cat)
COMMAND=$(printf '%s\n' "$INPUT" | jq -r '.tool_input.command // empty' 2>/dev/null) || true
# No command to check: log why when the payload itself was unreadable.
if [ -z "$COMMAND" ]; then
  failopen input "$INPUT" '.tool_name == "Bash"'
  exit 0
fi

# Judge only the push command itself (#3621, #3679). Text that merely mentions a push (a heredoc body, a quoted commit
# message, an echo) must not match, and a real push must not slip through because of how it is written. Steps:
#   1. Drop heredoc bodies. Take the quote characters off quoted text but keep the text, and turn `;`, `&`, `|`, `(`, `)`
#      and newlines inside quotes into spaces, so quoted text can't split a command and a quoted target ("main") stays.
#   2. Split at `;`, `&&`, `||`, `|`, `&`, `(` and `)` into simple commands.
#   3. Per command, skip what can come before `git`: `then do else elif if while until ! { }`, VAR=x words, and the wrappers
#      env, nohup, time, command, sudo, exec, builtin (with their `-options`) and timeout (with its options and duration).
#      Also (#5129) eval, stdbuf, ionice, setsid, nice (-n N), xargs, and a shell started with -c (bash, sh, zsh, dash, ksh), whose
#      quoted text is read as plain words; a path to git (`/usr/bin/git`) is git; redirects and their targets are dropped; an
#      `&&`, `||` or `|` at a line end carries to the next line; outside quotes a backslash goes and the next character stays.
#   4. Keep the commands that now start with `git push`, with git's own options between the two words skipped
#      (`-C <dir>`, `-c <k=v>`, `--git-dir <dir>`, `--no-pager`, ...), so `git -C <dir> push origin main` is judged too.
# Each kept push carries the directory it runs in (#4873), because a bare push lands on that repo's branch, and the hook's
# own directory is the session's checkout, not a worktree the command names:
#   `-C <dir>` of the push itself; else the last `cd <dir>` (or `pushd <dir>`) before it in the same command (a cd inside
#   `( ... )` ends at the `)`); else the payload's `.cwd`; else the hook's own directory.
# A relative directory is read against the next one in that order. `git --git-dir <dir>` (or `--git-dir=<dir>`) wins
# over all of them: the branch is the one that git dir has checked out (#5016).
# How a `cd` is read (#5016): its flags (`-L`, `-P`, `-e`, `-@`, `--`) are skipped, a bare `cd` goes to $HOME, and `cd ''`
# does not move. The dir stack is modelled where bash is exact: `pushd <dir>` and `popd`, `pushd -n <dir>`, a bare
# `pushd` (it swaps the top two, and fails on an empty stack), `dirs -c`, and a `popd` on an empty stack (it fails, the
# shell stays). A subshell gets the stack back at its `)`.
# When the hook loses the dir (`cd -`, `popd -N`, `pushd +N` or `-N`, a variable, a popd after `popd -n` or `popd +N`),
# it fails closed: the push is judged in every dir the command named and in the payload cwd, and it is blocked if any
# of them is on main or master (review of #5084). A rare false block is the price. A relative cd on a lost dir moves
# every candidate; only an absolute cd places the dir again. A cd is trusted only when it surely runs in this shell on
# a dir that exists: a cd to a missing dir and a cd after `||` lose the dir, a cd after `&&` holds only while `&&`
# chains it to the push, and a cd in a pipe or in the background is ignored (it runs in a subshell).
# `~`, `$HOME` and `${HOME}` are expanded, alone or with a path behind them. No other variable is:
#   - `cd $VAR`, `cd $(...)` or `pushd $VAR`: the target is unknown, so the dir is lost (see above). With no other dir
#     named, the push is judged by the payload cwd, then the hook dir: a session on main stays blocked, a session in a
#     feature worktree stays allowed. `--git-dir $VAR` is forgotten the same way.
#   - `git -C $VAR push`: the literal text is not a directory, so there is no branch and the bare push is allowed. The
#     hook fails open here, as it does for any directory that does not exist or is not a git repo.
# A deny prints its reason on stderr: Claude Code shows only stderr on exit 2 (the adapters join stdout and stderr).
# flatten <second>: the command as step 1 reads it. With second 0 every `<<word` starts a heredoc, and the end word is
# letters, digits and `_`. With second 1 a `<<` inside `$(( ))` or `(( ))` is a shift (a `$( )` or backticks inside them
# hold commands again), and the end word runs to a space, a quote or an operator: `END-X` is one word. The scan can be
# wrong about what `((` opens, so both readings are judged below: the second one can only add a block.
flatten() {
  printf '%s\n' "$COMMAND" | LC_ALL=C awk -v second="$1" '
# Byte by byte (C locale): the macOS awk stops on half a UTF-8 character. Only ASCII is looked for.
# An empty quoted word (a pair of quotes with nothing between) becomes the byte 0x1d, so `cd` with it is not a bare cd (review of #5084).
# The text is printed as it is read: olen is its length so far and last its last character. substr in a loop and
# out = out c each cost the length of the line, so their total grew with its square.
function emit(x) { printf "%s", x; olen += length(x); last = substr(x, length(x), 1) }
function closeq(nx) {
  if (olen == qlen && (qprev == "" || qprev ~ /[ \t]/) && (nx == "" || nx ~ /[ \t;&|)]/)) emit(EMPTY)
}
# frames: one letter for each open parenthesis or backtick, the innermost last. a is arithmetic, c and b are commands.
function top() { return substr(frames, length(frames), 1) }
function pop() { frames = substr(frames, 1, length(frames) - 1) }
BEGIN { sq = sprintf("%c", 39); dquote = sprintf("%c", 34); EMPTY = sprintf("%c", 29); st = "n"; hd = ""; hdtab = 0; olen = 0; last = ""; frames = "" }
{
  if (st == "h") {
    t = $0
    if (hdtab) sub(/^\t+/, "", t)
    if (t == hd) st = "n"
    next
  }
  n = split($0, ch, ""); i = 1; from = 0; len = 0; cont = 0
  while (i <= n) {
    c = ch[i]
    if (st == "s") {
      if (c == sq) { st = "n"; closeq(ch[i + 1]) }
      else if (c ~ /[;&|()]/) emit(" ")
      else emit(c)
      i++; continue
    }
    if (st == "d") {
      if (c == "\\" && i == n) { cont = 1; i++; continue }
      if (c == "\\") { emit(ch[i + 1]); i += 2; continue }
      if (c == dquote) { st = "n"; closeq(ch[i + 1]) }
      else if (c ~ /[;&|()]/) emit(" ")
      else emit(c)
      i++; continue
    }
    # An unquoted # at the start of a word starts a comment: the rest of the line is dropped, so its quotes and a
    # backslash at its end mean nothing (round 6 of #5084). A # inside a word (`a#b`) is text.
    if (c == "#" && (last == "" || last ~ /[ \t;&|()]/)) break
    # A backslash at the end of a line joins the next one (review of #5084: `cd <main> \` then `&& git push`).
    if (c == "\\" && i == n) { cont = 1; i++; continue }
    # Outside quotes bash drops a backslash and keeps the next character (`ma\in` is `main`). A backslash before a
    # character that means something to this scan (a separator, a quote, #, a redirect, a space) stays with it.
    if (c == "\\") {
      nxt = ch[i + 1]
      if (nxt ~ /[;&|()#<> \t\\"]/ || nxt == sq) emit(c nxt); else emit(nxt)
      i += 2; continue
    }
    if (c == sq || c == dquote) { st = (c == sq) ? "s" : "d"; qlen = olen; qprev = last; i++; continue }
    if (second) {
      # `((` opens arithmetic, except after `<` or `>` (a process substitution of a subshell).
      if (c == "(" && ch[i + 1] == "(" && last !~ /^[<>]$/) { frames = frames "aa"; emit("(("); i += 2; continue }
      if (c == "(") frames = frames ((top() == "a" && last != "$") ? "a" : "c")
      else if (c == ")") pop()
      else if (c == "`") { if (top() == "b") pop(); else if (top() == "a") frames = frames "b" }
      if (c == "<" && ch[i + 1] == "<" && top() == "a") { emit("<<"); i += 2; continue }
    }
    if (c == "<" && ch[i + 1] == "<") {
      # <<< is a here-string: take all three, or its last two read as a heredoc.
      if (ch[i + 2] == "<") { emit("<<<"); i += 3; continue }
      j = i + 2
      tab = (ch[j] == "-")
      if (tab) j++
      while (ch[j] == " " || ch[j] == "\t") j++
      if (ch[j] == sq || ch[j] == dquote || ch[j] == "\\") j++
      if (ch[j] ~ /^[A-Za-z_]$/) {
        from = j
        if (second) while (j <= n && ch[j] !~ /[ \t;&|()<>\047"\\`]/) j++
        else while (ch[j] ~ /^[A-Za-z0-9_]$/) j++
        len = j - from
        hdtab = tab
      }
      emit("<<"); i += 2; continue
    }
    emit(c); i++
  }
  # A logical line goes on after a backslash at its end, and inside quotes (a newline there is a space).
  if (cont && len == 0) next
  if (st == "s" || st == "d") { emit(" "); next }
  printf "\n"; olen = 0; last = ""
  if (len > 0) { hd = substr($0, from, len); st = "h" }
}
END { if (olen > 0) printf "\n" }'
}
FLAT=$(flatten 0)
# The same pass judges the refspecs of each push (#5129). An option that takes its value as the next word is skipped with
# it. The first word left is the remote; the others are refspecs, `[+]<src>[:<dst>]`, and the destination is the part after
# `:` (or the whole word). A destination of main or master blocks at once. A push with no refspec, or a destination of HEAD
# or `@`, lands on the branch of the dir it runs in, so it goes to the branch check below. A lone word `main` blocks too (a
# remote of that name is rare, and `git push main` used to be blocked).
# Blocks: git push origin main, git push -u origin master, git push origin HEAD:main, git push origin main:main
# Allows: git push origin main:feature (pushing main TO a non-main refspec)
# `git push --tags` with no refspec pushes tags only, so it is allowed on main (#5171).
# It prints, in the order of the command, `M` for a push that names main and `B <dir> <gitdir>` for a branch check, with
# the byte 0x1c between the fields (a tab would fold two empty fields into one). Each dir is printed once: the check below
# runs git once per dir, however many pushes the command holds.
BASE=$(printf '%s\n' "$INPUT" | jq -r '.cwd // empty' 2>/dev/null) || true
if [ -z "$BASE" ] || [ ! -d "$BASE" ]; then BASE="$PWD"; fi
# checks <flat>: what to check for one reading of the command.
checks() {
  printf '%s\n' "$1" | AW_PUSH_BASE="$BASE" LC_ALL=C awk '
function join(base, d) { if (base == "" || d ~ /^[\/~$]/) return d; return base "/" d }
# A path the hook cannot expand: a variable other than $HOME, $(...), a backtick.
function unknown(d) { return (d ~ /[$`]/ && d !~ /^\$(HOME|\{HOME\})(\/[^$`]*)?$/) }
function absolute(d) { return (d ~ /^[\/~]/ || d ~ /^\$(HOME|\{HOME\})(\/|$)/) }
# resolve: the real path of a dir as the hook writes it; "" is the payload cwd.
function resolve(d) {
  if (d == "" || d == ".") return base
  if (d == "~" || d == "$HOME" || d == "${HOME}") return home
  if (substr(d, 1, 2) == "~/") return home substr(d, 2)
  if (substr(d, 1, 6) == "$HOME/") return home substr(d, 6)
  if (substr(d, 1, 8) == "${HOME}/") return home substr(d, 8)
  if (substr(d, 1, 1) == "/") return d
  return base "/" d
}
function shq(x,   parts, m, o, j) { m = split(x, parts, sq); o = parts[1]; for (j = 2; j <= m; j++) o = o sq "\\" sq sq parts[j]; return sq o sq }
function exists(d,   x) { x = resolve(d); if (!(x in seen_dir)) seen_dir[x] = (system("test -d " shq(x)) == 0); return seen_dir[x] }
# lose: the hook no longer knows the dir. The candidates are the payload cwd (written "."), every dir named so far and
# the current one; a push is then blocked if any of them is on main or master (review of #5084).
function lose() {
  if (!pl) cands = LSEP "." named
  if (cdir != "") cands = cands LSEP cdir
  pl = 1
}
# A relative move on a lost dir moves every candidate.
function movecands(t,   C, m, j, o) {
  m = split(substr(cands, 2), C, LSEP); o = ""
  for (j = 1; j <= m; j++) o = o LSEP join(C[j] == "." ? "" : C[j], t)
  return o
}
# moveto: a cd or pushd to a target the hook can read. A missing dir fails and the shell stays, but the dir may be made
# at run time: lose it. A relative move on a lost dir is not checked: it moves every candidate. Nor is a cd that only
# `&&` chains to the next command: a missing dir stops the chain, so the push runs only once the dir exists.
function moveto(t) {
  if (chained && (!pl || t == "" || absolute(t)) && !exists(t == "" ? "~" : join(cdir, t))) chainmiss = 1
  if (!chained && (!pl || t == "" || absolute(t)) && !exists(t == "" ? "~" : join(cdir, t))) { named = named LSEP join(cdir, t); lose(); return 0 }
  if (t == "") { cdir = "~"; pl = 0; cands = ""; return 1 }
  if (pl && !absolute(t)) cands = movecands(t)
  cdir = join(cdir, t); named = named LSEP cdir
  if (absolute(t)) { pl = 0; cands = "" }
  return 1
}
# dirop: one cd, pushd, popd or dirs that surely runs in this shell.
function dirop(q,   A, nw, verb, i, t, tmp, tl, nl) {
  if (q ~ /^dirs([ \t]|$)/) { if (q ~ /[ \t]-[a-z]*c/) { nd = 0; sl = 0 } return }
  nw = split(q, A, /[ \t]+/); verb = A[1]; i = 2
  # popd: back to the dir under the top of the stack. On an empty stack it fails and the shell stays. `popd -n` and
  # `popd +N` drop an entry without moving: the stack is lost. Any other popd form loses the dir too.
  if (verb == "popd") {
    if (nw == 1 || (nw == 2 && A[2] == "+0")) {
      if (nd > 0) { cdir = dstack[nd]; tl = dlost[nd]; nd--; if (tl) lose(); else { pl = 0; cands = "" } }
      else if (sl) lose()
    } else if (nw == 2 && (A[2] == "-n" || A[2] ~ /^\+[0-9]+$/)) { nd = 0; sl = 1 }
    else { nd = 0; sl = 1; lose() }
    return
  }
  if (verb == "pushd") {
    # A bare pushd swaps the top two (and fails on an empty stack). `pushd -n <dir>` adds <dir> under the top.
    if (nw == 1) {
      if (nd > 0) { tmp = cdir; tl = pl; nl = dlost[nd]; cdir = dstack[nd]; dstack[nd] = tmp; dlost[nd] = tl; if (nl) lose(); else { pl = 0; cands = "" } }
      else if (sl) lose()
      return
    }
    if (nw == 3 && A[2] == "-n") {
      t = A[3]; nd++
      if (unknown(t) || t == EMPTY) { dstack[nd] = ""; dlost[nd] = 1 }
      else { dstack[nd] = join(cdir, t); dlost[nd] = pl && !absolute(t); named = named LSEP dstack[nd] }
      return
    }
    # pushd +N and -N rotate the stack: the hook loses both.
    if (A[2] ~ /^[+-]/ && A[2] != "--") { nd = 0; sl = 1; lose(); return }
  }
  if (verb == "cd") while (i <= nw && A[i] ~ /^-[LPe@]+$/) i++
  if (i <= nw && A[i] == "--") i++
  if (nw - i >= 1) return
  t = (i <= nw) ? A[i] : ""
  if (t == EMPTY) return
  # `cd -` and a target the hook cannot expand lose the dir (review of #4873: `cd "$X" && git push`).
  if (t == "-" || unknown(t)) { if (verb == "pushd") { nd++; dstack[nd] = cdir; dlost[nd] = pl } lose(); cdir = ""; return }
  if (verb == "pushd") { tmp = cdir; tl = pl }
  if (moveto(t) && verb == "pushd") { nd++; dstack[nd] = tmp; dlost[nd] = tl }
}
# judge: the refspecs of one push. Sets pmain (a refspec names main or master) and phead (the push lands on the branch of the dir).
function judge(rest,   W, n, k, w, d, name, pos, skip, tags, odd, eoo) {
  pmain = 0; phead = 0; pos = 0; skip = 0; tags = 0; odd = 0; eoo = 0
  n = split(rest, W, /[ \t]+/)
  for (k = 1; k <= n; k++) {
    w = W[k]
    if (w == "") continue
    if (skip) { skip = 0; continue }
    # `--` ends the options: every word after it is a positional, the remote first and then refspecs, even one that
    # starts with `-` (`git push origin -- -x:main` pushes the ref `-x`).
    if (!eoo && w == "--") { eoo = 1; continue }
    if (!eoo) {
      # A dash word other than these leaves `--tags` no tags-only allow (git takes any unambiguous prefix of an option,
      # so `--no-ta` is `--no-tags`). `--follow-tags` also pushes the branch, so it is not listed (#5171, #5183).
      # Only whole words are listed: a bundle of listed short flags (`--tags -q4`, `--tags -46`) is a dash word "other
      # than these" too, so it loses the allow and the push is blocked on main. That fails closed (#5220).
      if (w == "--tags") { tags = 1; continue }
      if (w ~ /^(-q|--quiet|-v|--verbose|--porcelain|--dry-run|-n)$/) continue
      # Flags with no value that change nothing but how tags are sent (#5192). `--force-with-lease=<ref>` has a value.
      if (w ~ /^--(no-verify|verify|atomic|no-atomic|force-with-lease|no-force-with-lease)$/) continue
      if (w ~ /^(--force-if-includes|--thin|--no-thin|--progress|--no-progress|--ipv4|--ipv6|-4|-6)$/) continue
      if (w ~ /^--.*=/) { odd = 1; continue }
      if (w ~ /^-/) odd = 1
      # A run of short flags that take no value, then `o` (`-qo`): the `o` takes the next word as its push-option value. An
      # attached value (`-ofoo`) takes no next word.
      if (w ~ /^-[vqnfdu46]*o$/) { skip = 1; continue }
      if (w ~ /^--/) {
        name = substr(w, 3)
        # `--repo <remote>`: its value is skipped and never read as the remote. the first positional word of git is the remote
        # and overrides --repo, so `git push --repo=fork origin` on main pushes main to origin (review of #5182). The
        # long options that take a value as the next word are matched by any prefix of two or more characters.
        # `--e` is `--exec`, the only long option that starts with e, so one letter is enough for it.
        if (prefix(name, "exec") || (length(name) >= 2 && (prefix(name, "repo") || prefix(name, "push-option") || prefix(name, "receive-pack") || prefix(name, "recurse-submodules")))) skip = 1
        # --all, --branches and --mirror push every branch, main included, from any dir: block (#5183).
        if ((length(name) >= 2 && prefix(name, "all")) || prefix(name, "branches") || prefix(name, "mirror")) pmain = 1
        continue
      }
      if (w ~ /^-/) continue
    }
    pos++
    sub(/^\+/, "", w)
    # The matching refspec `:` (or `+:`) pushes every branch that has a same-named remote branch, main included.
    if (w == ":") { pmain = 1; continue }
    if (pos == 1) { if (w == "main" || w == "master") pmain = 1; continue }
    d = w; sub(/^[^:]*:/, "", d)
    # git reads `heads/main` and `refs/heads/main` as the same ref.
    sub(/^refs\//, "", d)
    # A glob can match main: block it, except under tags/.
    if (d ~ /^tags\//) continue
    if (index(d, "*") > 0) pmain = 1
    sub(/^heads\//, "", d)
    if (d == "main" || d == "master") pmain = 1
    else if (d == "HEAD" || d == "@" || d == "") phead = 1
  }
  if (pos <= 1 && (!tags || odd)) phead = 1
}
function prefix(x, full) { return x != "" && index(full, x) == 1 }
function check(d, g,   key) { key = d SEP g; if (key in asked) return; asked[key] = 1; print "B" SEP key }
# pl: the hook does not know the current dir. sl: it does not know the stack. named: every dir the command named so far.
# condpend: a dir op ran after `&&`; it holds while only `&&` follows, and a later `;` or `||` loses the dir.
BEGIN {
  cdir = ""; depth = 0; nd = 0; pl = 0; sl = 0; named = ""; cands = ""; condpend = 0; carry = ";"
  SEP = "\034"; LSEP = "\036"; EMPTY = "\035"; OP = "\037"; sq = sprintf("%c", 39)
  base = ENVIRON["AW_PUSH_BASE"]; home = ENVIRON["HOME"]
}
{
  if (condpend && carry != "A") { lose(); condpend = 0 }
  lastsep = carry; carry = ";"
  s = $0
  gsub(/[0-9]*>&[0-9-]*/, " ", s)
  gsub(/&>/, ">", s)
  gsub(/\(/, "\n(\n", s)
  gsub(/\)/, "\n)\n", s)
  # Each separator becomes its own piece, the byte 0x1f and the separator, so a dir op knows what is around it.
  gsub(/&&/, "\n" OP "A\n", s); gsub(/\|\|/, "\n" OP "O\n", s); gsub(/;/, "\n" OP ";\n", s)
  gsub(/\|/, "\n" OP "|\n", s); gsub(/&/, "\n" OP "&\n", s)
  n = split(s, P, "\n")
  # A line that ends in `&&`, `||` or `|` carries it to the next line (#5129).
  for (k = n; k >= 1 && P[k] ~ /^[ \t]*$/; k--) ;
  if (k >= 1 && substr(P[k], 1, 1) == OP && substr(P[k], 2, 1) ~ /[AO|]/) carry = substr(P[k], 2, 1)
  for (k = 1; k <= n; k++) {
    p = P[k]; wrap = 0
    if (substr(p, 1, 1) == OP) {
      lastsep = substr(p, 2, 1)
      if ((lastsep == ";" || lastsep == "O") && condpend) { lose(); condpend = 0 }
      continue
    }
    # A subshell ends with its `)`: the dir, the whole stack and both lost flags come back (review of #5084).
    if (p == "(") {
      depth++; stack[depth] = cdir; ndstack[depth] = nd; plstack[depth] = pl; slstack[depth] = sl
      cstack[depth] = cands; cpstack[depth] = condpend
      for (j = 1; j <= nd; j++) { dsave[depth, j] = dstack[j]; lsave[depth, j] = dlost[j] }
      continue
    }
    if (p == ")") {
      if (depth > 0) {
        cdir = stack[depth]; nd = ndstack[depth]; pl = plstack[depth]; sl = slstack[depth]
        cands = cstack[depth]; condpend = cpstack[depth]
        for (j = 1; j <= nd; j++) { dstack[j] = dsave[depth, j]; dlost[j] = lsave[depth, j] }
        depth--
      }
      continue
    }
    for (;;) {
      sub(/^[ \t]+/, "", p)
      if (!match(p, /^[^ \t]+/)) break
      w = substr(p, 1, RLENGTH); r = substr(p, RLENGTH + 1)
      if (w ~ /^(then|do|else|elif|if|while|until|!|\{|\})$/) { p = r; wrap = 0; continue }
      if (w ~ /^(env|nohup|time|command|sudo|exec|builtin|eval|stdbuf|ionice|setsid|chrt|taskset)$/) { p = r; wrap = 1; continue }
      # A shell started with -c, and nice and xargs (#5129): the words after their options run as the command. The text
      # after `bash -c` was flattened with its quotes off, so it reads as plain words.
      bw = w; sub(/^.*\//, "", bw)
      if (bw ~ /^(bash|sh|zsh|dash|ksh)$/) { p = r; wrap = 1; continue }
      if (w == "nice") { p = r; wrap = 3; continue }
      if (w == "xargs") { p = r; wrap = 4; continue }
      if (w == "timeout") { p = r; wrap = 2; continue }
      if ((wrap == 1 && w ~ /^-[ugU]$/) || (wrap == 2 && w ~ /^-[sk]$/) || (wrap == 3 && w == "-n") || (wrap == 4 && w ~ /^-[IiLnPsEd]$/)) { p = r; sub(/^[ \t]+[^ \t]+/, "", p); continue }
      if (wrap > 0 && w ~ /^-/) { p = r; continue }
      if (wrap == 2 && w ~ /^[0-9.]+[smhd]?$/) { p = r; wrap = 0; continue }
      if (w ~ /^[A-Za-z_][A-Za-z0-9_]*=/) { p = r; continue }
      break
    }
    q = p
    gsub(/[ \t]+[0-9]*>+[ \t]*[^ \t]+/, "", q)
    if (q ~ /^(cd|pushd|popd|dirs)([ \t]|$)/) {
      sub(/[ \t]+$/, "", q)
      # A dir op in a pipe or in the background runs in a subshell: the shell never moves (review of #5084).
      nx = (k < n && substr(P[k + 1], 1, 1) == OP) ? substr(P[k + 1], 2, 1) : ""
      if (lastsep == "|" || nx == "|" || nx == "&") continue
      # A chained cd to a missing dir holds only while `&&` chains it: a later `;` loses the dir (review of #5084).
      chained = (nx == "A"); chainmiss = 0; dirop(q); if (chainmiss) condpend = 1
      # After `||` it may not run at all; after `&&` it ran if the commands chained to it by `&&` run.
      if (lastsep == "O") lose()
      else if (lastsep == "A") condpend = 1
      continue
    }
    # A path to git (`/usr/bin/git`) is git (#5129). Redirects and their target words are not arguments.
    sub(/^[^ \t]*\/git[ \t]/, "git ", p)
    if (p !~ /^git[ \t]/) continue
    gsub(/[ \t]*[0-9]*>+[ \t]*[^ \t]+/, "", p)
    r = substr(p, 4); dir = cdir; gd = ""; lost = pl; pc = cands
    for (;;) {
      sub(/^[ \t]+/, "", r)
      if (!match(r, /^[^ \t]+/)) break
      w = substr(r, 1, RLENGTH)
      if (w !~ /^-/) break
      r = substr(r, RLENGTH + 1)
      if (w == "-C" || w == "-c" || w ~ /^--(git-dir|work-tree|namespace|config-env|super-prefix|attr-source)$/) {
        sub(/^[ \t]+/, "", r); a = ""
        if (match(r, /^[^ \t]+/)) { a = substr(r, 1, RLENGTH); r = substr(r, RLENGTH + 1) }
        if (w == "-C") { if (lost && !absolute(a)) { save = cands; cands = pc; pc = movecands(a); cands = save } dir = join(dir, a); if (absolute(a)) lost = 0 }
        if (w == "--git-dir") gd = unknown(a) ? "" : a
      } else if (w ~ /^--git-dir=/) {
        a = substr(w, 11); gd = unknown(a) ? "" : a
      }
    }
    if (r !~ /^push([ \t]|$)/) continue
    gsub(/\t/, " ", r); gsub(EMPTY, "", r)
    judge(substr(r, 5))
    if (pmain) { print "M"; continue }
    if (!phead) continue
    check(dir, gd)
    # The hook lost the dir (`cd -`, `popd -1`, `pushd +1`, a variable): judge the push in every dir the command
    # named and in the payload cwd too, and block if any is on main or master (review of #5084).
    if (lost && gd == "") { m = split(substr(pc, 2), C, LSEP); for (j = 1; j <= m; j++) check(C[j], "") }
  }
}'
}
# The branch check: a push with no refspec, or one to HEAD, lands on the current branch (git push, git push origin,
# git push --tags, git push -u origin HEAD; each as its own command, so `git push && echo done` counts).
# The branch is the one of the directory the push runs in (see the order above), never just the hook's own.
# resolve_dir <dir> <base>: sets RESOLVED. Empty is <base>; `~`, `$HOME` and `${HOME}` are expanded, alone or with a path;
# a relative directory is read against <base>.
resolve_dir() {
  # shellcheck disable=SC2088,SC2016  # the patterns match the literal text `~/` and `$HOME/` of the command
  case "$1" in
    "") RESOLVED="$2" ;;
    "~" | '$HOME' | '${HOME}') RESOLVED="${HOME:-}" ;;
    "~/"*) RESOLVED="${HOME:-}/${1#\~/}" ;;
    '$HOME'/*) RESOLVED="${HOME:-}/${1#\$HOME/}" ;;
    '${HOME}'/*) RESOLVED="${HOME:-}/${1#\$\{HOME\}/}" ;;
    /*) RESOLVED="$1" ;;
    *) RESOLVED="$2/$1" ;;
  esac
}
# branch_of <dir> <gitdir>: sets CURRENT_BRANCH, "" in a non-git or unreadable directory.
branch_of() {
  if [ -n "$2" ]; then
    # git reads a relative --git-dir against the directory the command runs in.
    resolve_dir "$2" "$1"
    CURRENT_BRANCH=$(git --git-dir "$RESOLVED" branch --show-current 2>/dev/null || echo "")
  else
    CURRENT_BRANCH=$(git -C "$1" branch --show-current 2>/dev/null || echo "")
  fi
}
# judge_checks <checks>: exits 2 on the first check that blocks, else returns.
judge_checks() {
  [ -n "$1" ] || return 0
  while IFS=$'\034' read -r kind dir gitdir; do
    if [ "$kind" = M ]; then
      echo "BLOCKED: Pushing directly to main/master is not allowed." >&2
      echo "Suggestion: Create a feature branch and open a pull request instead." >&2
      exit 2
    fi
    resolve_dir "$dir" "$BASE"; dir="$RESOLVED"
    # Note: "" in a non-git or unreadable directory: the branch check silently passes (known limitation)
    branch_of "$dir" "$gitdir"
    if [ "$CURRENT_BRANCH" = "main" ] || [ "$CURRENT_BRANCH" = "master" ]; then
      echo "BLOCKED: You are on '$CURRENT_BRANCH'. Pushing directly to main/master is not allowed." >&2
      echo "Suggestion: Create a feature branch and open a pull request instead." >&2
      exit 2
    fi
  done <<<"$1"
}
CHECKS=$(checks "$FLAT")
judge_checks "$CHECKS"
# The second reading, only when there is a `<<` and it reads something else. It runs after the first one is judged, so
# its time never costs a block of the first.
case "$COMMAND" in
  *'<<'*)
    SECOND=$(flatten 1) || SECOND=""
    if [ -n "$SECOND" ] && [ "$SECOND" != "$FLAT" ]; then
      MORE=$(checks "$SECOND") || MORE=""
      judge_checks "$MORE"
    fi
    ;;
esac

exit 0
