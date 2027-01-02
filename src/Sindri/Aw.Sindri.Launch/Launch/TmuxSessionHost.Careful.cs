using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class TmuxSessionHost
{
    // Types like SendReply, the careful way. It never presses Escape.
    internal async ValueTask<CardReplySend> SendCarefully(HostRef host, string line, CarefulTyping careful, Func<ValueTask<bool>> mayType, CancellationToken cancellationToken)
    {
        using var keyboard = await Keyboard(host, cancellationToken).ConfigureAwait(false);
        if (await Input(host, cancellationToken).ConfigureAwait(false) != TerminalInput.Ready)
        {
            return CardReplySend.Refused;
        }

        var prompt = Prompt(host, mayType, _notKnown, cancellationToken) with { Careful = careful };
        var sent = await TypeThenEnter(line, prompt, cancellationToken).ConfigureAwait(false);
        return sent.Sent == CardReplySend.Sent ? await ReadBack(host, line, sent.Shown, cancellationToken).ConfigureAwait(false) : sent.Sent;
    }

    // why: the careful way looks at the screen first
    private static async ValueTask<PromptState> Ready(PromptTerminal prompt)
    {
        var screen = await prompt.Screen().ConfigureAwait(false);
        if (prompt.Careful?.Refuses(screen) == true)
        {
            return new(CardReplySend.Refused, Boxed: false);
        }

        var ready = await AgentPrompt.Ready(prompt, screen).ConfigureAwait(false);

        // why: a list to pick from is said first; its marked option is not a draft
        return ready.Hindrance is null && prompt.Careful?.Draft == true ? new(CardReplySend.Draft, Boxed: false) : ready;
    }
}
