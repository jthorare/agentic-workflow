using System.Globalization;
using System.Text;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Projects.Http;
using Aw.Sindri.Contracts.Setup.Http;
using Aw.Sindri.Core.Control;
using ViewsStatus = Aw.Sindri.Contracts.Home.Http.ViewsStatus;

namespace Aw.Sindri.Host.Commands;

/// <summary>The startup summary (factory addendum §17.29.1): one labelled line per part, state always as words.</summary>
internal static class SummaryText
{
    internal static string Render(GetStatusResponse status, ControlEndpoint endpoint, string? ui)
    {
        var lines = new StringBuilder();
        Line(lines, "profile", Profile(status.Profile));
        Line(lines, "services", status.Services.Count == 0
            ? "none scheduled"
            : string.Join(" · ", status.Services.Select(s => $"{s.Name.Value} every {s.Every}{LastRun(s.LastRun)}")));
        if (status.Views is { } views)
        {
            Line(lines, "views", Views(views));
        }

        if (status.Health is { } health)
        {
            Health(lines, health);
        }

        Line(lines, "api", endpoint.Url.Authority);
        if (ui is not null)
        {
            Line(lines, "ui", ui);
        }

        Line(lines, "lease", status.Running
            ? string.Create(CultureInfo.InvariantCulture, $"held by pid {status.Pid}, epoch {status.Epoch}")
            : "not held");
        Line(lines, "ready", Ready(status.Profile));
        return lines.ToString();
    }

    private static string Views(ViewsStatus v) => v switch
    {
        { Stalled: true } => $"{StalledPhrase(v)}: run `{Core.Views.EmptyText.FixFor(v.StalledType)}`",
        { Rebuilding: true } => string.Create(CultureInfo.InvariantCulture, $"rebuilding (cursor {v.Cursor} of {v.LedgerHead})"),
        _ => string.Create(CultureInfo.InvariantCulture, $"cursor {v.Cursor} of {v.LedgerHead}"),
    };

    private static string StalledPhrase(ViewsStatus views) => views.StalledAt is { } at
        ? string.Create(CultureInfo.InvariantCulture, $"stalled at {at} ({views.StalledType})")
        : $"can't be updated ({views.StalledType})";

    private static void Health(StringBuilder lines, HealthReport health)
    {
        Line(lines, "health", health.Word.ToString().ToLowerInvariant());
        foreach (var problem in health.Problems)
        {
            lines.Append(' ', 14).Append(problem.Code).Append(' ').AppendLine(problem.Text);
        }
    }

    private static string Profile(ProfileStatus p) => p switch
    {
        { ProblemKind: "missing" } => "not set up yet: finish setup in the app (or 'sindri setup' to see the steps)",
        { Problem: { } problem } => $"{problem}",
        { Live: null } => $"{p.Source} (no hash)",
        _ => $"{p.Source} (hash {p.Live.Value.Value[..6]})",
    };

    private static string Ready(ProfileStatus p) => p switch
    {
        { ProblemKind: "missing" } => "running; setup isn't finished",
        { Problem: not null } => "running; the live profile file has a problem",
        _ => "running",
    };

    private static string LastRun(DateTimeOffset? at) =>
        at is { } t ? string.Create(CultureInfo.InvariantCulture, $" (last {t:HH:mm:ss}Z)") : string.Empty;

    private static void Line(StringBuilder lines, string label, string value) =>
        lines.Append("  ").Append(label.PadRight(9)).Append(' ').AppendLine(value);
}
