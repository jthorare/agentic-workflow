using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.ListMessageRows;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>#3952 (messages spec §7.2, §8.5): Needs reply reads 'messages.requestPhrases' from the live profile, so a request phrase without a '?' makes a direct question.</summary>
[Lane(TestLane.Integration)]
public sealed class ListMessageRowsPhrasesTests : IDisposable
{
    private readonly MessagesHome _home = new(TimeProvider.System);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    private async Task<ListMessageRowsResponse> NeedsReply(SindriProfile? profile)
    {
        await _home.Conversation("T0HARBOR", "D0SAM", ConversationKind.Dm);
        _ = await _home.Put(new StoredMessage("D0SAM", MessagesHome.Ts(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)), ThreadTs: null, "U0SAM", "please ship the fare table today", Mine: false, NamesMe: false));
        var profiles = new InMemoryProfiles();
        if (profile is not null)
        {
            profiles.Live = new LoadedProfile(profile, ProfileHash.From(new string('a', 64)), "/home/profile.yaml");
        }

        var answer = await new ListMessageRowsService(_home.Store, new FixedCallerContextAccessor(current: null), profiles).Handle(new ListMessageRowsRequest(MessageList.NeedsReply, After: null, Limit: 50), Cancel);
        Assert.True(answer.IsSuccess);
        return answer.Value;
    }

    [Fact]
    public async Task A_request_phrase_of_the_profile_and_no_question_mark_is_a_direct_question()
    {
        var answer = await NeedsReply(new SindriProfile(1, "thor", Messages: new MessagesSettings(RequestPhrases: ["please ship"])));

        Assert.Equal(MessageClass.DirectQuestion, Assert.Single(answer.Rows).Class);
    }

    [Fact]
    public async Task The_default_phrases_apply_when_the_profile_has_no_messages_block()
    {
        var answer = await NeedsReply(new SindriProfile(1, "thor"));

        Assert.Equal(MessageClass.DirectQuestion, Assert.Single(answer.Rows).Class);
    }

    [Fact]
    public async Task An_empty_phrase_list_leaves_only_the_question_mark()
    {
        var answer = await NeedsReply(new SindriProfile(1, "thor", Messages: new MessagesSettings(RequestPhrases: [])));

        Assert.Empty(answer.Rows);
    }

    [Fact]
    public async Task An_unreadable_profile_falls_back_to_the_default_phrases()
    {
        var answer = await NeedsReply(profile: null);

        Assert.Equal(MessageClass.DirectQuestion, Assert.Single(answer.Rows).Class);
    }
}
