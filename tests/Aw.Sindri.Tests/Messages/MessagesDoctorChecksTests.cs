using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.MessagesDoctor;
using Aw.Sindri.Tests.Connections;

namespace Aw.Sindri.Tests.Messages;

/// <summary>The four 'messages:*' doctor rows (messages spec §8.4, §14 M1f, T1): token, sync, store and model. A box with no Slack connection reads 'not configured' on all four, and no row ever holds a token or message text.</summary>
[Lane(TestLane.Integration)]
public sealed class MessagesDoctorChecksTests : IDisposable
{
    private static readonly string[] _names = ["messages:token", "messages:sync", "messages:store", "messages:model"];

    private readonly ConnectionHarness _h = new();
    private readonly MessagesHome _home;

    public MessagesDoctorChecksTests()
    {
        _home = new MessagesHome(_h.Clock);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    private async Task<IReadOnlyList<DoctorCheck>> Rows() => await new MessagesDoctorChecks(_h.Store, _h.Ledger, _home.Store, _h.Clock, _h.Environment).Run(Cancel);

    [Fact]
    public async Task No_connection_gives_four_ok_rows_that_say_not_configured()
    {
        var rows = await Rows();

        Assert.True(_names.SequenceEqual(rows.Select(static r => r.Name), StringComparer.Ordinal));
        Assert.All(rows, static r =>
        {
            Assert.Equal(CheckState.Ok, r.State);
            Assert.StartsWith("not configured (", r.Detail, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("SLACK_TOKEN")]
    [InlineData("AW_MESSAGES_TOKEN")]
    public async Task A_leftover_token_variable_warns_by_name_and_never_shows_its_value(string variable)
    {
        _h.Environment.Set(variable, "xo" + "xp-not-a-real-value");

        var row = Assert.Single(await Rows(), static c => string.Equals(c.Name, "messages:token", StringComparison.Ordinal));

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains(variable, row.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("not-a-real-value", row.Detail, StringComparison.Ordinal);
        Assert.Equal($"unset {variable}", row.Fix);
    }
}
