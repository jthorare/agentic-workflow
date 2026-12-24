using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Infrastructure.Parsing;

// Classes and their members.
internal sealed partial class TsFinder
{
    private static readonly HashSet<string> _memberModifiers = ["public", "private", "protected", "static", "readonly", "abstract", "async", "override", "declare", "get", "set", "accessor"];

    private static readonly HashSet<string> _baseLeads = ["extends", "implements", ",", "."];

    private static readonly HashSet<string> _baseTrails = ["<", ",", "{", "implements"];

    // After a member modifier, these mean the modifier is the member's name ('get()', 'static = 1').
    private static readonly HashSet<string> _notNames = ["(", "=", ":", ";", "?", "!", "<", "}", ","];

    private int Class(Site site, int keyword)
    {
        var j = keyword + 1;
        var named = code.IsWord(j) && !code.Word(j, "extends") && !code.Word(j, "implements");
        var name = named ? code[j].Text : site.IsDefault ? "default" : null;
        var body = name is null ? -1 : ClassBody(named ? j + 1 : j);
        if (name is null || body < 0)
        {
            return SkipStatement(site.Start, site.To);
        }

        var end = Math.Min(code.Close(body), code.Count - 1);
        var declaration = new TsDecl
        {
            Name = name,
            Container = site.Container,
            Kind = SymbolKind.Class,
            Start = site.Start,
            Core = site.Core,
            End = end,
            HeadEnd = body - 1,
            Exported = site.Exported,
            Callable = false,
            Bases = BaseTypes(keyword + 1, body),
        };
        Add(declaration);
        WalkMembers(body + 1, end, Join(site.Container, name), site.Exported);
        return end + 1;
    }

    private int ClassBody(int from)
    {
        for (var k = from; k < code.Count; k++)
        {
            if (code.Punct(k, "{"))
            {
                return k;
            }

            if (code.Punct(k, ";") || code.Punct(k, "}"))
            {
                return -1;
            }

            k = code.Punct(k, "<") ? SkipAngles(k) - 1 : code.Punct(k, "(") ? code.Close(k) : k;
        }

        return -1;
    }

    // The names after 'extends' and 'implements': a word that follows one of them, a ',' or a '.' and is followed by '<', ',', 'implements' or the body.
    private List<int> BaseTypes(int from, int body)
    {
        var bases = new List<int>();
        for (var k = from; k < body; k++)
        {
            if (code.Punct(k, "<"))
            {
                k = SkipAngles(k) - 1;
            }
            else if (code.IsWord(k) && IsBase(k, body))
            {
                bases.Add(k);
            }
        }

        return bases;
    }

    private bool IsBase(int k, int body)
    {
        var named = _baseLeads.Contains(code.TextOf(k - 1));
        return named && !code.Word(k, "implements") && (k + 1 >= body || _baseTrails.Contains(code.TextOf(k + 1)));
    }

    private void WalkMembers(int from, int to, string container, bool exported)
    {
        var i = from;
        while (i < to)
        {
            cancellationToken.ThrowIfCancellationRequested();
            i = Member(i, to, container, exported);
        }
    }

    private int Member(int start, int to, string container, bool exported)
    {
        var i = start;
        while (code.Punct(i, "@"))
        {
            i = SkipDecorator(i + 1);
        }

        var flags = new List<string>();
        while (IsMemberModifier(i))
        {
            flags.Add(code[i].Text);
            i++;
        }

        if (code.Punct(i, "{") && flags.Contains("static"))
        {
            return code.Close(i) + 1;
        }

        i += code.Punct(i, "*") ? 1 : 0;
        var nameEnd = i < to ? NameEnd(i) : i;
        return nameEnd <= i ? SkipMember(Math.Max(i, start), to) : Named(new Site(start, i, to, container, exported && !flags.Contains("private") && !flags.Contains("protected"), IsDefault: false), nameEnd, flags);
    }

    // The member whose name spans [site.Core, nameEnd): a method when '(' follows, a property otherwise.
    private int Named(Site site, int nameEnd, List<string> flags)
    {
        var name = code.Text[code[site.Core].Start..code[nameEnd - 1].End];
        var after = SkipGenerics(nameEnd + (code.Punct(nameEnd, "?") || code.Punct(nameEnd, "!") ? 1 : 0));
        var visible = site with { Exported = site.Exported && !name.StartsWith('#') };
        return code.Punct(after, "(") ? Method(visible, name, after, flags) : Property(visible, name, after);
    }

    private int Method(Site site, string name, int open, List<string> flags)
    {
        var body = FindBody(code.Close(open) + 1, site.To);
        if (body < 0)
        {
            return SkipMember(open, site.To);
        }

        var kind = name == "constructor" ? SymbolKind.Constructor : flags.Contains("get") || flags.Contains("set") ? SymbolKind.Accessor : SymbolKind.Method;
        Add(Declared(site, name, kind, new TsFnShape(open, -1, body - 1, code.Close(body))));
        return code.Close(body) + 1;
    }

    // 'name = (...) => ...' and 'name: Type = function ...' are methods; any other property is skipped.
    private int Property(Site site, string name, int after)
    {
        var j = code.Punct(after, ":") ? ExpressionEnd(after + 1, site.To, stopAtComma: false, typeMode: true) : after;
        if (code.Punct(j, "=") && FunctionLike(j + 1, site.To) is { } fn)
        {
            Add(Declared(site, name, SymbolKind.Method, fn));
            return fn.End + 1 + (code.Punct(fn.End + 1, ";") ? 1 : 0);
        }

        return SkipMember(j, site.To);
    }

    private int SkipMember(int from, int to)
    {
        var end = ExpressionEnd(from, to, stopAtComma: false, typeMode: false);
        return Math.Max(code.Punct(end, ";") || code.Punct(end, ",") ? end + 1 : end, from + 1);
    }

    private int SkipDecorator(int i)
    {
        var j = i;
        while (code.IsWord(j) && code.Punct(j + 1, "."))
        {
            j += 2;
        }

        j += code.IsWord(j) ? 1 : 0;
        return code.Punct(j, "(") ? code.Close(j) + 1 : j;
    }

    private bool IsMemberModifier(int i)
    {
        if (!code.IsWord(i) || !_memberModifiers.Contains(code[i].Text))
        {
            return false;
        }

        return i + 1 < code.Count && !_notNames.Contains(code.TextOf(i + 1));
    }

    // The index after a member name: a word, string or number, or a '[computed]' group.
    private int NameEnd(int i)
    {
        if (code.Punct(i, "["))
        {
            return Math.Min(code.Close(i), code.Count - 1) + 1;
        }

        return i < code.Count && code[i].Kind is TsTokenKind.Word or TsTokenKind.String or TsTokenKind.Number ? i + 1 : i;
    }
}
