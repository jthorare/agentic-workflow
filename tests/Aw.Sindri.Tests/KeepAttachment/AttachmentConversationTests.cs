using Aw.Kernel.Testing;
using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using A = Aw.Sindri.Testing.A;

namespace Aw.Sindri.Tests.KeepAttachment;

/// <summary>Issue 6083: which launch's folder a conversation keeps.</summary>
[Lane(TestLane.Unit)]
public sealed class AttachmentConversationTests
{
    private static readonly SessionId _conversation = SessionId.From("conv-1");

    [Fact]
    public void The_first_launch_is_the_one_asked_for_first_and_never_a_terminal_opened_on_it()
    {
        var began = Row('a', LaunchMode.Open, asked: 0, changed: 30);
        var attach = Row('b', LaunchMode.Attach, asked: 1, changed: 20);
        var resumed = Row('c', LaunchMode.Resume, asked: 2, changed: 25);

        Assert.Equal(began.Id, AttachmentConversation.First([attach, resumed, began], _conversation)?.Id);
    }

    private static LaunchRow Row(char id, LaunchMode mode, int asked, long changed) => new(
        LaunchId.From("LCH-" + new string(id, 32)), A.FirstItemId, Repo: null, mode, AgentId.From("claude-code"), "engine", LaunchState.Started,
        KnownInstants.Epoch.AddMinutes(asked), OutcomeAt: null, Code: null, Message: null, Stage: null, _conversation, ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null,
        new LaunchStep(), changed);
}
