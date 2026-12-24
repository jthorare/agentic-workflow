namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Tells which path updates of the phone are another network.</summary>
public sealed class NetworkShape
{
    /// <summary>Takes one path update.</summary>
    /// <param name="usable">Whether anything can be reached over it.</param>
    /// <param name="interfaces">The interfaces it has, in the phone's order, each as its name and type.</param>
    /// <returns>True when it is another network than the last one.</returns>
    public bool Changed(bool usable, IReadOnlyList<string> interfaces) => throw new NotSupportedException();
}
