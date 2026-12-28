using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>The checked steps of a workshop file, and the hash an approval belongs to: it covers every field of every step, so any change of a step gives another one and a change of the file's layout doesn't.</summary>
public sealed class WorkshopPlan
{
    /// <summary>Where the file is in a worktree.</summary>
    public const string RelativePath = ".agentic-workflow/workshop.json";

    /// <summary>The most steps a file may have.</summary>
    internal const int MaxSteps = 20;

    private WorkshopPlan(IReadOnlyList<WorkshopStep> steps)
    {
        Steps = steps;
        Hash = HashOf(steps);
    }

    /// <summary>Gets the steps, in the order they start.</summary>
    public IReadOnlyList<WorkshopStep> Steps { get; }

    /// <summary>Gets the SHA-256 of the steps, in lower-case hex.</summary>
    public string Hash { get; }

    /// <summary>Checks the steps.</summary>
    /// <param name="steps">The steps as the file has them.</param>
    /// <returns>The plan, or SND-WORKSHOP-002 with the first rule a step breaks.</returns>
    public static Result<WorkshopPlan> Create(IReadOnlyList<WorkshopStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count is 0 or > MaxSteps)
        {
            return SindriErrors.WorkshopFileInvalid.With(string.Create(CultureInfo.InvariantCulture, $"a workshop file has 1 to {MaxSteps} steps"));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var servers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in steps)
        {
            var problem = WorkshopStepRules.Problem(step, servers) ?? (names.Add(step.Name) ? null : "has the name of an earlier step");
            if (problem is not null)
            {
                return SindriErrors.WorkshopFileInvalid.With($"step '{WorkshopStepRules.Printable(step.Name)}' {problem}");
            }

            if (step.Kind == WorkshopStepKind.Server)
            {
                _ = servers.Add(step.Name);
            }
        }

        return Opening(steps, servers.Count);
    }

    // One server's page opens. With one server there is no choice, so the file needn't say it.
    private static Result<WorkshopPlan> Opening(IReadOnlyList<WorkshopStep> steps, int servers) => (servers, steps.Count(static s => s.Open)) switch
    {
        (0, _) => SindriErrors.WorkshopFileInvalid.With("a workshop file needs a server: the one whose page opens"),
        (1, _) => new WorkshopPlan([.. steps.Select(static s => s with { Open = s.Kind == WorkshopStepKind.Server })]),
        (_, 1) => new WorkshopPlan([.. steps]),
        _ => SindriErrors.WorkshopFileInvalid.With("exactly one server has \"open\": true, the one whose page opens"),
    };

    /// <summary>The hash of the steps.</summary>
    /// <param name="steps">The steps.</param>
    /// <returns>SHA-256 in lower-case hex.</returns>
    internal static string HashOf(IReadOnlyList<WorkshopStep> steps)
    {
        var text = new StringBuilder("workshop-1\n");
        foreach (var step in steps)
        {
            string?[] fields = [step.Name, step.Kind.ToString(), step.Dir, step.Ready, step.Settings, step.Open ? "open" : null, .. step.Run];
            _ = text.Append(CultureInfo.InvariantCulture, $"{fields.Length}\n");
            foreach (var field in fields)
            {
                // why: the length goes first, so two different lists of words never write the same text
                _ = field is null ? text.Append("-\n") : text.Append(CultureInfo.InvariantCulture, $"{field.Length}:{field}\n");
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
