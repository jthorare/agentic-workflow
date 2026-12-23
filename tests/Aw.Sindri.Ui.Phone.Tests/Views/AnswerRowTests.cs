using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Up to three short answers lie side by side on the closed phone; more are one under the other, however wide the screen is.</summary>
[Trait("Lane", "integration")]
public sealed class AnswerRowTests
{
    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public Task Answers_lie_side_by_side_only_up_to_three(int answers, bool side) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AnswerRowTests).Assembly).Dispatch(
        () =>
        {
            var row = new AnswerRow();
            for (var i = 0; i < answers; i++)
            {
                row.Children.Add(new Button { Content = "no" });
            }

            var window = new Window { Width = 866, Height = 669, Content = row };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(side, row.Children[0].Bounds.Y.Equals(row.Children[1].Bounds.Y));
            window.Close();
        },
        TestContext.Current.CancellationToken);
}
