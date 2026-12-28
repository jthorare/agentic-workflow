namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>POST /sindri/workflow-runs/{run}/nodes/{node}/answer: a text or a choice, the item of a loop (null outside one), the version of the question and a note that goes with the answer.</summary>
internal sealed record AnswerStepBody(string? Text = null, string? Choice = null, int? Item = null, long? Ask = null, string? Note = null)
{
    /// <summary>The item to send for a step: none outside a loop.</summary>
    /// <param name="itemIndex">The step's item index, 0 outside a loop.</param>
    /// <returns>The item, or null.</returns>
    internal static int? LoopItem(int itemIndex) => itemIndex > 0 ? itemIndex : null;
}
