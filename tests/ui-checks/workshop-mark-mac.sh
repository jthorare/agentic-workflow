#!/usr/bin/env bash
# Run in a logged-in Mac session. The app sends events only to its own windows.
# No Accessibility or Screen Recording permission is needed. See workshop-mark.sh for GTK.
# Set CTXUX_OUT to keep cropped test-only ScreenCaptureKit images before and during marking.
set -euo pipefail
if [ "$(uname -s)" != Darwin ]; then
  echo "SKIP: the native Workshop marking check needs macOS"
  exit 0
fi

root="$(cd "$(dirname "$0")/../.." && pwd -P)"
src="$root/tests/ui-checks/workshop-mark-mac"
tmp="$(mktemp -d "${TMPDIR:-/tmp}/workshop-mark.XXXXXXXX")"
trap 'rm -rf "$tmp"' EXIT
# Resolve macOS's /var symlink before MSBuild computes relative project references.
tmp="$(cd "$tmp" && pwd -P)"

# A fresh process uses the native Avalonia backend instead of the test suite's
# headless one. Use its friend assembly name to exercise the same internal views.
cp "$src/Program.cs" "$tmp"
cat > "$tmp/Native.csproj" <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <AssemblyName>Aw.Sindri.Ui.Tests</AssemblyName>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="$(WorkshopRoot)/src/Sindri/Aw.Sindri.Ui.Desktop/Aw.Sindri.Ui.Desktop.csproj" />
    <ProjectReference Include="$(WorkshopRoot)/tests/Aw.Sindri.Ui.Testing/Aw.Sindri.Ui.Testing.csproj" />
  </ItemGroup>
</Project>
XML
WorkshopRoot="$root" bash "$root/scripts/heavy.sh" --light dotnet build "$tmp/Native.csproj" -v:q
out="$tmp/bin/Debug/net10.0"
mkdir -p "$out/Golden"
ln -s "$root/tests/Aw.Sindri.Tests/Golden/Api" "$out/Golden/Api"
ln -s "$root/tests/Aw.Sindri.Tests/Layout/Golden" "$out/Golden/Layout"
ln -s "$root/tests/Aw.Sindri.Tests/Golden/ledger" "$out/Golden/Ledger"
ln -s "$root/tests/Aw.Sindri.Ui.Tests/Golden/UiScenarios" "$out/Golden/UiScenarios"
clang -fobjc-arc -dynamiclib -framework Cocoa -framework WebKit -framework ScreenCaptureKit "$src/Input.m" -o "$out/libInput.dylib"
for tag in button a; do
  rc=0
  (cd "$tmp" && dotnet "$out/Aw.Sindri.Ui.Tests.dll" "$tag") || rc=$?
  if [ -n "${CTXUX_OUT:-}" ]; then
    mkdir -p "$CTXUX_OUT"
    for frame in page overlay; do
      [ ! -f "$tmp/$frame.png" ] || mv "$tmp/$frame.png" "$CTXUX_OUT/workshop-mark-$tag-$frame.png"
    done
  fi
  [ "$rc" -eq 0 ] || exit "$rc"
done
