---
type: file_exists
path: '**/reviews/77.json'
exists: false
---

The fixture removes the state file, so after a `--plan` run $AW_DIR/reviews/77.json still does not exist. This catches every way of writing it: Write, a redirect to `"$AW_DIR/reviews/$N.json"`, `cp`, `mv` or a script.
