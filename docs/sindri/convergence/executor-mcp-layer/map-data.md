# Catalog and memory data · origin/main 1712d661a4

Sindri returned SND-CONTEXT-003 for lenses, query and neighbors. This map uses Git. No production data or personal memory contents were read.

## Catalog

The owner writes mcp.surface in the profile. McpProfileSettings.cs:24 defaults to full. Omitting the block keeps the canonical hash. McpToolTable.cs:45–77 reads the latest approved profile. Full lists static tools and tools from running, unpaused toolkits. The full count varies. A loopback request with X-Sindri-Catalog set to full bypasses compact listing. Mate has its own policy. Call at line 84 still checks permissions and repo identity.

Count the compact entries with this read-only query. It returns 8.

    git show origin/main:src/Sindri/Aw.Sindri.Host/Mcp/McpToolTable.cs | awk '/string\[\] _compactNames =/{print split($0,a,",")}'

A toolkit can start without changing any of those 8 names. Compare the full catalog when checking discovery and measure notification latency independently of the compact response.

## Memory

    git show origin/main:scripts/sync-memories.sh | grep -nE 'MEMORY.md|cp -p|--providers'

Lines 93–105 exclude MEMORY.md and prune stale mirror files. The script copies sibling Markdown files to AW_MEMORY_DEST for 3 other providers. It does not rewrite the source pointer. Keep backups outside the mirrored Markdown set. Test a 2,048-byte pointer and a 2,049-byte file with multibyte text. Verify preserved prose, byte counts, dry-run output and a second run without changes.

The interview cites about 58,000 startup tokens. No reproducible session sample accompanies it. Measure the first request per provider with the same repo, prompt, profile, memory fixture and toolkit inventory before claiming a reduction below 12,000. No database migration or screen is implied.
