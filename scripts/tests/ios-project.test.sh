#!/usr/bin/env bash
# The iPhone head (src/Sindri/Aw.Sindri.Ui.iOS.Host) can't build on Linux, so this reads what a build would take: Debug has the UI driver and the
# screens with made-up data, Release has neither; no signing id is in it; no Linux build and no workflow sees it.
# Run: bash scripts/tests/ios-project.test.sh
set -uo pipefail
cd "$(cd "$(dirname "$0")/../.." && pwd)" || exit 2
PASS=0; FAIL=0
ok() { if [ "$2" = "$3" ]; then PASS=$((PASS + 1)); echo "  ok   $1"; else FAIL=$((FAIL + 1)); echo "  FAIL $1: expected $2, got $3"; fi; }
DIR=src/Sindri/Aw.Sindri.Ui.iOS.Host; PROJ=$DIR/Aw.Sindri.Ui.iOS.Host.csproj
python3 - "$PROJ" > /dev/null <<'PY' || { echo "  FAIL the project is not readable XML"; exit 1; }
import sys, xml.etree.ElementTree as t
t.parse(sys.argv[1])
PY
# The items of one configuration, by their conditions in the project file. Evaluating it with MSBuild needs the ios workload.
items() { python3 - "$PROJ" "$1" <<'PY'
import sys, xml.etree.ElementTree as t
debug = sys.argv[2] == "Debug"
known = {"'$(Configuration)' == 'Debug'": debug, "'$(Configuration)' != 'Debug'": not debug}
for g in t.parse(sys.argv[1]).getroot().findall("ItemGroup"):
    c = g.get("Condition")
    if c is not None and c not in known: sys.exit(f"a condition this test doesn't read: {c}")
    if c is None or known[c]:
        for i in g: print(i.tag, i.get("Include") or "-" + (i.get("Remove") or ""))
PY
}
DEBUG=$(items Debug) || FAIL=$((FAIL + 1)); RELEASE=$(items Release) || FAIL=$((FAIL + 1))
count() { grep -cF -- "$2" <<< "$1"; }
ok "Debug has the UI driver" 1 "$(count "$DEBUG" Aw.UiDriver.Avalonia.csproj)"
ok "Release has no UI driver" 0 "$(count "$RELEASE" Aw.UiDriver.Avalonia.csproj)"
ok "Debug compiles the made-up screens" 0 "$(count "$DEBUG" 'Compile -Fixtures/**')"
ok "Release leaves the made-up screens out" 1 "$(count "$RELEASE" 'Compile -Fixtures/**')"
ok "AW_PHONE_FIXTURE is read in Fixtures only" "$DIR/Fixtures/DebugStart.cs" "$(grep -rl '"AW_PHONE_FIXTURE"' src --include=*.cs | sort | tr '\n' ' ' | sed 's/ $//')"
# Every use of Fixtures outside its folder sits between '#if DEBUG' and '#endif'.
ok "the app names Fixtures only in DEBUG" "" "$(find "$DIR" -name '*.cs' -not -path '*/Fixtures/*' -exec awk '/^#if DEBUG/{d=1} /^#endif/{d=0} /Fixtures/&&!d{print FILENAME":"FNR}' {} +)"
ok "no signing id, certificate or profile" "" "$(grep -rnoE 'CodesignKey|CodesignProvision|CodesignTeamId|TeamIdentifier|\b[A-Z0-9]{10}\.[a-z]+\.' "$DIR")"
ok "the bundle id is a placeholder" 1 "$(grep -c '>com.example.sindri<' "$PROJ")"
ok "the version and the bundle id are not in Info.plist" "" "$(grep -oE 'CFBundle(Identifier|Version|ShortVersionString)' "$DIR/Info.plist")"
ok "only the simulator gets the entitlements" 1 "$(grep -c "<CodesignEntitlements Condition=\"\$(RuntimeIdentifier.StartsWith('iossimulator'))\">Simulator.entitlements<" "$PROJ")"
# The right for notifications: a Release build for a phone names it, and no other build does. A simulator build keeps its own file.
PHONE=$(cat <<'X'
<CodesignEntitlements Condition="'$(Configuration)' == 'Release' And '$(RuntimeIdentifier)' == 'ios-arm64'">Release.entitlements<
X
)
ok "a Release phone build gets the release's entitlements" 1 "$(grep -cF -- "$PHONE" "$PROJ")"
ok "and no other build gets any" 2 "$(grep -c '<CodesignEntitlements' "$PROJ")"
# With no profile the iOS SDK warns about the right (MT7139), and warnings are errors here: the unsigned build turns the SDK's check off.
# A build that signs keeps the check and still asks for a profile.
OFF=$(cat <<'X'
<ValidateEntitlements Condition="'$(Configuration)' == 'Release' And '$(RuntimeIdentifier)' == 'ios-arm64' And '$(EnableCodeSigning)' == 'false'">disable<
X
)
ok "an unsigned Release phone build does not check the rights against a profile" 1 "$(grep -cF -- "$OFF" "$PROJ")"
ok "and no other build turns that check off" 1 "$(grep -c '<ValidateEntitlements' "$PROJ")"
ok "only the simulator asks for no profile" 1 "$(grep -c '<CodesignRequireProvisioningProfile' "$PROJ")"
ok "they are exactly the rights the release signs" same "$(python3 -c 'import json,plistlib,re,sys
want = json.loads(re.search(r"^RIGHTS=\x27(.*)\x27$", open("scripts/ios-release.sh").read(), re.M).group(1))
print("same" if plistlib.load(open(sys.argv[1], "rb")) == want else "differ")' "$DIR/Release.entitlements" 2>&1 | tail -1)"
ok "no file that every build would sign with" "" "$(find "$DIR" -name Entitlements.plist)"
ok "the privacy file is in the app and reads as a plist" 3 "$([ "$(grep -c 'BundleResource Include="PrivacyInfo.xcprivacy"' "$PROJ")" = 1 ] && python3 -c 'import plistlib,sys; print(len(plistlib.load(open(sys.argv[1],"rb"))["NSPrivacyAccessedAPITypes"]))' "$DIR/PrivacyInfo.xcprivacy")"
# The icon: the project names the set, takes the catalog, and the one image is 1024x1024 with no transparency (the App Store refuses anything else).
icon() { python3 - "$1" <<'PY'
import json, os, struct, sys
s = sys.argv[1]
try:
    name = [i["filename"] for i in json.load(open(os.path.join(s, "Contents.json")))["images"] if i.get("size") == "1024x1024"][0]
    b = open(os.path.join(s, name), "rb").read()
    w, h, _, colour = struct.unpack(">IIBB", b[16:26])
    alpha = colour in (4, 6) or b"tRNS" in b
    print("ok" if b[:8] == b"\x89PNG\r\n\x1a\n" and (w, h) == (1024, 1024) and not alpha else f"{w}x{h} colour {colour}")
except (OSError, KeyError, IndexError, ValueError, struct.error) as e:
    print("missing", type(e).__name__)
PY
}
ok "the app has its icon, 1024x1024 without transparency" ok "$(icon "$DIR/Assets.xcassets/AppIcon.appiconset")"
ok "the project names the icon set" 1 "$(grep -c '<AppIcon>AppIcon</AppIcon>' "$PROJ")"
ok "the icon is in the app" 1 "$(grep -c 'ImageAsset Include="Assets.xcassets/' "$PROJ")"
ok "the solution doesn't hold it" 0 "$(grep -c 'Ui.iOS' AgenticWorkflow.slnx)"
ok "no workflow builds an iPhone app" "" "$(grep -rnE 'Ui\.iOS|workload (install|restore)|xcodebuild|net[0-9.]+-ios|iossimulator' .github/workflows)"
# Fixtures/PhoneFixtures.cs is compiled into the phone tests and into the app. A project that shows its internals to the tests only builds on Linux and breaks on the Mac.
for p in $(grep -rlF 'InternalsVisibleTo Include="Aw.Sindri.Ui.Phone.Tests"' src --include='*.csproj' | sort); do
  ok "$(basename "$p" .csproj) shows the app what it shows the phone tests" 1 "$(grep -cF 'InternalsVisibleTo Include="Aw.Sindri.Ui.iOS.Host"' "$p")"
done
echo "$PASS passed, 0 skipped, $FAIL failed"; [ "$FAIL" = 0 ]
