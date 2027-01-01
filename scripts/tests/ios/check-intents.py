"""Verify the actual compiled metadata. Run on either an app bundle or the Swift output directory."""
import json
import pathlib
import plistlib
import subprocess
import sys

bundle = pathlib.Path(sys.argv[1])
metadata = bundle / "Metadata.appintents" / "extract.actionsdata"
data = json.loads(subprocess.check_output(["plutil", "-convert", "json", "-o", "-", str(metadata)]))
actions = {"TellMate", "CheckNeedsYou", "AnswerNeedsYou", "CheckReviews", "CheckBoardStatus", "AddBoardCard", "StartAgent", "OpenSindri"}
assert set(data["actions"]) == {name + "Intent" for name in actions}, data["actions"].keys()
assert set(data["entities"]) == {"ComputerEntity", "BoardEntity"}
shortcuts = data["autoShortcuts"]
assert len(shortcuts) == 6
assert {item["actionIdentifier"] for item in shortcuts} == set(data["actions"]) - {"AnswerNeedsYouIntent", "OpenSindriIntent"}
guide = pathlib.Path("src/Sindri/Aw.Sindri.Ui.Phone/ViewModels/SiriShortcutsViewModel.cs").read_text()
for shortcut in shortcuts:
    phrase = shortcut["phraseTemplates"][0]["key"].replace("${applicationName}", "Sindri")
    assert f'Row("{phrase}")' in guide, phrase
if bundle.suffix == ".app":
    with (bundle / "Info.plist").open("rb") as info:
        executable = bundle / plistlib.load(info)["CFBundleExecutable"]
    symbols = subprocess.check_output(["nm", "-gU", str(executable)], text=True)
    assert " T _sindri_intents_register" in symbols, "The callback registration symbol must be public"
    assert not any(path.is_symlink() for path in bundle.rglob("*")), "Unexpected symlink in app"
print("8 actions, 6 matching phrases, BoardEntity and ComputerEntity")
