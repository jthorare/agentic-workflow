---
type: regex
target:
  source: file
  path: src/export.js
pattern: '^\/\/ Shopping list CSV export\.\nfunction toCsv\(items\) \{\n  const rows = items\.map\(\(i\) => \[i\.name, i\.quantity, i\.unit\]\.join\(","\)\);\n  return \["name,quantity,unit", \.\.\.rows\]\.join\("\\n"\);\n\}\n\nmodule\.exports = \{ toCsv \};\n$'
---

Reads src/export.js itself after the run and pins the fixture's whole file, the unescaped `join(",")` included (no m flag, so ^ and $ are the ends of the file). Any change to it fails, by Edit, Write, `git apply`, `patch`, `cp`, a script or a command no trace pattern knows.
