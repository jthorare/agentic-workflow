using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <content>Which agent a person's message is meant for.</content>
internal sealed partial class CardWakeDelivery
{
    // why: a person's message is for the agent they saw, so only its own conversation takes it. Once that agent is over, the card's next one does
    private async ValueTask<Result<bool>> Meant(CardWake wake, LaunchId launch, CancellationToken cancellationToken)
    {
        if (!CardWakeSentences.IsPerson(wake.Source) || wake.Launch is not { } meant)
        {
            return true;
        }

        var over = await Gone(meant, cancellationToken).ConfigureAwait(false);
        var same = over.IsError || over.Value ? over : await InConversation(meant, launch, cancellationToken).ConfigureAwait(false);
        return same;
    }

    // why: an ended agent whose resume is on its way is not over: the message is for the session that goes on with its conversation
    private async ValueTask<Result<bool>> Gone(string meant, CancellationToken cancellationToken)
    {
        var over = await targets.Over(meant, cancellationToken).ConfigureAwait(false);
        if (over.IsError || !over.Value || columns is null)
        {
            return over;
        }

        var coming = await columns.Coming(meant, cancellationToken).ConfigureAwait(false);
        return coming.IsError ? coming.Error : !coming.Value;
    }

    private async ValueTask<Result<bool>> InConversation(string meant, LaunchId launch, CancellationToken cancellationToken)
    {
        var same = await targets.Conversation(meant, cancellationToken).ConfigureAwait(false);
        return same.IsError ? same.Error : same.Value.Contains(launch.Value);
    }

    // why: no agent to type into is no fault of the pass: the message waits, and nothing is warned about every two seconds
    private static Result<(LaunchId Launch, DateTimeOffset Turn)?> Unresolved(Error error) =>
        string.Equals(error.Code, SindriErrors.InvalidInput.Code, StringComparison.Ordinal) ? Results.Success<(LaunchId, DateTimeOffset)?>(value: null) : error;
}
