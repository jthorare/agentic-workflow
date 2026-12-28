using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Storage;

/// <summary>Writes of typed text wait at most half a second and stay in order.</summary>
[Lane(TestLane.Unit)]
public sealed class LateWritesTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<string> _written = [];

    [Fact]
    public void Typing_writes_the_newest_text_half_a_second_after_the_first_key()
    {
        var writes = new LateWrites(_clock);

        writes.Later("chat", () => _written.Add("a"));
        After(300);
        writes.Later("chat", () => _written.Add("ab"));
        After(199);
        Assert.Empty(_written);
        After(1);

        Assert.Equal(["ab"], _written);
        writes.Later("chat", () => _written.Add("abc"));
        After(500);
        Assert.Equal(["ab", "abc"], _written);
    }

    [Fact]
    public void A_write_at_once_takes_the_place_of_the_one_that_waits()
    {
        var writes = new LateWrites(_clock);
        writes.Later("chat", () => _written.Add("old"));
        writes.Later("other", () => _written.Add("other"));

        writes.Now("chat", () => _written.Add("new"));

        Assert.Equal(["new"], _written);
        After(500);
        Assert.Equal(["new", "other"], _written);
    }

    [Fact]
    public void A_flush_writes_all_that_waits_and_nothing_twice()
    {
        var writes = new LateWrites(_clock);
        writes.Later("chat", () => _written.Add("chat"));
        writes.Later("prompt", () => _written.Add("prompt"));

        writes.Flush();

        Assert.Equal(["chat", "prompt"], _written.Order(StringComparer.Ordinal));
        After(500);
        writes.Flush();
        Assert.Equal(2, _written.Count);
    }

    private void After(int milliseconds) => _clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
}
