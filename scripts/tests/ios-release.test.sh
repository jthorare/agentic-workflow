#!/usr/bin/env bash
# scripts/ios-release*.sh, ios-asc.mjs and ios-ship-paths.mjs against stub Mac tools, a real git repo as "GitHub" and a
# fake App Store Connect on loopback: which commit is published, what stops it (the build, the phone tests), build numbers, retries, the lock, the key's
# path, the hourly agent. Never Apple, never a real key (one is made for the run), never launchd.
# Run: bash scripts/tests/ios-release.test.sh   (MAC_TEST_BASH=<bash 3.2> runs the scripts under that bash)
set -uo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=scripts/tests/mac-stubs.sh
. "$ROOT/scripts/tests/mac-stubs.sh"
. "$ROOT/scripts/mac/common.sh"   # the project's path has one home
T="$(cd "$(mktemp -d)" && pwd -P)"; ASC=""; HOLD=""
# shellcheck disable=SC2154
trap 'for p in $ASC $HOLD; do kill "$p" 2>/dev/null; done; rm -rf "$T"' EXIT
mac_stubs "$T/mac"; F=$MAC/fake; H=$MAC/home; R=$H/.aw-ios-release; U=src/Sindri/Aw.Sindri.Ui; P=$IOS_PROJECT_DEFAULT

G="$T/gh.git"; W="$T/work"; git init -q --bare "$G"; git init -q -b main "$W"
export GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.com GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.com GIT_CONFIG_NOSYSTEM=1
mkdir -p "$W/scripts" "$W/$(dirname "$P")" "$W/$U" "$W/src/Kernel" "$W/docs"
cp -R "$ROOT/scripts/mac" "$W/scripts/"; cp "$ROOT"/scripts/ios-* "$W/scripts/" 2>/dev/null
echo '{"sdk":{"version":"10.0.403"}}' >"$W/global.json"; echo '<Project><ItemGroup><ProjectReference Include="..\Aw.Sindri.Ui\Aw.Sindri.Ui.csproj" /></ItemGroup></Project>' >"$W/$P"
echo '<Project><ItemGroup><ProjectReference Include="..\..\Kernel\Kernel.csproj" /><AvaloniaResource Include="..\..\..\assets\**" /></ItemGroup></Project>' >"$W/$U/Aw.Sindri.Ui.csproj"
echo '<Project/>' >"$W/src/Kernel/Kernel.csproj"
PT=tests/Aw.Sindri.Ui.Phone.Tests/Aw.Sindri.Ui.Phone.Tests.csproj; mkdir -p "$W/$(dirname "$PT")"; echo '<Project/>' >"$W/$PT"
echo "url.$G.insteadOf=https://github.com/acme/app.git" >"$F/insteadof"; unset GIT_CONFIG_GLOBAL
commit() { mkdir -p "$W/$(dirname "$1")"; echo "$RANDOM$RANDOM" >>"$W/$1"; git -C "$W" add -A; git -C "$W" commit -qm "$1"; git -C "$W" push -q "$G" main; git -C "$W" rev-parse HEAD; }
# phone PASSED SKIPPED [FAILED_NAME...]: what the next run of the phone tests reports
phone() {
  jq -n --argjson p "$1" --argjson s "$2" '{results:{tests:([range($p) | {name:"N.Good.passes_\(.)",status:"passed"}] + [range($s) | {name:"N.Skip.waits_\(.)",status:"skipped"}]
    + [$ARGS.positional[] | {name:.,status:"failed",message:"boom"}])}}' --args "${@:3}" >"$F/ctrf.json"
}

# a fake App Store Connect that checks the token against a key made for this run
mkdir -p "$R"; chmod 700 "$R"; openssl ecparam -name prime256v1 -genkey -noout 2>/dev/null | openssl pkcs8 -topk8 -nocrypt -out "$R/AuthKey.p8" 2>/dev/null; chmod 600 "$R/AuthKey.p8"
cat >"$T/asc.mjs" <<'J'
import { createServer } from "node:http"; import { createPublicKey, verify } from "node:crypto"; import { readFileSync, writeFileSync, appendFileSync, existsSync } from "node:fs";
const [key, dir] = process.argv.slice(2), pub = createPublicKey(readFileSync(key));
createServer((q, r) => {
  appendFileSync(`${dir}/asc.calls`, `${q.url}\n`);
  const send = (c, b) => { r.writeHead(c, { "content-type": "application/json" }); r.end(JSON.stringify(b)); };
  const [h, p, s] = (q.headers.authorization ?? "").replace("Bearer ", "").split(".");
  const c = p ? JSON.parse(Buffer.from(p, "base64url")) : {};
  if (!s || !verify("sha256", Buffer.from(`${h}.${p}`), { key: pub, dsaEncoding: "ieee-p1363" }, Buffer.from(s, "base64url")) || c.iss !== "fixture-issuer" || c.exp - c.iat > 1200) return send(401, { errors: [{ detail: "bad token" }] });
  if (existsSync(`${dir}/asc.500`)) return send(500, { errors: [{ detail: "try later" }] });
  const u = new URL(q.url, "http://x");
  if (u.pathname === "/v1/apps") return send(200, { data: [["8", "short.other"], ["9", "com.example.fixture"], ["9", "short"]]
    .filter(([, b]) => b.startsWith(u.searchParams.get("filter[bundleId]"))).slice(0, Number(u.searchParams.get("limit"))).map(([id, bundleId]) => ({ id, attributes: { bundleId } })) });
  const v = readFileSync(`${dir}/asc.builds`, "utf8").split(/\s+/).filter(Boolean).map((x) => ({ attributes: { version: x } }));
  if (existsSync(`${dir}/asc.elsewhere`)) return send(200, { data: v, links: { next: "http://example.com/v1/builds" } });
  if (u.searchParams.get("cursor")) return send(200, { data: v.slice(1) });
  send(200, { data: v.slice(0, 1), links: { next: `http://127.0.0.1:${r.socket.localPort}/v1/builds?cursor=2` } });
}).listen(0, "127.0.0.1", function () { writeFileSync(`${dir}/asc.port`, String(this.address().port)); });
J
echo "3 41 2.0" >"$F/asc.builds"; node "$T/asc.mjs" "$R/AuthKey.p8" "$F" & ASC=$!
for _ in $(seq 50); do [ -s "$F/asc.port" ] && break; sleep 0.1; done
AW_ASC_API_BASE="http://127.0.0.1:$(cat "$F/asc.port")"; export AW_ASC_API_BASE
conf() { sed -i.bak "/^$1=/d" "$R/release.conf"; echo "$1=$2" >>"$R/release.conf"; rm -f "$R/release.conf.bak"; chmod 600 "$R/release.conf"; }
mac_stub df <<'S'
echo "Filesystem 1024-blocks Used Available Capacity Mounted"
echo "/dev/fixture 999999999 1 $(cat "$F/free.kb" 2>/dev/null || echo 104857600) 1% /Volumes/Fixture"
S
full_conf() { printf 'REPO=acme/app\nAPPLE_TEAM_ID=fixtureteam\nASC_KEY_ID=fixturekey\nASC_ISSUER_ID=fixture-issuer\nBUNDLE_ID=com.example.fixture\nITSAppUsesNonExemptEncryption=false\n' >"$R/release.conf"; chmod 600 "$R/release.conf"; }
full_conf; echo "** EXPORT SUCCEEDED ** Upload succeeded, team fixtureteam key fixturekey fixture-issuer" >"$F/export.out"
rel() { mac_run "$MAC_BASH" "$ROOT/scripts/ios-release.sh" "$@"; }
state() { cat "$R/state/$1" 2>/dev/null; }
uploads() { grep -- -exportArchive "$MAC/calls/xcodebuild" 2>/dev/null | grep -vc export-check; }   # the local export uploads nothing
none() { check "$1: nothing uploaded" test "$(uploads)" -eq 0 2>/dev/null; }
fresh() { rm -rf "$R/state" "$R/lock" "$F/asc.calls" "$F/asc.500"; rm -f "$F"/gh/repos*; calls_reset; full_conf; echo 0 >"$F/build.exit"; echo 0 >"$F/export.exit"; echo 0 >"$F/test.exit"; rm -f "$F/test.out" "$F/test-restore.out" "$F/free.kb" "$F/cut" "$F/prop-CodesignEntitlements" "$F/signed-rights.plist" "$F/export-drops" "$F/export-adds" "$F/local-export.exit" "$F/app-framework" "$F/msbuild.exit" "$F/app-plugin" "$F/codesign-silent" "$F/codesign-broken" "$F/app-widget" "$F/widget-link" "$F/widget-extra" "$F/export-widget-adds" "$F/signed-widget-rights.plist"; phone 3 1; touch "$MAC/calls/xcodebuild"; }

A=$(commit "$U/a.cs")
echo "== dry run"
fresh; rel --dry-run; expect "shows every step up to the upload" 0 "running the phone tests" "3 phone tests passed, 1 skipped" "would upload"
check "a dry run runs the phone tests" called dotnet "test --project $PT"
none "dry run"; check_not "no App Store Connect" test -e "$F/asc.calls"; check_not "no state" test -e "$R/state/last-build-number"
check "it builds the real thing, unsigned" called dotnet "-c Release -p:RuntimeIdentifier=ios-arm64 -p:EnableCodeSigning=false"
for x in Aw.UiDriver.Avalonia.dll Aw.UiDriver.Core.aotdata.arm64; do
  fresh; echo "$x" >"$F/app-extra"; rel; expect "an app with the UI driver in it ($x) is not published" 1 "UI driver"; none "$x"
  rel --dry-run; expect "and a dry run says it too ($x)" 1 "UI driver"; rm "$F/app-extra"
done
fresh; mv "$R" "$T/R"; echo "url.$G.insteadOf=https://github.com/jthorare/agentic-workflow.git" >>"$F/insteadof"
rel --dry-run; expect "works before any setup, and names what is missing" 0 "release.conf" "AuthKey.p8" "would upload"; rm -rf "$R"; mv "$T/R" "$R"

echo "== Apple's encryption question is the owner's to answer"
unset_answer() { sed -i.bak '/^ITSApp/d' "$R/release.conf"; rm -f "$R/release.conf.bak"; }
fresh; unset_answer; rel; expect "not answered: nothing is published" 1 "ITSAppUsesNonExemptEncryption is not set"; none "no answer"
check_not "no build" grep -q "^build " "$MAC/calls/dotnet"; check_not "no App Store Connect" test -e "$F/asc.calls"; rel --force --build 50; expect "no flag skips it" 1 "is not set"; none "with flags"
rel --dry-run; expect "a dry run goes on and names it" 0 "would upload" "ITSAppUsesNonExemptEncryption is not set"
fresh; conf ITSAppUsesNonExemptEncryption ask; rel; expect "ask: published, and it says where to answer" 0 "uploaded $A" "App Store Connect"
check "the app then holds no answer of its own" test -z "$(grep -a ITSAppUsesNonExemptEncryption "$F/last-app.plist" 2>/dev/null)"; check "it looked at the uploaded app" test -s "$F/last-app.plist"
fresh; echo '<key>ITSAppUsesNonExemptEncryption</key><true/>' >"$F/app-plist"; conf ITSAppUsesNonExemptEncryption ask; rel; expect "ask, but the project answers: stops" 1 "say different things"; none "ask and an answer"; rm "$F/app-plist"
fresh; conf ITSAppUsesNonExemptEncryption maybe; rel; expect "only true, false or ask" 1 "must be true, false or ask"; none "bad answer"
fresh; echo '<key>ITSAppUsesNonExemptEncryption</key><true/>' >"$F/app-plist"; rel; expect "the project says otherwise: stops" 1 "say different things"; none "two answers"; rm "$F/app-plist"

echo "== the build gets no key"
fresh; rel; expect "published" 0 "uploaded $A"
check "no git call reads the user's git config" test -z "$(grep -v '^/dev/null$' "$MAC/calls/git.config")"
check "the build runs under Seatbelt" called sandbox-exec "dotnet build"
check_not "the signing step does not" grep -q -- "-exportArchive" "$MAC/calls/sandbox-exec"
check "the profile denies the signing folder" grep -qF "(deny file-read* file-write* (subpath \"$R\"))" "$F/last-profile"
check "and opens only the copy of the code and the build's package cache" test "$(sed -n 's/^(allow file-read\* file-write\* (subpath "\(.*\)"))$/\1/p' "$F/last-profile" | tr '\n' ' ')" = "$R/src $R/nuget "
for d in .ssh .claude .claude.json .codex .aws .gnupg .config/gh .netrc .git-credentials; do check "the build can't read ~/$d" grep -qF "(deny file-read* file-write* (subpath \"$H/$d\"))" "$F/last-profile"; done
check "the copy of the code opens after every deny of the signing folder" test "$(grep -nF "(subpath \"$R/src\")" "$F/last-profile" | cut -d: -f1)" -gt "$(grep -nF "(deny file-read* file-write* (subpath \"$R\"))" "$F/last-profile" | tail -n 1 | cut -d: -f1)"
check "and denies the keychain" grep -qF '(deny mach-lookup (global-name "com.apple.SecurityServer") (global-name "com.apple.securityd") (global-name "com.apple.securityd.xpc") (global-name "com.apple.secd"))' "$F/last-profile"
check "the packages restore on their own, under Seatbelt" called sandbox-exec "dotnet restore"
check "and the build restores nothing" called dotnet "--no-restore -c Release"
check "the restore may ask the one service .NET needs for TLS, and no other" grep -qxF '(deny mach-lookup (global-name "com.apple.securityd") (global-name "com.apple.securityd.xpc") (global-name "com.apple.secd"))' "$F/restore-profile"
check "that is all the restore has more than the build" test "$(diff "$R/build.sb" "$R/restore.sb" | grep -c '^[<>]')" -eq 2
for p in build.sb restore.sb; do for d in "$H/Library/Keychains" /Library/Keychains; do check "$p denies the files of ${d#"$H"}" grep -qF "(deny file-read* file-write* (subpath \"$d\"))" "$R/$p"; done; done
check "a package cache of its own" grep -qx "NUGET_PACKAGES=$R/nuget" "$MAC/env/dotnet"
fresh; touch "$F/sandbox-open"; rel; expect "Seatbelt that stops nothing: nothing is built" 1 "Seatbelt"; none "open sandbox"; check_not "no build" grep -q "^build " "$MAC/calls/dotnet"; rm "$F/sandbox-open"
for p in build.sb restore.sb; do
  fresh; echo $p >"$F/profile-breaks"; rel; expect "$p does not run: nothing is built" 1 "does not run here"; none "$p"; check_not "no restore either ($p)" grep -q "^restore " "$MAC/calls/dotnet"
done; rm "$F/profile-breaks"
fresh; touch "$F/keychains-open"; rel; expect "a keychain folder the build could list: nothing is built" 1 "from the keychains"; none "open keychains"; check_not "no restore either" grep -q "^restore " "$MAC/calls/dotnet"; rm "$F/keychains-open"
fresh; echo "x.csproj : error NU1301: no answer" >"$F/restore.out"; rel; expect "packages that don't restore" 1 "did not restore" "NU1301"; none "no packages"; check_not "no build" grep -q "^build " "$MAC/calls/dotnet"; rm "$F/restore.out"
fresh; touch "$F/app-link"; rel; expect "a link in the built app is not uploaded" 1 "link"; none "a link"; rm "$F/app-link"

echo "== the newest commit of main, without GitHub's checks"
fresh; echo 1 >"$F/api.exit"; echo 1 >"$F/gh.exit"; conf REQUIRED_CHECKS "CI result|Second"; rel
expect "Newest_commit_is_published_without_GitHub_checks: no check, and an old REQUIRED_CHECKS line has no effect" 0 "uploaded $A as build 42"
check_not "GitHub's checks are never asked" test -e "$MAC/calls/gh"; rm "$F/api.exit" "$F/gh.exit"
check "one upload" test "$(uploads)" -eq 1
check "state" test "$(state last-published-sha) $(state last-build-number)" = "$A 42"
check "unsigned build with the id and number" called dotnet "-p:EnableCodeSigning=false -p:ApplicationId=com.example.fixture -p:ApplicationVersion=42"
check_not "the build's environment has no id and no key" grep -qiE "fixtureteam|fixturekey|fixture-issuer|aw-ios-release/Auth|ASC_" "$MAC/env/dotnet"
check "the key goes to the export only" test "$(grep -rl "AuthKey.p8" "$MAC/calls" "$MAC/env" | xargs -n1 basename | sort -u | tr '\n' ' ')" = "xcodebuild "
check "the archive holds the app" grep -q "ApplicationPath" "$F/last-archive.txt"
fresh; touch "$F/archive-leftover"; rel; expect "published over what the build left at the archive's name" 0 "uploaded $A"
check_not "none of it goes into the release" grep -q Leftover.app "$F/last-archive.txt"; rm "$F/archive-leftover"
check "the uploaded app carries the owner's answer" python3 -I -c 'import plistlib,sys; assert plistlib.load(open(sys.argv[1],"rb"))["ITSAppUsesNonExemptEncryption"] is False' "$F/last-app.plist"
check_not "no id in any log" grep -rqE "fixtureteam|fixturekey|fixture-issuer" "$R/logs"; check "but the log is there" grep -rq "Upload succeeded" "$R/logs"
check_not "no export options left" test -n "$(find "$R/logs" -name ExportOptions.plist)"
calls_reset; rel; expect "Nothing_new_is_quiet: one commit, one build" 0 "already build 42"
check_not "no build" grep -q "^build " "$MAC/calls/dotnet"; check_not "no tests" grep -q "^test " "$MAC/calls/dotnet"
check_not "no upload" test -e "$MAC/calls/xcodebuild"; check_not "no notification" test -e "$MAC/calls/osascript"
touch "$MAC/calls/xcodebuild"
B=$(commit docs/x.md); rel; expect "a commit the app does not ship" 0 "nothing the phone app ships changed"; check "is not uploaded" test "$(uploads)" -eq 0
C=$(commit src/Kernel/k.cs); rel; expect "a project two references away does ship; never below the last number" 0 "uploaded $C as build 43"
D=$(commit assets/logo.txt); rel; expect "so does a file linked from outside" 0 "uploaded $D as build 44"
D2=$(commit "$U/f.cs"); conf APP_PATHS "docs"; rel; expect "APP_PATHS replaces the list" 0 "nothing the phone app ships changed"
fresh; mkdir -p "$R/state"; echo 0123456789012345678901234567890123456789 >"$R/state/last-published-sha"; rel; expect "the last published commit is not in main: stops" 1 "is not in main"; none "rewritten main"

echo "== the phone tests"
fresh; rel; expect "published after the tests passed" 0 "3 phone tests passed, 1 skipped" "uploaded $D2"
check "the tests' packages restore under the restore profile" grep -qE "restore\.sb dotnet restore $PT" "$MAC/calls/sandbox-exec"
check "Tests_run_without_the_key: they run under the tests' profile" grep -qE "test\.sb dotnet test --project $PT --no-restore" "$MAC/calls/sandbox-exec"
check "which is the build's profile and more" test -z "$(diff "$R/build.sb" "$R/test.sb" | grep '^<')"
for d in "$R/src/artifacts/bin/$(basename "$P" .csproj)" "$R/src/$(dirname "$P")/bin"; do check "the tests can't write the built app under ${d#"$R/src/"}" grep -qxF "(deny file-write* (subpath \"$d\"))" "$R/test.sb"; done
check "which denies the signing folder" grep -qF "(deny file-read* file-write* (subpath \"$R\"))" "$F/last-profile"
check_not "and their environment has no id and no key" grep -qiE "fixtureteam|fixturekey|fixture-issuer|aw-ios-release/Auth|ASC_" "$MAC/env/dotnet"
fresh; echo 1 >"$F/build.exit"; echo "/x/A.cs(1,1): error CS1002: x" >"$F/build.out"; rel; expect "Failed_iPhone_build_uploads_nothing" 1 "error CS1002"; none "failed build"
check_not "no tests after it" grep -q "^test " "$MAC/calls/dotnet"; ag_status() { mac_run "$MAC_BASH" "$ROOT/scripts/ios-release-agent.sh" status; }
ag_status; expect "status names the error" 0 "the build failed" "error CS1002"
fresh; phone 2 0 "N.HomeFlowTests.Takes_over"; echo 2 >"$F/test.exit"; rel; expect "Failed_phone_test_uploads_nothing" 1 "phone test" "N.HomeFlowTests.Takes_over"; none "failed test"
check_not "nothing written down" test -e "$R/state/last-published-sha"; ag_status; expect "status names the test" 0 "failed: " "N.HomeFlowTests.Takes_over" "failures in a row: 1"
fresh; phone 2 0 "N.Red.but_exit_0"; rel; expect "a failed test with exit 0 still stops it" 1 "N.Red.but_exit_0"; none "red with exit 0"
fresh; echo 3 >"$F/test.exit"; rel; expect "a run that dies after some tests passed" 1 "did not finish"; none "crash"
fresh; phone 0 0; rel; expect "No_test_ran_uploads_nothing" 1 "no phone test ran"; none "empty run"
fresh; phone 0 4; rel; expect "all skipped proves nothing either" 1 "no phone test ran"; none "all skipped"
fresh; rm "$F/ctrf.json"; rel; expect "no report at all" 1 "no phone test ran"; none "no report"
fresh; rm "$F/ctrf.json"; echo 1 >"$F/test.exit"; echo "/x/T.cs(1,1): error CS1002: y" >"$F/test.out"; rel; expect "tests that don't compile" 1 "did not run" "error CS1002"; none "no compile"
fresh; echo "x.csproj : error NU1301: no answer" >"$F/test-restore.out"; rel; expect "test packages that don't restore" 1 "did not restore" "NU1301"; none "no test packages"
fresh; phone 2 0 "N.Red.dry"; rel --dry-run; expect "a dry run says it too" 1 "N.Red.dry"; check_not "and keeps no state" test -e "$R/state/failures"

echo "== three failures of one commit"
fresh; phone 2 0 "N.Red.always"; echo 2 >"$F/test.exit"; rel; rel; check_not "quiet for two" test -e "$MAC/calls/osascript"
rel; expect "the third" 1 "3 times"; rel; expect "Three_failures_of_one_commit_wait_for_the_next" 0 "gave up on $D2" "N.Red.always"
check "one notification" test "$(wc -l <"$MAC/calls/osascript")" -eq 1
phone 3 0; echo 0 >"$F/test.exit"; D2=$(commit "$U/g.cs"); rel; expect "a newer commit is taken" 0 "uploaded $D2"

echo "== failures"
fresh; echo 1 >"$F/build.exit"; echo "/x/A.cs(1,1): error CS1002: x" >"$F/build.out"; rel; expect "a failed build" 1 "error CS1002"; check_not "quiet the first time" test -e "$MAC/calls/osascript"
rel; rel; expect "the third" 1 "3 times"; check "one notification" test "$(wc -l <"$MAC/calls/osascript")" -eq 1
calls_reset; rel; expect "then it waits for a new commit" 0 "gave up on"; check_not "without building" grep -q "^build " "$MAC/calls/dotnet"; check_not "or notifying" test -e "$MAC/calls/osascript"
echo 0 >"$F/build.exit"; echo ok >"$F/build.out"; rel --force; expect "--force tries again" 0 "uploaded $D2 as build 42"; check "and clears the count" test ! -e "$R/state/failures"
fresh; echo "** EXPORT SUCCEEDED **" >"$F/export.out"; rel; expect "exit 0 without Upload succeeded is a failure" 1 "no \"Upload succeeded\""; check_not "not published" test -e "$R/state/last-published-sha"
check "its number is spent" test "$(state last-build-number)" = 42; echo "Upload succeeded" >"$F/export.out"; rel; expect "no retry by itself: it may be up" 1 "--force"; rel --force; expect "--force takes the next" 0 "as build 43"
fresh; echo 70 >"$F/export.exit"; rel; expect "Xcode fails after the upload" 1 "the app is uploaded, but Xcode failed after it"; check_not "it does not say that the upload failed" grep -q "the upload failed" "$R/state/reason"; echo 0 >"$F/export.exit"; rel; expect "it does not go up again by itself" 1 "--force"; check "one upload" test "$(uploads)" -eq 1
fresh; conf MAX_FAILURES none; rel; rel; rel; expect "MAX_FAILURES is not a number" 1 "MAX_FAILURES"; check "that notifies once too" test "$(cat "$MAC/calls/osascript" 2>/dev/null | wc -l)" -eq 1
fresh; touch "$F/asc.500"; rel; expect "App Store Connect is down" 1 "500"; none "ASC down"; rm "$F/asc.500"
fresh; touch "$F/asc.elsewhere"; rel; expect "a next page on another host is not followed" 1 "another host"; rm "$F/asc.elsewhere"
fresh; echo com.example.other >"$T/x"; conf BUNDLE_ID com.example.other; rel; expect "an app Apple does not know" 1 "no app with"; none "unknown app"
fresh; echo 27.1 >"$F/xcode"; rel; expect "another Xcode" 1 "needs Xcode 27.0"; none Xcode; echo 27.0 >"$F/xcode"
fresh; chmod 644 "$R/AuthKey.p8"; rel; expect "a key others can read" 1 "chmod 600"; none "open key"; chmod 600 "$R/AuthKey.p8"
fresh; chmod 755 "$R"; rel; expect "a folder others can read" 1 "chmod 700"; chmod 700 "$R"
fresh; conf BUNDLE_ID short; rel; expect "a bundle id with no dot, next to an app whose id starts with it" 0 "uploaded $D2 as build 42"
fresh; conf BUNDLE_ID short.oth; rel; expect "the start of another app's id is not that app" 1 "no app with"; none "another app"
fresh; conf BUNDLE_ID 'x;touch '"$T"'/ran'; rel; expect "a value that is no bundle id" 1 "BUNDLE_ID"; check_not "never runs" test -e "$T/ran"
fresh; mkdir -p "$R/state"; echo 41 >"$R/state/last-build-number"; rel --build 41; expect "--build below the last is refused" 2 "not above"; rel --build 50; expect "--build above" 0 "as build 50"
fresh; mkdir -p "$R/state"; echo broken >"$R/state/last-build-number"; rel; expect "a broken last number stops it" 1 "last-build-number"; none "broken number"
rel --nope; expect "usage" 2 "usage"

echo "== the app's rights"
signings() { grep -v -e "^-d " -e "^--verify " "$MAC/calls/codesign"; }
exports() { grep -c -- -exportArchive "$MAC/calls/xcodebuild"; }
# rights KEY VALUE...: the project names an entitlements file for the phone build, with these rights and the shared group
rights() {
  local file; file=$W/$(dirname "$P")/Release.entitlements
  python3 -I -c 'import plistlib,sys; a=sys.argv[2:]; plistlib.dump(dict(zip(a[::2],a[1::2]), **{"com.apple.security.application-groups": ["group.@BUNDLE_ID@"]}), open(sys.argv[1],"wb"))' "$file" "$@"
  git -C "$W" add -A; git -C "$W" commit -qm rights --allow-empty; git -C "$W" push -q "$G" main; D2=$(git -C "$W" rev-parse HEAD)
  echo Release.entitlements >"$F/prop-CodesignEntitlements"
}
fresh; rel; expect "App_without_rights_ships_as_before" 0 "uploaded $D2"
check_not "no local signature" test -e "$MAC/calls/codesign"; check "one export, the upload" test "$(exports)" -eq 1
check "the unsigned build gets no entitlements, which would need a profile" called dotnet "-p:CodesignEntitlements= "
check "the project is asked about the phone build" called dotnet "-p:Configuration=Release -p:RuntimeIdentifier=ios-arm64 -getProperty:CodesignEntitlements"
fresh; rights aps-environment production; touch "$F/app-framework"; rel; expect "an app with the listed right is published" 0 "uploaded $D2"
check "the local signature holds exactly the list" python3 -I -c 'import plistlib,sys; assert plistlib.load(open(sys.argv[1],"rb")) == {"aps-environment": "production", "com.apple.security.application-groups": ["group.com.example.fixture"]}' "$F/signed-rights.plist"
check "nested code is signed first, then the app" test "$(signings | sed 's#.*/##; s# *$##' | tr '\n' ' ')" = "libSkiaSharp.framework Phone.app "
check "with a local identity, no certificate" test "$(signings | grep -vc -- '--sign - ')" -eq 0
check "a local export to read, then the upload" test "$(exports) $(uploads)" = "2 1"
check "the local export comes first" grep -q export-check <(grep -m 1 -- -exportArchive "$MAC/calls/xcodebuild")
check_not "no id in the new log" grep -rqE "fixtureteam|fixturekey|fixture-issuer" "$R/logs"
for x in "com.apple.developer.associated-domains yes" "aps-environment development"; do
  # shellcheck disable=SC2086  # two words
  fresh; if [ "${x%% *}" = aps-environment ]; then rights $x; else rights aps-environment production $x; fi
  rel; expect "Unknown_right_stops_the_release ($x)" 1 "${x%% *}" "not on the list"; none "$x"; check_not "nothing is built ($x)" grep -q "^build " "$MAC/calls/dotnet"
done
fresh; rights; rel; expect "a file that lacks the listed right stops too" 1 "aps-environment"; none "empty file"
fresh; echo Gone.entitlements >"$F/prop-CodesignEntitlements"; rel; expect "a file that can't be read stops" 1 "Gone.entitlements"; none "no file"
fresh; rights aps-environment production; touch "$F/export-drops"; rel; expect "Dropped_right_stops_the_release" 1 "aps-environment" "exported app"; none "dropped right"
check_not "and it is not marked as maybe up" test -e "$R/state/uploading-sha"
fresh; rights aps-environment production; echo com.apple.developer.extra >"$F/export-adds"; rel; expect "a right the export added stops it" 1 "com.apple.developer.extra"; none "added right"
fresh; rights aps-environment production; echo 70 >"$F/local-export.exit"; rel; expect "a local export that fails uploads nothing" 1 "local export failed"; none "failed local export"
fresh; rights aps-environment production; echo 1 >"$F/msbuild.exit"; rel; expect "a project that can't be asked for its rights stops" 1 "could not read the app's entitlements"; none "failed msbuild"
check_not "nothing is built (failed msbuild)" grep -q "^build " "$MAC/calls/dotnet"
check "the log holds the error msbuild printed to stdout" grep -qs "error MSB4019" "$R"/logs/*/entitlements.log
for x in application-identifier=OTHER.com.example.fixture application-identifier=fixtureteam.x com.apple.developer.team-identifier=OTHER get-task-allow; do
  fresh; rights aps-environment production; echo "$x" >"$F/export-adds"; rel; expect "an exported app with $x stops it" 1 "not on the list: ${x%%=*}"; none "$x"
done
fresh; rights aps-environment production; touch "$F/codesign-silent"; rel; expect "codesign that prints nothing stops it" 1 "could not be read"; none "silent codesign"
for x in PlugIns/Share.appex Extensions/Widget.appex PlugIns Watch/Phone.app AppClips/Clip.app; do
  fresh; echo "$x" >"$F/app-plugin"; rel; expect "an app with an extension ($x) is not published" 1 "extension"; none "$x"
done

echo "== the widget"
WT=$W/src/Sindri/Aw.Sindri.Ui.iOS.Widget/SindriWidget.entitlements.template; mkdir -p "$(dirname "$WT")"; cp "$ROOT/${WT#"$W"/}" "$WT"
with_widget() { fresh; rights aps-environment production; : >"$F/app-widget"; }
with_widget; touch "$F/app-framework"; rel; expect "an app with its widget is published" 0 "uploaded $D2"
check "the widget is signed after the frameworks and before the app" test "$(signings | sed 's#.*/##; s# *$##' | tr '\n' ' ')" = "libSkiaSharp.framework SindriWidget.appex Phone.app "
check "the widget's only right is the shared folder" python3 -I -c 'import plistlib,sys; assert plistlib.load(open(sys.argv[1],"rb")) == {"com.apple.security.application-groups": ["group.com.example.fixture"]}' "$F/signed-widget-rights.plist"
check "the signed and the exported app are verified deeply" test "$(grep -c -- '^--verify --deep --strict ' "$MAC/calls/codesign")" -eq 2
with_widget; touch "$F/codesign-broken"; rel; expect "a signature that does not verify stops it" 1 "does not verify"; none "broken signature"
for x in keychain-access-groups aps-environment get-task-allow application-identifier; do
  with_widget; echo "$x" >"$F/export-widget-adds"; rel; expect "a widget exported with $x stops it" 1 "exported widget" "$x"; none "widget $x"
done
for x in NSExtensionPointIdentifier=com.apple.share-services CFBundleIdentifier=com.example.other CFBundleVersion=1 CFBundleShortVersionString=9.9; do
  with_widget; echo "$x" >"$F/app-widget"; rel; expect "a widget with $x stops it" 1 "${x%%=*}"; none "$x"
done
with_widget; touch "$F/widget-link"; rel; expect "a link inside the widget stops it" 1 "hold a link"; none "widget link"
with_widget; echo Aw.UiDriver.dll >"$F/widget-extra"; rel; expect "the UI driver inside the widget stops it" 1 "UI driver"; none "widget driver"
for x in PlugIns/More.appex Frameworks Nested.app Helper.xpc Watch AppClips; do
  with_widget; echo "$x" >"$F/widget-extra"; rel; expect "a widget that holds $x stops it" 1 "doesn't know"; none "widget with $x"
done
for x in PlugIns/Share.appex PlugIns/notes; do
  with_widget; echo "$x" >"$F/app-plugin"; rel; expect "$x beside the widget stops it" 1 "not uploaded"; none "$x beside"
done
with_widget; rm "$F/app-widget"; rel; expect "a build that lost the widget stops" 1 "has no PlugIns/SindriWidget.appex"; none "lost widget"
fresh; : >"$F/app-widget"; rel; expect "a widget without the app's rights stops before the build" 1 "names no entitlements"; none "no app rights"
# python3, not plutil: the Linux stand-in for plutil only reads
python3 -I -c 'import plistlib,sys; p=sys.argv[1]; d=plistlib.load(open(p,"rb")); d["aps-environment"]="production"; plistlib.dump(d,open(p,"wb"))' "$WT"; with_widget; rel; expect "a widget that asks for notifications stops before the build" 1 "widget's entitlements" "aps-environment"; none "widget aps"
check_not "nothing is built" grep -q "^build " "$MAC/calls/dotnet"
rm "$WT"; git -C "$W" add -A; git -C "$W" commit -qm "no widget"; git -C "$W" push -q "$G" main
fresh; : >"$F/app-widget"; rel; expect "a widget nobody declared stops it" 1 "doesn't know"; none "undeclared widget"
fresh; : >"$W/$(dirname "$P")/Entitlements.plist"; D2=$(commit "$U/e.cs"); rel; expect "a file every build would sign with still stops it" 1 "Entitlements.plist"; none "Entitlements.plist"
rm "$W/$(dirname "$P")/Entitlements.plist"; D2=$(commit "$U/e2.cs")

echo "== a main that stays broken"
fresh; echo 1 >"$F/build.exit"; rel; D2=$(commit "$U/h1.cs"); rel; check_not "quiet for two commits" test -e "$MAC/calls/osascript"
D2=$(commit "$U/h2.cs"); rel; check "three different failing commits give one notification" test "$(cat "$MAC/calls/osascript" 2>/dev/null | wc -l)" -eq 1
D2=$(commit "$U/h3.cs"); rel; check "and the fourth none" test "$(cat "$MAC/calls/osascript" 2>/dev/null | wc -l)" -eq 1
mac_run "$MAC_BASH" "$ROOT/scripts/ios-release-agent.sh" status; expect "status counts the runs, not the commit's" 0 "failures in a row: 4"
echo 0 >"$F/build.exit"; rel; check "a publish clears the count" test ! -e "$R/state/failed-runs"
echo 2 >"$R/state/failed-runs"; rel; expect "nothing to do" 0 "already build"; check "clears it too" test ! -e "$R/state/failed-runs"
echo 2 >"$R/state/failed-runs"; D2=$(commit docs/z.md); rel; expect "nothing the app ships" 0 "nothing the phone app ships changed"; check "clears it as well" test ! -e "$R/state/failed-runs"

echo "== never twice"
fresh; mkdir -p "$R/state"; chmod 500 "$R/state"; rel; expect "a state folder that takes no writes" 1 "could not write the state: nothing is uploaded"; none "unwritable state"; chmod 700 "$R/state"
fresh; touch "$F/cut"; rel; rm "$F/cut"; check "cut off after the upload left" test "$(uploads)" -eq 1; check_not "nothing recorded as published" test -e "$R/state/last-published-sha"
rel; expect "a run cut off after the upload does not upload again" 1 "may already be" "--force"; check "still one upload" test "$(uploads)" -eq 1
rel --force; expect "--force goes on, with the next number" 0 "as build 43"
fresh; cp "$F/export.out" "$T/export.out"; echo 70 >"$F/export.exit"; echo "error: refused" >"$F/export.out"; rel; expect "a refused upload" 1 "the upload failed"; echo 0 >"$F/export.exit"; cp "$T/export.out" "$F/export.out"; rel; expect "a failed upload is still retried" 0 "as build 43"

echo "== a full disk"
fresh; echo 2097152 >"$F/free.kb"; rel; expect "too little room: names the disk" 1 "2 GB free on /Volumes/Fixture"; none "full disk"
check_not "no build" grep -q "^build " "$MAC/calls/dotnet"; check "not counted against the commit" test ! -e "$R/state/failures"; check "but it is a failed run" test "$(state failed-runs)" = 1
rel; rel; check "and three of them notify" test "$(cat "$MAC/calls/osascript" 2>/dev/null | wc -l)" -eq 1; rm "$F/free.kb"; rel; expect "room again: published, no --force" 0 "uploaded $D2"
fresh; conf MIN_FREE_GB 200; rel; expect "MIN_FREE_GB sets the floor" 1 "needs 200"; none "own floor"

echo "== the copy of the code goes"
fresh; rel; check_not "after a publish" test -e "$R/src"
fresh; rel --dry-run; check_not "after a dry run" test -e "$R/src"; check "the logs stay" test -n "$(find "$R/logs" -name build.log)"
fresh; phone 2 0 "N.Red.x"; rel; check_not "after a failure" test -e "$R/src"
fresh; echo TERM >"$F/cut"; rel; rm "$F/cut"; check_not "after a kill" test -e "$R/src"
fresh; mkdir -p "$T/elsewhere"; touch "$T/elsewhere/keep"; echo "$T/elsewhere" >"$F/swap-src"; phone 2 0 "N.Red.x"; rel; rm "$F/swap-src"; check "a link in its place is left alone" test -L "$R/src"; check "and not followed" test -e "$T/elsewhere/keep"; rm -f "$R/src"

echo "== the lock"
fresh; mkdir -p "$R/lock"; sleep 60 & HOLD=$!; { echo $HOLD; LC_ALL=C ps -o lstart= -p $HOLD | tr -s ' ' | sed 's/^ //;s/ $//'; } >"$R/lock/owner"
rel; expect "another release runs" 0 "another release is running"; none locked
{ echo $HOLD; echo "Thu Jan 1 00:00:00 1970"; } >"$R/lock/owner"; rel; expect "a pid that was used again is stale" 0 "as build 42"; check_not "the lock is gone after" test -e "$R/lock"
kill "$HOLD"; wait "$HOLD" 2>/dev/null; HOLD=""

echo "== the hourly agent"
ag() { mac_run "$MAC_BASH" "$ROOT/scripts/ios-release-agent.sh" "$@"; }
PL=$H/Library/LaunchAgents/dev.agentic-workflow.ios-release.plist
fresh; ag install --interval 60; expect "not more than every 5 minutes" 2 "300"; mv "$R/AuthKey.p8" "$T/k"; ag install; expect "no key: installs nothing" 1 "AuthKey.p8"; check_not "no plist" test -e "$PL"; mv "$T/k" "$R/AuthKey.p8"
MB=$H/Library/LaunchAgents/dev.agentic-workflow.macbox.plist
mkdir -p "$H/Library/LaunchAgents"; : >"$MB"; ag install; expect "Install_still_refuses_beside_the_Mac_box" 1 "Mac box" "LET_PR_APPS_READ_MY_RELEASE_KEY=1"; check_not "no plist" test -e "$PL"
conf LET_PR_APPS_READ_MY_RELEASE_KEY 1; ag install; expect "the owner may allow it" 0 "every 3600 s" "WARNING"; conf LET_PR_APPS_READ_MY_RELEASE_KEY 0; rm "$MB"; ag uninstall
mkdir -p "$T/ghonly"; mv "$MAC/bin/gh" "$T/ghonly/gh"; mac_run /usr/bin/env PATH="$T/ghonly:$MAC/bin:$PATH" "$MAC_BASH" "$ROOT/scripts/ios-release-agent.sh" install; expect "install" 0 "every 3600 s"
check_not "the agent takes no gh into its PATH, also where gh is installed" grep -qF "$T/ghonly" "$PL"
check "an hourly agent that does not run at load, with no id in it" python3 -I -c 'import plistlib,sys; b=open(sys.argv[1],"rb").read(); d=plistlib.loads(b); assert d["StartInterval"]==3600 and not d.get("RunAtLoad") and b"fixture" not in b and sys.argv[2] in d["EnvironmentVariables"]["PATH"]' "$PL" "$MAC/bin"
stub() { mac_run /usr/bin/env AW_IOS_RELEASE_HOME="$R" "$MAC_BASH" "$R/bin/ios-release.sh"; }
stub; expect "the agent's stub runs main's own copy" 0 "as build 42"
sed -i.bak '2i\
echo "this is the new copy"' "$W/scripts/ios-release.sh"; rm -f "$W/scripts/ios-release.sh.bak"; N=$(commit docs/y.md); stub; expect "a change on main needs no reinstall" 0 "this is the new copy"
mv "$G" "$G.away"; stub; expect "no network" 1 "could not fetch"; check_not "quiet at first" called osascript "fetch"; stub; stub; stub; check "one notification after three" test "$(grep -c fetch "$MAC/calls/osascript")" -eq 1; mv "$G.away" "$G"
python3 -c "print('x' * 1200000)" >"$R/logs/agent.log"; stub; check "the agent's log is cut" test "$(wc -c <"$R/logs/agent.log")" -lt 300000
for i in $(seq 10 25); do mkdir -p "$R/logs/202001$i-000000-aaaaaaa"; done; commit "$U/z.cs" >"$T/z"; rel; check "the newest 10 run logs stay" test "$(find "$R/logs" -mindepth 1 -maxdepth 1 -type d | wc -l)" -eq 10
ag status; expect "status" 0 "loaded" "uploaded"; ag uninstall; expect "uninstall" 0 "removed"; check_not "no plist" test -e "$PL"; check_not "no agent" test -e "$F/loaded"; check "the key and the state stay" test -s "$R/AuthKey.p8"
finish
