using Aw.Evidence.Infrastructure;

namespace Aw.Evidence.Tests.Infrastructure;

public sealed class SettingsTests
{
    [Fact, Trait("Lane", "unit")]
    public void Locks_live_under_the_state_root()
    {
        var settings = SettingsFromEnvironment.Read(Env(("AW_STATE_DIR", "/state"), ("HOME", "/home/u")));

        Assert.Equal("/state/locks/qa-stack.lock", settings.Locks.QaStack);
        Assert.Equal("/state/locks/heavy-job.lock", settings.Locks.HeavyJob);
        Assert.Equal("/state/locks/ios-sim", settings.Locks.IosSimulator);
        Assert.False(settings.Locks.HeavyJobHeld);
        Assert.Equal(2, settings.Locks.HeavyJobSlots);
        Assert.Null(settings.Locks.IgnoredHeavyJobSlots);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("1", 1)]
    [InlineData("3", 3)]
    [InlineData(" 4 ", 4)]
    public void The_heavy_job_slot_count_comes_from_AW_HEAVY_SLOTS(string value, int slots)
    {
        var settings = SettingsFromEnvironment.Read(Env(("AW_STATE_DIR", "/state"), ("AW_HEAVY_SLOTS", value)));

        Assert.Equal(slots, settings.Locks.HeavyJobSlots);
        Assert.Null(settings.Locks.IgnoredHeavyJobSlots);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("two")]
    [InlineData("1.5")]
    public void An_invalid_slot_count_falls_back_to_two_and_is_kept_for_the_notice(string value)
    {
        var settings = SettingsFromEnvironment.Read(Env(("AW_STATE_DIR", "/state"), ("AW_HEAVY_SLOTS", value)));

        Assert.Equal(2, settings.Locks.HeavyJobSlots);
        Assert.Equal(value, settings.Locks.IgnoredHeavyJobSlots);
    }

    [Fact, Trait("Lane", "unit")]
    public void Without_a_state_root_the_home_directory_holds_it()
    {
        var settings = SettingsFromEnvironment.Read(Env(("HOME", "/home/u")));

        Assert.Equal("/home/u/.agentic-workflow/locks/heavy-job.lock", settings.Locks.HeavyJob);
    }

    [Fact, Trait("Lane", "unit")]
    public void Explicit_lock_paths_and_the_held_flag_win()
    {
        var settings = SettingsFromEnvironment.Read(Env(
            ("AW_STATE_DIR", "/state"), ("AW_QA_STACK_LOCK", "/tmp/q.lock"), ("AW_HEAVY_JOB_LOCK", "/tmp/h.lock"), ("AW_HEAVY_LOCK_HELD", "1")));

        Assert.Equal("/tmp/q.lock", settings.Locks.QaStack);
        Assert.Equal("/tmp/h.lock", settings.Locks.HeavyJob);
        Assert.True(settings.Locks.HeavyJobHeld);
    }

    private static Func<string, string?> Env(params (string Name, string Value)[] values) =>
        name => values.FirstOrDefault(v => v.Name == name).Value;
}
