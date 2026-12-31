using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Proofs as the control plane answers them.</summary>
internal static class BoardProofSamples
{
    internal static FixProofView Proof(string verdict) => new(new string('a', 40), new string('b', 40), DateTimeOffset.UnixEpoch, verdict, "why", ["old", "new"])
    {
        Steps = ["1. Open /orders. Expects the element \"save\" to show.", "2. Click the button \"Save\". Expects the text \"Saved\" to show."],
    };
}
