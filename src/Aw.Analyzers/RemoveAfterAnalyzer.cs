using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Aw.Analyzers;

/// <summary>AW1010 checks the comment syntax. Only the weekly scanner compares dates with today.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class RemoveAfterAnalyzer : DiagnosticAnalyzer
{
    private const string Marker = "@removeAfter";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [AwDiagnostics.RemoveAfter];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxTreeAction(Analyze);
    }

    private static void Analyze(SyntaxTreeAnalysisContext context)
    {
        var root = context.Tree.GetRoot(context.CancellationToken);
        foreach (var trivia in root.DescendantTrivia())
        {
            if (trivia.Kind() is not (SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia))
            {
                continue;
            }

            var comment = trivia.ToString().AsSpan();
            if (trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) && comment.EndsWith("*/".AsSpan()))
            {
                comment = comment.Slice(0, comment.Length - 2);
            }

            CheckComment(context, comment, trivia.SpanStart);
        }
    }

    private static void CheckComment(SyntaxTreeAnalysisContext context, ReadOnlySpan<char> comment, int start)
    {
        var index = comment.IndexOf(Marker.AsSpan());
        if (index < 0)
        {
            if (IsRemovalNote(comment))
            {
                Report(context, start, comment.Length);
            }

            return;
        }

        while (index >= 0)
        {
            var offset = index + Marker.Length;
            var rest = comment.Slice(offset);
            var next = rest.IndexOf(Marker.AsSpan());
            var value = next < 0 ? rest : rest.Slice(0, next);
            var newline = value.IndexOfAny('\r', '\n');
            if (!IsDated(newline < 0 ? value : value.Slice(0, newline)))
            {
                Report(context, start + index, Marker.Length);
            }

            start += offset;
            comment = rest;
            index = next;
        }
    }

    private static bool IsDated(ReadOnlySpan<char> value)
    {
        var text = value.TrimStart();
        return text.Length < value.Length && text.Length > 12 && text[10] == ':' && char.IsWhiteSpace(text[11]) &&
            !text.Slice(12).Trim().IsEmpty &&
            DateTime.TryParseExact(text.Slice(0, 10).ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private static bool IsRemovalNote(ReadOnlySpan<char> text)
    {
        if (text.IndexOf("remove".AsSpan(), StringComparison.OrdinalIgnoreCase) < 0)
        {
            return false;
        }

        var task = false;
        var remove = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsLetterOrDigit(text[i]))
            {
                continue;
            }

            var start = i;
            while (i < text.Length && char.IsLetterOrDigit(text[i]))
            {
                i++;
            }

            var word = text.Slice(start, i - start);
            if (remove && Is(word, "after"))
            {
                return true;
            }

            remove = task && Is(word, "remove");
            task |= IsTask(word);
        }

        return false;
    }

    private static bool IsTask(ReadOnlySpan<char> word) =>
        Is(word, "TODO") || Is(word, "FIXME") || Is(word, "HACK") || Is(word, "TEMP");

    private static bool Is(ReadOnlySpan<char> word, string expected) =>
        word.Equals(expected.AsSpan(), StringComparison.OrdinalIgnoreCase);

    private static void Report(SyntaxTreeAnalysisContext context, int start, int length) =>
        context.ReportDiagnostic(Diagnostic.Create(AwDiagnostics.RemoveAfter, Location.Create(context.Tree, new TextSpan(start, length))));
}
