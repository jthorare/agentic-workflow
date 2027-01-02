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
ok "device Release uses Mono AOT without the slow LLVM pass" false "$(python3 - "$PROJ" <<'PY'
import sys, xml.etree.ElementTree as t
for item in t.parse(sys.argv[1]).iter("MtouchUseLlvm"):
    if item.get("Condition") == "'$(Configuration)' == 'Release' And '$(RuntimeIdentifier)' == 'ios-arm64'":
        print(item.text)
PY
)"
ok "AW_PHONE_FIXTURE is read in Fixtures only" "$DIR/Fixtures/DebugStart.cs" "$(grep -rl '"AW_PHONE_FIXTURE"' src --include=*.cs | sort | tr '\n' ' ' | sed 's/ $//')"
# Every use of Fixtures outside its folder sits between '#if DEBUG' and '#endif'.
ok "the app names Fixtures only in DEBUG" "" "$(find "$DIR" -name '*.cs' -not -path '*/Fixtures/*' -exec awk '/^#if DEBUG/{d=1} /^#endif/{d=0} /Fixtures/&&!d{print FILENAME":"FNR}' {} +)"
ok "no signing id, certificate or profile" "" "$(grep -rnoE 'CodesignKey|CodesignProvision|CodesignTeamId|TeamIdentifier|\b[A-Z0-9]{10}\.[a-z]+\.' "$DIR" src/Sindri/Aw.Sindri.Ui.iOS.Widget)"
ok "the bundle id is a placeholder" 1 "$(grep -c '>com.example.sindri<' "$PROJ")"
ok "the version and the bundle id are not in Info.plist" "" "$(grep -oE 'CFBundle(Identifier|Version|ShortVersionString)' "$DIR/Info.plist")"
# AvaloniaAppDelegate supplies the scene delegate and its unnamed configuration at connection time.
ok "iOS 27 uses Avalonia's single scene" yes "$(python3 - "$DIR/Info.plist" <<'PY'
import plistlib, sys
with open(sys.argv[1], "rb") as f:
    scene = plistlib.load(f).get("UIApplicationSceneManifest", {})
if scene.get("UIApplicationSupportsMultipleScenes") is False and not scene.get("UISceneConfigurations"):
    print("yes")
PY
)"
ok "only the simulator gets the entitlements" 1 "$(grep -c "<CodesignEntitlements Condition=\"\$(RuntimeIdentifier.StartsWith('iossimulator'))\">Simulator.entitlements.template<" "$PROJ")"
ok "the phone's Release build names its rights" Release.entitlements.template "$(python3 - "$PROJ" <<'PY'
import sys, xml.etree.ElementTree as t
for item in t.parse(sys.argv[1]).iter("CodesignEntitlements"):
    if item.get("Condition") == "'$(Configuration)' == 'Release' And '$(RuntimeIdentifier)' == 'ios-arm64'":
        print(item.text)
PY
)"
ok "the rights are the release's own list" yes "$(python3 - "$DIR/Release.entitlements.template" "$(sed -n "s/^RIGHTS='\(.*\)'$/\1/p" scripts/ios-release.sh)" <<'PY'
import json, plistlib, sys
with open(sys.argv[1], "rb") as f:
    print("yes" if plistlib.load(f) == json.loads(sys.argv[2]) else "no")
PY
)"
# What the tabs showed last is work data: the shared code asks for both, and only this adapter can do them.
ok "snapshots are written with complete file protection" 1 "$(grep -c 'NSDataWritingOptions.Atomic | NSDataWritingOptions.FileProtectionComplete,' "$DIR/Adapters/ProtectedFiles.cs")"
ok "snapshots stay out of backups" 1 "$(grep -c 'SetResource(NSUrl.IsExcludedFromBackupKey, NSNumber.FromBoolean(value: true), out' "$DIR/Adapters/ProtectedFiles.cs")"
ok "the app keeps its snapshots there" 1 "$(grep -c 'IProtectedFiles? Snapshots { get; } = new ProtectedFiles();' "$DIR/Adapters/PhoneFile.cs")"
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
ok "Swift bridge is statically linked with bundled metadata" yes "$(python3 - "$PROJ" <<'PY'
import sys, xml.etree.ElementTree as t
project = t.parse(sys.argv[1])
symbol = project.find("./ItemGroup/ReferenceNativeSymbol[@Include='sindri_intents_register']")
target = project.find("./Target[@Name='BuildSwiftIntents']")
if target is not None:
    native = target.find("./ItemGroup/NativeReference")
    metadata = target.find("./ItemGroup/BundleResource")
    if (symbol is not None and symbol.get("SymbolType") == "Function" and symbol.get("SymbolMode") is None
            and native is not None and native.get("Include", "").endswith("libSindriIntents.a")
            and native.get("ForceLoad") == "true" and "-framework AppIntents" in native.get("LinkerFlags", "")
            and metadata is not None and "Metadata.appintents/" in metadata.get("LogicalName", "")):
        print("yes")
PY
)"
ok "only the simulator's and the release's entitlements, both as templates" "Release.entitlements.template Simulator.entitlements.template" \
  "$(find "$DIR" -name '*.entitlements*' -exec basename {} \; | sort | tr '\n' ' ' | sed 's/ $//')"
WIDGET=src/Sindri/Aw.Sindri.Ui.iOS.Widget
ok "the widget's only right is the shared folder, and the release agrees" yes "$(python3 - "$WIDGET/SindriWidget.entitlements.template" "$(sed -n "s/^WIDGET_RIGHTS='\(.*\)'$/\1/p" scripts/ios-release.sh)" <<'PY'
import json, plistlib, sys
with open(sys.argv[1], "rb") as f:
    got = plistlib.load(f)
print("yes" if got == json.loads(sys.argv[2]) == {"com.apple.security.application-groups": ["group.@BUNDLE_ID@"]} else "no")
PY
)"
ok "the simulator keeps the app's keys out of the folder it shares with the widget" @BUNDLE_ID@ \
  "$(python3 -c 'import plistlib,sys; print(plistlib.load(open(sys.argv[1],"rb"))["application-identifier"])' "$DIR/Simulator.entitlements.template")"
ok "no template names a real bundle id" "" "$(grep -rn '<string>group\.' "$DIR" "$WIDGET" | grep -v '>group\.@BUNDLE_ID@<')"
ok "the widget is a WidgetKit extension that leaves its ids and versions to the build" yes "$(python3 - "$WIDGET/Info.plist" <<'PY'
import plistlib, sys
with open(sys.argv[1], "rb") as f:
    info = plistlib.load(f)
ok = info["NSExtension"] == {"NSExtensionPointIdentifier": "com.apple.widgetkit-extension"} and not info.keys() & {"CFBundleIdentifier", "CFBundleVersion", "CFBundleShortVersionString"}
print("yes" if ok else "no")
PY
)"
ok "no other app can open Sindri with a link" "" "$(grep -rnE 'CFBundleURLTypes|widgetURL|sindri://' "$DIR" "$WIDGET")"
ok "the only background mode is the silent notification" "remote-notification" "$(python3 -c 'import plistlib,sys; print(" ".join(plistlib.load(open(sys.argv[1],"rb"))["UIBackgroundModes"]))' "$DIR/Info.plist")"
ok "a widget's button carries no text" "computerId door expiresAt nonce" "$(sed -n '/^struct WidgetDoor/,/^}/s/^    let \([a-zA-Z]*\):.*/\1/p' "$WIDGET/Shared/WidgetDoorIntents.swift" | sort | tr '\n' ' ' | sed 's/ $//')"
ok "the doors are the ones the app knows" "$(sed -n 's/.*internal const string [A-Za-z]* = "\(.*\)";/\1/p' src/Sindri/Aw.Sindri.Ui.Phone/Widgets/WidgetDoor.cs | sort | tr '\n' ' ')" \
  "$(sed -n 's/.*case needsYou = "\([a-z-]*\)", \(.*\)/\1, \2/p' "$WIDGET/Shared/WidgetDoorIntents.swift" | tr -d ' ' | tr ',' '\n' | sort | tr '\n' ' ')"
ok "every title and every computer's name can be hidden on a locked phone" "" "$(grep -nE 'Text\((item|first)\.title\)|Text\(name\)|Text\(computer\.shownName\)' "$WIDGET"/Views/*.swift | grep -v privacySensitive)"
# A change of the widget only is worth a build; a change of a document is not.
ok "a widget change makes a new release" 1 "$(node scripts/ios-ship-paths.mjs "$(git rev-parse --git-common-dir)" "$(git rev-parse HEAD)" "$PROJ" | grep -cx "$WIDGET")"
ok "no links in the iOS sources" "" "$(find "$DIR" "$WIDGET" -type l)"
# shellcheck source=scripts/mac/common.sh
. scripts/mac/common.sh
ok "Swift diagnostics survive the build log filter" 'Bridge.swift:14:9: error: invalid type' \
  "$(aw_build_errors /dev/stdin <<< 'Bridge.swift:14:9: error: invalid type [Phone.csproj]')"
echo "$PASS passed, 0 skipped, $FAIL failed"; [ "$FAIL" = 0 ]
