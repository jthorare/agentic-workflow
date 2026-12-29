using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.Mate;

/// <summary>What a receipt file says when it can't be used. No path and no system text: a phone shows this.</summary>
/// <param name="Invalid">The error.</param>
/// <param name="Damaged">What it says of a file that can't be parsed.</param>
/// <param name="Closed">What it says of a file that can't be read or written.</param>
internal sealed record ReceiptRefusals(ErrorDefinition Invalid, string Damaged, string Closed)
{
    // why: the restart comes first: it ends the old conversation, so none of its messages can be typed again without a receipt
    public static ReceiptRefusals Mate { get; } = new(SindriErrors.MateReceiptsInvalid,
        "mate/messages.json in Sindri's home is damaged, so Sindri can't tell what it typed before; nothing was typed (fix, on the computer: run 'sindri mate restart', then move that file away)",
        "mate/messages.json in Sindri's home can't be read or written; nothing was typed (fix, on the computer: check the file's rights and the free disk space)");

    public static ReceiptRefusals Sessions { get; } = new(SindriErrors.SessionReceiptsInvalid,
        "sessions/messages.json in Sindri's home is damaged, so Sindri can't tell what it typed before; nothing was typed (fix, on the computer: look at the agents' terminals, then move that file away)",
        "sessions/messages.json in Sindri's home can't be read or written; nothing was typed (fix, on the computer: check the file's rights and the free disk space)");
}
