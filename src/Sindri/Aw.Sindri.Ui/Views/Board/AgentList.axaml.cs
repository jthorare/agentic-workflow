using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The list of agents a start can take, drawn the same on an opened card and in the Add card form.</summary>
internal sealed partial class AgentList : ComboBox
{
    public AgentList()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ComboBox);
}
