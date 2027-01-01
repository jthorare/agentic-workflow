using Aw.Kernel;

namespace Aw.Workshop.Core;

/// <summary>Topological ordering of workshop steps by <see cref="WorkshopStep.DependsOn"/>, breaking ties by original file order.</summary>
internal static class WorkshopStepOrder
{
    /// <summary>Orders <paramref name="steps"/> so every dependency runs before its dependents.</summary>
    /// <param name="steps">Steps with unique names in file order.</param>
    /// <returns>The ordered steps, or SND-WORKSHOP-002 when a dependency is unknown or forms a cycle.</returns>
    internal static Result<IReadOnlyList<WorkshopStep>> Sort(IReadOnlyList<WorkshopStep> steps)
    {
        if (!steps.Any(static s => s.DependsOn is { Count: > 0 }))
        {
            return Results.Success(steps);
        }

        var built = BuildGraph(steps);
        return built.IsError ? built.Error : Kahn(steps, built.Value.InDegree, built.Value.Dependents);
    }

    private static Result<(int[] InDegree, List<int>[] Dependents)> BuildGraph(IReadOnlyList<WorkshopStep> steps)
    {
        var indexByName = new Dictionary<string, int>(steps.Count, StringComparer.Ordinal);
        for (var i = 0; i < steps.Count; i++)
        {
            indexByName[steps[i].Name] = i;
        }

        var inDegree = new int[steps.Count];
        var dependents = Enumerable.Range(0, steps.Count).Select(static _ => new List<int>()).ToArray();
        for (var i = 0; i < steps.Count; i++)
        {
            var problem = AddEdges(steps[i], i, indexByName, inDegree, dependents);
            if (problem is not null)
            {
                return problem;
            }
        }

        return (inDegree, dependents);
    }

    private static Error? AddEdges(WorkshopStep step, int index, Dictionary<string, int> indexByName, int[] inDegree, List<int>[] dependents)
    {
        if (step.DependsOn is not { Count: > 0 } deps)
        {
            return null;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dep in deps)
        {
            if (!seen.Add(dep))
            {
                continue;
            }

            if (!indexByName.TryGetValue(dep, out var target))
            {
                return WorkshopErrors.WorkshopFileInvalid.With(
                    $"step '{WorkshopStepRules.Printable(step.Name)}' depends on '{WorkshopStepRules.Printable(dep)}', which isn't in the file");
            }

            if (target == index)
            {
                return WorkshopErrors.WorkshopFileInvalid.With($"step '{WorkshopStepRules.Printable(step.Name)}' can't depend on itself");
            }

            dependents[target].Add(index);
            inDegree[index]++;
        }

        return null;
    }

    private static Result<IReadOnlyList<WorkshopStep>> Kahn(IReadOnlyList<WorkshopStep> steps, int[] inDegree, List<int>[] dependents)
    {
        var ready = new PriorityQueue<int, int>();
        for (var i = 0; i < steps.Count; i++)
        {
            if (inDegree[i] == 0)
            {
                ready.Enqueue(i, i);
            }
        }

        var ordered = new List<WorkshopStep>(steps.Count);
        while (ready.TryDequeue(out var current, out _))
        {
            ordered.Add(steps[current]);
            foreach (var next in dependents[current])
            {
                if (--inDegree[next] == 0)
                {
                    ready.Enqueue(next, next);
                }
            }
        }

        return ordered.Count == steps.Count
            ? ordered
            : WorkshopErrors.WorkshopFileInvalid.With("steps have a depends_on cycle");
    }
}
