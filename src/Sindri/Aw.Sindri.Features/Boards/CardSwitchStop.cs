using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>Ends the card's own agent for a switch (issue 5696): never in a turn or at a question, and a command it left running is shown to the person first.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardSwitchStop(CardAgentRest rest, ILaunchStop launcher, ILaunchSignals files, CardSwitchWarnings warnings)
{
    /// <summary>SND-WAKE-020 while the agent can't be ended, and at the first press while a command of it still runs in the background.</summary>
    internal async ValueTask<Result<Unit>> Waits(BoardCardId card, LaunchRow old, NewCardWake message, CancellationToken cancellationToken)
    {
        var held = await rest.Press(card, old, message.Request, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        if (held.Value.Waits is { } waits)
        {
            return Busy(waits);
        }

        if (!held.Value.Background)
        {
            return Unit.Value;
        }

        var since = files.BackgroundSince(old.Id);
        return warnings.Confirmed(card, new CardSwitchWarning(message.Agent, message.Model, message.Effort, old.Id, since), message.Request)
            ? Unit.Value
            : SindriErrors.WakeAgentBusy.With(Background(old, since));
    }

    /// <summary>Stops the agent; SND-WAKE-020 when nothing proves that it stopped.</summary>
    internal async ValueTask<Result<Unit>> End(BoardCardId card, LaunchRow old, CancellationToken cancellationToken)
    {
        // why: a caller that hangs up while the session ends must not leave the card without an agent
        cancellationToken.ThrowIfCancellationRequested();
        var stopped = await launcher.Stop(old.Id, CancellationToken.None).ConfigureAwait(false);
        if (stopped.IsError)
        {
            return Busy(CardWaits.Stopping);
        }

        warnings.Forget(card);
        return Unit.Value;
    }

    internal static Error Busy(string waits) => SindriErrors.WakeAgentBusy.With(waits + " Nothing was switched or sent (fix: send it again after that)");

    // why: no port reads which command it is, so the sentence says what is known and names no command
    private static string Background(LaunchRow old, DateTimeOffset? since)
    {
        var name = CardAgents.Name(old.Target.Value);
        var runs = since is { } at
            ? string.Create(CultureInfo.InvariantCulture, $"A command of {name} runs in the background since {at.UtcDateTime:yyyy-MM-dd HH:mm} UTC.")
            : $"A command of {name} runs in the background. Sindri can't tell since when.";
        return runs + " Sindri can't read which one: look in the agent's terminal. The switch ends the agent and that command. Nothing was switched or sent (fix: send the switch again to go on)";
    }
}
