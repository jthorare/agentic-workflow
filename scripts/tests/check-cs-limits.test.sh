#!/usr/bin/env bash
# scripts/check-cs-limits.sh: each of CA1502, MA0051, AW1006 and AW1005 fails at its limit + 1 with
# file:line, name, count and limit, and passes at the limit; what the analyzers do not count stays silent; --changed reads
# the files changed since the merge base; usage exits 2. The real tree is not checked here: that would make this a CI gate.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CHECK="$ROOT/scripts/check-cs-limits.sh"
TMP="$(mktemp -d)"
trap 'rm -r "$TMP"' EXIT

ok() { echo "PASS: $1"; }
# a file, not a variable: `... | check` runs in a subshell, which would lose the count
bad() { echo "FAIL: $1"; : > "$TMP/failed"; }

R="$TMP/repo"
mkdir -p "$R/src" "$R/tests"
git -C "$R" init -q
git -C "$R" config user.email t@example.invalid
git -C "$R" config user.name t
git -C "$R" config commit.gpgsign false

CONFIG=(CodeMetricsConfig.txt .editorconfig src/Aw.Analyzers/AwDiagnostics.cs)
mkdir -p "$R/src/Aw.Analyzers"
for f in "${CONFIG[@]}"; do cp "$ROOT/$f" "$R/$f"; done

# check <path> <expected line, or empty for clean> <what>: the file is read from stdin
check() {
  local out rc
  mkdir -p "$R/$(dirname "$1")"; cat > "$R/$1"; git -C "$R" add "$1"
  out="$(bash "$CHECK" "$R" 2>&1)"; rc=$?
  if [ -z "$2" ]; then
    { [ "$rc" = 0 ] && [ -z "$out" ]; } && ok "$3" || bad "$3: rc=$rc out=$out"
  else
    { [ "$rc" = 1 ] && [ "$out" = "$1:$2" ]; } && ok "$3" || bad "$3: rc=$rc out=$out"
  fi
  git -C "$R" rm -qf "$1"
}

# rep <n> <text>: n lines of text
rep() { local i; for ((i = 0; i < $1; i++)); do printf '%s\n' "$2"; done; }
# wrap <body lines...>: a class with one method M whose body is stdin
wrap() { printf 'class C\n{\n    void M(bool a, string? s)\n    {\n'; cat; printf '    }\n}\n'; }

# CA1502: 1 + the branches
rep 10 'if (a) { }' | wrap | check src/A.cs '3: CA1502 M 11 (10)' "ten ifs are complexity 11"
rep 9 'if (a) { }' | wrap | check src/A.cs '' "nine ifs are complexity 10"
{ rep 4 'foreach (var x in s ?? "") { }'; printf 'while (a && a || a) { }\n'; } | wrap | check src/A.cs '3: CA1502 M 12 (10)' "foreach, ??, while, && and || count"
{ printf 'switch (s)\n{\n'; rep 7 'case "x": break;'; printf 'default: break;\n}\n'; rep 2 'var n = s?.Length;'; } | wrap | check src/A.cs '3: CA1502 M 11 (10)' "case, default: and ?. count"
rep 5 'var n = a ? s?[0] : default;' | wrap | check src/A.cs '3: CA1502 M 11 (10)' "?: and ?[ count"
rep 10 '_ = $"{(a ? 1 : 2),3} {s?.Length:N0}";' | wrap | check src/A.cs '3: CA1502 M 21 (10)' "a branch inside an interpolation hole counts"
{ printf 'var n = s switch\n{\n'; rep 12 '"x" => 1,'; printf '_ => 2,\n};\n'; rep 8 's ??= "";'; rep 8 'try { } catch { }'; } | wrap | check src/A.cs '' "switch expression arms and ??= do not count"
rep 12 'int? x = null; string?[] y = []; List<int?> z = new(); Foo(out string? w, b: 1); _ = s is { Length: > 0 };' | wrap | check src/A.cs '' "nullable types and named arguments are not ternaries"
rep 12 '// if (a && a) // ?.
_ = "if (a) && ??"; _ = @"x "" if ||"; _ = """ if ?: && """; _ = '"'"'?'"'"';' | wrap | check src/A.cs '' "comments, strings and chars are not read"

# MA0051: the lines from the opening to the closing brace of the body
rep 40 'a = true;' | wrap | check src/A.cs '3: MA0051 M 41 (40)' "a body over 40 lines fails"
rep 39 'a = true;' | wrap | check src/A.cs '' "a body of 40 lines passes"
{ printf 'class C\n{\n    void M(\n'; rep 40 '        // why'; printf '        int b)\n    {\n'; rep 39 'a = 1;'; printf '    }\n}\n'; } | check src/A.cs '' "the signature is not counted"
{ printf 'class C\n{\n    int P\n    {\n        get\n        {\n'; rep 40 'x();'; printf '        }\n    }\n}\n'; } | check src/A.cs '5: MA0051 get 41 (40)' "an accessor has its own limit"
{ printf 'class C\n{\n    string M() => string.Concat(\n'; rep 40 '        "x",'; printf '        "y");\n}\n'; } | check src/A.cs '3: MA0051 M 41 (40)' "an expression body counts from the arrow"
{ printf 'class C\n{\n    static readonly string[] X =\n    [\n'; rep 60 '        "x",'; printf '    ];\n}\n'; } | check src/A.cs '' "a long field initializer is no method"
{ printf 'class C\n{\n#if X\n    void M()\n    {\n#else\n    void M()\n    {\n#endif\n'; rep 3 'x();'; printf '    }\n}\n'; } | check src/A.cs '' "#else does not unbalance the braces"

# AW1006
check src/A.cs '3: AW1006 M 6 (5)' "six parameters fail" <<'X'
class C
{
    (int, int) M(int a, (int, int) b, Dictionary<int, int> c, [Named(1, 2)] int d, int e = 1, int f = 2) => b;
}
X
check src/A.cs '1: AW1006 S 6 (5)' "a struct's primary constructor is counted" <<'X'
readonly struct S(int a, int b, int c, int d, int e, int f);
X
check src/A.cs '1: AW1006 M 6 (5)' "a generic method is named without its type parameters" <<'X'
class C { static void M<T, U>(T a, U b, int c, int d, int e, int f) { } }
X
check src/A.cs '3: AW1006 S 6 (5)' "a struct's constructor is counted" <<'X'
struct S
{
    public S(int a, int b, int c, int d, int e, int f) { }
}
X
check src/A.cs '5: AW1006 Local 6 (5)' "a local function is counted" <<'X'
class C
{
    void M()
    {
        static void Local(int a, int b, int c, int d, int e, int f) { }
    }
}
X
check src/A.cs '1: AW1006 D 6 (5)' "a delegate is counted" <<'X'
delegate void D(int a, int b, int c, int d, int e, int f);
X
check src/A.cs '' "constructors of classes and records, overrides, partials, lambdas, implementations, calls and lambdas pass" <<'X'
record R(int A, int B, int C, int D, int E, int F);
record struct S(int A, int B, int C, int D, int E, int F);
class C(int a, int b, int c, int d, int e, int f) : Base(a, b, c, d, e, f)
{
    public C(int a) : this(a, 1, 2, 3, 4, 5) { }
    public override void M(int a, int b, int c, int d, int e, int f) { }
    void I.N(int a, int b, int c, int d, int e, int f) { }
    [LibraryImport("x")] private static partial int Sysctl(int a, int b, int c, int d, int e, int f);
    void Maps() => Map("/", [Named] async (int a, int b, int c, int d, int e, int f) => 0, async Task<int> (int a, int b, int c, int d, int e, int f) => 0);
    void Calls()
    {
        using (Open(1, 2, 3, 4, 5, 6)) { }
        var x = new Thing(1, 2, 3, 4, 5, 6) { Y = 1 };
        var f = (int a, int b, int c, int d, int e, int g) => 0;
    }
}
X
six='class C
{
    void M(int a, int b, int c, int d, int e, int f) { }
}'
printf '%s\n' "$six" | check tests/A.cs '' "AW1006 is off in tests"
printf '%s\n' "$six" | check src/A.g.cs '' "a .g.cs file is skipped"
printf '// <auto-generated/>\n%s\n' "$six" | check src/A.cs '' "an auto-generated file is skipped"
printf '#pragma warning disable AW1006\n%s\n' "$six" | check src/A.cs '' "a #pragma disable is read"

# array types of a nullable element are no `?[` branch
rep 10 'var n = new string?[2]; string?[,] v; var m = new A.B<int>?[2];' | wrap | check src/A.cs '' "new T?[n] and T?[,] are types"
# a comparison before `? [` is no generic bracket: the walk back must not reach an older `new`
rep 10 'var l = new List<int>(); var m = s.Length > Max ? [a] : b;' | wrap | check src/A.cs '3: CA1502 M 11 (10)' "x > y ? [a] : b after a new List<T> counts"
rep 10 'var n = s?[0];' | wrap | check src/A.cs '3: CA1502 M 11 (10)' "s?[0] still counts"

# a generic local function with a nullable return type is not a ternary
rep 12 'T? L<T>() where T : class => null; int? K(int a) { return a; }' | wrap | check src/A.cs '' "T? L<T>() is no ternary"

# a verbatim string that starts with a quote is no raw string
rep 10 'if (a) { }' | { printf '_ = @"""a"" b";\n'; cat; } | wrap | check src/A.cs '3: CA1502 M 11 (10)' 'the code after @"""a"" b" is read'

# top-level statements are no members; a local function among them is still checked
{ printf 'using System;\nif (args.Length == 0)\n{\n'; rep 45 '    x();'; printf '}\nrun(1, 2, 3, 4, 5, 6);\nforeach (var x in Y(1, 2, 3, 4, 5, 6)) { }\n'; } | check src/A.cs '' "top-level statements are not members"
printf 'run();\nstatic void L(int a, int b, int c, int d, int e, int f) { }\nclass C { }\n' | check src/A.cs '2: AW1006 L 6 (5)' "a top-level local function is counted"
{ printf 'run();\nvoid L()\n{\n'; rep 40 '    x();'; printf '}\n'; } | check src/A.cs '2: MA0051 L 41 (40)' "a long top-level local function fails"

# C# 14 extension blocks hold members
{ printf 'static class C\n{\n    extension(string s)\n    {\n'; rep 45 '        public int P => 1;'; printf '    }\n    extension<T>(T x)\n    {\n        public void M(int a, int b, int c, int d, int e, int f) { }\n    }\n}\n'; } | check src/A.cs '53: AW1006 M 6 (5)' "an extension block is no method"

# #if: only what a Debug build compiles; an unknown condition is not read at all
six_member='    void M(int a, int b, int c, int d, int e, int f) { }'
printf 'class C\n{\n#if NEVER\n%s\n#endif\n}\n' "$six_member" | check src/A.cs '' "#if NEVER is not read"
printf 'class C\n{\n#if NEVER\n/* open\n#endif\n%s\n}\n' "$six_member" | check src/A.cs '6: AW1006 M 6 (5)' "a comment in dead code does not hide #endif"
printf 'class C\n{\n#if DEBUG\n%s\n#endif\n}\n' "$six_member" | check src/A.cs '4: AW1006 M 6 (5)' "#if DEBUG is read"
printf 'class C\n{\n#if NET10_0 || X\n#else\n%s\n#endif\n}\n' "$six_member" | check src/A.cs '' "an unknown condition: neither branch"
for tail in '#if X\n#else\nx' '#if X\nx' '// x' '#pragma warning disable'; do
  printf "class C { }\n$tail" > "$R/src/Tail.cs"; git -C "$R" add src/Tail.cs
  out="$(perl -e 'alarm 20; exec @ARGV' bash "$CHECK" "$R" 2>&1)"; rc=$?
  [ "$rc" = 0 ] && ok "no final newline ends: $tail" || bad "no final newline $tail: rc=$rc $out"
  git -C "$R" rm -qf src/Tail.cs; mkdir -p "$R/src"
done

# the limits are the checked repo's
sed 's/^CA1502: .*/CA1502: 2/' "$ROOT/CodeMetricsConfig.txt" > "$R/CodeMetricsConfig.txt"
rep 2 'if (a) { }' | wrap | check src/A.cs '3: CA1502 M 3 (2)' "CA1502 comes from the checked repo"
cp "$ROOT/CodeMetricsConfig.txt" "$R/CodeMetricsConfig.txt"
sed 's/^MA0051.maximum_lines_per_method = .*/MA0051.maximum_lines_per_method = 2/' "$ROOT/.editorconfig" > "$R/.editorconfig"
rep 2 'a = true;' | wrap | check src/A.cs '3: MA0051 M 3 (2)' "MA0051 comes from the checked repo"
cp "$ROOT/.editorconfig" "$R/.editorconfig"
sed -e 's/MaxFileLines = 300/MaxFileLines = 2/' -e 's/MaxParameters = 5/MaxParameters = 1/' "$ROOT/src/Aw.Analyzers/AwDiagnostics.cs" > "$R/src/Aw.Analyzers/AwDiagnostics.cs"
printf 'delegate void D(int a, int b);\n' | check src/A.cs '1: AW1006 D 2 (1)' "AW1006 comes from the checked repo"
rep 3 '// x' | check src/A.cs '3: AW1005 A.cs 3 (2)' "AW1005 comes from the checked repo"
mv "$R/CodeMetricsConfig.txt" "$TMP/config"
bash "$CHECK" "$R" >/dev/null 2>&1; [ $? = 2 ] && ok "a repo without the limits: exit 2" || bad "missing config"
mv "$TMP/config" "$R/CodeMetricsConfig.txt"; cp "$ROOT/src/Aw.Analyzers/AwDiagnostics.cs" "$R/src/Aw.Analyzers/AwDiagnostics.cs"

# a file that cannot be read is exit 2, not "over a limit"
mkdir -p "$R/src/dir"; ln -s dir "$R/src/Link.cs"; git -C "$R" add src/Link.cs
bash "$CHECK" "$R" >/dev/null 2>&1; rc=$?
[ "$rc" = 2 ] && ok "a read error: exit 2" || bad "read error rc=$rc"
git -C "$R" rm -qf src/Link.cs

bash_path="$(command -v bash)"
PATH=/nonexistent "$bash_path" "$CHECK" "$R" >/dev/null 2>&1; rc=$?
[ "$rc" = 2 ] && ok "no node: exit 2" || bad "no node rc=$rc"

# AW1005
rep 301 '// x' | check src/A.cs '301: AW1005 A.cs 301 (300)' "a file of 301 lines fails"
rep 300 '// x' | check src/A.cs '' "a file of 300 lines passes"
rep 301 '// x' | check tests/A.cs '' "AW1005 is off in tests"
rep 40 'a = true;' | wrap | check tests/A.cs '3: MA0051 M 41 (40)' "MA0051 holds in tests"

# --changed: an old fault before the base stays out; committed, edited and untracked faults since the base are found
mkdir -p "$R/src"
printf '%s\n' "$six" > "$R/src/Old.cs"
printf 'class A;\n' > "$R/src/Edited.cs"
printf '%s\n// renamed\n' "$six" > "$R/src/Before.cs"
printf '%s\n// gone\n' "$six" > "$R/src/Gone.cs"
printf 'class S;\n' > "$R/src/Staged.cs"
git -C "$R" add -A && git -C "$R" commit -qm base && git -C "$R" branch base
printf '%s\n' "$six" > "$R/src/Committed.cs"
git -C "$R" add -A && git -C "$R" commit -qm change
printf '%s\n' "$six" > "$R/src/Edited.cs"
printf '%s\n' "$six" > "$R/src/New file.cs"
printf '%s\n' "$six" > "$R/src/Staged.cs"; git -C "$R" add src/Staged.cs
git -C "$R" mv src/Before.cs src/After.cs
git -C "$R" rm -q src/Gone.cs
out="$(bash "$CHECK" --changed --base base "$R" 2>&1)"; rc=$?
[ "$rc" = 1 ] && ok "--changed fails on a changed file" || bad "--changed rc=$rc out=$out"
for f in Committed.cs Edited.cs 'New file.cs' Staged.cs After.cs; do
  grep -q "^src/$f:3: AW1006 " <<<"$out" && ok "--changed reads $f" || bad "--changed missed $f: $out"
done
grep -q -e Gone.cs -e Before.cs <<<"$out" && bad "--changed read a deleted or old name" || ok "--changed leaves deleted and old names"
grep -q Old.cs <<<"$out" && bad "--changed read a file from before the base" || ok "--changed leaves unchanged files"

for args in "--changed --base nope $R" "--base base $R" "--what" "$TMP/missing" "$R $R"; do
  # shellcheck disable=SC2086  # the words are the arguments
  bash "$CHECK" $args >/dev/null 2>&1; rc=$?
  [ "$rc" = 2 ] && ok "usage exit 2: ${args//$TMP/TMP}" || bad "rc=$rc for $args"
done

[ ! -e "$TMP/failed" ]
