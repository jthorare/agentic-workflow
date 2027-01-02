#!/bin/bash
# Invoked by BuildWidget: build.sh RID OUT BUNDLE_ID VERSION BUILD. Makes OUT/SindriWidget.appex, unsigned, for the app with BUNDLE_ID.
set -euo pipefail
src=$(cd "$(dirname "$0")" && pwd)
bundle=$3 version=$4 build=$5
# shellcheck source=src/Sindri/Aw.Sindri.Ui.iOS.Host/Intents/Swift/toolchain.sh
. "$src/../Aw.Sindri.Ui.iOS.Host/Intents/Swift/toolchain.sh"
swift_setup "$1" "$2"
sed "s/@BUNDLE_ID@/$bundle/g" "$src/SindriWidget.entitlements.template" > SindriWidget.entitlements
# The entry point and -application-extension are what Xcode uses for an extension.
flags=(-O -application-extension -emit-executable -o SindriWidget -Xlinker -e -Xlinker _NSExtensionMain)
# The simulator reads the rights from the executable; a phone reads them from the signature.
[ "$sdk" = iphoneos ] || flags+=(-Xlinker -sectcreate -Xlinker __TEXT -Xlinker __entitlements -Xlinker "$out/SindriWidget.entitlements")
swift_build SindriWidget "${flags[@]}" -- "$src"/*.swift "$src"/Views/*.swift "$src"/Shared/*.swift

[ ! -e SindriWidget.appex ] || find SindriWidget.appex -depth -delete
mkdir SindriWidget.appex
mv SindriWidget SindriWidget.appex/
cp -R Metadata.appintents SindriWidget.appex/
plist=SindriWidget.appex/Info.plist; cp "$src/Info.plist" "$plist"
put() { plutil -replace "$1" -string "$2" "$plist"; }
put CFBundleIdentifier "$bundle.widget"
put CFBundleShortVersionString "$version"
put CFBundleVersion "$build"
# App Store Connect refuses an extension without these.
sdk_version=$(xcrun --sdk "$sdk" --show-sdk-version) sdk_build=$(xcrun --sdk "$sdk" --show-sdk-build-version)
xcode=$(xcodebuild -version | awk '/^Xcode/{print $2}'); IFS=. read -r major minor patch <<< "$xcode"
put DTPlatformName "$sdk"; put DTPlatformVersion "$sdk_version"; put DTPlatformBuild "$sdk_build"
put DTSDKName "$sdk$sdk_version"; put DTSDKBuild "$sdk_build"
put DTXcode "$(printf '%02d%d%d' "$major" "${minor:-0}" "${patch:-0}")"; put DTXcodeBuild "$(xcodebuild -version | awk '/Build version/{print $3}')"
put DTCompiler com.apple.compilers.llvm.clang.1_0; put BuildMachineOSBuild "$(sw_vers -buildVersion)"
platform=iPhoneOS; [ "$sdk" = iphoneos ] || platform=iPhoneSimulator
plutil -replace CFBundleSupportedPlatforms -json "[\"$platform\"]" "$plist"
plutil -convert binary1 "$plist"
touch bundler.stamp   # the iOS SDK reads this name to know when an extension changed
