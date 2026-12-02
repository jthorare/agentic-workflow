namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The Files view's columns (#3675): a column with nothing to say in any row read so far is not drawn.</summary>
internal sealed partial class FileMapViewModel
{
    /// <summary>Whether any row read so far is for a feature.</summary>
    public bool HasForColumn => _entries.Any(static e => e.Features.Count > 0);

    /// <summary>Whether any row read so far has a ticket or a decision.</summary>
    public bool HasIntentColumn => _entries.Any(static e => e.Intent is { } intent && (intent.Records > 0 || intent.Decisions > 0));

    /// <summary>The widths of the header's and every row's columns (file, what it is for, tickets and decisions, symbols); a hidden column is 0.</summary>
    public string ColumnLayout => string.Join(',', "2*", HasForColumn ? "3*" : "0", HasIntentColumn ? "2*" : "0", "2*");
}
