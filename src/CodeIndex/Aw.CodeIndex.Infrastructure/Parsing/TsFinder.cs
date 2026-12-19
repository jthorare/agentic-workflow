using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>
/// Finds the symbols of one TypeScript or JavaScript file from its tokens (spec §5.3): the functions, the arrow and function
/// expressions bound to a name (components and hooks are these), the classes and their methods, at the top of the file, inside
/// 'namespace' blocks and inside classes. Code nested in a function body belongs to that function. No type is resolved.
/// </summary>
internal sealed partial class TsFinder(TsCode code, ParseLimits limits, CancellationToken cancellationToken)
{
    // Calls that wrap a component or callback and hand it back: 'memo(() => ...)' is a symbol, 'list.map(x => ...)' is not.
    private static readonly HashSet<string> _wrappers = new(StringComparer.Ordinal) { "memo", "forwardRef", "useCallback", "observer", "lazy" };

    private readonly List<SymbolDraft> _drafts = [];

    /// <summary>Walks the file.</summary>
    /// <returns>The symbols in source order.</returns>
    public IReadOnlyList<SymbolDraft> Run()
    {
        Walk(0, code.Count, container: string.Empty);
        return _drafts;
    }

    private void Walk(int from, int to, string container)
    {
        var i = from;
        while (i < to)
        {
            cancellationToken.ThrowIfCancellationRequested();
            i = Statement(i, to, container);
        }
    }

    private int Statement(int start, int to, string container)
    {
        var i = start;
        var (exported, isDefault) = (false, false);
        while (i < to && IsStatementModifier(i))
        {
            exported |= code.Word(i, "export");
            isDefault |= code.Word(i, "default");
            i++;
        }

        return Declaration(new Site(start, i, to, container, exported, isDefault));
    }

    private int Declaration(Site site)
    {
        var i = site.Core;
        if (code.Word(i, "function"))
        {
            return Function(site, i);
        }

        if (code.Word(i, "class"))
        {
            return Class(site, i);
        }

        if (code.Word(i, "const") || code.Word(i, "let") || code.Word(i, "var"))
        {
            return Variables(site, i);
        }

        if (IsNamespace(i))
        {
            Walk(i + 3, code.Close(i + 2), Join(site.Container, code[i + 1].Text));
            return code.Close(i + 2) + 1;
        }

        return site.IsDefault ? DefaultExpression(site) : SkipStatement(site.Start, site.To);
    }

    private bool IsNamespace(int i) => (code.Word(i, "namespace") || code.Word(i, "module")) && code.IsWord(i + 1) && code.Punct(i + 2, "{");

    // 'export default' followed by an arrow, an async function or an anonymous function: the symbol is named 'default'.
    private int DefaultExpression(Site site)
    {
        var shape = FunctionLike(site.At, site.To);
        if (shape is not { } fn)
        {
            return SkipStatement(site.Start, site.To);
        }

        Add(Declared(site, "default", SymbolKind.Function, fn));
        return fn.End + 1;
    }

    private bool IsStatementModifier(int i)
        => code.Word(i, "export") || code.Word(i, "default") || code.Word(i, "declare") || (code.Word(i, "abstract") && code.Word(i + 1, "class"))
            || (code.Word(i, "async") && code.Word(i + 1, "function"));

    private int Function(Site site, int fn)
    {
        var j = fn + 1;
        j += code.Punct(j, "*") ? 1 : 0;
        var named = code.IsWord(j) && !code.Punct(j, "(");
        var name = named ? code[j].Text : site.IsDefault ? "default" : null;
        j = SkipGenerics(named ? j + 1 : j);
        if (name is null || !code.Punct(j, "("))
        {
            return SkipStatement(site.Start, site.To);
        }

        var body = FindBody(code.Close(j) + 1, site.To);
        if (body < 0)
        {
            return SkipStatement(site.Start, site.To);
        }

        var end = code.Close(body);
        Add(Declared(site, name, SymbolKind.Function, new TsFnShape(j, -1, body - 1, end)));
        return end + 1;
    }

    private int Variables(Site site, int keyword)
    {
        var i = keyword + 1;
        var first = true;
        while (i < site.To)
        {
            i = Declarator(first ? site : site with { Start = i, Core = i }, i);
            first = false;
            if (!code.Punct(i, ","))
            {
                break;
            }

            i++;
        }

        return Math.Max(code.Punct(i, ";") ? i + 1 : i, keyword + 1);
    }

    // One 'name = value' of a const, let or var; a name bound to an arrow or function expression is a symbol. Returns the index after it.
    private int Declarator(Site site, int i)
    {
        if (!code.IsWord(i))
        {
            return ExpressionEnd(i, site.To, stopAtComma: true, typeMode: false);
        }

        var j = i + 1;
        j += code.Punct(j, "!") ? 1 : 0;
        j = code.Punct(j, ":") ? ExpressionEnd(j + 1, site.To, stopAtComma: true, typeMode: true) : j;
        if (!code.Punct(j, "="))
        {
            return j;
        }

        if (Initializer(j + 1, site.To) is { } shape)
        {
            Add(Declared(site, code[i].Text, SymbolKind.Lambda, shape));
            return shape.End + 1;
        }

        return ExpressionEnd(j + 1, site.To, stopAtComma: true, typeMode: false);
    }

    // An arrow or function expression, or a call whose first argument is one ('memo((props) => ...)', 'useCallback(...)').
    private TsFnShape? Initializer(int at, int to)
    {
        if (FunctionLike(at, to) is { } direct)
        {
            return direct;
        }

        var j = at;
        while (code.IsWord(j) && code.Punct(j + 1, "."))
        {
            j += 2;
        }

        j = code.IsWord(j) && _wrappers.Contains(code[j].Text) ? SkipGenerics(j + 1) : -1;
        if (!code.Punct(j, "(") || FunctionLike(j + 1, to) is not { } inner)
        {
            return null;
        }

        return inner with { End = code.Close(j) };
    }

    private TsFnShape? FunctionLike(int at, int to)
    {
        var j = at + (code.Word(at, "async") && !code.Punct(at + 1, "=>") ? 1 : 0);
        return code.Word(j, "function") ? FunctionExpression(j, to) : ArrowAt(j, to);
    }

    private TsFnShape? FunctionExpression(int fn, int to)
    {
        var j = fn + 1;
        j += code.Punct(j, "*") ? 1 : 0;
        j = SkipGenerics(code.IsWord(j) ? j + 1 : j);
        var body = code.Punct(j, "(") ? FindBody(code.Close(j) + 1, to) : -1;
        return body < 0 ? null : new TsFnShape(j, -1, body - 1, code.Close(body));
    }

    private TsFnShape? ArrowAt(int at, int to)
    {
        var open = SkipGenerics(at);
        if (code.Punct(open, "("))
        {
            var arrow = FindArrow(code.Close(open) + 1, to);
            return arrow < 0 ? null : Arrow(new TsFnShape(open, -1, arrow, arrow), to);
        }

        return code.IsWord(at) && code.Punct(at + 1, "=>") ? Arrow(new TsFnShape(-1, at, at + 1, at + 1), to) : null;
    }

    private TsFnShape Arrow(TsFnShape head, int to)
    {
        var body = head.HeadEnd + 1;
        var end = code.Punct(body, "{") ? code.Close(body) : ExpressionEnd(body, to, stopAtComma: true, typeMode: false) - 1;
        return head with { End = Math.Max(end, head.HeadEnd) };
    }

    private static string Join(string container, string name) => container.Length == 0 ? name : container + "." + name;

    /// <summary>Where a statement starts, where its keyword sits, where its range ends and what it sits in.</summary>
    private sealed record Site(int Start, int Core, int To, string Container, bool Exported, bool IsDefault)
    {
        public int At => Core;
    }
}
