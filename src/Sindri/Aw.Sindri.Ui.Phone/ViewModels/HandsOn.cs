namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Whether a person is busy with a list: with a finger on it, scrolling it, or typing in it.</summary>
internal sealed class HandsOn
{
    private readonly HashSet<int> _fingers = [];

    /// <summary>Gets or sets a value indicating whether the list scrolls under a finger, or still runs on.</summary>
    internal bool Scrolls { get; set; }

    /// <summary>Gets or sets a value indicating whether a person types in the list.</summary>
    internal bool Types { get; set; }

    /// <summary>Gets a value indicating whether the list must stay as it is.</summary>
    internal bool Any => _fingers.Count > 0 || Scrolls || Types;

    /// <summary>A finger came down.</summary>
    /// <param name="finger">Which one.</param>
    internal void Down(int finger) => _ = _fingers.Add(finger);

    /// <summary>A finger lifted, or its touch was taken away.</summary>
    /// <param name="finger">Which one.</param>
    internal void Up(int finger) => _ = _fingers.Remove(finger);

    /// <summary>The list left the screen: no touch goes on, and the end of one may never be told. What is being typed stays.</summary>
    internal void Left()
    {
        _fingers.Clear();
        Scrolls = false;
    }
}
