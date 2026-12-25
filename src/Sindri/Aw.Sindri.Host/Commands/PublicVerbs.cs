using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel.Services;
using Aw.Sindri.Core.PublicText;
using Aw.Sindri.Features.PublicCheck;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri public check' (docs/workflows/shared-boards.md): whether files may become public. It runs in this process, prints
/// file, line and rule and never the text it found: exit 0 clean, 1 hits, 2 could not check.
/// </summary>
/// <param name="services">The CLI's scoped services.</param>
/// <param name="output">Where answers go.</param>
internal sealed class PublicVerbs(IServiceProvider services, Output output)
{
    internal const string Usage = "public check <file or folder>... [--repo <clone>] [--public-only] [--json]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        try
        {
            return await Verb(args, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // why: whatever goes wrong, this command must end in 2, never in a code a hook or a script reads as clean
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // why: the message of an exception can hold the text that was being checked
            return await output.Text($"public check: could not check ({e.GetType().Name})", 2).ConfigureAwait(false);
        }
    }

    private Task<int> Verb(string[] args, CancellationToken ct) => args switch
    {
        ["check", .. var rest] when Parse(rest) is { } parsed => Report(parsed.Request, parsed.Json, ct),
        _ => output.Text($"sindri {Usage}", 2),
    };

    /// <summary>Runs a check and prints it.</summary>
    /// <param name="request">What to check.</param>
    /// <param name="json">Whether to print JSON.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>0 clean, 1 hits, 2 could not check.</returns>
    private async Task<int> Report(CheckPublicTextRequest request, bool json, CancellationToken ct)
    {
        var done = await services.GetRequiredService<IService<CheckPublicTextRequest, CheckPublicTextResponse>>().Handle(request, ct).ConfigureAwait(false);
        if (done.IsError)
        {
            _ = await output.Error(done.Error).ConfigureAwait(false);
            return 2;
        }

        var (findings, lines, names, home) = done.Value;
        var code = findings.Count == 0 ? 0 : 1;
        return await output.Text(json ? Json(findings, lines, names) : Text(findings, lines, names, home), code).ConfigureAwait(false);
    }

    private static string Text(IReadOnlyList<PublicFinding> findings, int lines, bool names, string? home)
    {
        var rows = findings.Select(static f => string.Create(CultureInfo.InvariantCulture, $"{f.Source}:{f.Line}: rule {f.Rule}: {f.What}"));
        var total = string.Create(CultureInfo.InvariantCulture, $"public check: {findings.Count} findings in {lines} lines{(names ? "; names from " + home : "; rule 4 (private names) did not run")}");
        return string.Join('\n', rows.Append(total));
    }

    private static string Json(IReadOnlyList<PublicFinding> findings, int lines, bool names) => new JsonObject
    {
        ["findings"] = new JsonArray([.. findings.Select(static f => new JsonObject { ["file"] = f.Source, ["line"] = f.Line, ["rule"] = f.Rule, ["what"] = f.What })]),
        ["lines"] = lines,
        ["namesChecked"] = names,
    }.ToJsonString();

    private static (CheckPublicTextRequest Request, bool Json)? Parse(string[] args)
    {
        var paths = new List<string>();
        var repository = Directory.GetCurrentDirectory();
        var (json, publicOnly) = (false, false);
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json":
                    json = true;
                    break;
                case "--public-only":
                    publicOnly = true;
                    break;
                case "--repo" when i + 1 < args.Length:
                    repository = args[++i];
                    break;
                case var path when !path.StartsWith('-'):
                    paths.Add(path);
                    break;
                default:
                    return null;
            }
        }

        return paths.Count == 0 ? null : (new CheckPublicTextRequest(repository, paths, [], publicOnly), json);
    }
}
