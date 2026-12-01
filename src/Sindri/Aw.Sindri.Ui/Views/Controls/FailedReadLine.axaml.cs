using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.Views.Controls;

/// <summary>The line a failed or stale read draws (#3056): its sentence, Retry and a fix button when one exists. A click only calls the <see cref="FailedRead"/>.</summary>
internal sealed partial class FailedReadLine : UserControl
{
    /// <summary>The read the line draws.</summary>
    internal static readonly StyledProperty<FailedRead?> ReadProperty = AvaloniaProperty.Register<FailedReadLine, FailedRead?>(nameof(Read));

    /// <summary>Loads the line's XAML.</summary>
    public FailedReadLine()
    {
        InitializeComponent();
    }

    /// <summary>The read the line draws; null when there is none (the host hides the line).</summary>
    internal FailedRead? Read
    {
        get => GetValue(ReadProperty);
        set => SetValue(ReadProperty, value);
    }

    private void OnRetry(object? sender, RoutedEventArgs e) => _ = Read?.Retry(CancellationToken.None);

    private void OnFix(object? sender, RoutedEventArgs e) => _ = Read?.Fix?.Invoke(CancellationToken.None);
}
