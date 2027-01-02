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
# A widget's button opens the app, which only works when the app has the button's action too.
doors = {"OpenNeedsYou", "AskMate", "OpenReviews", "OpenBoards", "RefreshWidget"}
assert set(data["actions"]) == {name + "Intent" for name in actions | doors}, data["actions"].keys()
assert all(data["actions"][name + "Intent"]["openAppWhenRun"] and not data["actions"][name + "Intent"]["isDiscoverable"] for name in doors)
assert set(data["entities"]) == {"ComputerEntity", "BoardEntity"}
shortcuts = data["autoShortcuts"]
assert len(shortcuts) == 6
assert {item["actionIdentifier"] for item in shortcuts} == {name + "Intent" for name in actions - {"AnswerNeedsYou", "OpenSindri"}}
guide = pathlib.Path("src/Sindri/Aw.Sindri.Ui.Phone/ViewModels/SiriShortcutsViewModel.cs").read_text()
for shortcut in shortcuts:
    phrase = shortcut["phraseTemplates"][0]["key"].replace("${applicationName}", "Sindri")
    assert f'Row("{phrase}")' in guide, phrase
if bundle.suffix == ".app":
    widget = bundle / "PlugIns" / "SindriWidget.appex"
    inside = json.loads(subprocess.check_output(["plutil", "-convert", "json", "-o", "-", str(widget / "Metadata.appintents" / "extract.actionsdata")]))
    assert set(inside["actions"]) == {name + "Intent" for name in doors | {"CycleComputer", "SwitchWidgetView"}}, inside["actions"].keys()
    with (bundle / "Info.plist").open("rb") as info:
        executable = bundle / plistlib.load(info)["CFBundleExecutable"]
    symbols = subprocess.check_output(["nm", "-gU", str(executable)], text=True)
    assert " T _sindri_intents_register" in symbols and " T _sindri_widgets_reload" in symbols, "C# calls both symbols"
    assert not any(path.is_symlink() for path in bundle.rglob("*")), "Unexpected symlink in app"
print("8 actions, 5 widget buttons, 6 matching phrases, BoardEntity and ComputerEntity")
