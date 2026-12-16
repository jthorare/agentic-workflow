using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Features.FindDuplicates;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Features.CodeIndexReads;
using Aw.Sindri.Host.Text;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri index duplicates --repo &lt;path&gt; [--base &lt;ref&gt;] [--head &lt;ref&gt;] [--json]' (issue 4928): the code index's duplicate check, in
/// process. It reads the repo's index file and git, never starts or calls the control plane, and calls no model. Exit 0 with an answer (clean
/// or with findings), 3 when the repo is not in the profile or has no index yet (nothing checked: a caller falls back to its own search), 2 for
/// a tool or index error (not a git repo, an unknown ref, a damaged index).
/// </summary>
internal static class DuplicatesCommand
{
    /// <summary>The command's form, for its errors and the usage text.</summary>
    internal const string Usage = "index duplicates --repo <path> [--base <ref>] [--head <ref>] [--json]";

    /// <summary>The exit code of a not-indexed answer.</summary>
    internal const int NotIndexedExit = 3;

    private static readonly string[] _valued = ["--repo", "--base", "--head"];

    /// <summary>Runs the check.</summary>
    /// <param name="args">The words after 'index duplicates'.</param>
    /// <param name="services">The scoped container: the profile scopes and the check.</param>
    /// <param name="output">Where the answer goes.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> Run(string[] args, IServiceProvider services, Output output, CancellationToken ct)
    {
        if (Parse(args) is not { } line)
        {
            return await output.Error(SindriErrors.InvalidInput.With($"'index duplicates {string.Join(' ', args)}' isn't a duplicates command: {Usage}")).ConfigureAwait(false);
        }

        var scope = await services.GetRequiredService<CodeIndexScopes>().Current(ct).ConfigureAwait(false);
        if (scope.IsError && scope.Error.Code != SindriErrors.ProfileMissing.Code)
        {
            return await output.Error(scope.Error).ConfigureAwait(false);
        }

        var request = new FindDuplicatesRequest(scope.IsError ? new CodeIndexScope([], new CodeIndexCaller(CallerKind.Service, Repo: null)) : scope.Value, Path.GetFullPath(line.Repo), line.Base, line.Head);
        var answer = await services.GetRequiredService<IService<FindDuplicatesRequest, DuplicatesAnswer>>().Handle(request, ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var exit = answer.Value.State == DuplicatesState.NotIndexed ? NotIndexedExit : 0;
        return line.Json ? await output.Json(answer.Value, exit).ConfigureAwait(false) : await output.Text(DuplicatesText.Answer(answer.Value), exit).ConfigureAwait(false);
    }

    /// <summary>The flags in any order, each once; '--repo' is required. Null for anything else.</summary>
    private static Line? Parse(string[] args)
    {
        var flags = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (flags.ContainsKey(arg) || !(arg == "--json" || (_valued.Contains(arg, StringComparer.Ordinal) && i + 1 < args.Length)))
            {
                return null;
            }

            flags[arg] = arg == "--json" ? string.Empty : args[++i];
        }

        return flags.TryGetValue("--repo", out var repo) && repo.Length > 0
            ? new Line(repo, flags.GetValueOrDefault("--base"), flags.GetValueOrDefault("--head"), flags.ContainsKey("--json"))
            : null;
    }

    private sealed record Line(string Repo, string? Base, string? Head, bool Json);
}
