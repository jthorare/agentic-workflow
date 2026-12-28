using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.Kernel;

namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>
/// The TypeScript and JavaScript parser (spec §5.3): a hand-written scanner and a declaration finder over the tokens, no compiler,
/// no project loading, nothing of the repo executed. It reads functions, arrow and function expressions bound to a name (components
/// and hooks), classes and their methods. The scan is linear and never recurses over the source, so a guard that trips (bracket
/// depth, symbol count, call-site count, time) ends the file as a skip, never an error (CI12).
/// </summary>
internal sealed class TypeScriptParser : ISymbolParser
{
    /// <summary>The parser's version word; a new version re-parses every file (spec §5.2).</summary>
    public const string ParserVersion = "typescript-2";

    private static readonly string[] _extensions = [".ts", ".tsx", ".js", ".jsx", ".mts", ".cts", ".mjs", ".cjs"];

    private static readonly string[] _declarationSuffixes = [".d.ts", ".d.mts", ".d.cts", ".min.js"];

    private readonly ParseLimits _limits;

    /// <summary>Creates the parser with the limits of a real build.</summary>
    public TypeScriptParser()
        : this(ParseLimits.Default)
    {
    }

    internal TypeScriptParser(ParseLimits limits)
    {
        _limits = limits;
    }

    /// <inheritdoc />
    public string Version => ParserVersion;

    /// <inheritdoc />
    public bool Handles(string path)
        => _extensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase)) && !_declarationSuffixes.Any(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public Result<ParseOutcome> Parse(string path, string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var timeout = new CancellationTokenSource(_limits.TimeLimit);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var tokens = new TsScanner(text, linked.Token).Run();
            var code = new TsCode(text, tokens, _limits.MaxDepth);
            var drafts = new TsFinder(code, _limits, linked.Token).Run();
            return drafts.Sum(d => d.CallSites.Count) > _limits.MaxCallSites
                ? Skipped(SkipReasons.TooManyCallSites)
                : new ParseOutcome([.. drafts.Select(d => d.ToSymbol())]);
        }
        catch (ParseLimitExceededException limit)
        {
            return Skipped(limit.Reason);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Skipped(SkipReasons.Timeout);
        }
    }

    private static ParseOutcome Skipped(string reason) => new([], reason);
}
