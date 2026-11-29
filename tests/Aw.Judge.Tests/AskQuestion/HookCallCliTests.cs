using Aw.Judge.Core.Decisions;
using Aw.Judge.Core.Ids;

namespace Aw.Judge.Tests.AskQuestion;

// Issue 4256: 'judge <question>' reads AW_HOOK_CALL at the Host edge and stores it on the decision row; absent or malformed is NULL.
public sealed class HookCallCliTests : IDisposable
{
    private const string Ack = """{"text":"ok","senderKind":"teammate"}""";

    private readonly TempStateDirectory _state = new();

    private async Task<DecisionRecord> Asked(string? hookCall)
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        if (hookCall is not null)
        {
            environment["AW_HOOK_CALL"] = hookCall;
        }

        var run = await new JudgeCli(_state) { Environment = environment }.RunWithInput(Ack, "wake-gate");
        Assert.Equal(0, run.ExitCode);
        var id = run.Json().GetProperty("id").GetString();
        return (await _state.DecisionLog().Find(DecisionId.From(id!), TestContext.Current.CancellationToken)).Value;   // why: a decided envelope has an id
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_hook_call_comes_from_AW_HOOK_CALL_and_round_trips()
    {
        var row = await Asked("s-1:4242:1795510634.123456");

        Assert.Equal(HookCall.From("s-1:4242:1795510634.123456"), row.HookCall);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("")]
    [InlineData("s-1:4242")]
    [InlineData("the prompt text:4242:1795510634")]
    [InlineData("s-1:-3:1795510634")]
    public async Task A_malformed_AW_HOOK_CALL_is_stored_as_null(string value) =>
        Assert.Null((await Asked(value)).HookCall);

    [Fact, Trait("Lane", "integration")]
    public async Task Without_AW_HOOK_CALL_the_row_has_no_hook_call() =>
        Assert.Null((await Asked(hookCall: null)).HookCall);

    public void Dispose() => _state.Dispose();
}
