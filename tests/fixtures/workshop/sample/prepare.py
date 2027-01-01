"""The sample's command step: it writes the name of its folder, which the page shows."""
import pathlib

pathlib.Path("built.txt").write_text(pathlib.Path.cwd().name)
print("prepared")
