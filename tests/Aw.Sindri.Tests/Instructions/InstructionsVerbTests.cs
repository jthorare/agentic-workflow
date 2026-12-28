using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Instructions;

/// <summary>The words 'sindri instructions' takes.</summary>
public sealed class InstructionsVerbTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData(true, "show")]
    [InlineData(true, "show", "--board", "brd-1", "--json")]
    [InlineData(true, "set", "--text", "Use tabs.")]
    [InlineData(true, "set", "--board", "brd-1", "--stdin")]
    [InlineData(false, "set")]
    [InlineData(false, "set", "--text", "a", "--stdin")]
    [InlineData(false, "show", "--text", "a")]
    [InlineData(false, "show", "--board")]
    [InlineData(false, "drop")]
    public void Only_the_two_forms_parse(bool taken, params string[] words) => Assert.Equal(taken, InstructionsVerbs.Parse(words) is not null);
}
