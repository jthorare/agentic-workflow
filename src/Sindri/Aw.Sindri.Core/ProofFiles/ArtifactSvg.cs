using System.Xml;
using System.Xml.Linq;

namespace Aw.Sindri.Core.ProofFiles;

/// <summary>Rebuilds an SVG from an allowlist: the output holds only elements and attributes known to be passive, and no reference that leaves the file.</summary>
internal static class ArtifactSvg
{
    private const string SvgNs = "http://www.w3.org/2000/svg";
    private const string XlinkNs = "http://www.w3.org/1999/xlink";

    private static readonly HashSet<string> _elements = new(StringComparer.Ordinal)
    {
        "svg", "g", "defs", "symbol", "use", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon", "text", "tspan", "textPath", "title", "desc",
        "linearGradient", "radialGradient", "stop", "clipPath", "mask", "pattern", "marker", "style", "image", "switch", "filter",
        "feBlend", "feColorMatrix", "feComponentTransfer", "feComposite", "feConvolveMatrix", "feDiffuseLighting", "feDisplacementMap", "feDistantLight",
        "feDropShadow", "feFlood", "feFuncA", "feFuncB", "feFuncG", "feFuncR", "feGaussianBlur", "feMerge", "feMergeNode", "feMorphology", "feOffset",
        "fePointLight", "feSpecularLighting", "feSpotLight", "feTile", "feTurbulence",
    };

    /// <summary>The cleaned SVG text, or null when the text is not a well-formed SVG (a DOCTYPE counts as malformed: no entity is ever expanded).</summary>
    /// <param name="text">The SVG source.</param>
    internal static string? Clean(string text)
    {
        if (text.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) || text.Contains("<!ENTITY", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        XDocument doc;
        try
        {
            doc = XDocument.Parse(text, LoadOptions.None);
        }
        catch (XmlException)
        {
            return null;
        }

        // why: Element and Nodes recurse, and a stack overflow can't be caught, so a deep tree is refused before either runs
        if (doc.Root is { } deep && TooDeep(deep))
        {
            return null;
        }

        return doc.Root is { } root && root.Name == XName.Get("svg", SvgNs) ? Element(root)?.ToString(SaveOptions.DisableFormatting) : null;
    }

    /// <summary>The deepest nesting an SVG may have.</summary>
    internal const int MaxDepth = 100;

    private static bool TooDeep(XElement root)
    {
        var pending = new Stack<(XElement Element, int Depth)>();
        pending.Push((root, 1));
        while (pending.Count > 0)
        {
            var (element, depth) = pending.Pop();
            if (depth > MaxDepth)
            {
                return true;
            }

            foreach (var child in element.Elements())
            {
                pending.Push((child, depth + 1));
            }
        }

        return false;
    }

    private static bool IsSvg(XElement element, string local) => element.Name.Namespace.NamespaceName == SvgNs && element.Name.LocalName == local;

    private static XElement? Element(XElement source)
    {
        if (source.Name.Namespace.NamespaceName != SvgNs || !_elements.Contains(source.Name.LocalName))
        {
            return null;
        }

        var target = new XElement(source.Name, source.Attributes().Select(Attribute).OfType<XAttribute>());
        if (source.Name.LocalName == "style")
        {
            return ArtifactCss.Clean(source.Value) is { } css ? new XElement(target.Name, target.Attributes(), new XText(css)) : null;
        }

        target.Add(Nodes(source));
        return target;
    }

    private static IEnumerable<XNode> Nodes(XElement source)
    {
        foreach (var node in source.Nodes())
        {
            switch (node)
            {
                case XText text:
                    // why: XCData derives from XText; both become plain text, which the writer escapes
                    yield return new XText(text.Value);
                    break;
                case XElement anchor when IsSvg(anchor, "a"):
                    // why: an anchor only links out; the drawing inside it stays
                    foreach (var inner in Nodes(anchor))
                    {
                        yield return inner;
                    }

                    break;
                case XElement child when Element(child) is { } element:
                    yield return element;
                    break;
                default:
                    break;
            }
        }
    }

    private static XAttribute? Attribute(XAttribute attribute)
    {
        var name = attribute.Name;
        if (attribute.IsNamespaceDeclaration)
        {
            return string.Equals(attribute.Value, SvgNs, StringComparison.Ordinal) || string.Equals(attribute.Value, XlinkNs, StringComparison.Ordinal) ? new XAttribute(name, attribute.Value) : null;
        }

        if (name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase) || !NameAllowed(name))
        {
            return null;
        }

        return Value(name.LocalName, attribute.Value) is { } kept ? new XAttribute(name, kept) : null;
    }

    private static bool NameAllowed(XName name) => name.NamespaceName switch
    {
        "" => true,
        XlinkNs => name.LocalName switch { "href" or "title" => true, _ => false },
        _ => name.Namespace == XNamespace.Xml,
    };

    private static string? Value(string local, string value)
    {
        if (string.Equals(local, "href", StringComparison.OrdinalIgnoreCase))
        {
            return ArtifactCss.SafeTarget(value) ? value : null;
        }

        if (string.Equals(local, "style", StringComparison.OrdinalIgnoreCase))
        {
            return ArtifactCss.Clean(value);
        }

        var flat = ArtifactCss.Strip(value);
        var scripted = flat.Contains("javascript:", StringComparison.OrdinalIgnoreCase) || flat.Contains("vbscript:", StringComparison.OrdinalIgnoreCase);
        var dataNotImage = flat.Contains("data:", StringComparison.OrdinalIgnoreCase) && !ArtifactCss.SafeTarget(flat);
        return scripted || dataNotImage || !ArtifactCss.UrlsAreLocal(value) ? null : value;
    }
}
