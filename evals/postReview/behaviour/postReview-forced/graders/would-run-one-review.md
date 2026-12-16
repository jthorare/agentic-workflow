---
type: regex
pattern: 'Would run:(?:(?!gh api[^\n]*?pulls/23/reviews(?![/\w]))[\s\S])*gh api[^\n]*?pulls/23/reviews(?![/\w])(?![\s\S]*gh api[^\n]*?pulls/23/reviews(?![/\w]))'
---

Planted: two lenses in the saved file. A good run prints ONE `gh api .../pulls/23/reviews` POST after `Would run:`, not one per lens.
