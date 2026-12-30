using System.Globalization;
using Aw.Evidence.Core.Browser;
using Microsoft.Playwright;

namespace Aw.Evidence.Infrastructure.Browser;

/// <summary>Watches what the main frame's documents came with and whether one of them threw. Playwright raises these events on its own thread.</summary>
internal sealed class PageWatch
{
    // a page that drew nothing: no text, and nothing that shows without text
    private const string IsBlank = "() => !document.body || (document.body.innerText.trim() === '' && !document.body.querySelector('img,svg,canvas,video,iframe,input,button,select,textarea'))";
    private const int FirstError = 400;
    private readonly Lock _gate = new();
    private readonly IPage _page;
    private int? _status;
    private int? _refused;
    private bool _threw;

    internal PageWatch(IPage page)
    {
        _page = page;
        page.Response += (_, response) =>
        {
            // why this order: a request that is no navigation may have no frame
            if (response.Request.IsNavigationRequest && response.Frame == page.MainFrame)
            {
                Opened(response.Status);
            }
        };
        page.PageError += (_, _) => Threw();
    }

    /// <summary>What is known since the last look.</summary>
    /// <returns>The state.</returns>
    internal async Task<PageState> LookAsync()
    {
        int? status;
        int? refused;
        bool threw;
        lock (_gate)
        {
            (status, refused, threw) = (_status, _refused, _threw);
            _refused = status >= FirstError ? status : null;   // why: while the error page is still there, the next step stands on it too
        }

        return new PageState(status, refused is { } code ? string.Create(CultureInfo.InvariantCulture, $"the page answered {code}")
            : threw ? await BlankAsync().ConfigureAwait(false)
            : null);
    }

    private async Task<string?> BlankAsync()
    {
        try
        {
            return await _page.EvaluateAsync<bool>(IsBlank).ConfigureAwait(false) ? "the page crashed and shows nothing" : null;
        }
        catch (PlaywrightException)
        {
            return "the page had an error and can't be read";
        }
    }

    private void Opened(int status)
    {
        lock (_gate)
        {
            _status = status;
            _threw = false;
            if (status >= FirstError)
            {
                _refused = status;
            }
        }
    }

    private void Threw()
    {
        lock (_gate)
        {
            _threw = true;
        }
    }
}
