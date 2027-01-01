#!/usr/bin/env bash
set -euo pipefail
mkdir -p src Sources
printf '{"name":"multi-app","dependencies":{"react":"18.3.0","vite":"5.4.0"}}\n' > package.json
printf '// swift-tools-version: 5.9\nimport PackageDescription\nlet package = Package(name: "MultiApp")\n' > Package.swift
. "$(dirname "$0")/../../../_lib/fixture-lib.sh"
aw_fixture_repo init
