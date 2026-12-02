namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The Files view's headings and words.</summary>
internal sealed partial class FileMapViewModel
{
    /// <summary>The symbols column's heading.</summary>
    public string ColSymbols { get; } = Labels.ContextSymbolsColumn;

    /// <summary>The heading with where the names came from ("symbols · from 7c3e1a2", "· stale"): provenance in words, since a dimmed cell says it by colour alone. When the index cannot answer, each cell says why instead.</summary>
    public string SymbolsHeading => Symbols is { Unavailable: false } column ? Labels.Dots(ColSymbols, column.Caption) : ColSymbols;

    /// <summary>The first column's heading.</summary>
    public string ColFile { get; } = Labels.ContextFilesColFile;

    /// <summary>The second column's heading.</summary>
    public string ColFor { get; } = Labels.ContextFilesColFor;

    /// <summary>The third column's heading.</summary>
    public string ColIntent { get; } = Labels.ContextMapAreaIntent;

    /// <summary>The breadcrumb's name.</summary>
    public string CrumbsName { get; } = Labels.ContextFilesCrumbsName;

    /// <summary>The word while a folder is read.</summary>
    public string LoadingWord { get; } = Labels.ContextFilesLoading;

    /// <summary>The word for a folder with nothing in it.</summary>
    public string EmptyWord { get; } = Labels.ContextFilesEmpty;

    /// <summary>The filter box's hint.</summary>
    public string FilterHint { get; } = Labels.ContextFilesFilter;
}
