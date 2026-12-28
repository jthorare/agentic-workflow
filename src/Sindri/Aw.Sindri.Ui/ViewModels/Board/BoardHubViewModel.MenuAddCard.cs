using System.ComponentModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The menu bar's "Add card" (<see cref="BoardHubViewModel"/>, continued; issue 6105): the add box of the To Do column, or the first one, opens once a board is drawn, with the keys.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The column whose add box is to take the keys, until it has them.</summary>
    internal BoardColumnViewModel? AddKeysFor { get; private set; }

    /// <summary><see cref="AddKeysFor"/> was set.</summary>
    internal event EventHandler? AddKeysAsked;

    /// <summary>Opens an add box now, or when the board's first read draws its columns.</summary>
    internal void BeginAddCardFromMenu()
    {
        ForgetMenuAddCard();
        if (Columns.Count > 0)
        {
            AddCardFromMenu();
            return;
        }

        PropertyChanged += OnBoardReadForMenu;
    }

    /// <summary>The add box has the keys.</summary>
    internal void AddKeysTaken() => AddKeysFor = null;

    // a request that still waits is let go: the person left the board, picked another, or there is none
    private void ForgetMenuAddCard()
    {
        PropertyChanged -= OnBoardReadForMenu;
        AddKeysFor = null;
    }

    private void OnBoardReadForMenu(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(IsEmpty), StringComparison.Ordinal) && IsEmpty)
        {
            ForgetMenuAddCard();
        }
        else if (string.Equals(e.PropertyName, nameof(HasBoard), StringComparison.Ordinal) && Columns.Count > 0)
        {
            ForgetMenuAddCard();
            AddCardFromMenu();
        }
    }

    private void AddCardFromMenu()
    {
        var column = Columns.FirstOrDefault(static c => c.IsTodo) ?? Columns[0];
        _ = BeginAddCard(column, CancellationToken.None);   // the form opens at once; its list of agents follows
        AddKeysFor = column;
        AddKeysAsked?.Invoke(this, EventArgs.Empty);
    }
}
