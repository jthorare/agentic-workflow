using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Tour;

namespace Aw.Sindri.Ui.Tests.Tour;

/// <summary>The five-step first-run tour (#6111, Clawban parity row 109): steps, navigation, skip, replay, and announcements.</summary>
[Lane(TestLane.Unit)]
public sealed class FirstTourViewModelTests
{
    [Fact]
    public void The_tour_has_five_steps_covering_board_card_Mate_and_Needs_You()
    {
        var tour = new FirstTourViewModel();

        Assert.Equal(5, tour.Steps.Count);
        Assert.Equal(["welcome", "board", "card", "mate", "needs-you"], tour.Steps.Select(static s => s.Id), StringComparer.Ordinal);
        Assert.All(tour.Steps, static step =>
        {
            Assert.False(string.IsNullOrWhiteSpace(step.Title));
            Assert.False(string.IsNullOrWhiteSpace(step.Body));
            Assert.False(string.IsNullOrWhiteSpace(step.Shortcut));
        });
        var text = string.Join(' ', tour.Steps.Select(static s => s.Title + " " + s.Body));
        Assert.Contains("board", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("card", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Mate", text, StringComparison.Ordinal);
        Assert.Contains("Needs You", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Opening_starts_at_step_one_and_stepping_walks_through_to_Done()
    {
        var dismissed = 0;
        var tour = new FirstTourViewModel(() => dismissed++);

        tour.Open();

        Assert.True(tour.IsOpen);
        Assert.Equal((0, "Step 1 of 5", false, false, "Next"), (tour.StepIndex, tour.StepCounter, tour.CanGoBack, tour.IsLastStep, tour.PrimaryLabel));

        tour.Next();
        Assert.Equal((1, "Step 2 of 5", true, false, "Next"), (tour.StepIndex, tour.StepCounter, tour.CanGoBack, tour.IsLastStep, tour.PrimaryLabel));

        tour.Next();
        tour.Next();
        tour.Next();
        Assert.Equal((4, "Step 5 of 5", true, true, "Done"), (tour.StepIndex, tour.StepCounter, tour.CanGoBack, tour.IsLastStep, tour.PrimaryLabel));

        tour.Next();
        Assert.False(tour.IsOpen);
        Assert.True(tour.HasSeen);
        Assert.Equal(1, dismissed);
    }

    [Fact]
    public void Back_moves_to_the_previous_step_and_stops_at_step_one()
    {
        var tour = new FirstTourViewModel();
        tour.Open();

        tour.Back();
        Assert.Equal(0, tour.StepIndex);

        tour.Next();
        tour.Next();
        Assert.Equal(2, tour.StepIndex);

        tour.Back();
        Assert.Equal(1, tour.StepIndex);
    }

    [Fact]
    public void GoToStep_jumps_directly_to_the_chosen_step_and_ignores_out_of_range()
    {
        var tour = new FirstTourViewModel();
        tour.Open();

        tour.GoToStep(4);
        Assert.Equal((3, "Step 4 of 5"), (tour.StepIndex, tour.StepCounter));

        tour.GoToStep(0);
        tour.GoToStep(6);
        Assert.Equal(3, tour.StepIndex);
    }

    [Fact]
    public void Closing_early_skips_the_tour_and_marks_it_seen_once()
    {
        var dismissed = 0;
        var tour = new FirstTourViewModel(() => dismissed++);
        tour.Open();
        tour.Next();

        tour.Close();
        tour.Close();

        Assert.False(tour.IsOpen);
        Assert.True(tour.HasSeen);
        Assert.Equal(1, dismissed);
    }

    [Fact]
    public void OpenIfFirstRun_opens_only_before_seen_while_Open_always_replays_from_step_one()
    {
        var tour = new FirstTourViewModel();

        Assert.True(tour.OpenIfFirstRun());
        Assert.True(tour.IsOpen);
        Assert.False(tour.OpenIfFirstRun());

        tour.Next();
        tour.Close();

        Assert.False(tour.OpenIfFirstRun());
        Assert.False(tour.IsOpen);

        tour.Open();
        Assert.True(tour.IsOpen);
        Assert.Equal(0, tour.StepIndex);
    }

    [Fact]
    public void Restore_applies_seen_state_without_opening_and_dots_and_announcement_follow_steps()
    {
        var tour = new FirstTourViewModel();
        tour.Restore(hasSeen: true);

        Assert.True(tour.HasSeen);
        Assert.False(tour.IsOpen);
        Assert.False(tour.OpenIfFirstRun());

        tour.Open();
        Assert.Equal(5, tour.Dots.Count);
        Assert.True(tour.Dots[0].IsCurrent);
        Assert.False(tour.Dots[0].IsVisited);
        Assert.Contains("1 of 5", tour.Announcement, StringComparison.Ordinal);

        tour.GoToStep(3);
        Assert.True(tour.Dots[0].IsVisited);
        Assert.True(tour.Dots[1].IsVisited);
        Assert.True(tour.Dots[2].IsCurrent);
        Assert.False(tour.Dots[3].IsVisited);
        Assert.Contains("3 of 5", tour.Announcement, StringComparison.Ordinal);
        Assert.Contains(tour.Title, tour.Announcement, StringComparison.Ordinal);
    }
}
