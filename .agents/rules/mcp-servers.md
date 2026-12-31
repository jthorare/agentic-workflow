---
description: MCP servers and where each one comes from (setup registers serena with every provider; the rest are a plugin, opt-in or by hand)
globs: []
alwaysApply: true
---

# MCP Servers

`setup.sh` registers `serena` with every installed provider (and `xcodebuildmcp` under `--with-ios` on macOS). Skill text refers to MCP tools as `mcp: <server>/<tool>`; map that via `skills/_shared/capabilities.md`. For installation details, per-provider registration, `executor`, `headroom`, and the one-time Serena Docker C# build (~15 min), see `docs/reference/mcp-setup.md`.

| Server | Purpose | Use instead of |
|--------|---------|----------------|
| `serena` | LSP symbol navigation — definitions, references, file symbol overview | File search + read for code structure questions |
| `context7` | Up-to-date library/framework documentation | Guessing API shapes from training data |
| `playwright` | Browser automation — click, fill, screenshot, DOM inspection | Manual browser testing |
| `github` | GitHub API — PRs, issues, releases, comments (opt-in; skills use `gh` CLI) | `gh` CLI for read operations, if registered |
| `design-comparison` | Visual diff between implementation and design reference | Manual screenshot comparison |
| `xcodebuildmcp` | iOS Simulator control — build, launch, `snapshot_ui`, screenshot, tap, swipe (opt-in macOS) | Manual iOS testing |
| `sindri` | Per-repo Sindri workflow and context tools at `/sindri/mcp` (fenced untrusted output) | Manual Sindri CLI reads inside a session |

## When to use Serena vs search/read

| Task | Tool |
|------|------|
| Where is function/class X defined? | `serena: find_symbol` |
| What calls or references function X? | `serena: find_referencing_symbols` |
| What symbols does this file define? | `serena: get_symbols_overview` |
| Navigate to a type definition | `serena: find_symbol` |
| Search for a string, log message, or config value | Search files (`rg` / Grep) |
| Read full file context | Read file (Serena excludes raw file reads) |

## When to use XcodeBuildMCP

| Task | Tool |
|------|------|
| Check what's on screen (structural) | `xcodebuildmcp: snapshot_ui` |
| Check layout/visual appearance | `xcodebuildmcp: screenshot` |
| Tap a button or UI element | `xcodebuildmcp: tap` |
| Swipe / scroll | `xcodebuildmcp: swipe` |
| List available simulators | `xcodebuildmcp: list_sims` |
| Launch app on simulator | `xcodebuildmcp: launch_app_sim` |

Use `snapshot_ui` by default; use `screenshot` only for pixel-level visual inspection.

Serena requires `.serena/project.yml` in the repo root (run `/bootstrap` if missing).
