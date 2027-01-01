using System.Text;
using Aw.Evidence.Core.Ios;

namespace Aw.Evidence.Tests.Ios;

public sealed class PhoneTreeReaderTests
{
    private static byte[] Nested(int levels)
    {
        const string Open = """{"id":"0","type":"Panel","automationId":null,"name":null,"text":null,"visible":true,"enabled":true,"x":0,"y":0,"width":1.5,"height":2,"children":[""";
        return Encoding.UTF8.GetBytes("""{"root":""" + string.Concat(Enumerable.Repeat(Open, levels)) + string.Concat(Enumerable.Repeat("]}", levels)) + "}");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_tree_as_deep_as_the_driver_reports_is_read_to_its_end()
    {
        var node = PhoneTreeReader.Read(Nested(64)).Value;
        var levels = 1;
        for (; node.Children is [var child]; node = child)
        {
            levels++;
        }

        Assert.Equal((64, 1.5), (levels, node.Width));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_deeper_tree_is_refused_because_the_driver_cut_it() =>
        Assert.Contains("deeper than", PhoneTreeReader.Read(Nested(65)).Error.Message, StringComparison.Ordinal);

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"root":{"type":1}}""")]
    public void Anything_else_is_refused(string text) => Assert.True(PhoneTreeReader.Read(Encoding.UTF8.GetBytes(text)).IsError);
}
