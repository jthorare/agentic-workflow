using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.ProofFiles;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.ProofFiles;

/// <summary>The sanitizer (control plane hardening PR 6): nothing active or remote survives in an SVG or HTML proof, and the size and type checks refuse before anything is read.</summary>
[Lane(TestLane.Unit)]
public sealed class ArtifactSanitizerTests
{
    private static readonly byte[] _pngHead = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private sealed class MaskingScrubber : ITextScrubber
    {
        public string Scrub(string text) => text.Replace("sk-live-123", "[REDACTED:key]", StringComparison.Ordinal);
    }

    private static string Clean(string name, string text, ITextScrubber? scrubber = null)
    {
        var answer = ArtifactSanitizer.Sanitize(name, Encoding.UTF8.GetBytes(text), scrubber ?? new PassThroughScrubber());
        Assert.True(answer.IsSuccess, answer.IsError ? answer.Error.Message : "");
        return Encoding.UTF8.GetString(answer.Value.Content.Span);
    }

    [Fact]
    public void ArtifactSanitizer_StripsScriptTagsAndExternalRefsFromSvgAndHtml()
    {
        var svg = Clean("a.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" onload=\"alert(1)\">"
            + "<script>alert(1)</script>"
            + "<foreignObject><div xmlns=\"http://www.w3.org/1999/xhtml\">x</div></foreignObject>"
            + "<a xlink:href=\"https://evil.example/x\"><rect width=\"5\" height=\"5\"/></a>"
            + "<image href=\"https://evil.example/a.png\" width=\"5\" height=\"5\"/>"
            + "<circle r=\"3\" onclick=\"x()\" fill=\"red\"/></svg>");
        var html = Clean("a.html", "<p onclick=x>hi</p><ScRiPt>alert(1)</sCrIpT><img src=\"https://evil.example/a.png\"><a href=\"javascript:alert(1)\">go</a>");

        foreach (var text in new[] { svg, html })
        {
            Assert.DoesNotContain("script", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("alert", text, StringComparison.Ordinal);
            Assert.DoesNotContain("evil.example", text, StringComparison.Ordinal);
            Assert.DoesNotContain("onclick", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("onload", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("foreignObject", text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("<circle", svg, StringComparison.Ordinal);
        Assert.Contains("hi", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"jav&#x61;script:alert(1)\"><rect/></a><rect fill=\"url(https://evil.example/x)\"/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><use href=\"https://evil.example/x.svg#a\"/><rect style=\"fill:url('//evil.example/x')\"/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><style>@import url(https://evil.example/a.css); rect{fill:red}</style><rect/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><style>@IMPORT 'https://evil.example/a.css';</style><rect/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><style>rect{background:\\75rl(https://evil.example/a)}</style><rect/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"\n   ONLOAD\n=\n\"alert(1)\"><rect/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><animate attributeName=\"href\" to=\"javascript:alert(1)\"/><set attributeName=\"onload\" to=\"alert(1)\"/><rect/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><x:script xmlns:x=\"http://www.w3.org/2000/svg\">alert(1)</x:script><rect/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=\" width=\"1\" height=\"1\"/></svg>")]
    public void Obfuscated_svg_forms_leave_nothing_active_or_remote(string input)
    {
        var text = Clean("o.svg", input);

        Assert.DoesNotContain("evil.example", text, StringComparison.Ordinal);
        Assert.DoesNotContain("javascript", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("alert", text, StringComparison.Ordinal);
        Assert.DoesNotContain("@import", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onload", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("svg+xml", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<animate", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<set", text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("<SCRIPT\nsrc=x>alert(1)</SCRIPT\n>")]
    [InlineData("<scr<script>ipt>alert(1)</script>")]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("<img\nsrc=\"x\"\nOnError\n=\n'alert(1)'>")]
    [InlineData("<a href=\"&#106;avascript:alert(1)\">x</a>")]
    [InlineData("<a href=\"java&#x09;script:alert(1)\">x</a>")]
    [InlineData("<a href=\" JaVaScRiPt:alert(1)\">x</a>")]
    [InlineData("<a href=https://evil.example>x</a>")]
    [InlineData("<svg onload=alert(1)><script>alert(1)</script></svg>")]
    [InlineData("<iframe src=\"https://evil.example\"></iframe><object data=\"https://evil.example\"></object><embed src=\"https://evil.example\">")]
    [InlineData("<style>@import url(https://evil.example/a.css);</style><p style=\"background:url(https://evil.example/a)\">x</p>")]
    [InlineData("<meta http-equiv=\"refresh\" content=\"0;url=https://evil.example\"><link rel=stylesheet href=https://evil.example/a.css><base href=https://evil.example/>")]
    [InlineData("<form action=https://evil.example><button formaction=https://evil.example>x</button></form>")]
    [InlineData("<p title=\"a\" onmouseover=\"alert(1)\">x</p><!-- <script>alert(1)</script> --><script>alert(1)")]
    [InlineData("<math><mi xlink:href=\"javascript:alert(1)\">x</mi></math><img src=\"data:text/html;base64,PHNjcmlwdD4=\">")]
    public void Obfuscated_html_forms_leave_nothing_active_or_remote(string input)
    {
        var text = Clean("o.html", input);

        Assert.DoesNotContain("evil.example", text, StringComparison.Ordinal);
        Assert.DoesNotContain("javascript", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("alert", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onerror", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onmouseover", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@import", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<meta", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("text/html", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("formaction", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_data_image_stays_and_plain_markup_is_kept()
    {
        var svg = Clean("a.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><image href=\"data:image/png;base64,iVBORw0KGgo=\" width=\"1\" height=\"1\"/><text x=\"1\" y=\"2\">hello</text></svg>");
        var html = Clean("a.html", "<h1>Plan</h1><table><tr><td colspan=\"2\">a &amp; b</td></tr></table><img alt=\"x\" src=\"data:image/png;base64,iVBORw0KGgo=\">");

        Assert.Contains("data:image/png;base64,iVBORw0KGgo=", svg, StringComparison.Ordinal);
        Assert.Contains("viewBox", svg, StringComparison.Ordinal);
        Assert.Contains("hello", svg, StringComparison.Ordinal);
        Assert.Contains("<h1>Plan</h1>", html, StringComparison.Ordinal);
        Assert.Contains("a &amp; b", html, StringComparison.Ordinal);
        Assert.Contains("data:image/png;base64,iVBORw0KGgo=", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_doctype_with_entities_is_refused_not_expanded()
    {
        var answer = ArtifactSanitizer.Sanitize("b.svg", Encoding.UTF8.GetBytes("<!DOCTYPE svg [<!ENTITY a \"aaaa\"><!ENTITY b \"&a;&a;&a;&a;\">]><svg xmlns=\"http://www.w3.org/2000/svg\"><text>&b;</text></svg>"), new PassThroughScrubber());

        Assert.Equal(SindriErrors.InvalidInput.Code, answer.Error.Code);
    }

    [Fact]
    public void Malformed_svg_is_refused()
    {
        var answer = ArtifactSanitizer.Sanitize("b.svg", Encoding.UTF8.GetBytes("<svg><rect></svg>"), new PassThroughScrubber());

        Assert.Equal(SindriErrors.InvalidInput.Code, answer.Error.Code);
    }

    [Fact]
    public void Text_payloads_pass_through_the_scrubber()
    {
        Assert.DoesNotContain("sk-live-123", Clean("a.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><text>key sk-live-123</text></svg>", new MaskingScrubber()), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-live-123", Clean("a.html", "<p>key sk-live-123</p>", new MaskingScrubber()), StringComparison.Ordinal);
    }

    [Fact]
    public void A_png_passes_through_after_the_magic_bytes_check()
    {
        var answer = ArtifactSanitizer.Sanitize("shot.png", _pngHead, new PassThroughScrubber());

        Assert.Equal(ArtifactKind.Png, answer.Value.Kind);
        Assert.True(_pngHead.AsSpan().SequenceEqual(answer.Value.Content.Span));
        Assert.Equal(64, answer.Value.Sha256.Length);
    }

    [Fact]
    public void A_file_named_png_without_the_magic_bytes_is_refused() => Assert.Equal(SindriErrors.InvalidInput.Code, ArtifactSanitizer.Sanitize("shot.png", Encoding.UTF8.GetBytes("<svg/>"), new PassThroughScrubber()).Error.Code);

    [Fact]
    public void An_unknown_extension_is_refused() => Assert.Equal(SindriErrors.InvalidInput.Code, ArtifactSanitizer.Sanitize("run.exe", [1, 2, 3], new PassThroughScrubber()).Error.Code);

    [Fact]
    public void More_than_five_megabytes_is_refused_and_exactly_five_is_not()
    {
        var png = new byte[ArtifactSanitizer.MaxBytes];
        _pngHead.CopyTo(png, 0);
        var over = new byte[ArtifactSanitizer.MaxBytes + 1];
        _pngHead.CopyTo(over, 0);

        Assert.True(ArtifactSanitizer.Sanitize("a.png", png, new PassThroughScrubber()).IsSuccess);
        Assert.Equal(SindriErrors.InvalidInput.Code, ArtifactSanitizer.Sanitize("a.png", over, new PassThroughScrubber()).Error.Code);
    }

    [Fact]
    public void The_same_input_gives_the_same_digest()
    {
        var one = ArtifactSanitizer.Sanitize("a.html", Encoding.UTF8.GetBytes("<p onclick=x>a</p>"), new PassThroughScrubber()).Value;
        var two = ArtifactSanitizer.Sanitize("a.html", Encoding.UTF8.GetBytes("<p>a</p>"), new PassThroughScrubber()).Value;

        Assert.Equal(one.Sha256, two.Sha256);
    }

    [Fact]
    public void A_ten_thousand_deep_svg_is_refused_without_overflowing_the_stack()
    {
        var deep = "<svg xmlns=\"http://www.w3.org/2000/svg\">" + string.Concat(Enumerable.Repeat("<g>", 10_000)) + string.Concat(Enumerable.Repeat("</g>", 10_000)) + "</svg>";

        var answer = ArtifactSanitizer.Sanitize("deep.svg", Encoding.UTF8.GetBytes(deep), new PassThroughScrubber());

        Assert.Equal(SindriErrors.InvalidInput.Code, answer.Error.Code);
    }

    [Fact]
    public void An_svg_at_the_depth_limit_is_kept()
    {
        var ok = "<svg xmlns=\"http://www.w3.org/2000/svg\">" + string.Concat(Enumerable.Repeat("<g>", 90)) + "<rect/>" + string.Concat(Enumerable.Repeat("</g>", 90)) + "</svg>";

        Assert.Contains("<rect", Clean("ok.svg", ok), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("rect{background-image:image-set(\"https://evil.example/p.png\" 1x)}")]
    [InlineData("rect{background-image:-webkit-image-set(\"https://evil.example/p.png\" 1x)}")]
    [InlineData("rect{background-image:cross-fade(\"https://evil.example/p.png\", red)}")]
    [InlineData("rect{cursor:url(https://evil.example/c.cur), auto}")]
    [InlineData("rect{content:src(\"https://evil.example/p.png\")}")]
    public void Css_image_functions_with_a_remote_target_are_dropped(string css)
    {
        var quoted = css.Replace("\"", "&quot;", StringComparison.Ordinal);
        var inStyle = Clean("a.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><style>" + css + "</style><rect/></svg>");
        var inAttribute = Clean("b.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect style=\"" + quoted + "\" fill=\"" + quoted + "\"/></svg>");

        Assert.DoesNotContain("evil.example", inStyle, StringComparison.Ordinal);
        Assert.DoesNotContain("evil.example", inAttribute, StringComparison.Ordinal);
    }

    [Fact]
    public void A_benign_svg_keeps_what_makes_it_render()
    {
        const string Real = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" viewBox=\"0 0 200 100\" width=\"200\" height=\"100\">"
            + "<title>Flow</title><defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"#09f\"/><stop offset=\"1\" stop-color=\"#f90\"/></linearGradient><path id=\"p\" d=\"M10 10 L90 10 L90 60 Z\"/></defs>"
            + "<style>.box{fill:url(#g);stroke:#333}text{font:12px sans-serif}</style>"
            + "<g transform=\"translate(5,5)\"><rect class=\"box\" x=\"0\" y=\"0\" width=\"80\" height=\"40\" rx=\"4\"/><use href=\"#p\"/><use xlink:href=\"#p\"/>"
            + "<text x=\"10\" y=\"30\">build &amp; test</text><image href=\"data:image/png;base64,iVBORw0KGgo=\" width=\"8\" height=\"8\"/></g></svg>";

        var cleaned = Clean("flow.svg", Real);

        foreach (var kept in new[] { "viewBox=\"0 0 200 100\"", "<title>Flow</title>", "<stop offset=\"0\"", "M10 10 L90 10 L90 60 Z", "fill:url(#g)", "font:12px sans-serif", "translate(5,5)", "rx=\"4\"", "href=\"#p\"", "build &amp; test", "data:image/png;base64,iVBORw0KGgo=" })
        {
            Assert.Contains(kept, cleaned, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_benign_report_page_keeps_its_structure_and_text()
    {
        const string Page = "<!doctype html><html><head><title>Run</title><style>body{color:red}</style></head><body><h1>Evidence</h1>"
            + "<table><thead><tr><th>Step</th><th>Result</th></tr></thead><tbody><tr><td colspan=\"2\">login &lt; ok</td></tr></tbody></table>"
            + "<pre><code>dotnet test</code></pre><p>See <b>below</b><br>done</p><img alt=\"shot\" src=\"data:image/png;base64,iVBORw0KGgo=\" width=\"40\"></body></html>";

        var cleaned = Clean("report.html", Page);

        foreach (var kept in new[] { "<h1>Evidence</h1>", "<th>Step</th>", "colspan=\"2\"", "login &lt; ok", "<pre><code>dotnet test</code></pre>", "<b>below</b>", "<br>", "alt=\"shot\"", "src=\"data:image/png;base64,iVBORw0KGgo=\"", "width=\"40\"" })
        {
            Assert.Contains(kept, cleaned, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("color:red", cleaned, StringComparison.Ordinal);
    }
}
