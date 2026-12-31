using Aw.Sindri.Contracts.Boards;
namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Client-side interpretation of BoardBindingRowView.</summary>
internal static class BoardBindingRowViewExtensions
{
    extension(BoardBindingRowView value)
    {
        // why: InputMap is a dictionary, which records compare by reference; a changed one comes with a new Revision
        internal bool Same(BoardBindingRowView other) => (value with { InputMap = null, Skills = null }) == (other with { InputMap = null, Skills = null });
    }

}
