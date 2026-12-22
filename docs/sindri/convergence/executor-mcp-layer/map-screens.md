# Setup and provider surfaces

Sindri returned SND-CONTEXT-003. This map reads origin/main at 1712d661a4. No new application screen appears in the brief.

| Provider | Registration writer | Instructions and user-visible output |
|---|---|---|
| Claude | providers/claude/install.sh:253 runs claude mcp add in user scope. Lines 159–199 also maintain an Xcode file. | Line 477 writes CLAUDE.md. Check both registration paths for duplicates. |
| Codex | providers/codex/install.sh:29 runs codex mcp add with command arguments. | Line 85 writes AGENTS.md. |
| Cursor | providers/cursor/install.sh:32–71 merges ~/.cursor/mcp.json and prints server names. | Lines 137–141 prepare pasteable instructions. Setup already uses ~/.cursor/rules/aw-memory.mdc for memory. |
| Antigravity | providers/antigravity/install.sh:26–62 merges ~/.gemini/config/mcp_config.json and prints server names. | Line 86 writes the rules file. The proposed stdio shim belongs in the command field. |

## Read-only checks

1. Run `git ls-tree -r --name-only origin/main providers | grep '/install.sh$'`. Four providers use two CLI writers and two JSON writers.
2. Run `git show origin/main:providers/lib.sh | sed -n '578,595p'`. Setup calls this catalog at setup.sh:587. It lists one server by default (Serena) and two with the iOS pack on macOS (adds XcodeBuildMCP).
3. Run `git grep -inE 'executor|aw:shell-hygiene|aw-gh-elevated' origin/main -- setup.sh providers/lib.sh 'providers/*/install.sh' src/Sindri/Aw.Sindri.Core/Doctor/DoctorRules.cs`. Zero matches. Verify scrubbed doctor output and setup dry-run output when adding Executor.
4. Run `git show origin/main:setup.sh | sed -n '728,745p'`. Memory sync selects up to three destinations. Claude alone skips sync. A sync failure warns and setup continues.

These counts describe source files. No provider session or token measurement ran.
