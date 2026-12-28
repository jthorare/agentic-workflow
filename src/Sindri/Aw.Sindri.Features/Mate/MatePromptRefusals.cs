using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>The refusals that come from what stands in the Mate's prompt (issue 7089).</summary>
internal static class MatePromptRefusals
{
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
