using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>What the board does to text and links it did not write (boards spec D14): no terminal escapes, control characters or direction overrides in a title, and only https links open.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardTextTests
{
    [Theory]
    [InlineData("Fix the login timeout", "Fix the login timeout")]
    [InlineData("\u001b[31mRed\u001b[0m alert", "Red alert")]                         // CSI colour
    [InlineData("\u001b[2J\u001b[HWiped", "Wiped")]                                    // clear screen, cursor home
    [InlineData("\u001b]0;evil title\u0007Real", "Real")]                              // OSC ended by BEL
    [InlineData("\u001b]8;;https://evil.example\u001b\\link\u001b]8;;\u001b\\", "link")]   // OSC 8 hyperlink ended by ST
    [InlineData("\u009d0;evil title\u0007Real", "Real")]                               // 8-bit C1 OSC ended by BEL
    [InlineData("a\u001b]0;unterminated\nb", "a b")]                                   // unterminated OSC stops at line break
    [InlineData("lone escape \u001b then", "lone escape then")]                        // lone ESC does not swallow the following character
    [InlineData("\u009b31mC1", "C1")]                                                  // the one-character CSI
    [InlineData("Cut \u001b[31", "Cut")]                                               // a sequence the text ends inside
    [InlineData("a\u0000b\u0007c\u007fd", "abcd")]                                     // other control characters
    [InlineData("safe‮gnp.exe", "safegnp.exe")]                                   // right-to-left override
    [InlineData("⁦iso⁩ ‎mark‏ ؜alm", "iso mark alm")]         // isolates, marks, Arabic letter mark
    [InlineData("  two\n\tlines \r\n here  ", "two lines here")]                        // white space runs become one space
    [InlineData("foo\rbar\vbaz\fqux\u0085end", "foo bar baz qux end")]                  // bare CR, VT, FF, NEL collapse to spaces
    [InlineData("a\u200bb\u2060c\ufeffd\u00ade", "abcde")]                              // zero-width space, word joiner, byte order mark, soft hyphen
    [InlineData("ok\U000E0041\U000E0042", "ok")]                                       // tag characters (surrogate pairs)
    [InlineData("\U0001F468\u200d\U0001F469 team", "\U0001F468\u200d\U0001F469 team")]   // a joined emoji keeps its joiner
    [InlineData("\u200b", "")]                                                        // nothing visible
    [InlineData(" \u200d ", "")]                                                      // a joiner with nothing to join
    [InlineData("", "")]
    public void A_title_is_drawn_without_escapes_controls_or_direction_overrides(string served, string drawn) =>
        Assert.Equal(drawn, BoardText.Clean(served));

    [Fact]
    public void A_missing_title_is_empty() => Assert.Equal(string.Empty, BoardText.Clean(text: null));

    [Theory]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", "\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F")]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F", "\U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F")]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0077\U000E006C\U000E0073\U000E007F", "\U0001F3F4\U000E0067\U000E0062\U000E0077\U000E006C\U000E0073\U000E007F")]
    [InlineData("\U0001F3F4\U000E0075\U000E0073\U000E0063\U000E0061\U000E007F", "\U0001F3F4")]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067", "\U0001F3F4")]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F\U000E0061", "\U0001F3F4")]
    [InlineData("\U0001F3F4\U000E007F", "\U0001F3F4")]
    public void An_icon_keeps_tag_characters_only_in_a_flag_that_exists(string served, string drawn) =>
        Assert.Equal(drawn, BoardText.CleanIcon(served));

    [Theory]
    [InlineData("https://github.com/acme/app/pull/42", true)]
    [InlineData("http://github.com/acme/app/pull/42", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("rex://focus/blk_1", false)]
    [InlineData("/acme/app/pull/42", false)]
    [InlineData("github.com/acme/app/pull/42", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_an_absolute_https_link_opens(string? served, bool opens) =>
        Assert.Equal(opens, BoardText.HttpsLink(served) is not null);
}
