using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The threads of the pull request on screen, one view model each for as long as it is on screen (#2980): a newer read updates them and keeps what the person chose.</summary>
internal sealed class ReviewThreadsViewModel(TimeZoneInfo zone)
{
    private readonly Dictionary<string, ReviewThreadViewModel> _byId = new(StringComparer.Ordinal);
    private string _pull = string.Empty;

    /// <summary>In the order served: oldest first.</summary>
    public IReadOnlyList<ReviewThreadViewModel> All { get; private set; } = [];

    /// <summary>Takes a read of <paramref name="pull"/>'s threads.</summary>
    internal IReadOnlyList<ReviewThreadViewModel> Show(string pull, IReadOnlyList<ReviewThreadView> threads)
    {
        if (!string.Equals(pull, _pull, StringComparison.Ordinal))
        {
            (_pull, All) = (pull, []);
            _byId.Clear();
        }

        All = [.. threads.Select(One)];
        return All;
    }

    private ReviewThreadViewModel One(ReviewThreadView thread)
    {
        if (_byId.TryGetValue(thread.Id, out var held))
        {
            held.Update(thread, zone);
            return held;
        }

        return _byId[thread.Id] = new ReviewThreadViewModel(thread, zone);
    }
}
