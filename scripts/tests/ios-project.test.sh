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
ok "no file that every build would sign with" "" "$(find "$DIR" -name Entitlements.plist)"
ok "the privacy file is in the app and reads as a plist" 3 "$(grep -c 'BundleResource Include="PrivacyInfo.xcprivacy"' "$PROJ" | grep -qx 1 && python3 -c 'import plistlib,sys; print(len(plistlib.load(open(sys.argv[1],"rb"))["NSPrivacyAccessedAPITypes"]))' "$DIR/PrivacyInfo.xcprivacy")"
ok "the icon the project names is there" AppIcon.png "$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["images"][0]["filename"])' "$DIR/Assets.xcassets/$(sed -n 's:.*<AppIcon>\(.*\)</AppIcon>.*:\1:p' "$PROJ").appiconset/Contents.json")"
ok "the solution doesn't hold it" 0 "$(grep -c 'Ui.iOS' AgenticWorkflow.slnx)"
ok "no workflow builds an iPhone app" "" "$(grep -rnE 'Ui\.iOS|workload (install|restore)|xcodebuild|net[0-9.]+-ios|iossimulator' .github/workflows)"
echo "$PASS passed, 0 skipped, $FAIL failed"; [ "$FAIL" = 0 ]
