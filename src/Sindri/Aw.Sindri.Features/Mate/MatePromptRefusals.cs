using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>The refusals that come from what stands in the Mate's prompt (issue 7089).</summary>
internal static class MatePromptRefusals
{
    /// <summary>What a person reads when the text stands in the box without Enter (issue 7127).</summary>
    internal const string NotEntered = "Your text stands in the Mate's input box. Sindri did not press Enter, because it can't tell the box from a question. Open the Mate's terminal and press Enter yourself.";

    /// <summary>The refusal, or null for every other outcome.</summary>
    internal static Error? Of(MateSend send)
    {
        if (send == MateSend.Draft)
        {
            return SindriErrors.MateChatUnavailable.With("a draft stands in the Mate's input box; nothing was typed (fix: send or clear it in the Mate's terminal)");
        }

        return send == MateSend.NoLetters
            ? SindriErrors.MateChatUnavailable.With("the Mate's prompt reads letters as commands (vim keys) and did not go back to text; nothing was typed (fix: press i in the Mate's terminal, after Escape when it shows VISUAL)")
            : null;
    }
}
