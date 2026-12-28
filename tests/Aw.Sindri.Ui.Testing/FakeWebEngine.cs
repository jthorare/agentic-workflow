using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Testing;

/// <summary>A web engine with no browser: it remembers its pages, and the test says what happens to them.</summary>
internal sealed class FakeWebEngine : IWebEngine
{
    private readonly List<FakeWebPage> _pages = [];

    /// <inheritdoc />
    public string? Missing { get; init; }

    /// <summary>Every page opened, in order.</summary>
    public IReadOnlyList<FakeWebPage> Pages => _pages;

    /// <summary>The page opened last.</summary>
    public FakeWebPage Last => _pages[^1];

    /// <inheritdoc />
    public IWebPage Open(Func<Uri, bool> mayOpen)
    {
        var page = new FakeWebPage(mayOpen);
        _pages.Add(page);
        return page;
    }
}
