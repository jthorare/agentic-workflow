#!/bin/bash
# Invoked by BuildSwiftIntents: build.sh RID OUT. Keep generated files and both module caches in the RID's obj directory.
set -euo pipefail
src=$(cd "$(dirname "$0")" && pwd)
shared=$(cd "$src/../../../Aw.Sindri.Ui.iOS.Widget/Shared" && pwd)
# shellcheck source=src/Sindri/Aw.Sindri.Ui.iOS.Host/Intents/Swift/toolchain.sh
. "$src/toolchain.sh"
swift_setup "$1" "$2"
swift_build SindriIntents -emit-library -static -o libSindriIntents.a -- "$src"/*.swift "$shared"/*.swift
