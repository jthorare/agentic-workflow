#!/usr/bin/env bash
# scripts/ios-release*.sh, ios-asc.mjs and ios-ship-paths.mjs against stub Mac tools, a stub gh, a real git repo as "GitHub" and a
# fake App Store Connect on loopback: which commit is published, what stops it, build numbers, retries, the lock, the key's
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
echo "url.$G.insteadOf=https://github.com/acme/app.git" >"$F/insteadof"; unset GIT_CONFIG_GLOBAL
commit() { mkdir -p "$W/$(dirname "$1")"; echo "$RANDOM$RANDOM" >>"$W/$1"; git -C "$W" add -A; git -C "$W" commit -qm "$1"; git -C "$W" push -q "$G" main; git -C "$W" rev-parse HEAD; }
ci() { # ci SHA STATUS CONCLUSION [NAME] [APP]
  jq -n --arg s "$2" --arg c "$3" --arg n "${4:-CI result}" --arg a "${5:-github-actions}" '{check_runs:[{name:"Other job",app:{slug:"github-actions"},status:"completed",conclusion:"failure"},{name:$n,app:{slug:$a},status:$s,conclusion:(if $c == "" then null else $c end)}]}' >"$F/gh/repos_acme_app_commits_$1_check_runs.json"
}
green() { ci "$1" completed success; }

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
full_conf() { printf 'REPO=acme/app\nAPPLE_TEAM_ID=fixtureteam\nASC_KEY_ID=fixturekey\nASC_ISSUER_ID=fixture-issuer\nBUNDLE_ID=com.example.fixture\nITSAppUsesNonExemptEncryption=false\n' >"$R/release.conf"; chmod 600 "$R/release.conf"; }
full_conf; echo "** EXPORT SUCCEEDED ** Upload succeeded, team fixtureteam key fixturekey fixture-issuer" >"$F/export.out"
rel() { mac_run "$MAC_BASH" "$ROOT/scripts/ios-release.sh" "$@"; }
state() { cat "$R/state/$1" 2>/dev/null; }
uploads() { grep -c -- -exportArchive "$MAC/calls/xcodebuild" 2>/dev/null || true; }
none() { check "$1: nothing uploaded" test "$(uploads)" -eq 0 2>/dev/null; }
fresh() { rm -rf "$R/state" "$R/lock" "$F/asc.calls" "$F/asc.500"; rm -f "$F"/gh/repos*; calls_reset; full_conf; echo 0 >"$F/build.exit"; echo 0 >"$F/export.exit"; touch "$MAC/calls/xcodebuild"; }

A=$(commit "$U/a.cs")
echo "== dry run"
fresh; ci "$A" completed failure; rel --dry-run; expect "red CI: says it would stop, and still shows the rest" 0 "CI is red at $A" "would stop here" "would upload"
none "dry run"; check_not "no App Store Connect" test -e "$F/asc.calls"; check_not "no state" test -e "$R/state/last-build-number"
check "it builds the real thing, unsigned" called dotnet "-c Release -p:RuntimeIdentifier=ios-arm64 -p:EnableCodeSigning=false"
for x in Aw.UiDriver.Avalonia.dll Aw.UiDriver.Core.aotdata.arm64; do
  fresh; green "$A"; echo "$x" >"$F/app-extra"; rel; expect "an app with the UI driver in it ($x) is not published" 1 "UI driver"; none "$x"
  rel --dry-run; expect "and a dry run says it too ($x)" 1 "UI driver"; rm "$F/app-extra"
done
fresh; ci "$A" completed failure
mv "$R" "$T/R"; green "$A"; echo "url.$G.insteadOf=https://github.com/jthorare/agentic-workflow.git" >>"$F/insteadof"; cp "$F/gh/repos_acme_app_commits_${A}_check_runs.json" "$F/gh/repos_jthorare_agentic_workflow_commits_${A}_check_runs.json"
rel --dry-run; expect "works before any setup, and names what is missing" 0 "release.conf" "AuthKey.p8" "would upload"; rm -rf "$R"; mv "$T/R" "$R"

echo "== Apple's encryption question is the owner's to answer"
unset_answer() { sed -i.bak '/^ITSApp/d' "$R/release.conf"; rm -f "$R/release.conf.bak"; }
fresh; green "$A"; unset_answer; rel; expect "not answered: nothing is published" 1 "ITSAppUsesNonExemptEncryption is not set"; none "no answer"
check_not "no build" grep -q "^build " "$MAC/calls/dotnet"; check_not "no App Store Connect" test -e "$F/asc.calls"; rel --force --build 50; expect "no flag skips it" 1 "is not set"; none "with flags"
rel --dry-run; expect "a dry run goes on and names it" 0 "would upload" "ITSAppUsesNonExemptEncryption is not set"
fresh; green "$A"; conf ITSAppUsesNonExemptEncryption ask; rel; expect "ask: published, and it says where to answer" 0 "uploaded $A" "App Store Connect"
check "the app then holds no answer of its own" test -z "$(grep -a ITSAppUsesNonExemptEncryption "$F/last-app.plist" 2>/dev/null)"; check "it looked at the uploaded app" test -s "$F/last-app.plist"
fresh; green "$A"; echo '<key>ITSAppUsesNonExemptEncryption</key><true/>' >"$F/app-plist"; conf ITSAppUsesNonExemptEncryption ask; rel; expect "ask, but the project answers: stops" 1 "say different things"; none "ask and an answer"; rm "$F/app-plist"
fresh; green "$A"; conf ITSAppUsesNonExemptEncryption maybe; rel; expect "only true, false or ask" 1 "must be true, false or ask"; none "bad answer"
fresh; green "$A"; echo '<key>ITSAppUsesNonExemptEncryption</key><true/>' >"$F/app-plist"; rel; expect "the project says otherwise: stops" 1 "say different things"; none "two answers"; rm "$F/app-plist"

echo "== the build gets no key"
fresh; green "$A"; rel; expect "published" 0 "uploaded $A"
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
check "that is all the restore has more than the build" test "$(diff "$F/last-profile" "$F/restore-profile" | grep -c '^[<>]')" -eq 2
for p in last-profile restore-profile; do for d in "$H/Library/Keychains" /Library/Keychains; do check "$p denies the files of ${d#"$H"}" grep -qF "(deny file-read* file-write* (subpath \"$d\"))" "$F/$p"; done; done
check "a package cache of its own" grep -qx "NUGET_PACKAGES=$R/nuget" "$MAC/env/dotnet"
fresh; green "$A"; touch "$F/sandbox-open"; rel; expect "Seatbelt that stops nothing: nothing is built" 1 "Seatbelt"; none "open sandbox"; check_not "no build" grep -q "^build " "$MAC/calls/dotnet"; rm "$F/sandbox-open"
for p in build.sb restore.sb; do
  fresh; green "$A"; echo $p >"$F/profile-breaks"; rel; expect "$p does not run: nothing is built" 1 "does not run here"; none "$p"; check_not "no restore either ($p)" grep -q "^restore " "$MAC/calls/dotnet"
done; rm "$F/profile-breaks"
fresh; green "$A"; touch "$F/keychains-open"; rel; expect "a keychain folder the build could list: nothing is built" 1 "from the keychains"; none "open keychains"; check_not "no restore either" grep -q "^restore " "$MAC/calls/dotnet"; rm "$F/keychains-open"
fresh; green "$A"; echo "x.csproj : error NU1301: no answer" >"$F/restore.out"; rel; expect "packages that don't restore" 1 "did not restore" "NU1301"; none "no packages"; check_not "no build" grep -q "^build " "$MAC/calls/dotnet"; rm "$F/restore.out"
fresh; green "$A"; touch "$F/app-link"; rel; expect "a link in the built app is not uploaded" 1 "link"; none "a link"; rm "$F/app-link"

echo "== only a green commit of main"
fresh; ci "$A" completed failure; rel; expect "red" 0 "not published: CI is red at $A"; none red
check_not "and builds nothing" grep -q "^build " "$MAC/calls/dotnet"; check "one notification" test "$(wc -l <"$MAC/calls/osascript")" -eq 1; rel; check "not one an hour" test "$(wc -l <"$MAC/calls/osascript")" -eq 1
fresh; ci "$A" completed cancelled; rel; expect "a cancelled run, such as a replaced commit's, is not called red" 0 "not published: CI was cancelled at $A"; check_not "and notifies nobody" test -e "$MAC/calls/osascript"
for c in cancelled timed_out skipped neutral action_required startup_failure; do fresh; ci "$A" completed $c; rel; none "$c"; done
fresh; ci "$A" in_progress ""; rel; expect "still running" 0 "not published"; none "still running"
fresh; echo '{"total_count":0,"check_runs":[]}' >"$F/gh/repos_acme_app_commits_${A}_check_runs.json"; rel; expect "no CI at all" 0 "not published"; none "no CI"
fresh; ci "$A" completed success "Other"; rel; none "the required check is missing"
fresh; ci "$A" completed success "CI result" some-app; rel; none "a check of the same name from another app"
fresh; green "$A"; jq '.check_runs += [{name:"CI result",app:{slug:"github-actions"},status:"completed",conclusion:"failure"}]' "$F/gh/repos_acme_app_commits_${A}_check_runs.json" >"$T/j"; cp "$T/j" "$F/gh/repos_acme_app_commits_${A}_check_runs.json"; rel; none "two runs of the check, one red"
fresh; green "$A"; echo 1 >"$F/api.exit"; rel; expect "GitHub does not answer" 1 "could not read CI"; none "no answer"; rm "$F/api.exit"
fresh; green "$A"; conf REQUIRED_CHECKS "CI result|Second"; rel; none "one of two required checks missing"
fresh; ci "$A" completed failure; rel --force; none "--force does not skip CI"

echo "== publish"
fresh; green "$A"; rel; expect "green" 0 "uploaded $A as build 42"; check "one upload" test "$(uploads)" -eq 1
check "state" test "$(state last-published-sha) $(state last-build-number)" = "$A 42"
check "unsigned build with the id and number" called dotnet "-p:EnableCodeSigning=false -p:ApplicationId=com.example.fixture -p:ApplicationVersion=42"
check_not "the build's environment has no id and no key" grep -qiE "fixtureteam|fixturekey|fixture-issuer|aw-ios-release/Auth|ASC_" "$MAC/env/dotnet"
check "the key goes to the export only" test "$(grep -rl "AuthKey.p8" "$MAC/calls" "$MAC/env" | xargs -n1 basename | sort -u | tr '\n' ' ')" = "xcodebuild "
check "the archive holds the app" grep -q "ApplicationPath" "$F/last-archive.txt"
fresh; green "$A"; touch "$F/archive-leftover"; rel; expect "published over what the build left at the archive's name" 0 "uploaded $A"
check_not "none of it goes into the release" grep -q Leftover.app "$F/last-archive.txt"; rm "$F/archive-leftover"
check "the uploaded app carries the owner's answer" python3 -I -c 'import plistlib,sys; assert plistlib.load(open(sys.argv[1],"rb"))["ITSAppUsesNonExemptEncryption"] is False' "$F/last-app.plist"
check_not "no id in any log" grep -rqE "fixtureteam|fixturekey|fixture-issuer" "$R/logs"; check "but the log is there" grep -rq "Upload succeeded" "$R/logs"
check_not "no export options left" test -n "$(find "$R/logs" -name ExportOptions.plist)"
rel; expect "one commit, one build" 0 "already build 42"; check "no second upload" test "$(uploads)" -eq 1
B=$(commit docs/x.md); green "$B"; rel; expect "a commit the app does not ship" 0 "nothing the phone app ships changed"; check "is not uploaded" test "$(uploads)" -eq 1
C=$(commit src/Kernel/k.cs); green "$C"; rel; expect "a project two references away does ship; never below the last number" 0 "uploaded $C as build 43"
D=$(commit assets/logo.txt); green "$D"; rel; expect "so does a file linked from outside" 0 "uploaded $D as build 44"
E=$(commit "$U/e.cs"); ci "$E" in_progress ""; rel; expect "CI still runs on the newest" 0 "skipped $E: CI has not finished" "not published: CI has not finished at $E" "build 44"
D2=$(commit "$U/f.cs"); ci "$D2" in_progress ""; green "$E"; rel; expect "the newest green one goes" 0 "skipped $D2: CI has not finished" "uploaded $E as build 45"
ci "$D2" completed failure; rel; expect "red again, and what is published is not published twice" 0 "not published: CI is red at $D2"; check "no upload" test "$(uploads)" -eq 4
X1=$(commit "$U/g.cs"); X2=$(commit "$U/h.cs"); X3=$(commit "$U/i.cs"); green "$X1"; ci "$X2" completed failure; ci "$X3" completed cancelled
rel; expect "red commits are walked past" 0 "skipped $X3: CI was cancelled" "skipped $X2: CI is red" "uploaded $X1 as build 46"
lacks "a commit below the chosen one is not looked at" "skipped $D2"
green "$D2"; rel; expect "never back to before the last published" 0 "not published: CI was cancelled at $X3"; rel --force; expect "nor with --force" 0 "not published: CI was cancelled at $X3"
ci "$X3" in_progress ""; rel; expect "the reason is the newest commit's" 0 "not published: CI has not finished at $X3"; check "no upload in all that" test "$(uploads)" -eq 5
green "$X2"; echo 1 >"$F/api.exit"; rel; expect "no answer is not walked past" 1 "could not read CI of $X3"; rm "$F/api.exit"; green "$X3"; D2=$X3
conf APP_PATHS "docs"; green "$D2"; rel; expect "APP_PATHS replaces the list" 0 "nothing the phone app ships changed"
fresh; mkdir -p "$R/state"; echo 0123456789012345678901234567890123456789 >"$R/state/last-published-sha"; green "$D2"; rel; expect "the last published commit is not in main: stops" 1 "is not in main"; none "rewritten main"

echo "== failures"
fresh; green "$D2"; echo 1 >"$F/build.exit"; echo "/x/A.cs(1,1): error CS1002: x" >"$F/build.out"; rel; expect "a failed build" 1 "error CS1002"; check_not "quiet the first time" test -e "$MAC/calls/osascript"
rel; rel; expect "the third" 1 "3 times"; check "one notification" test "$(wc -l <"$MAC/calls/osascript")" -eq 1
calls_reset; rel; expect "then it waits for a new commit" 0 "gave up on"; check_not "without building" grep -q "^build " "$MAC/calls/dotnet"; check_not "or notifying" test -e "$MAC/calls/osascript"
echo 0 >"$F/build.exit"; echo ok >"$F/build.out"; rel --force; expect "--force tries again" 0 "uploaded $D2 as build 42"; check "and clears the count" test ! -e "$R/state/failures"
fresh; green "$D2"; echo "** EXPORT SUCCEEDED **" >"$F/export.out"; rel; expect "exit 0 without Upload succeeded is a failure" 1 "no \"Upload succeeded\""; check_not "not published" test -e "$R/state/last-published-sha"
check "its number is spent" test "$(state last-build-number)" = 42; echo "Upload succeeded" >"$F/export.out"; rel; expect "the retry takes the next" 0 "as build 43"
fresh; green "$D2"; echo 70 >"$F/export.exit"; rel; expect "a refused upload" 1 "upload"; echo 0 >"$F/export.exit"
fresh; green "$D2"; touch "$F/asc.500"; rel; expect "App Store Connect is down" 1 "500"; none "ASC down"; rm "$F/asc.500"
fresh; green "$D2"; touch "$F/asc.elsewhere"; rel; expect "a next page on another host is not followed" 1 "another host"; rm "$F/asc.elsewhere"
fresh; green "$D2"; echo com.example.other >"$T/x"; conf BUNDLE_ID com.example.other; rel; expect "an app Apple does not know" 1 "no app with"; none "unknown app"
fresh; green "$D2"; echo Entitlements.plist >"$F/prop-CodesignEntitlements"; rel; expect "entitlements would be lost: stops" 1 "entitlements"; none entitlements; rm "$F/prop-CodesignEntitlements"
fresh; green "$D2"; echo 27.1 >"$F/xcode"; rel; expect "another Xcode" 1 "needs Xcode 27.0"; none Xcode; echo 27.0 >"$F/xcode"
fresh; green "$D2"; chmod 644 "$R/AuthKey.p8"; rel; expect "a key others can read" 1 "chmod 600"; none "open key"; chmod 600 "$R/AuthKey.p8"
fresh; green "$D2"; chmod 755 "$R"; rel; expect "a folder others can read" 1 "chmod 700"; chmod 700 "$R"
fresh; green "$D2"; conf BUNDLE_ID short; rel; expect "a bundle id with no dot, next to an app whose id starts with it" 0 "uploaded $D2 as build 42"
fresh; green "$D2"; conf BUNDLE_ID short.oth; rel; expect "the start of another app's id is not that app" 1 "no app with"; none "another app"
fresh; green "$D2"; conf BUNDLE_ID 'x;touch '"$T"'/ran'; rel; expect "a value that is no bundle id" 1 "BUNDLE_ID"; check_not "never runs" test -e "$T/ran"
fresh; green "$D2"; mkdir -p "$R/state"; echo 41 >"$R/state/last-build-number"; rel --build 41; expect "--build below the last is refused" 2 "not above"; rel --build 50; expect "--build above" 0 "as build 50"
fresh; green "$D2"; mkdir -p "$R/state"; echo broken >"$R/state/last-build-number"; rel; expect "a broken last number stops it" 1 "last-build-number"; none "broken number"
rel --nope; expect "usage" 2 "usage"

echo "== the lock"
fresh; green "$D2"; mkdir -p "$R/lock"; sleep 60 & HOLD=$!; { echo $HOLD; LC_ALL=C ps -o lstart= -p $HOLD | tr -s ' ' | sed 's/^ //;s/ $//'; } >"$R/lock/owner"
rel; expect "another release runs" 0 "another release is running"; none locked
{ echo $HOLD; echo "Thu Jan 1 00:00:00 1970"; } >"$R/lock/owner"; rel; expect "a pid that was used again is stale" 0 "as build 42"; check_not "the lock is gone after" test -e "$R/lock"
kill "$HOLD"; wait "$HOLD" 2>/dev/null; HOLD=""

echo "== the hourly agent"
ag() { mac_run "$MAC_BASH" "$ROOT/scripts/ios-release-agent.sh" "$@"; }
PL=$H/Library/LaunchAgents/dev.agentic-workflow.ios-release.plist
fresh; ag install --interval 60; expect "not more than every 5 minutes" 2 "300"; mv "$R/AuthKey.p8" "$T/k"; ag install; expect "no key: installs nothing" 1 "AuthKey.p8"; check_not "no plist" test -e "$PL"; mv "$T/k" "$R/AuthKey.p8"
MB=$H/Library/LaunchAgents/dev.agentic-workflow.macbox.plist
mkdir -p "$H/Library/LaunchAgents"; : >"$MB"; ag install; expect "the box runs as this user: no hourly release" 1 "Mac box" "LET_PR_APPS_READ_MY_RELEASE_KEY=1"; check_not "no plist" test -e "$PL"
conf LET_PR_APPS_READ_MY_RELEASE_KEY 1; ag install; expect "the owner may allow it" 0 "every 3600 s" "WARNING"; conf LET_PR_APPS_READ_MY_RELEASE_KEY 0; rm "$MB"; ag uninstall
ag install; expect "install" 0 "every 3600 s"
check "an hourly agent that does not run at load, with no id in it" python3 -I -c 'import plistlib,sys; b=open(sys.argv[1],"rb").read(); d=plistlib.loads(b); assert d["StartInterval"]==3600 and not d.get("RunAtLoad") and b"fixture" not in b and sys.argv[2] in d["EnvironmentVariables"]["PATH"]' "$PL" "$MAC/bin"
stub() { mac_run /usr/bin/env AW_IOS_RELEASE_HOME="$R" "$MAC_BASH" "$R/bin/ios-release.sh"; }
green "$D2"; stub; expect "the agent's stub runs main's own copy" 0 "as build 42"
sed -i.bak '2i\
echo "this is the new copy"' "$W/scripts/ios-release.sh"; rm -f "$W/scripts/ios-release.sh.bak"; N=$(commit docs/y.md); green "$N"; stub; expect "a change on main needs no reinstall" 0 "this is the new copy"
mv "$G" "$G.away"; stub; expect "no network" 1 "could not fetch"; check_not "quiet at first" called osascript "fetch"; stub; stub; stub; check "one notification after three" test "$(grep -c fetch "$MAC/calls/osascript")" -eq 1; mv "$G.away" "$G"
python3 -c "print('x' * 1200000)" >"$R/logs/agent.log"; stub; check "the agent's log is cut" test "$(wc -c <"$R/logs/agent.log")" -lt 300000
for i in $(seq 10 25); do mkdir -p "$R/logs/202001$i-000000-aaaaaaa"; done; green "$N"; commit "$U/z.cs" >"$T/z"; green "$(cat "$T/z")"; rel; check "the newest 10 run logs stay" test "$(find "$R/logs" -mindepth 1 -maxdepth 1 -type d | wc -l)" -eq 10
ag status; expect "status" 0 "loaded" "uploaded"; ag uninstall; expect "uninstall" 0 "removed"; check_not "no plist" test -e "$PL"; check_not "no agent" test -e "$F/loaded"; check "the key and the state stay" test -s "$R/AuthKey.p8"
finish
