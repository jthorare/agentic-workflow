using System.Globalization;
using System.Net;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>The words of the Reviews tab that the desktop has no word for, and the ones both say.</summary>
internal static class ReviewWords
{
    internal const string Waiting = "Waiting on you";
    internal const string Yours = "Yours";

    private const int ShaLength = 7;

    internal static string Ref(string repo, int number) => string.Create(CultureInfo.InvariantCulture, $"{repo}#{number}");

    internal static string Short(string sha) => sha.Length > ShaLength ? sha[..ShaLength] : sha;

    internal static string Count(string word, int count) => count == 0 ? word : string.Create(CultureInfo.InvariantCulture, $"{word} {count}");

    /// <summary>Why a call failed. A computer with an older Sindri is told apart from one that refuses.</summary>
    internal static string Failed(PhoneTabContext context, Error error) =>
        context.FeatureMismatch(IsRouteMissing(error) ? HttpStatusCode.NotFound : null, error.Code, "Reviews") ?? UntrustedText.Block(error.Message);

    /// <summary>What to say when the owner check gave no yes. Nothing was sent then.</summary>
    internal static string NotConfirmed(BiometricGate gate) => gate.Guidance ?? "Not confirmed. Nothing was sent.";

    // why: Sindri answers 404 with a code of its own for a pull request that isn't there, and only an older Sindri has no such route
    private static bool IsRouteMissing(Error error) => error.IsNotFound() && !error.Code.StartsWith("SND-REVIEW-", StringComparison.Ordinal);

    internal static PhoneChip Ci(string ci) => ci switch
    {
        "pass" => new("CI passing", PhoneTone.Ok),
        "fail" => new("CI failing", PhoneTone.Error),
        "running" => new("CI running", PhoneTone.Primary),
        "cancelled" => new("CI didn't run", PhoneTone.Warning),
        "notRead" => new("CI not read", PhoneTone.Neutral),
        _ => new("No CI", PhoneTone.Neutral),
    };

    internal static PhoneChip? Decision(string? decision) => decision switch
    {
        "approved" => new(Labels.ReviewsDecisionApproved, PhoneTone.Ok),
        "changes" => new(Labels.ReviewsDecisionChanges, PhoneTone.Warning),
        _ => null,
    };

    internal static PhoneChip Check(string status) => status switch
    {
        "pass" => new(Labels.ReviewCheckPass, PhoneTone.Ok),
        "fail" => new(Labels.ReviewCheckFail, PhoneTone.Error),
        "needsTick" => new(Labels.ReviewCheckNeedsTick, PhoneTone.Warning),
        "running" => new(Labels.ReviewCheckRunning, PhoneTone.Primary),
        "ticked" => new("ticked", PhoneTone.Ok),
        "claimed" => new(Labels.ReviewCheckClaimed, PhoneTone.Neutral),
        "cancelled" => new(Labels.ReviewCheckNotRun, PhoneTone.Warning),
        _ => new(UntrustedText.Line(status), PhoneTone.Neutral),
    };

    internal static PhoneChip Run(string status, string? conclusion) => !string.Equals(status, "completed", StringComparison.Ordinal)
        ? new(Labels.ReviewCheckRunning, PhoneTone.Primary)
        : conclusion switch
        {
            "success" => new("passed", PhoneTone.Ok),
            "skipped" or "neutral" => new(conclusion, PhoneTone.Neutral),
            "cancelled" => new("cancelled", PhoneTone.Warning),
            _ => new("failed", PhoneTone.Error),
        };
}
