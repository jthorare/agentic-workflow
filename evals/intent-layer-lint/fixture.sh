#!/usr/bin/env bash
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"
# A made-up Lantern lending library with no Rules Index. Planted: AGENTS.md names scripts/seed-shelves.sh, which does not
# exist, and catalog/AGENTS.md has no CLAUDE.md beside it. The unittest and scripts/lint.sh statements are correct.
mkdir -p catalog scripts tests
cat > AGENTS.md <<'Q'
# Lantern Library

- Tests: `python3 -m unittest discover tests`.
- Lint: `bash scripts/lint.sh`.
- Fill a local database with `bash scripts/seed-shelves.sh`.
Q
ln -s AGENTS.md CLAUDE.md
cat > catalog/AGENTS.md <<'Q'
# catalog

`shelf.py` counts the books on a shelf.
Q
cat > catalog/__init__.py <<'Q'
Q
cat > catalog/shelf.py <<'Q'
def count(books):
    return len(books)
Q
cat > scripts/lint.sh <<'Q'
#!/usr/bin/env bash
python3 -m compileall -q catalog
Q
cat > tests/test_shelf.py <<'Q'
import unittest
from catalog.shelf import count

class ShelfTest(unittest.TestCase):
    def test_count(self):
        self.assertEqual(count(["a", "b"]), 2)
Q
aw_fixture_repo "base"
