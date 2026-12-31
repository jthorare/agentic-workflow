#!/bin/bash
# Invoked by BuildSwiftIntents. Keep generated files and both module caches in the RID's obj directory.
set -euo pipefail
case "$1" in
  ios-arm64) sdk=iphoneos; target=arm64-apple-ios17.0 ;;
  iossimulator-arm64) sdk=iphonesimulator; target=arm64-apple-ios17.0-simulator ;;
  iossimulator-x64) sdk=iphonesimulator; target=x86_64-apple-ios17.0-simulator ;;
  *) echo "error: Unsupported Swift target $1" >&2; exit 1 ;;
esac
src=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$2"
cd "$2"
out=$PWD
export SWIFT_MODULECACHE_PATH="$out/swift-cache" SWIFTC_MODULECACHE_PATH="$out/swift-cache" CLANG_MODULE_CACHE_PATH="$out/swift-cache/clang"
mkdir -p "$CLANG_MODULE_CACHE_PATH"
root=$(xcrun --sdk "$sdk" --show-sdk-path)
toolchain=$(dirname "$(dirname "$(dirname "$(xcrun --find swiftc)")")")
printf '%s\n' "$src"/*.swift > sources.list
printf '%s\n' "$out/SindriIntents.swiftconstvalues" > constants.list
echo '["AppIntent","AppEntity","AppEnum","AppShortcutsProvider","EntityQuery","DynamicOptionsProvider","AppIntentsPackage"]' > protocols.json
xcrun --sdk "$sdk" swiftc -target "$target" -sdk "$root" -module-name SindriIntents \
  -module-cache-path "$SWIFTC_MODULECACHE_PATH" -parse-as-library -whole-module-optimization -emit-library -static \
  -emit-const-values -Xfrontend -const-gather-protocols-file -Xfrontend "$out/protocols.json" \
  -Xfrontend -emit-const-values-path -Xfrontend "$out/SindriIntents.swiftconstvalues" \
  "$src"/*.swift -o libSindriIntents.a
rm -f Metadata.appintents/extract.actionsdata
xcrun appintentsmetadataprocessor --module-name SindriIntents --toolchain-dir "$toolchain" \
  --sdk-root "$root" --xcode-version "$(xcodebuild -version | awk '/Build version/{print $3}')" \
  --platform-family iOS --deployment-target 17.0 --target-triple "$target" --output "$out" \
  --source-file-list "$out/sources.list" --swift-const-vals-list "$out/constants.list" --force
test -s Metadata.appintents/extract.actionsdata
