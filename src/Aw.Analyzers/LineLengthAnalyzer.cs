using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Aw.Analyzers;

/// <summary>
/// AW1011: a line in an audited declarative registry has at most 160 characters. Uses linear O(n) scanning with zero
/// regexes, skipping single-line and XML doc comments, raw string literals, and single-token URLs.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class LineLengthAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [AwDiagnostics.LineLength];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxTreeAction(Analyze);
    }

    private static void Analyze(SyntaxTreeAnalysisContext context)
    {
        if (!DeclarativeRegistryFiles.IsMatch(context.Tree.FilePath))
        {
            return;
        }

        Scan(context.Tree, (span, length) =>
        {
            var location = Location.Create(context.Tree, span);
            context.ReportDiagnostic(Diagnostic.Create(AwDiagnostics.LineLength, location, length, AwDiagnostics.MaxLineLength));
        }, context.CancellationToken);
    }

    internal static void Scan(SyntaxTree tree, Action<TextSpan, int> report, CancellationToken cancellationToken)
    {
        var text = tree.GetText(cancellationToken);
        SyntaxNode? root = null;

        foreach (var line in text.Lines)
        {
            var length = line.Span.Length;
            if (length <= AwDiagnostics.MaxLineLength)
            {
                continue;
            }

            if (IsExemptLine(text, line, tree, ref root, cancellationToken))
            {
                continue;
            }

            report(line.Span, length);
        }
    }

    private static bool IsExemptLine(
        SourceText text,
        TextLine line,
        SyntaxTree tree,
        ref SyntaxNode? root,
        CancellationToken cancellationToken)
    {
        var first = SkipWhitespace(text, line.Start, line.End);
        var last = TrimTrailingWhitespace(text, first, line.End);

        if (IsComment(text, first, last) || IsSingleTokenUrl(text, first, last))
        {
            return true;
        }

        root ??= tree.GetRoot(cancellationToken);
        return IsRawStringLine(root, text, line, first);
    }

    private static int SkipWhitespace(SourceText text, int start, int end)
    {
        var i = start;
        while (i < end && char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        return i;
    }

    private static int TrimTrailingWhitespace(SourceText text, int start, int end)
    {
        var i = end;
        while (i > start && char.IsWhiteSpace(text[i - 1]))
        {
            i--;
        }

        return i;
    }

    private static bool IsComment(SourceText text, int first, int last) =>
        last - first >= 2 && text[first] == '/' && text[first + 1] == '/';

    private static bool IsSingleTokenUrl(SourceText text, int first, int last)
    {
        if (first >= last)
        {
            return false;
        }

        var urlStart = SkipUrlPrefixQuotes(text, first, last);
        if (!StartsWithScheme(text, urlStart, last))
        {
            return false;
        }

        for (var i = first; i < last; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static int SkipUrlPrefixQuotes(SourceText text, int first, int last)
    {
        var i = first;
        if (i < last && (text[i] == '@' || text[i] == '$'))
        {
            i++;
        }

        if (i < last && text[i] == '"')
        {
            i++;
        }

        return i;
    }

    private static bool StartsWithScheme(SourceText text, int start, int end) =>
        StartsWithOrdinal(text, start, end, "https://") || StartsWithOrdinal(text, start, end, "http://");

    private static bool StartsWithOrdinal(SourceText text, int start, int end, string prefix)
    {
        if (end - start < prefix.Length)
        {
            return false;
        }

        for (var i = 0; i < prefix.Length; i++)
        {
            if (text[start + i] != prefix[i])
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsRawStringLine(SyntaxNode root, SourceText text, TextLine line, int first)
    {
        var probe = first < line.End ? first : line.Start;
        if (IsInsideRawString(root.FindToken(probe)))
        {
            return true;
        }

        var search = first;
        while (search < line.End)
        {
            var triple = FindTripleQuote(text, search, line.End);
            if (triple < 0)
            {
                return false;
            }

            if (IsInsideRawString(root.FindToken(triple)))
            {
                return true;
            }

            search = triple + 3;
        }

        return false;
    }

    private static int FindTripleQuote(SourceText text, int start, int end)
    {
        var quotes = 0;
        for (var i = start; i < end; i++)
        {
            if (text[i] == '"')
            {
                quotes++;
                if (quotes == 3)
                {
                    return i - 2;
                }
            }
            else
            {
                quotes = 0;
            }
        }

        return -1;
    }

    private static bool IsInsideRawString(SyntaxToken token)
    {
        if (IsRawStringTokenKind(token.Kind()))
        {
            return true;
        }

        for (var node = token.Parent; node is not null; node = node.Parent)
        {
            if (node is InterpolatedStringExpressionSyntax interpolated
                && IsRawStringTokenKind(interpolated.StringStartToken.Kind()))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRawStringTokenKind(SyntaxKind kind) =>
        kind is SyntaxKind.SingleLineRawStringLiteralToken
            or SyntaxKind.MultiLineRawStringLiteralToken
            or SyntaxKind.Utf8SingleLineRawStringLiteralToken
            or SyntaxKind.Utf8MultiLineRawStringLiteralToken
            or SyntaxKind.InterpolatedSingleLineRawStringStartToken
            or SyntaxKind.InterpolatedMultiLineRawStringStartToken;
}
