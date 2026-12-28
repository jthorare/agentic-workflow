using Aw.Sindri.Core.Setup;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>The contract every <see cref="IProfileListWriter"/> honours, over a profile whose 'context.sources.github.repos' holds "acme/web".</summary>
public abstract class ProfileListWriterContract
{
    private const string Key = "context.sources.github.repos";

    /// <summary>A writer over that profile.</summary>
    /// <returns>The writer.</returns>
    protected abstract IProfileListWriter Create();

    /// <summary>A plan holds the old entry and the new one, and writes nothing.</summary>
    [Fact]
    public void A_new_entry_is_planned_after_the_old_ones_and_nothing_is_written()
    {
        var writer = Create();

        var first = writer.PlanAdd(Key, "acme/app").Value;
        var second = writer.PlanAdd(Key, "acme/app").Value;

        Expect.True(first.Changed);
        Expect.True(first.Text.IndexOf("acme/web", StringComparison.Ordinal) < first.Text.IndexOf("acme/app", StringComparison.Ordinal));
        Expect.Equal(first.Text, second.Text);
    }

    /// <summary>The writer does not look for the entry: the caller does.</summary>
    [Fact]
    public void An_entry_the_list_holds_already_is_added_again()
    {
        var plan = Create().PlanAdd(Key, "acme/web").Value;

        Expect.True(plan.Changed);
        Expect.True(plan.Text.IndexOf("acme/web", StringComparison.Ordinal) != plan.Text.LastIndexOf("acme/web", StringComparison.Ordinal));
    }

    /// <summary>A missing list is created.</summary>
    [Fact]
    public void A_missing_list_is_created()
    {
        var plan = Create().PlanAdd("context.sources.slack.channels", "C0123").Value;

        Expect.True(plan.Changed);
        Expect.True(plan.Text.Contains("C0123", StringComparison.Ordinal));
    }

    /// <summary>A key that is no dotted key, and an entry over two lines, are SND-CLI-003.</summary>
    [Fact]
    public void A_bad_key_or_entry_is_refused()
    {
        var writer = Create();

        Expect.Equal("SND-CLI-003", writer.PlanAdd("context..repos", "acme/app").Error.Code);
        Expect.Equal("SND-CLI-003", writer.PlanAdd(Key, "acme/app\nacme/other").Error.Code);
    }

    /// <summary>A key under a single value is SND-PROFILE-002.</summary>
    [Fact]
    public void A_key_under_a_single_value_is_refused() => Expect.Equal("SND-PROFILE-002", Create().PlanAdd("owner.repos", "acme/app").Error.Code);
}
