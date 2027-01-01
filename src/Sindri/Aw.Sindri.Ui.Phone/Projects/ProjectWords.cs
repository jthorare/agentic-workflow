using System.Globalization;
using System.Net;
using Aw.Kernel;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Projects;

/// <summary>What the Projects tab says. Words the desktop's page has too come from its labels.</summary>
internal static class ProjectWords
{
    private const string Feature = "Projects";

    internal static string Of(ProjectView view) => view switch
    {
        ProjectView.NeedsMe => "Needs Me",
        ProjectView.MyWork => "My Work",
        ProjectView.All => "All",
        ProjectView.Triage => "Triage",
        _ => string.Empty,
    };

    internal static string Of(PhoneProjectSort sort) => sort switch
    {
        PhoneProjectSort.Updated => "Updated",
        PhoneProjectSort.Target => "Target",
        PhoneProjectSort.Name => "Name",
        PhoneProjectSort.Progress => "Progress",
        _ => string.Empty,
    };

    internal static string Of(ProjectGrouping grouping) => grouping switch
    {
        ProjectGrouping.State => "State",
        ProjectGrouping.Health => "Health",
        ProjectGrouping.Repo => "Repo",
        ProjectGrouping.None => "None",
        _ => string.Empty,
    };

    internal static (string Title, string Hint) Empty(ProjectView view) => view switch
    {
        ProjectView.NeedsMe => (Labels.ProjectsNeedsMeEmptyTitle, "Projects show here when one of their PRs waits on you."),
        ProjectView.MyWork => (Labels.ProjectsMyWorkEmptyTitle, "Projects you lead or make by hand show here."),
        ProjectView.All or ProjectView.Triage => ("No projects yet", "Add one from Linear or by hand."),
        _ => (string.Empty, string.Empty),
    };

    /// <summary>Why a call failed. A computer with an older Sindri is told apart from one that refuses.</summary>
    internal static string Failed(PhoneTabContext context, Error error, string feature = Feature) =>
        context.FeatureMismatch(error.IsNotFound() ? HttpStatusCode.NotFound : null, error.Code, feature) ?? UntrustedText.Block(error.Message);

    /// <summary>What to say when the owner check gave no yes. Nothing was sent then.</summary>
    internal static string NotConfirmed(BiometricGate gate) => gate.Guidance ?? "Not confirmed. Nothing was changed.";

    internal static string? HealthOf(ProjectCardView card) => card.Truth?.Health?.Level ?? card.Health;

    internal static PhoneTone Tone(string? health) => health switch
    {
        "onTrack" => PhoneTone.Ok,
        "atRisk" => PhoneTone.Warning,
        "offTrack" => PhoneTone.Error,
        _ => PhoneTone.Neutral,
    };

    /// <summary>How much of a project's work is done, from 0 to 100, or null when Sindri knows no work item of it.</summary>
    internal static double? Progress(ProjectCardView card) =>
        card.Truth is { TotalItems: > 0 } truth ? 100.0 * truth.DoneItems / truth.TotalItems : null;

    internal static string ProgressText(ProjectCardView card) =>
        card.Truth is { TotalItems: > 0 } truth
            ? string.Create(CultureInfo.InvariantCulture, $"{truth.DoneItems} of {truth.TotalItems} work items done")
            : string.Empty;

    internal static string Count(string word, int count) => count == 0 ? word : string.Create(CultureInfo.InvariantCulture, $"{word} {count}");
}
