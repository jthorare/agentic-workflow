using Aw.Sindri.Core.PhonePush;
using Xunit;

namespace Aw.Sindri.Testing.PhonePush;

/// <summary>The contract every <see cref="IPhonePush"/> honours, run against the fake and against Apple's sender with a local server.</summary>
public abstract class PhonePushContract
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>A sender that can send.</summary>
    /// <param name="gone">The one address Apple no longer knows.</param>
    /// <returns>The sender.</returns>
    protected abstract ValueTask<IPhonePush> Create(PushAddress gone);

    /// <summary>A sender that was set up says that it can send.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_sender_that_is_set_up_can_send()
    {
        var push = await Create(new PushAddress("bbbb", PushEnvironment.Production));

        Expect.True(push.CanSend());
    }

    /// <summary>A note to a known address is sent; one to a forgotten address answers that it is gone.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_known_address_is_sent_to_and_a_forgotten_one_is_gone()
    {
        var gone = new PushAddress("bbbb", PushEnvironment.Production);
        var push = await Create(gone);

        var sent = await push.Send(new PushAddress("aaaa", PushEnvironment.Production), new PushNote(1, "tap-1"), Cancel);
        var forgotten = await push.Send(gone, new PushNote(1, "tap-1"), Cancel);

        Expect.True(sent.Result == PushResult.Sent && forgotten.Result == PushResult.Gone);
    }
}
