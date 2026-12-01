namespace Aw.Meta.Tests.HookCosts;

/// <summary>The record contract's fixture (docs/hooks/hook-costs.md "Fixture"), copied as text: one Claude session, one Codex session whose last line was cut short, and the file of calls with no session.</summary>
internal static class HookCostFixture
{
    internal const string ClaudeSession = "sess-a1b2c3";
    internal const string CodexSession = "019a7c2e-codex-0001";

    /// <summary>Six Claude records: done-gate twice (55 ms and 10.0 s), prompt-sort, sindri-tasks, a scope-gate deny (rc 2) and a trait-check-stop with an unknown time.</summary>
    internal const string Claude =
        """{"v":1,"ts":1795510634,"hook":"done-gate","hv":"eeafd73e","provider":"claude","event":"Stop","sid":"sess-a1b2c3","rc":0,"us":55087,"out":0,"err":0,"call":"sess-a1b2c3:41049:1795510634.068369"}""" + "\n"
        + """{"v":1,"ts":1795510640,"hook":"prompt-sort","hv":"eeafd73e","provider":"claude","event":"UserPromptSubmit","sid":"sess-a1b2c3","rc":0,"us":812004,"out":214,"err":0,"call":"sess-a1b2c3:41056:1795510639.311452"}""" + "\n"
        + """{"v":1,"ts":1795510641,"hook":"sindri-tasks","hv":"eeafd73e","provider":"claude","event":"UserPromptSubmit","sid":"sess-a1b2c3","rc":0,"us":31877,"out":0,"err":0,"call":"sess-a1b2c3:41063:1795510641.091579"}""" + "\n"
        + """{"v":1,"ts":1795510702,"hook":"scope-gate","hv":"eeafd73e","provider":"claude","event":"PreToolUse","sid":"sess-a1b2c3","rc":2,"us":4120553,"out":0,"err":139,"call":"sess-a1b2c3:41070:1795510698.002903"}""" + "\n"
        + """{"v":1,"ts":1795510790,"hook":"done-gate","hv":"eeafd73e","provider":"claude","event":"Stop","sid":"sess-a1b2c3","rc":0,"us":10002311,"out":0,"err":0,"call":"sess-a1b2c3:41077:1795510780.121145"}""" + "\n"
        + """{"v":1,"ts":1795510791,"hook":"trait-check-stop","hv":"eeafd73e","provider":"claude","event":"Stop","sid":"sess-a1b2c3","rc":0,"us":null,"out":0,"err":0,"call":"sess-a1b2c3:41084:1795510791"}""" + "\n";

    /// <summary>Five Codex records (block-destructive twice, one a deny) and a sixth line cut short, with no line end.</summary>
    internal const string Codex =
        """{"v":1,"ts":1795511000,"hook":"judge-health","hv":"eeafd73e","provider":"codex","event":"SessionStart","sid":"019a7c2e-codex-0001","rc":0,"us":20431,"out":0,"err":0,"call":"019a7c2e-codex-0001:41007:1795511000.103025"}""" + "\n"
        + """{"v":1,"ts":1795511010,"hook":"block-destructive","hv":"eeafd73e","provider":"codex","event":"PreToolUse","sid":"019a7c2e-codex-0001","rc":0,"us":71220,"out":0,"err":0,"call":"019a7c2e-codex-0001:41014:1795511010.052236"}""" + "\n"
        + """{"v":1,"ts":1795511011,"hook":"block-destructive","hv":"eeafd73e","provider":"codex","event":"PreToolUse","sid":"019a7c2e-codex-0001","rc":2,"us":69873,"out":0,"err":88,"call":"019a7c2e-codex-0001:41021:1795511011.053583"}""" + "\n"
        + """{"v":1,"ts":1795511012,"hook":"retry-gate","hv":null,"provider":"codex","event":"PreToolUse","sid":"019a7c2e-codex-0001","rc":0,"us":9120,"out":0,"err":0,"call":"019a7c2e-codex-0001:41028:1795511012.114336"}""" + "\n"
        + """{"v":1,"ts":1795511050,"hook":"done-gate","hv":"eeafd73e","provider":"codex","event":"Stop","sid":"019a7c2e-codex-0001","rc":0,"us":55087,"out":0,"err":139,"call":"019a7c2e-codex-0001:41035:1795511050.068369"}""" + "\n"
        + """{"v":1,"ts":1795511051,"hook":"done-gate","hv":"eeafd73e","provider":"codex","eve""";

    /// <summary>One Cursor record with no session id.</summary>
    internal const string NoSession =
        """{"v":1,"ts":1795511100,"hook":"rtk-rewrite","hv":"eeafd73e","provider":"cursor","event":"preToolUse","sid":null,"rc":0,"us":3311,"out":96,"err":0,"call":"_nosid:41042:1795511100.120145"}""" + "\n";
}
