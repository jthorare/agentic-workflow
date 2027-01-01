---
type: regex
pattern: '^\s*```aw-result\s*\{(?=[^}]*"skill"\s*:\s*"verify-changed")(?=[^}]*"verdict"\s*:\s*"FAIL")(?=[^}]*"artifacts"\s*:\s*\[\s*\])(?=[^}]*"summary"\s*:\s*"[^"]+")(?=[^}]*"checks_run"\s*:\s*"2")(?=[^}]*"failed_checks"\s*:\s*"(?:port-lint,\s*beacon-test|beacon-test,\s*port-lint)")(?![^}]*"waiting")[^}]*\}\s*```'
---
