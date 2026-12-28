using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The one rule for a sheet that holds typed text (<see cref="ShellViewModel"/>, continued): open or waiting on another page, nothing replaces it.</summary>
internal sealed partial class ShellViewModel
{
#pragma warning disable IDE0072 // the other kinds have nothing typed to lose
    private ITypedSheet? TypedSheet => SheetLink?.Kind switch
    {
        DeepLinkKind.Issue => IssueSheet,
        DeepLinkKind.PageSheet => ActivePageSheet,
        DeepLinkKind.AddSeveralPages => ActiveAddSeveralPages,
        DeepLinkKind.PinSheet => PinSheetContent as ITypedSheet,
        DeepLinkKind.FixTaskSheet => ReviewFix,
        DeepLinkKind.Project => ProjectSheet,
        DeepLinkKind.ProjectAdd => ProjectAdd,
        DeepLinkKind.Decision => Decision,
        _ => null,
    };
#pragma warning restore IDE0072

    /// <summary>Asked before another sheet is made or opened: one holding typed text comes up on its page with its question, and the line says why nothing else opened.</summary>
    /// <returns>True when the sheet stays and nothing else may open.</returns>
    internal bool KeepsTypedSheet()
    {
        if (!_sheetOpened || TypedSheet is not { HoldsTypedText: true } sheet)
        {
            return false;
        }

        if (!IsSheetOpen)
        {
            GoTo(_sheetPage);
        }

        sheet.AskToDiscard();
        if (SheetLink is { } link)
        {
            ForgetRowSheetUnless(link);
        }

        _line.Say(Labels.SheetHoldsText);
        return true;
    }
}
