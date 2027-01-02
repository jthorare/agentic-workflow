# shellcheck shell=bash
# Sourced by the Swift builds of the app and of the widget. swift_setup RID OUT: picks the SDK, moves to OUT and keeps every cache in it, because
# the release builds under a Seatbelt profile. swift_build MODULE FLAGS... -- SOURCES...: compiles one module and writes its App Intents metadata to OUT.
swift_setup() {
  case "$1" in
    ios-arm64) sdk=iphoneos target=arm64-apple-ios17.0 ;;
    iossimulator-arm64) sdk=iphonesimulator target=arm64-apple-ios17.0-simulator ;;
    iossimulator-x64) sdk=iphonesimulator target=x86_64-apple-ios17.0-simulator ;;
    *) echo "error: Unsupported Swift target $1" >&2; return 1 ;;
  esac
  mkdir -p "$2"; cd "$2" || return 1
  out=$PWD
  export SWIFT_MODULECACHE_PATH="$out/swift-cache" SWIFTC_MODULECACHE_PATH="$out/swift-cache" CLANG_MODULE_CACHE_PATH="$out/swift-cache/clang"
  mkdir -p "$CLANG_MODULE_CACHE_PATH"
  root=$(xcrun --sdk "$sdk" --show-sdk-path)
  toolchain=$(dirname "$(dirname "$(dirname "$(xcrun --find swiftc)")")")
}
swift_build() {
  local module=$1 flags=(); shift
  while [ "$1" != -- ]; do flags+=("$1"); shift; done; shift
  printf '%s\n' "$@" > sources.list
  printf '%s\n' "$out/$module.swiftconstvalues" > constants.list
  echo '["AppIntent","AppEntity","AppEnum","AppShortcutsProvider","EntityQuery","DynamicOptionsProvider","AppIntentsPackage"]' > protocols.json
  xcrun --sdk "$sdk" swiftc -target "$target" -sdk "$root" -module-name "$module" \
    -module-cache-path "$SWIFTC_MODULECACHE_PATH" -parse-as-library -whole-module-optimization \
    -emit-const-values -Xfrontend -const-gather-protocols-file -Xfrontend "$out/protocols.json" \
    -Xfrontend -emit-const-values-path -Xfrontend "$out/$module.swiftconstvalues" "${flags[@]}" "$@"
  rm -f Metadata.appintents/extract.actionsdata
  xcrun appintentsmetadataprocessor --module-name "$module" --toolchain-dir "$toolchain" \
    --sdk-root "$root" --xcode-version "$(xcodebuild -version | awk '/Build version/{print $3}')" \
    --platform-family iOS --deployment-target 17.0 --target-triple "$target" --output "$out" \
    --source-file-list "$out/sources.list" --swift-const-vals-list "$out/constants.list" --force
  test -s Metadata.appintents/extract.actionsdata
}
