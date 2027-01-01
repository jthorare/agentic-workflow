using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <content>Which agent a person's message is meant for, and whether it can take one yet.</content>
internal sealed partial class CardWakeDelivery
{
    private static readonly TimeSpan _drawsWithin = TimeSpan.FromMinutes(2);

    private async ValueTask<Result<(LaunchId Launch, DateTimeOffset Turn)?>> AtTurn(
        LaunchId launch, HashSet<LaunchId> busy, CancellationToken cancellationToken, bool columnSkill = false)
    {
        var none = Results.Success<(LaunchId, DateTimeOffset)?>(value: null);
        // A timeout from display-message also holds the launch for this pass, before capture-pane runs.
        if (!busy.Add(launch) || ports.Files.TakenOver(launch) || !await targets.Takes(launch, cancellationToken).ConfigureAwait(false))
        {
            return none;
        }

        var row = await targets.Row(launch, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        if (await EndedTurn(launch, row.Value, columnSkill, cancellationToken).ConfigureAwait(false) is not { } turn)
        {
            return none;
        }

        _ = busy.Remove(launch);
        return (launch, turn);
    }

    private bool CanCheckTurn(LaunchId launch, LaunchRow? row, bool columnSkill) =>
        CardAgents.ReportsTurns(ports.Files, launch, row?.Target.Value) || (columnSkill && CardAgents.CanInspectForSkill(row));

    private async ValueTask<DateTimeOffset?> EndedTurn(LaunchId launch, LaunchRow? row, bool columnSkill, CancellationToken cancellationToken)
    {
        // A first hook may arrive during the pass. Keep a terminal-only launch busy so a later wake cannot overtake this one.
        if (!CanCheckTurn(launch, row, columnSkill))
        {
            return CardAgents.OnlyInTerminal(reportsTurnEnds: false, row?.Target.Value) ? null : await WithoutHooks(launch, cancellationToken).ConfigureAwait(false);
        }

        if (await targets.IdleTurn(launch, row, cancellationToken).ConfigureAwait(false) is not { } turn)
        {
            turns.Ready(launch, ready: true);   // it works
            return null;
        }

        if (!turns.Due(launch, turn, clock.GetUtcNow()))
        {
            return null;
        }

        // the message before began no turn that was reported, so only an empty box says that the agent waits for text
        // why: a text that got no Enter stands in the box, and the next one must not run into it (issue 7127)
        var takes = turns.HoldsText(launch) ? await ports.Terminal.HasEmptyBox(launch, cancellationToken).ConfigureAwait(false)
            : turns.Took(launch, turn) ? await targets.EmptyAfterSend(launch, row, turn, cancellationToken).ConfigureAwait(false)
            : await Drawn(launch, turn, row, cancellationToken).ConfigureAwait(false);
        return takes ? turn : null;
    }

    private async ValueTask<DateTimeOffset?> WithoutHooks(LaunchId launch, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return ports.Files.Started(launch) && turns.Due(launch, now, now)
            && (!turns.HoldsText(launch) || await ports.Terminal.HasEmptyBox(launch, cancellationToken).ConfigureAwait(false)) ? now : null;
    }

    // why: a resumed Claude Code reports the end of a turn before it has drawn its conversation, and a long one takes seconds. Text typed until then can get
    // lost, and nothing on the screen proves it (issue 7124). So nothing is typed without a box, and after a while the card asks a person to look
    private async ValueTask<bool> Drawn(LaunchId launch, DateTimeOffset turn, LaunchRow? row, CancellationToken cancellationToken)
    {
        var other = row is not null and not { Mode: LaunchMode.Resume, Target.Value: "claude-code" };
        var drawn = other || await ports.Terminal.HasDrawn(launch, cancellationToken).ConfigureAwait(false);
        turns.Ready(launch, drawn || clock.GetUtcNow() - turn < _drawsWithin);
        return drawn;
    }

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
        var reaches = await targets.Reaches(meant, launch.Value, cancellationToken).ConfigureAwait(false);
        return reaches.IsError ? reaches.Error : reaches.Value;
    }

    // why: no agent to type into is no fault of the pass: the message waits, and nothing is warned about every two seconds
    private static Result<(LaunchId Launch, DateTimeOffset Turn)?> Unresolved(Error error) =>
        string.Equals(error.Code, SindriErrors.InvalidInput.Code, StringComparison.Ordinal) ? Results.Success<(LaunchId, DateTimeOffset)?>(value: null) : error;
}
