using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Testing;

/// <summary>What every <see cref="IWebEngine"/> does before a browser is needed: the fake, and the desktop's adapter with its library lookup replaced.</summary>
public abstract class WebEngineContract
{
    /// <summary>An engine that is ready.</summary>
    /// <returns>The engine.</returns>
    protected abstract IWebEngine Ready();

    /// <summary>An engine whose browser library isn't installed.</summary>
    /// <returns>The engine.</returns>
    protected abstract IWebEngine NotInstalled();

    /// <summary>Runs a body where the engine's controls may be made.</summary>
    /// <param name="body">The body.</param>
    /// <returns>A task that ends with the body.</returns>
    protected abstract Task OnUi(Func<Task> body);

    [Fact]
    public void A_ready_engine_misses_nothing() => Expect.True(Ready().Missing is null);

    [Fact]
    public void An_engine_that_is_not_installed_says_what_to_install() => Expect.True(NotInstalled().Missing is { Length: > 0 });

    [Fact]
    public Task A_page_that_no_window_ever_showed_closes() => OnUi(async () =>
    {
        var page = Ready().Open(static _ => true);
        page.Go(new Uri("http://localhost:5173/"));

        await page.Close().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(true);
    });

    [Fact]
    public Task A_page_that_is_not_there_yet_or_no_more_has_no_answer_and_no_picture() => OnUi(async () =>
    {
        var page = Ready().Open(static _ => true);
        var reads = page as IMarkablePage;
        Expect.True(reads is not null);
        Expect.True(await reads!.Run("'here'", TestContext.Current.CancellationToken).ConfigureAwait(true) is null);
        Expect.True(await reads.Picture(default, TestContext.Current.CancellationToken).ConfigureAwait(true) is null);

        await page.Close().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(true);

        Expect.True(await reads.Run("'here'", TestContext.Current.CancellationToken).ConfigureAwait(true) is null);
        Expect.True(await reads.Picture(default, TestContext.Current.CancellationToken).ConfigureAwait(true) is null);
    });

    [Fact]
    public Task A_page_that_may_not_open_its_first_address_stays_empty() => OnUi(async () =>
    {
        List<Uri> asked = [];
        var page = Ready().Open(address =>
        {
            asked.Add(address);
            return false;
        });

        List<WebPageEventArgs> told = [];
        page.Changed += (_, e) => told.Add(e);

        page.Go(new Uri("http://example.test/"));

        Expect.True(asked.Count == 1);
        Expect.True(told is [{ Step: WebPageStep.Refused, Address.Host: "example.test" }]);
        await page.Close().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(true);
    });
}
