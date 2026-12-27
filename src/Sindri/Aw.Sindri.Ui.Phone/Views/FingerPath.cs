using Avalonia;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>Which way a finger went last in one drag. The deltas and the coast count the same way: the way the page moves.</summary>
internal sealed class FingerPath
{
    /// <summary>Takes one move of the drag.</summary>
    internal void Moved(Vector delta)
    {
    }

    /// <summary>Whether a coast at this speed goes back against the finger.</summary>
    internal bool Against(Vector coast) => false;
}
