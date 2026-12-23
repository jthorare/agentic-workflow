using System.Runtime.CompilerServices;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>
/// One Open in Rex per target at a time, for every button that has one (board card, quick action, Rex wall, Mate). A press while one is on its way gets that one's answer:
/// a second request would open a second Rex window.
/// </summary>
internal static class RexOpens
{
    private static readonly ConditionalWeakTable<ISindriApi, Dictionary<string, Task<Result<FocusRexResult>>>> _onTheWay = [];

    internal static Task<Result<FocusRexResult>> FocusRexOnce(this ISindriApi api, Uri url, string block, CancellationToken cancellationToken) =>
        Once(api, "block " + block, () => api.FocusRex(url, block, cancellationToken));

    internal static Task<Result<FocusRexResult>> FocusRexSessionOnce(this ISindriApi api, Uri url, string session, CancellationToken cancellationToken) =>
        Once(api, "session " + session, () => api.FocusRexSession(url, session, cancellationToken));

    private static async Task<Result<FocusRexResult>> Once(ISindriApi api, string target, Func<Task<Result<FocusRexResult>>> ask)
    {
        var onTheWay = _onTheWay.GetOrCreateValue(api);
        Task<Result<FocusRexResult>>? request;
        lock (onTheWay)
        {
            if (!onTheWay.TryGetValue(target, out request) || request.IsCompleted)
            {
                onTheWay[target] = request = ask();
            }
        }

        return await request.ConfigureAwait(true);
    }
}
