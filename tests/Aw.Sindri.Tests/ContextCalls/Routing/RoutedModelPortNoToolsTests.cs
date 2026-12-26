using Aw.Context.Core.Models;
using Aw.Judge.Core.Providers;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.ContextCalls.Routing;

/// <summary>Issue 6774, F7: a call that asks for no tools reaches claude only.</summary>
[Lane(TestLane.Unit)]
public sealed class RoutedModelPortNoToolsTests
{
    private static ModelRequest Request() => RouterRig.Request(ModelPurpose.WorkflowPrompt) with { NoTools = true };

    [Fact]
    public async Task A_limited_claude_is_not_replaced_by_a_harness_with_tools()
    {
        var codex = new ScriptedCli(ProviderName.CodexCli, RouterRig.Answered("from codex"));
        var cursor = new ScriptedCli(ProviderName.CursorCli, RouterRig.Answered("from cursor"));
        var rig = new RouterRig(settings: null, new ScriptedCli(ProviderName.ClaudeCli, RouterRig.Limit()), codex, cursor);

        var answer = await rig.Ask(Request());

        Assert.True(answer.IsError);
        Assert.Empty(codex.Asked);
        Assert.Empty(cursor.Asked);
    }

    [Fact]
    public async Task With_no_claude_the_call_is_refused_and_says_why()
    {
        var codex = new ScriptedCli(ProviderName.CodexCli, RouterRig.Answered("from codex"));
        var rig = new RouterRig(settings: null, codex);

        var answer = await rig.Ask(Request());

        Assert.Contains("only claude", answer.Error.Message, StringComparison.Ordinal);
        Assert.Empty(codex.Asked);
    }
}
