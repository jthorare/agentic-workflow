using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A board or column pill: the filled look says nothing aloud, so its words say that it is picked.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneChoiceTests
{
    [Theory]
    [InlineData(true, "Sprint, selected")]
    [InlineData(false, "Sprint")]
    public void The_one_that_shows_is_said_as_selected(bool isOn, string said) =>
        Assert.Equal(said, new PhoneChoice("Sprint", isOn, new PhoneCommand(static () => { })).Said);
}
