using System.Globalization;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Host.Commands;

/// <summary>Describe the deleted workflow and any resources left on disk.</summary>
internal static class WorkflowDeleteText
{
    internal static string Sentence(this DeleteWorkflowResponse response)
    {
        var runs = response.RunsKept == 1 ? "1 run" : response.RunsKept.ToString(CultureInfo.InvariantCulture) + " runs";
        var line = string.Create(CultureInfo.InvariantCulture, $"Deleted {response.Slug.Value}. {runs} kept, {response.BytesFreed / 1_000_000.0:0.0} MB freed");
        var plain = response.ResourcesStayed.Where(static s => !IsMovedAside(s)).ToList();
        var aside = response.ResourcesStayed.Where(IsMovedAside).ToList();
        if (plain.Count > 0)
        {
            line += ". These resources stayed: " + string.Join(", ", plain) + "; run 'sindri resources purge <owner>' to try again";
        }

        return aside.Count == 0 ? line : line + ". Move these folders back by hand, a purge can't find them: " + string.Join("; ", aside);
    }

    private static bool IsMovedAside(string stayed) => stayed.Contains(" (", StringComparison.Ordinal);
}
