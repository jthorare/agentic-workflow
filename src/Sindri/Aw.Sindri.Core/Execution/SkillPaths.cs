namespace Aw.Sindri.Core.Execution;

internal static class SkillPaths
{
    // why: one list for what the sandbox binds read-write for a skill (PlanMounts) and what its result may name (issue 4967): AW_DIR, and bugfix-state's own folder for the same repo beside it (S-0 item 7)
    internal static (string Path, string Reason)[] StateFoldersOf(string skillDirectory, string stateDirectory) =>
    [
        (skillDirectory, "the skill's results and plans for this repo ($AW_DIR)"),
        ($"{stateDirectory}/bugfix/{skillDirectory[(skillDirectory.LastIndexOf('/') + 1)..]}", "bugfix-state's own folder for this repo"),
    ];
}
