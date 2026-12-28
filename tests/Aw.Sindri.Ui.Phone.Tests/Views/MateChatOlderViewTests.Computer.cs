using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>The computer the chat reads from.</content>
public sealed partial class MateChatOlderViewTests
{
    // A conversation of numbered messages that answers 50 at a time, as Sindri does.
    private sealed class Computer(int count, int words = 3)
    {
        private readonly List<(TaskCompletionSource<Result<MateMessagesView>> Answer, long Before)> _held = [];

        public List<long> Asked { get; } = [];

        public bool Holds { get; init; }

        public int Fails { get; set; }

        public bool Silent { get; init; }

        public MateMessagesView Newest() => Silent ? new("a", "idle", [], Earlier: true, Before: count + 1) : Part(count + 1);

        public Task<Result<MateMessagesView>> Before(long before)
        {
            Asked.Add(before);
            if (Fails-- > 0)
            {
                return Task.FromResult<Result<MateMessagesView>>(SindriUiErrors.Unreachable.With("the link dropped"));
            }

            if (!Holds)
            {
                return Task.FromResult<Result<MateMessagesView>>(Part((int)before));
            }

            var answer = new TaskCompletionSource<Result<MateMessagesView>>();
            _held.Add((answer, before));
            return answer.Task;
        }

        public void Release()
        {
            foreach (var (answer, before) in _held)
            {
                answer.SetResult(Part((int)before));
            }

            _held.Clear();
        }

        private MateMessagesView Part(int before)
        {
            var from = Math.Max(1, before - 50);
            return new MateMessagesView("a", "idle", [.. Enumerable.Range(from, before - from).Select(i => Said(i, words))], from > 1, Before: (Silent || before <= count) && from > 1 ? from : null);
        }
    }
}
