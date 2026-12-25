using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.PublicText;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.PublicCheck;

/// <summary>Rules 3 to 5 on files and lines. Any source it can't read is an error, never a pass.</summary>
/// <param name="repository">What main publishes.</param>
/// <param name="names">The private names of this computer.</param>
/// <param name="files">Reads the files.</param>
/// <param name="secrets">Finds secrets.</param>
internal sealed class CheckPublicTextService(
    IPublicRepository repository,
    IPrivateNamesSource names,
    IPublicFiles files,
    ISecretFinder secrets) : IService<CheckPublicTextRequest, CheckPublicTextResponse>
{
    public async ValueTask<Result<CheckPublicTextResponse>> Handle(CheckPublicTextRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var corpus = await repository.Main(request.Repository, cancellationToken).ConfigureAwait(false);
        if (corpus.IsError)
        {
            return corpus.Error;
        }

        // no names at all under --public-only; the rules then say that rule 4 did not run
        Result<PrivateNames?> mine = (PrivateNames?)null;
        if (!request.PublicOnly)
        {
            mine = await Mine(cancellationToken).ConfigureAwait(false);
        }

        if (mine.IsError)
        {
            return mine.Error;
        }

        List<PublicLine> lines = [.. request.Lines];
        foreach (var path in request.Paths)
        {
            var found = await files.Read(path, cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return found.Error;
            }

            Add(found.Value, lines);
        }

        bool Secret(string text) => secrets.Find(text, out var complete).Count > 0 || !complete;
        var findings = PublicTextRules.Check(lines, corpus.Value, mine.Value, Secret);
        var hidden = HiddenSources.Of(findings, source => PublicTextRules.Check([new PublicLine(source, 0, source, PublicTextKind.Other)], corpus.Value, mine.Value, Secret).Count > 0);
        return new CheckPublicTextResponse(hidden, lines.Count, mine.Value is not null, mine.Value?.Home);
    }

    private async ValueTask<Result<PrivateNames?>> Mine(CancellationToken cancellationToken)
    {
        var read = await names.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return read.Value;
    }

    private static void Add(IReadOnlyDictionary<string, string> found, List<PublicLine> lines)
    {
        foreach (var (name, text) in found.OrderBy(static f => f.Key, StringComparer.Ordinal))
        {
            if (name.EndsWith(".diff", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".patch", StringComparison.OrdinalIgnoreCase))
            {
                lines.AddRange(DiffLines.Of(name, text));
                continue;
            }

            var kind = name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? PublicTextKind.Docs : PublicTextKind.Other;
            lines.Add(new PublicLine(name, 0, name, PublicTextKind.Other));
            lines.AddRange(text.Split('\n').Select((line, at) => new PublicLine(name, at + 1, line.TrimEnd('\r'), kind)));
        }
    }
}
