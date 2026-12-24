using System.Text.Json.Nodes;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>The input of the re-run an answer starts: <c lang="json">{"plan": …, "reason": …}</c>, within what a re-run takes. The plan is cut before the note, and a cut text says so.</summary>
internal static class AnswerRerunInput
{
    private const string PlanCut = "[The plan was cut here to fit; the rest is not included.]";
    private const string ReasonCut = "[The reason was cut here to fit; the rest is not included.]";

    /// <summary>Builds the input.</summary>
    /// <param name="plan">The question as it was shown.</param>
    /// <param name="reason">The answer's note; empty when it had none.</param>
    /// <returns>The JSON text.</returns>
    internal static string Build(string plan, string reason)
    {
        if (Fits(plan, reason))
        {
            return Json(plan, reason);
        }

        var cut = Cut(plan, PlanCut, p => Fits(p, reason));
        return Fits(cut, reason) ? Json(cut, reason) : Json(cut, Cut(reason, ReasonCut, r => Fits(cut, r)));
    }

    // why: a character costs one to six in the JSON, so the longest start that fits is searched for and not counted
    private static string Cut(string text, string marker, Func<string, bool> fits)
    {
        var (low, high) = (0, text.Length);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (fits(Start(text, middle) + marker))
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return Start(text, low) + marker;
    }

    // why: half of a surrogate pair is no character
    private static string Start(string text, int length) => text[..(length > 0 && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

    private static bool Fits(string plan, string reason) => Json(plan, reason).Length <= RerunWorkflowRunService.MaxInput;

    private static string Json(string plan, string reason) => new JsonObject { ["plan"] = plan, ["reason"] = reason }.ToJsonString(RerunWorkflowRunService.AsRead);
}
