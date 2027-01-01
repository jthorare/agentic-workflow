using System.Text;
using Aw.Kernel;
using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure;

/// <summary>Port variable substitution (${STEP_*_PORT:-default}, $$VAR -> $VAR) and relative path normalization for process-compose files.</summary>
internal static class ProcessComposePorts
{
    /// <summary>Rewrites approved STEP_*_PORT expansions to ${STEP_*_PORT} and $$ to literal $, refusing all other $VAR references.</summary>
    internal static Result<string> WithPorts(string text, string who)
    {
        var output = new StringBuilder(text.Length);
        var at = 0;
        while (at < text.Length)
        {
            if (text[at] != '$')
            {
                _ = output.Append(text[at++]);
                continue;
            }

            var step = ReadDollar(text, ref at, who, output);
            if (step is not null)
            {
                return step;
            }
        }

        return output.ToString();
    }

    /// <summary>Normalizes a relative path (optionally under <paramref name="workingDir"/>) and ensures it stays inside the worktree.</summary>
    internal static Result<string?> NormalizeRelativePath(string? workingDir, string? path, string who, string field, bool allowRoot)
    {
        if (string.IsNullOrEmpty(path))
        {
            return Results.Success<string?>(value: null);
        }

        if (path[0] is '/' or '~' || path.Contains('\\', StringComparison.Ordinal))
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} has '{field}' outside the worktree");
        }

        var combined = string.IsNullOrEmpty(workingDir) ? path : workingDir + "/" + path;
        return CollapseSegments(combined, who, field, allowRoot);
    }

    private static Error? ReadDollar(string text, ref int at, string who, StringBuilder output)
    {
        if (at + 1 < text.Length && text[at + 1] == '$')
        {
            _ = output.Append('$');
            at += 2;
            return null;
        }

        var braced = at + 1 < text.Length && text[at + 1] == '{';
        var start = braced ? at + 2 : at + 1;
        var end = ScanName(text, start);
        var name = text[start..end];
        if (!IsStepPortName(name))
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} uses ${name}, which Workshop doesn't fill in. Write $${name} to leave it to the shell.");
        }

        if (braced)
        {
            var closed = AdvanceBraced(text, end, name, who);
            if (closed.IsError)
            {
                return closed.Error;
            }

            end = closed.Value;
        }

        _ = output.Append("${").Append(name).Append('}');
        at = end;
        return null;
    }

    private static int ScanName(string text, int start)
    {
        var end = start;
        while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '_'))
        {
            end++;
        }

        return end;
    }

    private static bool IsStepPortName(string name) =>
        name.Length > 10 && name.StartsWith("STEP_", StringComparison.Ordinal) && name.EndsWith("_PORT", StringComparison.Ordinal);

    private static Result<int> AdvanceBraced(string text, int end, string name, string who)
    {
        var close = text.IndexOf('}', end);
        if (close < 0)
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} uses ${{{name} without a closing '}}'.");
        }

        var otherwise = text[end..close];
        if (otherwise.Length > 0 && !otherwise.StartsWith(":-", StringComparison.Ordinal))
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} uses ${{{name} in a way Workshop doesn't read. Write ${{{name}:-<default port>}}.");
        }

        return close + 1;
    }

    private static Result<string?> CollapseSegments(string combined, string who, string field, bool allowRoot)
    {
        var parts = new List<string>();
        foreach (var segment in combined.Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (parts.Count == 0)
                {
                    return WorkshopErrors.WorkshopFileInvalid.With($"{who} has '{field}' outside the worktree");
                }

                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            parts.Add(segment);
        }

        return parts.Count == 0
            ? allowRoot
                ? Results.Success<string?>(value: null)
                : WorkshopErrors.WorkshopFileInvalid.With($"{who} has '{field}' pointing to the worktree folder, not a file")
            : string.Join('/', parts);
    }
}
