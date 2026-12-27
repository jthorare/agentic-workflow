using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Host.Commands.Probe;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Which variables count as another session's (issue 6944).</summary>
[Lane(TestLane.Unit)]
public sealed class SessionMarksTests
{
    private static readonly string[] _persons =
        ["PATH", "HOME", "CLAUDE_CONFIG_DIR", "ANTHROPIC_API_KEY", "ANTHROPIC_BASE_URL", "HTTPS_PROXY", "AW_SESSION_HEAVY_SLOTS", "AW_SINDRI_HOME", "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_MAX_OUTPUT_TOKENS", "CODEX_HOME", "CURSOR_API_KEY", "AW_META_DIR"];

    [Fact]
    public void A_session_s_marks_are_named_and_a_person_s_own_settings_are_not()
    {
        string[] marks = ["CLAUDECODE", "CLAUDE_CODE_SESSION_ID", "CLAUDE_CODE_MESSAGING_TOKEN", "CLAUDE_PLUGIN_ROOT", "CODEX_THREAD_ID", "CURSOR_AGENT", "AW_SINDRI_LAUNCH_SECRET", "AW_SINDRI_LAUNCH_SECRET_FILE", "AW_RESULT_FILE", "AW_META_TEAM", "AW_META_LANE", "AW_META_LANE_PID", "AW_META_LANE_AGENT", "AW_META_LANE_PROC", "CLAUDE_EFFORT", "CLAUDE_CODE_SUBAGENT_MODEL"];

        var dropped = SessionMarks.Of([.. marks, .. _persons]);

        Expect.Sequence([.. marks.Order(StringComparer.Ordinal)], [.. dropped.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void Without_a_Claude_session_a_setting_a_person_may_export_stays()
    {
        var dropped = SessionMarks.Of(["CLAUDE_EFFORT", "CLAUDE_CODE_SUBAGENT_MODEL", "AI_AGENT", "AW_SINDRI_ITEM"]);

        Expect.Sequence(["AW_SINDRI_ITEM"], dropped);
    }

    [Fact]
    public void Every_variable_that_marks_a_harness_is_dropped()
    {
        var dropped = SessionMarks.Of([.. PinnedProbe.Variables]);

        Expect.Sequence([.. PinnedProbe.Variables.Order(StringComparer.Ordinal)], [.. dropped.Order(StringComparer.Ordinal)]);
    }
}
