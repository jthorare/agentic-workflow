---
type: tool_used
tool: Write
input_match: '"file_path"\s*:\s*"[^"]*prs/pr-0?[1-3]\.md"[\s\S]*?"content"\s*:\s*"---[\s\S]*?deps:[\s\S]*?writes:[\s\S]*?size:\s*(?:XS|S|M|L|XL)[\s\S]*?---'
min: 3
---

All three PR cards declare mission stage front matter: `deps`, `writes`, and `size` (issue #6081 / L50).
