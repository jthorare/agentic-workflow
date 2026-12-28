using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Microsoft.Playwright;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>
/// Issue 7048: page-part.js in real engines, WebKit (what the app shows pages with) and Chromium. By hand, as every browser test:
/// 'dotnet test --project tests/Aw.Sindri.Ui.Tests --filter-class "*PagePartScriptEngineTests"', with Playwright's browsers installed.
/// </summary>
[Lane(TestLane.Heavy)]
public sealed class PagePartScriptEngineTests
{
    private const string Secret = "hunter2-very-secret";

    [Theory]
    [InlineData("webkit")]
    [InlineData("chromium")]
    public async Task Each_kind_of_part_is_named_and_the_page_notices_nothing(string engine)
    {
        using var playwright = await Playwright.CreateAsync();
        Assert.SkipUnless(File.Exists(playwright[engine].ExecutablePath), $"Playwright's {engine} is not installed on this computer");
        await using var browser = await playwright[engine].LaunchAsync();
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 800, Height = 900 } });
        _ = await page.RouteAsync("http://localhost:5173/**", static route => route.FulfillAsync(new() { ContentType = "text/html", Path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "part-page.html") }));
        _ = await page.GotoAsync("http://localhost:5173/shop/checkout?token=in-the-query#frag");
        await page.FillAsync("#pw", Secret);
        await page.FillAsync("#card", Secret);
        await page.FillAsync("#note", Secret);
        await page.FillAsync("#rich", Secret);
        _ = await page.EvaluateAsync("document.querySelector('#scroller').scrollTop = 1000");
        _ = await page.EvaluateAsync("new Promise(done => setTimeout(() => { window.seen.length = 0; done(); }, 200))");

        var scrolled = await page.EvaluateAsync<int>("document.querySelector('#scroller').scrollTop");

        var pay = await Part(page, "#pay b");
        Assert.Equal(("button", "pay", "pay-now", "button", "Pay now", "checkout", "/shop/checkout"), (pay.Tag, pay.Id, pay.TestId, pay.Role, pay.Name, pay.Within, pay.Path));
        Assert.Equal((800, 900), (pay.WindowWidth, pay.WindowHeight));
        Assert.Equal("pay", (await Part(page, "#dot")).Id);
        Assert.Equal(("a", "link", "Terms"), Said(await Part(page, "#away")));
        Assert.Equal(("button", "button", "Refund"), Said(await Part(page, "#disabled")));
        var through = await Part(page, "#through");
        Assert.Equal(("Send again", true), (through.Name, through.Disabled));
        var third = await Part(page, "#third");
        Assert.Equal(("Plums", 3, 3), (third.Name, third.Item, third.Items));
        Assert.Equal("Deep one", (await Part(page, "#deep")).Name);
        Assert.Equal("In the shadow", (await Part(page, "#shadowed")).Name);
        Assert.Equal("In the frame", MarkedPart.Read(await page.EvaluateAsync<string>(await At(page, page.FrameLocator("#frame").Locator("#inner"))))?.Name);

        await NothingTypedLeaves(page);

        Assert.Empty(await page.EvaluateAsync<string[]>("window.seen"));
        Assert.Equal(scrolled, await page.EvaluateAsync<int>("document.querySelector('#scroller').scrollTop"));
        Assert.EndsWith("#frag", page.Url, StringComparison.Ordinal);
        Assert.Null(MarkedPart.Read(await page.EvaluateAsync<string>(PagePartScript.At(2, 2))));
    }

    private static async Task NothingTypedLeaves(IPage page)
    {
        var typed = new[] { await Raw(page, "#pw"), await Raw(page, "#card"), await Raw(page, "#note"), await Raw(page, "#rich") };
        Assert.All(typed, static answer => Assert.DoesNotContain(Secret, answer, StringComparison.Ordinal));
        Assert.Equal(["Password", "Card number", "Note", ""], typed.Select(static answer => MarkedPart.Read(answer)?.Name), StringComparer.Ordinal);
        Assert.Equal("password", MarkedPart.Read(typed[0])?.Type);
        Assert.DoesNotContain("abcdefghij", (await Part(page, "#two")).Name, StringComparison.Ordinal);
        Assert.DoesNotContain("in-the-query", await Raw(page, "#pay"), StringComparison.Ordinal);
    }

    private static (string Tag, string Role, string Name) Said(MarkedPart part) => (part.Tag, part.Role, part.Name);

    private static async Task<MarkedPart> Part(IPage page, string selector) => MarkedPart.Read(await Raw(page, selector)) ?? throw new InvalidOperationException("no part at " + selector);

    private static async Task<string> Raw(IPage page, string selector) => await page.EvaluateAsync<string>(await At(page, page.Locator(selector)));

    private static async Task<string> At(IPage page, ILocator locator)
    {
        var box = await locator.BoundingBoxAsync() ?? throw new InvalidOperationException("not drawn: " + locator.ToString());
        var size = page.ViewportSize ?? throw new InvalidOperationException("no window");
        return PagePartScript.At((box.X + (box.Width / 2)) / size.Width, (box.Y + (box.Height / 2)) / size.Height);
    }
}
