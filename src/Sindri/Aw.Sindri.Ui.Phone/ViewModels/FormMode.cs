namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the computer form is open for.</summary>
internal enum FormMode
{
    /// <summary>A new computer.</summary>
    Add,

    /// <summary>The password again, for a computer whose other fields are filled.</summary>
    Password,

    /// <summary>The name and address of a saved computer; no password.</summary>
    Edit,
}
