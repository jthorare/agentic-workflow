namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>Builds a <see cref="SymbolDraft"/> from a located declaration.</summary>
internal static class TsDraft
{
    /// <summary>Reads the names, the span, the signature, the measure and the call sites of a declaration.</summary>
    /// <param name="code">The file.</param>
    /// <param name="declaration">The declaration.</param>
    /// <returns>The draft.</returns>
    public static SymbolDraft Build(TsCode code, TsDecl declaration)
    {
        var (arity, parameterTypes) = Parameters(code, declaration);
        var first = code[declaration.Start];
        var last = code[declaration.End];
        var draft = new SymbolDraft
        {
            Name = declaration.Name,
            Qualified = declaration.Container.Length == 0 ? declaration.Name : declaration.Container + "." + declaration.Name,
            Kind = declaration.Kind,
            Arity = arity,
            ParameterTypesText = parameterTypes,
            StartLine = first.Line,
            EndLine = last.EndLine,
            Exported = declaration.Exported,
            Signature = SyntaxText.Normalize(code.Text[first.Start..code[Math.Max(declaration.HeadEnd, declaration.Start)].End]),
            Measure = TsMeasures.Measure(code, declaration),
            Body = declaration.Callable ? code.Text[first.Start..last.End] : null,
        };
        draft.CallSites.AddRange(TsMeasures.CallSites(code, declaration));
        return draft;
    }

    // The parameter count (a trailing comma is no parameter) and the parameters' text.
    private static (int Count, string Text) Parameters(TsCode code, TsDecl declaration)
    {
        if (declaration.BareParam >= 0)
        {
            return (1, code[declaration.BareParam].Text);
        }

        if (declaration.ParamsOpen < 0)
        {
            return (0, string.Empty);
        }

        var open = declaration.ParamsOpen;
        var close = Math.Min(code.Close(open), code.Count);
        if (close <= open + 1)
        {
            return (0, string.Empty);
        }

        var count = CountParameters(code, open, close);
        return (count, SyntaxText.Normalize(code.Text[code[open + 1].Start..code[close - 1].End]));
    }

    private static int CountParameters(TsCode code, int open, int close)
    {
        var count = 1;
        var angles = 0;
        for (var k = open + 1; k < close; k++)
        {
            if (code.IsOpen(k))
            {
                k = code.Close(k);
                continue;
            }

            angles += code.Punct(k, "<") ? 1 : code.Punct(k, ">") && angles > 0 ? -1 : 0;
            count += code.Punct(k, ",") && angles == 0 && k < close - 1 ? 1 : 0;
        }

        return count;
    }
}
