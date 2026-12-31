using Aw.Sindri.Contracts.Workflows;
namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>Client-side interpretation of AnswerStepBody.</summary>
internal static class AnswerStepBodyExtensions
{
    extension(AnswerStepBody)
    {
        /// <summary>The item to send for a step: none outside a loop.</summary>
        /// <param name="itemIndex">The step's item index, 0 outside a loop.</param>
        /// <returns>The item, or null.</returns>
        internal static int? LoopItem(int itemIndex) => itemIndex > 0 ? itemIndex : null;
    }

}
